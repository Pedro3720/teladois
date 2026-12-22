package app.teladois

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.Gravity
import android.view.WindowManager
import android.widget.TextView

/** Tela da prova: guarda o código recebido do PC e mostra o que o servidor conta. */
class MainActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        val text = TextView(this).apply {
            gravity = Gravity.CENTER
            textSize = 24f
            setTextColor(Color.WHITE)
            setBackgroundColor(Color.BLACK)
        }
        setContentView(text)
        ProbeServer.onStatus = { message -> runOnUiThread { text.text = message } }
        use(intent)
        ProbeServer.start()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        use(intent)
    }

    private fun use(intent: Intent) {
        ProbeServer.code = parseCode(intent.getStringExtra("codigo"))
        ProbeServer.onStatus("TelaDois\nEsperando o PC pelo cabo")
    }
}

/** 32 dígitos hexadecimais viram 16 bytes; qualquer outra coisa vira null. */
fun parseCode(hex: String?): ByteArray? {
    if (hex == null || !Regex("[0-9a-fA-F]{32}").matches(hex)) return null
    return ByteArray(16) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}
