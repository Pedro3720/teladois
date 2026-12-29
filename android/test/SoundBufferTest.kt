package app.teladois

import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.sin

/** [frames] quadros com o mesmo valor nos dois lados (o direito com sinal trocado). */
private fun pcm(frames: Int, value: (Int) -> Int): ByteArray {
    val out = ByteArray(frames * 4)
    for (i in 0 until frames) {
        val v = value(i)
        out[i * 4] = v.toByte()
        out[i * 4 + 1] = (v shr 8).toByte()
        out[i * 4 + 2] = (-v).toByte()
        out[i * 4 + 3] = (-v shr 8).toByte()
    }
    return out
}

fun soundTests() {
    test("a fila só começa a tocar depois de encher") {
        val buffer = SoundBuffer()
        buffer.add(pcm(SoundBuffer.START - 1) { 7 })
        same(null, buffer.take())
        buffer.add(pcm(1) { 7 })
        same(true, buffer.take() != null)
    }
    test("as amostras saem com o valor e o lado certos") {
        val buffer = SoundBuffer()
        buffer.add(pcm(SoundBuffer.START) { -12345 })
        val block = buffer.take()!!
        same(true, block.size / 2 in Pcm.BLOCK - 2..Pcm.BLOCK + 2)
        same(setOf<Short>(-12345), block.filterIndexed { i, _ -> i % 2 == 0 }.toSet())
        same(setOf<Short>(12345), block.filterIndexed { i, _ -> i % 2 == 1 }.toSet())
    }
    test("uma falta curta continua na hora; com a saída vazia, enche de novo") {
        val buffer = SoundBuffer()
        buffer.add(pcm(SoundBuffer.START) { 1 })
        while (true) if (buffer.take() == null) break
        buffer.add(pcm(Pcm.BLOCK) { 1 })
        same(true, buffer.take() != null)
        buffer.refill()
        buffer.add(pcm(SoundBuffer.START - Pcm.BLOCK) { 1 })
        same(null, buffer.take())
        buffer.add(pcm(Pcm.BLOCK) { 1 })
        same(true, buffer.take() != null)
    }
    test("uma saída maior pede mais som antes de começar, sem passar do limite") {
        val buffer = SoundBuffer()
        buffer.setOutput(Pcm.frames(60))
        buffer.add(pcm(Pcm.frames(89)) { 1 })
        same(null, buffer.take())
        buffer.add(pcm(Pcm.frames(1)) { 1 })
        same(true, buffer.take() != null)
        val large = SoundBuffer()
        large.setOutput(Pcm.RATE)
        large.add(pcm(SoundBuffer.LIMIT) { 1 })
        same(true, large.take() != null)
    }
    test("rajadas de 40 ms depois do silêncio não descartam nada") {
        val buffer = SoundBuffer()
        repeat(200) {
            repeat(4) { buffer.add(pcm(Pcm.BLOCK) { 1 }) }
            repeat(4) { buffer.take() }
        }
        same(0, buffer.drops)
    }
    test("com o PC atrasando, o alvo cresce até o máximo e a fila o acompanha") {
        val buffer = SoundBuffer()
        repeat(20) { buffer.growTarget() }
        buffer.add(pcm(SoundBuffer.MAX_TARGET + Pcm.frames(20)) { 1 })
        var ahead = 0 // o PC manda conforme o tempo que o som levou para tocar
        repeat(3_000) {
            ahead += buffer.take()!!.size / 2
            while (ahead >= Pcm.BLOCK) {
                buffer.add(pcm(Pcm.BLOCK) { 1 })
                ahead -= Pcm.BLOCK
            }
        }
        same(0, buffer.drops)
        same(true, buffer.queued in Pcm.frames(55)..Pcm.frames(75))
    }
    test("o excesso sai de uma vez e é contado") {
        val buffer = SoundBuffer()
        buffer.add(pcm(SoundBuffer.LIMIT + 10) { 1 })
        same(SoundBuffer.TARGET, buffer.queued)
        same(1, buffer.drops)
    }
    test("mais de um segundo de uma vez não quebra a fila") {
        val buffer = SoundBuffer()
        buffer.add(pcm(Pcm.RATE + 500) { it % 100 })
        same(SoundBuffer.TARGET, buffer.queued)
    }
    for (drift in listOf(-0.001, 0.001)) {
        test("relógios diferentes ($drift) não acumulam atraso em uma hora") {
            val buffer = SoundBuffer()
            buffer.add(pcm(SoundBuffer.START) { 1 })
            var arrived = 0.0
            var played = 0.0
            var sent = 0L
            var highest = 0
            var dry = 0
            while (played < Pcm.RATE * 3600.0) {
                val block = buffer.take()
                if (block == null) dry++
                played += (block?.size ?: (Pcm.BLOCK * 2)) / 2
                arrived = played * (1 + drift)
                while (sent + Pcm.BLOCK <= arrived) {
                    buffer.add(ByteArray(Pcm.BLOCK * 4))
                    sent += Pcm.BLOCK
                }
                highest = maxOf(highest, buffer.queued)
            }
            same(0, dry)
            same(0, buffer.drops)
            same(true, highest <= Pcm.frames(65))
        }
    }
    test("a correção não cria estalos") {
        val buffer = SoundBuffer()
        val wave = { i: Int -> (10_000 * sin(2 * PI * 440 * i / Pcm.RATE)).toInt() }
        var at = 0
        var last: Short? = null
        var jump = 0
        repeat(500) {
            repeat(if (it == 0) 5 else 1) {
                val start = at
                buffer.add(pcm(Pcm.BLOCK) { wave(start + it) })
                at += Pcm.BLOCK
            }
            val block = buffer.take()!!
            for (i in block.indices step 2) {
                last?.let { jump = maxOf(jump, abs(block[i] - it)) }
                last = block[i]
            }
        }
        same(true, jump <= 1200) // a própria onda muda até 576 por amostra
    }
    test("SOUND_STATS tem os bytes de referência") {
        same("0B00000010" + "00000014" + "0000001E" + "00000002" + "00000001", hex(Link.soundStats(20, 30, 2, 1)))
    }
}
