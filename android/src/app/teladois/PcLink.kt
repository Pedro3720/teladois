package app.teladois

import android.net.LocalServerSocket
import android.net.LocalSocket
import android.util.Log
import android.view.Surface
import java.io.DataInputStream
import java.io.IOException
import java.io.OutputStream
import kotlin.concurrent.thread

/** O que a conexão usa da tela. Chamado na thread da conexão. */
interface PcScreen {
    /** Em primeiro plano e com o celular desbloqueado. */
    val visible: Boolean

    /** Tamanho da tela deitada, em pixels. */
    val size: Pair<Int, Int>

    /** Prepara a tela para o vídeo; null se ela não ficou pronta. */
    fun showVideo(width: Int, height: Int): Surface?

    fun showPanel()
}

/**
 * Escuta o PC em localabstract:teladois enquanto o processo viver, uma conexão por vez. Só atende o serviço do adb e só
 * depois de um código entregue pelo PC na abertura do app; cada código vale para uma conexão.
 */
object PcLink {
    private const val ADB_UID = 2000
    private const val UNLOCK_WAIT_MS = 25_000L
    private const val SILENCE_MS = 5_000
    private const val STATS_MS = 1_000L

    @Volatile private var screen: PcScreen? = null
    private var code: ByteArray? = null
    private var current: LocalSocket? = null
    private var live = false
    private var started = false

    fun attach(target: PcScreen) {
        screen = target
    }

    fun detach(target: PcScreen) {
        if (screen === target) screen = null
    }

    /**
     * Vale para a próxima conexão e não derruba a atual: qualquer app do celular consegue abrir a tela com um código, e o PC
     * sempre fecha a conexão antiga antes de pedir outra.
     */
    @Synchronized
    fun open(newCode: ByteArray) {
        code = newCode
    }

    @Synchronized
    fun start() {
        if (started) return
        started = true
        thread(name = "teladois-pc", isDaemon = true) {
            try {
                val server = LocalServerSocket("teladois")
                while (true) {
                    val socket = server.accept()
                    try {
                        serve(socket)
                    } catch (e: Exception) {
                        // Conexão perdida ou decodificador com falha: a próxima abertura recomeça.
                        Log.w("TelaDois", "conexão encerrada: ${e.message}")
                    } finally {
                        release(socket)
                    }
                }
            } catch (e: IOException) {
                Log.e("TelaDois", "não deu para escutar o PC", e)
                synchronized(this) { started = false }
            }
        }
    }

    /** O app saiu da tela: avisa o PC e encerra. Antes do HELLO não faz nada, porque o celular pode estar só bloqueado. */
    fun leave() {
        val socket = synchronized(this) { current?.takeIf { live } } ?: return
        thread(name = "teladois-saida") {
            try {
                send(socket.outputStream, Link.encode(Link.BYE))
            } catch (_: IOException) {
                // O PC já tinha saído.
            }
            closeQuietly(socket)
        }
    }

    private fun serve(socket: LocalSocket) {
        if (socket.peerCredentials.uid != ADB_UID) return
        val opening = synchronized(this) {
            val taken = code ?: return
            code = null
            current = socket
            taken
        }
        val output = socket.outputStream
        output.write(opening)
        val target = waitVisible() ?: return
        output.write(1)
        val (width, height) = target.size
        socket.soTimeout = SILENCE_MS
        send(output, Link.hello(width, height))
        synchronized(this) { live = true }
        receive(DataInputStream(socket.inputStream), output, target)
    }

    private fun receive(input: DataInputStream, output: OutputStream, target: PcScreen) {
        var decoder: ScreenDecoder? = null
        var lastStats = System.currentTimeMillis()
        try {
            while (true) {
                val frame = Link.read(input)
                when (frame.type) {
                    Link.CONFIG -> {
                        val config = Link.config(frame) ?: throw IOException("formato de vídeo inválido")
                        decoder?.close()
                        decoder = null
                        val surface = target.showVideo(config.width, config.height) ?: throw IOException("a tela não ficou pronta")
                        decoder = ScreenDecoder(surface, config.width, config.height)
                    }
                    Link.VIDEO -> if (frame.payload.size > Link.VIDEO_HEADER) decoder?.feed(frame)
                    Link.VIDEO_END -> {
                        decoder?.close()
                        decoder = null
                        target.showPanel()
                    }
                    Link.PING -> send(output, Link.encode(Link.PONG, frame.payload))
                    Link.BYE -> return
                }
                val now = System.currentTimeMillis()
                if (now - lastStats >= STATS_MS) {
                    lastStats = now
                    decoder?.let { send(output, Link.stats(it.takeStats())) }
                }
            }
        } finally {
            decoder?.close()
            target.showPanel()
        }
    }

    /** Null se o prazo acabou ou se veio um código novo. */
    private fun waitVisible(): PcScreen? {
        val deadline = System.currentTimeMillis() + UNLOCK_WAIT_MS
        while (System.currentTimeMillis() < deadline) {
            if (synchronized(this) { code != null }) return null
            screen?.takeIf { it.visible }?.let { return it }
            Thread.sleep(100)
        }
        return null
    }

    private fun send(output: OutputStream, bytes: ByteArray) = synchronized(output) { output.write(bytes) }

    private fun release(socket: LocalSocket) {
        synchronized(this) {
            if (current === socket) {
                current = null
                live = false
            }
        }
        closeQuietly(socket)
    }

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
