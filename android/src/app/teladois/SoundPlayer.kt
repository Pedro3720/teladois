package app.teladois

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.AudioTimestamp
import android.os.Process
import android.util.Log
import java.io.Closeable
import java.io.IOException
import kotlin.concurrent.thread

/** Toca a fila na saída de som do celular, com a menor demora que ele permitir. */
class SoundPlayer : Closeable {
    private val buffer = SoundBuffer()
    private val track = createTrack()
    private val lock = Object()
    @Volatile private var closed = false
    @Volatile private var failed = false
    @Volatile private var outputMs = 0
    @Volatile private var gaps = 0
    @Volatile private var starvedAt = 0L // quando a saída esvaziou; 0 = tocando
    private val player = thread(name = "teladois-som-toca") { play() }

    fun add(pcm: ByteArray) {
        if (failed) throw IOException("a saída de som parou")
        val starved = starvedAt
        // Som de verdade logo depois da falta: foi atraso do PC, não silêncio.
        if (starved != 0L && System.nanoTime() - starved < LATE_NS && pcm.any { it != 0.toByte() }) {
            starvedAt = 0
            gaps++
            buffer.growTarget()
        }
        buffer.add(pcm)
        synchronized(lock) { lock.notifyAll() }
    }

    fun stats(): ByteArray = Link.soundStats(Pcm.ms(buffer.queued), outputMs, gaps, buffer.drops)

    override fun close() {
        closed = true
        synchronized(lock) { lock.notifyAll() }
        player.join(1_000)
        track.release()
    }

    private fun play() {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
        try {
            track.play()
            var written = 0L
            var blocks = 0
            var muted = false
            var dry = true // a saída esvaziou
            var rested = true // esvaziou desde a última conferência: a falha dela não é falta de folga
            var underruns = 0
            var emptyAt = 0L
            while (!closed) {
                val block = buffer.take()
                if (block == null) {
                    val now = System.nanoTime()
                    if (emptyAt == 0L) emptyAt = now
                    if (!dry && now - emptyAt > track.bufferSizeInFrames * 1_000_000_000L / Pcm.RATE) {
                        dry = true
                        buffer.refill()
                        starvedAt = now
                    }
                    synchronized(lock) { if (!closed) lock.wait(if (dry) WAIT_MS else SHORT_WAIT_MS) }
                    continue
                }
                emptyAt = 0
                starvedAt = 0
                rested = rested || dry
                dry = false
                if (blocks++ % CHECK_BLOCKS == 0) {
                    val call = SpeakerService.inCall()
                    if (call != muted) track.setVolume(if (call) 0f else 1f)
                    muted = call
                    outputMs = waiting(written)
                    val now = track.underrunCount
                    if (now > underruns && !rested) {
                        gaps += now - underruns
                        growOutput()
                    }
                    underruns = now
                    rested = false
                }
                val count = track.write(block, 0, block.size)
                if (count < 0) throw IOException("erro $count")
                written += count / 2
            }
        } catch (_: Exception) {
            failed = !closed
        }
    }

    /** A saída picou com som na fila: este aparelho precisa de mais folga. */
    private fun growOutput() {
        val size = track.bufferSizeInFrames
        val larger = track.setBufferSizeInFrames(minOf(size + Pcm.BLOCK, Pcm.frames(MAX_OUTPUT_MS)))
        if (larger > size) buffer.setOutput(larger)
    }

    /** Milissegundos entre escrever e ouvir, segundo o Android; 0 se ele ainda não sabe. */
    private fun waiting(written: Long): Int {
        val time = AudioTimestamp()
        if (!track.getTimestamp(time)) return 0
        val heard = time.framePosition + (System.nanoTime() - time.nanoTime) * Pcm.RATE / 1_000_000_000
        return Pcm.ms((written - heard).coerceIn(0, Pcm.RATE.toLong()).toInt())
    }

    private fun createTrack(): AudioTrack {
        val format = AudioFormat.Builder()
            .setSampleRate(Pcm.RATE)
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
            .build()
        val smallest = AudioTrack.getMinBufferSize(Pcm.RATE, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
        val track = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build()
            )
            .setAudioFormat(format)
            .setBufferSizeInBytes(maxOf(smallest, Pcm.frames(MAX_OUTPUT_MS) * Pcm.FRAME_BYTES))
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .build()
        // Sem a via rápida (fone Bluetooth, por exemplo), o Android mistura em ciclos maiores e 20 ms não bastam.
        val fast = track.performanceMode == AudioTrack.PERFORMANCE_MODE_LOW_LATENCY
        val wanted = if (fast) Pcm.frames(OUTPUT_MS) else (smallest / Pcm.FRAME_BYTES).coerceIn(Pcm.frames(SLOW_OUTPUT_MS), Pcm.frames(MAX_OUTPUT_MS))
        val real = track.setBufferSizeInFrames(wanted)
        buffer.setOutput(if (real > 0) real else track.bufferSizeInFrames)
        Log.i("TelaDois", "som do PC: via rápida $fast, saída de ${Pcm.ms(track.bufferSizeInFrames)} ms")
        return track
    }

    private companion object {
        const val OUTPUT_MS = 20
        const val SLOW_OUTPUT_MS = 40
        const val MAX_OUTPUT_MS = 80
        const val WAIT_MS = 100L
        const val SHORT_WAIT_MS = 5L
        const val LATE_NS = 200_000_000L
        const val CHECK_BLOCKS = 50 // meio segundo
    }
}
