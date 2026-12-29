package app.teladois

import java.io.DataInputStream
import java.io.IOException
import java.nio.ByteBuffer

/** Mensagens entre o PC e o celular: [tipo: 1 byte][tamanho: 4 bytes][dados], sempre big-endian. Sem nada do Android. */
object Link {
    const val HELLO = 1
    const val CONFIG = 2
    const val VIDEO = 3
    const val PING = 5
    const val PONG = 6
    const val BYE = 7
    const val VIDEO_END = 8
    const val STATS = 9
    const val SOUND = 10
    const val SOUND_STATS = 11
    const val VERSION = 1
    const val VIDEO_HEADER = 9
    private const val MAX_PAYLOAD = 16 * 1024 * 1024

    class Frame(val type: Int, val payload: ByteArray)

    data class Config(val width: Int, val height: Int)

    fun encode(type: Int, payload: ByteArray = ByteArray(0)): ByteArray =
        ByteBuffer.allocate(5 + payload.size).put(type.toByte()).putInt(payload.size).put(payload).array()

    fun hello(width: Int, height: Int): ByteArray =
        encode(HELLO, ByteBuffer.allocate(10).putShort(VERSION.toShort()).putInt(width).putInt(height).array())

    /** Os 9 contadores do STATS, na ordem do protocolo. */
    fun stats(fields: IntArray): ByteArray {
        require(fields.size == 9)
        val payload = ByteBuffer.allocate(36)
        fields.forEach { payload.putInt(it) }
        return encode(STATS, payload.array())
    }

    /** O que o PC anota sobre o som: fila e saída em milissegundos, falhas da saída e descartes da fila. */
    fun soundStats(queueMs: Int, outputMs: Int, underruns: Int, drops: Int): ByteArray =
        encode(SOUND_STATS, ByteBuffer.allocate(16).putInt(queueMs).putInt(outputMs).putInt(underruns).putInt(drops).array())

    /** A próxima mensagem inteira; lança [IOException] no fim da conexão ou num tamanho impossível. */
    fun read(input: DataInputStream, limit: Int = MAX_PAYLOAD): Frame {
        val type = input.readUnsignedByte()
        val size = input.readInt()
        if (size !in 0..limit) throw IOException("tamanho inválido: $size")
        return Frame(type, ByteArray(size).also(input::readFully))
    }

    fun config(frame: Frame): Config? {
        if (frame.type != CONFIG || frame.payload.size != 10) return null
        val data = ByteBuffer.wrap(frame.payload)
        val config = Config(data.getInt(), data.getInt())
        return config.takeIf { it.width in 2..8192 && it.height in 2..8192 }
    }

    fun isKeyframe(video: Frame) = video.payload[0].toInt() and 1 != 0

    fun timestamp(video: Frame) = ByteBuffer.wrap(video.payload).getLong(1)
}

/** 32 dígitos hexadecimais viram 16 bytes; qualquer outra coisa vira null. */
fun parseCode(hex: String?): ByteArray? {
    if (hex == null || !Regex("[0-9a-fA-F]{32}").matches(hex)) return null
    return ByteArray(16) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}

/**
 * Quantas imagens prontas pular. Duas juntas são normais (o decodificador entrega em pares) e a tela mostra uma depois da
 * outra; acima disso é atraso acumulado, e as mais antigas saem.
 */
fun imagesToSkip(ready: Int): Int = maxOf(0, ready - 2)

/** O maior tamanho com a proporção do vídeo que cabe na tela. */
fun fit(screenWidth: Int, screenHeight: Int, videoWidth: Int, videoHeight: Int): Pair<Int, Int> {
    val byWidth = screenWidth.toLong() * videoHeight / videoWidth
    return if (byWidth <= screenHeight) Pair(screenWidth, byWidth.toInt())
    else Pair((screenHeight.toLong() * videoWidth / videoHeight).toInt(), screenHeight)
}
