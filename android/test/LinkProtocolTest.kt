package app.teladois

import java.io.ByteArrayInputStream
import java.io.DataInputStream
import java.io.IOException
import kotlin.system.exitProcess

private var failures = 0

internal fun test(name: String, body: () -> Unit) {
    try {
        body()
        println("ok: $name")
    } catch (e: Throwable) {
        failures++
        println("FALHOU: $name: $e")
    }
}

internal fun same(expected: Any?, actual: Any?) {
    if (expected != actual) throw AssertionError("esperava $expected, veio $actual")
}

internal fun hex(bytes: ByteArray) = bytes.joinToString("") { "%02X".format(it) }

private fun bytes(hex: String) = ByteArray(hex.length / 2) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }

private fun input(hex: String) = DataInputStream(ByteArrayInputStream(bytes(hex)))

private fun fails(body: () -> Unit) {
    try {
        body()
    } catch (_: IOException) {
        return
    }
    throw AssertionError("deveria falhar")
}

/** Os bytes são os mesmos dos testes do PC (LinkProtocolTests.cs). */
fun main() {
    test("HELLO tem os bytes de referência") {
        same("010000000A0001000009FC0000049B", hex(Link.hello(2556, 1179)))
    }
    test("PONG devolve os dados do PING") {
        val ping = Link.read(input("05000000080000000000000007"))
        same(Link.PING, ping.type)
        same("06000000080000000000000007", hex(Link.encode(Link.PONG, ping.payload)))
    }
    test("BYE não tem dados") { same("0700000000", hex(Link.encode(Link.BYE))) }
    test("STATS tem 9 contadores") {
        same("0900000024" + (1..9).joinToString("") { "%08X".format(it) }, hex(Link.stats(IntArray(9) { it + 1 })))
    }
    test("CONFIG traz o tamanho") {
        same(Link.Config(1338, 618), Link.config(Link.read(input("020000000A0000053A0000026A003C"))))
    }
    test("CONFIG impossível é recusado") {
        same(null, Link.config(Link.read(input("020000000A000000000000026A003C"))))
        same(null, Link.config(Link.read(input("02000000020001"))))
    }
    test("VIDEO traz marca e tempo") {
        val video = Link.read(input("030000000D01000000000000410000000165"))
        same(true, Link.isKeyframe(video))
        same(0x4100L, Link.timestamp(video))
    }
    test("mensagens grudadas saem separadas") {
        val stream = input("07000000000500000008000000000000000A")
        same(Link.BYE, Link.read(stream).type)
        same(Link.PING, Link.read(stream).type)
    }
    test("mensagem cortada ou grande demais falha") {
        fails { Link.read(input("0500000008000000")) }
        fails { Link.read(input("03FFFFFFFF")) }
        fails { Link.read(input("0301000001")) }
    }
    test("código de abertura") {
        same("00FF10AB" + "00".repeat(12), hex(parseCode("00ff10AB" + "00".repeat(12))!!))
        same(null, parseCode(null))
        same(null, parseCode("00"))
        same(null, parseCode("zz".repeat(16)))
    }
    test("só pula imagens com atraso acumulado") {
        same(listOf(0, 0, 0, 1, 3), listOf(0, 1, 2, 3, 5).map(::imagesToSkip))
    }
    test("a imagem mantém a proporção") {
        same(Pair(2340, 1080), fit(2340, 1080, 1338, 618))
        same(Pair(1600, 719), fit(1600, 720, 1334, 600))
        same(Pair(1000, 500), fit(1000, 800, 200, 100))
    }
    soundTests()
    if (failures > 0) exitProcess(1)
}
