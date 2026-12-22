package app.teladois

import android.net.LocalServerSocket
import android.net.LocalSocket
import java.io.DataInputStream
import java.io.IOException
import kotlin.concurrent.thread

/** Escuta em localabstract:teladois enquanto o processo viver e atende uma conexão por vez. */
object ProbeServer {
    private const val MAX_SIZE = 1 shl 20

    @Volatile var code: ByteArray? = null
    @Volatile var onStatus: (String) -> Unit = {}
    private var started = false

    @Synchronized
    fun start() {
        if (started) return
        started = true
        thread(name = "teladois-servidor", isDaemon = true) {
            try {
                val server = LocalServerSocket("teladois")
                while (true) {
                    server.accept().use(::serve)
                }
            } catch (e: IOException) {
                onStatus("Não deu para escutar o PC: ${e.message}")
            }
        }
    }

    private fun serve(socket: LocalSocket) {
        val opening = code
        code = null // vale para uma conexão só
        if (opening == null) return
        try {
            // Quem conecta pelo cabo é o serviço do adb (uid 2000, "shell").
            onStatus("PC conectado\nuid ${socket.peerCredentials.uid}")
            val output = socket.outputStream
            val input = DataInputStream(socket.inputStream)
            output.write(opening)
            while (true) {
                val kind = input.read()
                if (kind < 0) break
                val size = input.readInt()
                if (size !in 0..MAX_SIZE) break
                val data = ByteArray(size)
                input.readFully(data)
                output.write(if (kind == 'E'.code) data else byteArrayOf(1))
            }
        } catch (_: IOException) {
            // O PC fechou no meio: a próxima conexão recomeça.
        }
        onStatus("TelaDois\nO PC desconectou")
    }
}
