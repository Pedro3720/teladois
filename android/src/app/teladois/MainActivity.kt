package app.teladois

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.app.KeyguardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.drawable.ColorDrawable
import android.graphics.Point
import android.os.Build
import android.os.Bundle
import android.view.Gravity
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout

/** Painel (relógio, clima, música) e, quando o PC liga, a segunda tela por cima dele. */
class MainActivity : Activity(), PcScreen {
    private lateinit var root: FrameLayout
    private lateinit var video: SurfaceView
    private lateinit var panel: WebView
    private var videoSize: Pair<Int, Int>? = null
    @Volatile private var surface: Surface? = null
    @Volatile private var resumed = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        window.attributes = window.attributes.apply {
            layoutInDisplayCutoutMode = if (Build.VERSION.SDK_INT >= 30) WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            else WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        }
        root = FrameLayout(this).apply { setBackgroundColor(Color.BLACK) }
        video = SurfaceView(this)
        video.holder.addCallback(object : SurfaceHolder.Callback {
            override fun surfaceCreated(holder: SurfaceHolder) {
                surface = holder.surface
            }

            override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit

            override fun surfaceDestroyed(holder: SurfaceHolder) {
                surface = null
            }
        })
        panel = createPanel()
        root.addView(video, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT, Gravity.CENTER))
        root.addView(panel)
        root.addOnLayoutChangeListener { _, left, top, right, bottom, oldLeft, oldTop, oldRight, oldBottom ->
            if (right - left != oldRight - oldLeft || bottom - top != oldBottom - oldTop) root.post(::placeVideo)
        }
        // A faixa ao lado da câmera mostra o fundo da janela: preto, como o painel.
        window.setBackgroundDrawable(ColorDrawable(Color.BLACK))
        setContentView(root)
        PcLink.attach(this)
        PcLink.start()
        // Uma recriação da tela traz de volta o intent antigo, com um código já usado.
        if (savedInstanceState == null) use(intent)
        panel.loadUrl(PANEL)
        askNotifications(savedInstanceState)
    }

    /** O botão Parar do alto-falante fica numa notificação. Nunca durante a abertura da segunda tela: o pedido a cobriria. */
    private fun askNotifications(savedInstanceState: Bundle?) {
        if (Build.VERSION.SDK_INT < 33 || savedInstanceState != null || intent.hasExtra("codigo") || !SpeakerService.wasUsed(this)) return
        if (checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED) return
        requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 0)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        PcLink.start() // recomeça se a escuta falhou
        use(intent)
    }

    override fun onResume() {
        super.onResume()
        resumed = true
        hideBars()
    }

    override fun onPause() {
        resumed = false
        super.onPause()
    }

    override fun onStop() {
        PcLink.leave()
        super.onStop()
    }

    override fun onDestroy() {
        PcLink.detach(this)
        panel.destroy()
        super.onDestroy()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) hideBars()
    }

    private fun use(intent: Intent) {
        parseCode(intent.getStringExtra("codigo"))?.let(PcLink::open)
    }

    override val visible: Boolean
        get() = resumed && !getSystemService(KeyguardManager::class.java).isKeyguardLocked

    override val size: Pair<Int, Int>
        get() {
            val (a, b) = if (Build.VERSION.SDK_INT >= 30) {
                val bounds = windowManager.maximumWindowMetrics.bounds
                Pair(bounds.width(), bounds.height())
            } else {
                val point = Point()
                @Suppress("DEPRECATION")
                windowManager.defaultDisplay.getRealSize(point)
                Pair(point.x, point.y)
            }
            return Pair(maxOf(a, b), minOf(a, b))
        }

    override fun showVideo(width: Int, height: Int): Surface? {
        runOnUiThread {
            videoSize = Pair(width, height)
            placeVideo()
            panel.visibility = View.GONE
            panel.onPause()
        }
        val deadline = System.currentTimeMillis() + SURFACE_WAIT_MS
        while (surface == null && System.currentTimeMillis() < deadline) Thread.sleep(20)
        return surface
    }

    override fun showPanel() = runOnUiThread {
        if (videoSize == null) return@runOnUiThread
        videoSize = null
        panel.onResume()
        panel.visibility = View.VISIBLE
    }

    private fun placeVideo() {
        val (width, height) = videoSize ?: return
        if (root.width == 0 || root.height == 0) return
        val (w, h) = fit(root.width, root.height, width, height)
        video.layoutParams = FrameLayout.LayoutParams(w, h, Gravity.CENTER)
    }

    private fun hideBars() {
        if (Build.VERSION.SDK_INT >= 30) {
            window.insetsController?.let {
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                it.hide(WindowInsets.Type.systemBars())
            }
        } else {
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_FULLSCREEN or
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun createPanel() = WebView(this).apply {
        setBackgroundColor(Color.BLACK)
        settings.javaScriptEnabled = true
        settings.domStorageEnabled = true
        settings.allowFileAccess = false
        settings.allowContentAccess = false
        // A letra grande do Android aumentaria só os textos do painel e cortaria o relógio: ele já é feito para ler de longe.
        settings.textZoom = 100
        webViewClient = object : WebViewClient() {
            // Só o painel do PC abre aqui dentro.
            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest) =
                request.url.host != "localhost" || request.url.port != 7101

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                if (!request.isForMainFrame) return
                view.loadDataWithBaseURL(null, WAITING, "text/html", "utf-8", null)
                view.postDelayed({ if (!isDestroyed) view.loadUrl(PANEL) }, PANEL_RETRY_MS)
            }
        }
    }

    private companion object {
        const val PANEL = "http://localhost:7101/"
        const val SURFACE_WAIT_MS = 3_000L
        const val PANEL_RETRY_MS = 5_000L
        const val WAITING = "<body style='background:#000;color:#bbb;font:24px sans-serif;display:flex;height:95vh;" +
            "align-items:center;justify-content:center;text-align:center'>Conecte o cabo e abra a Central do Celular no PC</body>"
    }
}
