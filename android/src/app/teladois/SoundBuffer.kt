package app.teladois

/** Som do alto-falante: PCM de 16 bits, estéreo, 48 kHz. Um "quadro" é um par de amostras (esquerda e direita). */
object Pcm {
    const val RATE = 48_000
    const val FRAME_BYTES = 4
    const val BLOCK = RATE / 100 // 10 ms

    fun ms(frames: Int): Int = frames * 1000 / RATE

    fun frames(ms: Int): Int = RATE / 1000 * ms
}

/**
 * Fila entre o cabo e a saída de som. Cada placa de som tem o próprio relógio, então a fila cresceria ou secaria aos poucos:
 * cada bloco sai com até [MAX_STRETCH] quadros a mais ou a menos para ela ficar no alvo. Sem nada do Android.
 */
class SoundBuffer {
    private val left = ShortArray(CAPACITY)
    private val right = ShortArray(CAPACITY)
    private var head = 0
    private var size = 0
    private var filling = true
    private var target = TARGET
    private var output = Pcm.frames(20)
    private var error = 0.0 // suavizado: os blocos chegam até alguns milissegundos antes ou depois

    /** Quantas vezes o excesso foi jogado fora desde o começo. */
    @get:Synchronized
    var drops = 0
        private set

    /** A saída de som guarda [frames] quadros: a fila junta isso a mais antes de começar, porque ela engole tudo de uma vez. */
    @Synchronized
    fun setOutput(frames: Int) {
        output = frames
    }

    /** A saída também esvaziou: junta som de novo antes de voltar a tocar. */
    @Synchronized
    fun refill() {
        filling = true
    }

    /** O PC atrasou e o som falhou: guarda um pouco mais daqui para a frente. */
    @Synchronized
    fun growTarget() {
        target = minOf(target + Pcm.BLOCK, MAX_TARGET)
    }

    private val limit get() = target + SPARE

    private val start get() = minOf(target + output, limit - Pcm.BLOCK)

    @get:Synchronized
    val queued: Int get() = size

    /** Som s16le estéreo que chegou do PC. */
    @Synchronized
    fun add(pcm: ByteArray) {
        for (at in 0..pcm.size - Pcm.FRAME_BYTES step Pcm.FRAME_BYTES) {
            if (size == CAPACITY) skip(1)
            val tail = (head + size) % CAPACITY
            left[tail] = sample(pcm, at)
            right[tail] = sample(pcm, at + 2)
            size++
        }
        if (size > limit) {
            skip(size - target)
            error = 0.0
            drops++
        }
        if (filling && size >= start) {
            filling = false
            error = 0.0
        }
    }

    /**
     * O próximo bloco pronto para tocar, ou null se não há um inteiro ou se a fila está enchendo. Uma falta curta não reinicia
     * o enchimento, porque a saída ainda tem som guardado: quem toca chama [refill] se ela esvaziar.
     */
    @Synchronized
    fun take(): ShortArray? {
        if (filling || size < Pcm.BLOCK) return null
        error += (size - target - error) / SMOOTH
        val extra = Math.round(-error / GAIN).toInt().coerceIn(-MAX_STRETCH, MAX_STRETCH)
        val out = stretched(Pcm.BLOCK + extra)
        skip(Pcm.BLOCK)
        return out
    }

    private fun stretched(count: Int): ShortArray {
        val out = ShortArray(count * 2)
        val step = (Pcm.BLOCK - 1).toDouble() / (count - 1)
        for (i in 0 until count) {
            val place = i * step
            val first = minOf(place.toInt(), Pcm.BLOCK - 1)
            val next = minOf(first + 1, Pcm.BLOCK - 1)
            val part = place - first
            val a = (head + first) % CAPACITY
            val b = (head + next) % CAPACITY
            out[i * 2] = Math.round(left[a] + (left[b] - left[a]) * part).toInt().toShort()
            out[i * 2 + 1] = Math.round(right[a] + (right[b] - right[a]) * part).toInt().toShort()
        }
        return out
    }

    private fun skip(frames: Int) {
        head = (head + frames) % CAPACITY
        size -= frames
    }

    private fun sample(pcm: ByteArray, at: Int) = ((pcm[at + 1].toInt() shl 8) or (pcm[at].toInt() and 0xFF)).toShort()

    companion object {
        const val MAX_STRETCH = 2
        val TARGET = Pcm.frames(30)
        val MAX_TARGET = Pcm.frames(60)

        /** Antes de tocar, com uma saída de 20 ms. */
        val START = Pcm.frames(50)
        private val SPARE = Pcm.frames(100)
        val LIMIT = TARGET + SPARE
        private const val CAPACITY = Pcm.RATE
        private const val SMOOTH = 50
        private const val GAIN = 100
    }
}
