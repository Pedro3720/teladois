package app.teladois

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.media.AudioManager
import android.os.Handler
import android.os.Looper
import android.os.PowerManager

/**
 * O celular como alto-falante do PC, com a tela acesa ou apagada. Só o adb consegue abrir (a permissão DUMP do manifesto não
 * é dada a apps), e o PC manda um código a cada abertura.
 */
class SpeakerService : Service() {
    private val main = Handler(Looper.getMainLooper())
    private var awake: PowerManager.WakeLock? = null
    private var lastStart = 0

    override fun onBind(intent: Intent?) = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        lastStart = startId
        if (intent?.action == STOP) {
            SoundLink.close(byUser = true)
            finish()
            return START_NOT_STICKY
        }
        // O Android exige a notificação logo depois de abrir, mesmo que o código não sirva.
        startForeground(NOTE, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK)
        audio = getSystemService(AudioManager::class.java)
        val code = parseCode(intent?.getStringExtra("codigo"))
        if (code == null) {
            if (awake == null) finish()
            return START_NOT_STICKY
        }
        getSharedPreferences(PREFS, MODE_PRIVATE).edit().putBoolean(USED, true).apply()
        if (awake == null) {
            awake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "teladois:som").apply { acquire() }
        }
        val session = SoundLink.open(code) { ended -> main.post { if (SoundLink.isLatest(ended)) finish() } }
        main.postDelayed({ if (SoundLink.isWaiting(session)) finish() }, CONNECT_MS)
        return START_NOT_STICKY
    }

    override fun onDestroy() {
        main.removeCallbacksAndMessages(null)
        SoundLink.close(byUser = false)
        release()
        super.onDestroy()
    }

    /** Com outra abertura já a caminho, o serviço continua: encerrá-lo agora derrubaria o app inteiro. */
    private fun finish() {
        if (!stopSelfResult(lastStart)) return
        release()
        stopForeground(STOP_FOREGROUND_REMOVE)
    }

    private fun release() {
        awake?.release()
        awake = null
    }

    private fun notification(): Notification {
        val manager = getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(
            NotificationChannel(CHANNEL, "Alto-falante do PC", NotificationManager.IMPORTANCE_LOW).apply { setShowBadge(false) }
        )
        val stop = PendingIntent.getService(this, 0, Intent(this, SpeakerService::class.java).setAction(STOP), PendingIntent.FLAG_IMMUTABLE)
        return Notification.Builder(this, CHANNEL)
            .setSmallIcon(android.R.drawable.ic_lock_silent_mode_off)
            .setContentTitle("Alto-falante do PC")
            .setContentText("O som do PC está tocando neste celular")
            .setOngoing(true)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .addAction(Notification.Action.Builder(null as Icon?, "Parar", stop).build())
            .build()
    }

    companion object {
        private const val STOP = "app.teladois.PARAR_SOM"
        private const val CHANNEL = "alto-falante"
        private const val PREFS = "alto-falante"
        private const val USED = "usado"
        private const val NOTE = 1
        private const val CONNECT_MS = 15_000L
        @Volatile private var audio: AudioManager? = null

        /** Tocando para chamar ou em ligação: o som do PC fica mudo. */
        fun inCall(): Boolean = (audio?.mode ?: AudioManager.MODE_NORMAL) != AudioManager.MODE_NORMAL

        /** Só quem já usou o alto-falante precisa ver o pedido de notificações. */
        fun wasUsed(context: Context) = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getBoolean(USED, false)
    }
}
