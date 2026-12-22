package app.teladois

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.Surface
import java.io.IOException
import java.util.concurrent.ConcurrentHashMap
import kotlin.concurrent.thread

/**
 * H.264 direto para a tela. Toda imagem é decodificada, porque a seguinte depende dela; as prontas aparecem em ordem e só
 * as que passam de [imagesToSkip] são puladas.
 */
class ScreenDecoder(surface: Surface, width: Int, height: Int) {
    private val codec = MediaCodec.createDecoderByType(MIME)
    private val receivedAt = ConcurrentHashMap<Long, Long>()
    private val counters = Any()
    private var received = 0
    private var delivered = 0
    private var displayed = 0
    private var reportsDisplayed = false
    private var dropped = 0
    private var bytes = 0
    private var delaySum = 0L
    private var delayMax = 0L
    @Volatile private var running = true
    private val output: Thread

    init {
        try {
            val format = MediaFormat.createVideoFormat(MIME, width, height)
            format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, MAX_IMAGE)
            format.setInteger(MediaFormat.KEY_PRIORITY, 0)
            if (Build.VERSION.SDK_INT >= 30 &&
                codec.codecInfo.getCapabilitiesForType(MIME).isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)
            ) {
                format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            // O Android avisa as imagens que apareceram mesmo; nem todo aparelho avisa.
            codec.setOnFrameRenderedListener({ _, _, _ ->
                synchronized(counters) {
                    reportsDisplayed = true
                    displayed++
                }
            }, Handler(Looper.getMainLooper()))
            codec.configure(format, surface, null, 0)
            codec.start()
        } catch (e: RuntimeException) {
            codec.release()
            throw e
        }
        output = thread(name = "teladois-imagem") { showLoop() }
    }

    fun feed(video: Link.Frame) {
        val size = video.payload.size - Link.VIDEO_HEADER
        val time = Link.timestamp(video)
        val index = codec.dequeueInputBuffer(INPUT_WAIT_US)
        if (index < 0) throw IOException("o decodificador parou")
        val buffer = codec.getInputBuffer(index) ?: throw IOException("sem espaço para a imagem")
        if (size > buffer.capacity()) throw IOException("imagem grande demais")
        buffer.clear()
        buffer.put(video.payload, Link.VIDEO_HEADER, size)
        receivedAt[time] = System.nanoTime()
        synchronized(counters) {
            received++
            bytes += size
        }
        codec.queueInputBuffer(index, 0, size, time, if (Link.isKeyframe(video)) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
    }

    /** Os contadores do STATS desde a última chamada. O tempo vai da chegada até a entrega para a tela. */
    fun takeStats(): IntArray = synchronized(counters) {
        val average = if (delivered == 0) 0 else (delaySum / delivered).toInt()
        val fields = intArrayOf(received, if (reportsDisplayed) displayed else delivered, dropped, bytes, 0, 0, average, delayMax.toInt(), 0)
        received = 0
        delivered = 0
        displayed = 0
        dropped = 0
        bytes = 0
        delaySum = 0
        delayMax = 0
        fields
    }

    fun close() {
        running = false
        output.join(1000)
        try {
            codec.stop()
        } catch (_: IllegalStateException) {
            // Já tinha parado (a tela sumiu primeiro).
        }
        codec.release()
    }

    private fun showLoop() {
        val info = MediaCodec.BufferInfo()
        val ready = ArrayDeque<Pair<Int, Long>>()
        try {
            while (running) {
                var index = codec.dequeueOutputBuffer(info, OUTPUT_WAIT_US)
                while (index >= 0) {
                    ready.addLast(Pair(index, info.presentationTimeUs))
                    index = codec.dequeueOutputBuffer(info, 0)
                }
                repeat(imagesToSkip(ready.size)) {
                    val (old, time) = ready.removeFirst()
                    codec.releaseOutputBuffer(old, false)
                    receivedAt.remove(time)
                    synchronized(counters) { dropped++ }
                }
                while (ready.isNotEmpty()) {
                    val (next, time) = ready.removeFirst()
                    codec.releaseOutputBuffer(next, true)
                    val delay = receivedAt.remove(time)?.let { (System.nanoTime() - it) / 1000 } ?: 0
                    synchronized(counters) {
                        delivered++
                        delaySum += delay
                        delayMax = maxOf(delayMax, delay)
                    }
                }
            }
        } catch (_: IllegalStateException) {
            // A tela sumiu ou o decodificador falhou: a próxima imagem recebida encerra a conexão.
        }
    }

    private companion object {
        const val MIME = MediaFormat.MIMETYPE_VIDEO_AVC
        const val MAX_IMAGE = 2 * 1024 * 1024
        const val INPUT_WAIT_US = 1_000_000L
        const val OUTPUT_WAIT_US = 10_000L
    }
}
