package app.teladois

import android.net.LocalServerSocket
import android.net.LocalSocket
import android.util.Log
import java.io.DataInputStream
import java.io.IOException
import java.io.OutputStream
import kotlin.concurrent.thread

/**
 * Recebe o som do PC em localabstract:teladois-som. Como na segunda tela, só atende o adb e só depois de um código que o PC
 * entrega ao abrir o serviço; o app escreve o código primeiro para o PC saber que está falando com ele.
 */
object SoundLink {
    private const val ADB_UID = 2000
    private const val SILENCE_MS = 5_000
    private const val MAX_BLOCK = 64 * 1024

    /** Chamado na thread da conexão quando a sessão [turn] termina. */
    private var ended: (Int) -> Unit = {}
    private var turn = 0
    private var code: ByteArray? = null
    private var current: LocalSocket? = null
    private var started = false

    /** Espera uma conexão com este código e encerra a anterior. Devolve o número da sessão. */
    fun open(newCode: ByteArray, onEnd: (Int) -> Unit): Int {
        val (old, mine) = synchronized(this) {
            code = newCode
            ended = onEnd
            Pair(current.also { current = null }, ++turn)
        }
        old?.let(::closeQuietly)
        listen()
        return mine
    }

    @Synchronized
    fun isLatest(session: Int) = session == turn

    /** O PC ainda não chegou: o código continua sem uso. */
    @Synchronized
    fun isWaiting(session: Int) = session == turn && code != null

    /** Encerra tudo; com [byUser], avisa o PC para ele não voltar sozinho. */
    fun close(byUser: Boolean) {
        val socket = synchronized(this) {
            code = null
            turn++
            current.also { current = null }
        } ?: return
        thread(name = "teladois-som-saida") {
            try {
                if (byUser) send(socket.outputStream, Link.encode(Link.BYE))
            } catch (_: IOException) {
                // O PC já tinha saído.
            }
            closeQuietly(socket)
        }
    }

    @Synchronized
    private fun listen() {
        if (started) return
        started = true
        thread(name = "teladois-som", isDaemon = true) {
            try {
                val server = LocalServerSocket("teladois-som")
                while (true) serve(server.accept())
            } catch (e: IOException) {
                Log.e("TelaDois", "não deu para escutar o som do PC", e)
                synchronized(this) { started = false }
            }
        }
    }

    private fun serve(socket: LocalSocket) {
        var session = 0
        var finish: (Int) -> Unit = {}
        try {
            if (socket.peerCredentials.uid != ADB_UID) return
            val opening = synchronized(this) {
                val taken = code ?: return
                code = null
                current = socket
                session = turn
                finish = ended
                taken
            }
            socket.soTimeout = SILENCE_MS
            // A saída abre antes do código: sem ela o PC não pode achar que está tocando.
            SoundPlayer().use { player ->
                socket.outputStream.write(opening)
                receive(DataInputStream(socket.inputStream.buffered(MAX_BLOCK)), socket.outputStream, player)
            }
        } catch (e: Exception) {
            // Cabo solto ou saída de som com falha: a Central abre de novo.
            Log.w("TelaDois", "som encerrado: ${e.message}")
        } finally {
            synchronized(this) { if (current === socket) current = null }
            closeQuietly(socket)
            if (session != 0) finish(session)
        }
    }

    private fun receive(input: DataInputStream, output: OutputStream, player: SoundPlayer) {
        while (true) {
            val frame = Link.read(input, MAX_BLOCK)
            when (frame.type) {
                Link.SOUND -> player.add(frame.payload)
                Link.PING -> {
                    send(output, Link.encode(Link.PONG, frame.payload))
                    send(output, player.stats())
                }
                Link.BYE -> return
            }
        }
    }

    private fun send(output: OutputStream, bytes: ByteArray) = synchronized(output) { output.write(bytes) }

    /** O shutdown acorda a leitura da outra thread; só o close não acorda. */
    private fun closeQuietly(socket: LocalSocket) {
        try {
            socket.shutdownInput()
            socket.shutdownOutput()
        } catch (_: IOException) {
            // Já estava fechado.
        }
        try {
            socket.close()
        } catch (_: IOException) {
            // Idem.
        }
    }
}
