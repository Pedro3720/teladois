package app.teladois

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.AudioTimestamp
import android.os.Process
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
    private val player = thread(name = "teladois-som-toca") { play() }

    fun add(pcm: ByteArray) {
        if (failed) throw IOException("a saída de som parou")
        buffer.add(pcm)
        synchronized(lock) { lock.notifyAll() }
    }

    fun stats(): ByteArray = Link.soundStats(Pcm.ms(buffer.queued), outputMs, track.underrunCount, buffer.drops)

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
            while (!closed) {
                val block = buffer.take()
                if (block == null) {
                    synchronized(lock) { if (!closed) lock.wait(WAIT_MS) }
                    continue
                }
                if (blocks++ % CHECK_BLOCKS == 0) {
                    val call = SpeakerService.inCall()
                    if (call != muted) track.setVolume(if (call) 0f else 1f)
                    muted = call
                    outputMs = waiting(written)
                }
                val count = track.write(block, 0, block.size)
                if (count < 0) throw IOException("erro $count")
                written += count / 2
            }
        } catch (_: Exception) {
            failed = !closed
        }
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
            .setBufferSizeInBytes(maxOf(smallest, Pcm.frames(OUTPUT_MS) * Pcm.FRAME_BYTES))
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .build()
        // O Android arredonda para cima se for pouco para este aparelho.
        track.setBufferSizeInFrames(Pcm.frames(OUTPUT_MS))
        return track
    }

    private companion object {
        const val OUTPUT_MS = 20
        const val WAIT_MS = 100L
        const val CHECK_BLOCKS = 50 // meio segundo
    }
}
