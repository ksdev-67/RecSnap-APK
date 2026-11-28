package ks.dev.recsnap.app

import android.accessibilityservice.AccessibilityService
import android.annotation.SuppressLint
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.res.Configuration
import android.graphics.PixelFormat
import android.hardware.display.DisplayManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.view.Display
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.animation.OvershootInterpolator
import kotlin.math.abs

/**
 * The swipe trigger.
 *
 * An accessibility service is the only normal app component Android lets draw on top of the
 * navigation bar. It owns one tiny invisible window in the bottom corner (to the right of the Back
 * button by default). Swipe up / inward on that corner and the record button pops out. Tap it to
 * start, tap it again to stop and save.
 *
 * It also reports which app is on screen, so the app can list played games and file each
 * recording under the right game. It never reads screen content (canRetrieveWindowContent = false).
 */
class TriggerService : AccessibilityService() {

    companion object {
        @Volatile
        var instance: TriggerService? = null
            private set

        /** Called after settings change (for example the trigger side). */
        fun refreshLayout() {
            val s = instance ?: return
            s.main.post { s.applyLayout() }
        }
    }

    private val main = Handler(Looper.getMainLooper())
    private var wm: WindowManager? = null
    private var button: RecordButtonView? = null
    private var params: WindowManager.LayoutParams? = null

    private var revealed = false
    private var pressing = false
    private var moved = false
    private var downX = 0f
    private var downY = 0f

    private val hideRunnable = Runnable { if (!pressing) hideButton() }
    private val dimRunnable = Runnable {
        if (!pressing && RecState.state == RecState.RECORDING) {
            if (Prefs.hideWhileRecording) hideButton() else button?.animate()?.alpha(0.5f)?.setDuration(300)?.start()
        }
    }

    private val stateListener: () -> Unit = { onRecordingStateChanged() }

    private val screenReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            GameTracker.screenOff()
        }
    }

    // ------------------------------------------------------------------------ lifecycle

    override fun onServiceConnected() {
        super.onServiceConnected()
        instance = this
        wm = getSystemService(Context.WINDOW_SERVICE) as WindowManager
        addOverlay()
        RecState.add(stateListener)
        try {
            registerReceiver(screenReceiver, IntentFilter(Intent.ACTION_SCREEN_OFF))
        } catch (e: Exception) {
        }
        onRecordingStateChanged()
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (event == null || event.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val pkg = event.packageName?.toString() ?: return
        val cls = event.className?.toString() ?: ""
        GameTracker.onWindowChanged(this, pkg, cls)
    }

    override fun onInterrupt() {
        // nothing to interrupt
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        applyLayout()
    }

    override fun onUnbind(intent: Intent?): Boolean {
        teardown()
        return super.onUnbind(intent)
    }

    override fun onDestroy() {
        teardown()
        super.onDestroy()
    }

    private fun teardown() {
        instance = null
        RecState.remove(stateListener)
        main.removeCallbacksAndMessages(null)
        try {
            unregisterReceiver(screenReceiver)
        } catch (e: Exception) {
        }
        removeOverlay()
        GameTracker.screenOff()
    }

    // ------------------------------------------------------------------------ overlay window

    @SuppressLint("ClickableViewAccessibility")
    private fun addOverlay() {
        val manager = wm ?: return
        removeOverlay()
        val b = RecordButtonView(this)
        b.alpha = 0f
        b.scaleX = 0.4f
        b.scaleY = 0.4f
        b.setOnTouchListener { v, e -> onTouch(v, e) }
        val p = buildParams()
        try {
            manager.addView(b, p)
        } catch (t: Throwable) {
            return
        }
        button = b
        params = p
        revealed = false
    }

    private fun removeOverlay() {
        val b = button ?: return
        try {
            b.animate().cancel()
            wm?.removeView(b)
        } catch (e: Exception) {
        }
        button = null
        params = null
        revealed = false
    }

    /** Re-creates the window (new rotation, or the user switched sides in Settings). */
    private fun applyLayout() {
        val b = button
        val p = params
        val manager = wm
        if (b == null || p == null || manager == null) {
            addOverlay()
            return
        }
        val fresh = buildParams()
        p.width = fresh.width
        p.height = fresh.height
        p.gravity = fresh.gravity
        try {
            manager.updateViewLayout(b, p)
        } catch (e: Exception) {
            addOverlay()
        }
    }

    private fun buildParams(): WindowManager.LayoutParams {
        val d = resources.displayMetrics.density
        val landscape = resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE
        val w = (46 * d).toInt()
        val h = if (landscape) (46 * d).toInt() else navBarHeightPx()
        val p = WindowManager.LayoutParams(
            w, h,
            WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or
                WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED,
            PixelFormat.TRANSLUCENT
        )
        p.gravity = Gravity.BOTTOM or (if (Prefs.rightSide) Gravity.END else Gravity.START)
        p.title = "RecSnap trigger"
        if (Build.VERSION.SDK_INT >= 30) {
            p.setFitInsetsTypes(0)
            p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
        } else {
            p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        }
        return p
    }

    /** Height of the navigation bar (3-button) or of the gesture bar (gesture navigation). */
    private fun navBarHeightPx(): Int {
        val d = resources.displayMetrics.density
        val mode = try {
            Settings.Secure.getInt(contentResolver, "navigation_mode", 0)
        } catch (e: Exception) {
            0
        }
        val gestures = mode == 2
        val name = if (gestures) "navigation_bar_gesture_height" else "navigation_bar_height"
        val id = resources.getIdentifier(name, "dimen", "android")
        val fromSystem = if (id > 0) resources.getDimensionPixelSize(id) else 0
        val fallback = ((if (gestures) 24 else 48) * d).toInt()
        val h = if (fromSystem > 0) fromSystem else fallback
        return h.coerceIn((24 * d).toInt(), (64 * d).toInt())
    }

    // ------------------------------------------------------------------------ touch handling

    private fun onTouch(v: View, e: MotionEvent): Boolean {
        val d = resources.displayMetrics.density
        val threshold = 18 * d
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                downX = e.rawX
                downY = e.rawY
                moved = false
                pressing = true
                main.removeCallbacks(hideRunnable)
                main.removeCallbacks(dimRunnable)
                if (revealed) {
                    v.animate().cancel()
                    v.animate().alpha(1f).scaleX(0.9f).scaleY(0.9f).setDuration(90).start()
                }
            }

            MotionEvent.ACTION_MOVE -> {
                val dx = e.rawX - downX
                val dy = e.rawY - downY
                val inward = if (Prefs.rightSide) -dx else dx
                if (!moved && (abs(dx) > threshold || abs(dy) > threshold)) {
                    moved = true
                    if (!revealed && (dy <= -threshold || inward >= threshold)) reveal()
                }
            }

            MotionEvent.ACTION_UP -> {
                pressing = false
                if (revealed) {
                    v.animate().scaleX(1f).scaleY(1f).setDuration(140).start()
                    if (!moved) {
                        v.performHapticFeedback(HapticFeedbackConstants.CONTEXT_CLICK)
                        Recorder.toggle(this)
                    }
                }
                scheduleAutoHide()
            }

            MotionEvent.ACTION_CANCEL -> {
                pressing = false
                if (revealed) v.animate().scaleX(1f).scaleY(1f).setDuration(140).start()
                scheduleAutoHide()
            }
        }
        return true
    }

    // ------------------------------------------------------------------------ show / hide

    private fun reveal() {
        val b = button ?: return
        revealed = true
        b.performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK)
        val d = resources.displayMetrics.density
        b.animate().cancel()
        b.translationX = (if (Prefs.rightSide) 22 * d else -22 * d)
        b.translationY = 14 * d
        b.alpha = 0f
        b.scaleX = 0.4f
        b.scaleY = 0.4f
        b.animate()
            .alpha(1f).scaleX(1f).scaleY(1f).translationX(0f).translationY(0f)
            .setDuration(340)
            .setInterpolator(OvershootInterpolator(1.7f))
            .start()
        scheduleAutoHide()
    }

    private fun hideButton() {
        val b = button ?: return
        revealed = false
        b.animate().cancel()
        b.animate()
            .alpha(0f).scaleX(0.4f).scaleY(0.4f)
            .setDuration(220)
            .setInterpolator(null)
            .start()
    }

    private fun scheduleAutoHide() {
        main.removeCallbacks(hideRunnable)
        main.removeCallbacks(dimRunnable)
        if (!revealed) return
        when (RecState.state) {
            RecState.RECORDING -> main.postDelayed(dimRunnable, 2500)
            RecState.IDLE -> main.postDelayed(hideRunnable, 4000)
            else -> Unit // starting / stopping: keep it visible
        }
    }

    private fun onRecordingStateChanged() {
        val b = button ?: return
        val s = RecState.state
        b.recording = s == RecState.RECORDING
        b.busy = s == RecState.STARTING || s == RecState.STOPPING
        when (s) {
            RecState.RECORDING -> if (!revealed) reveal() else {
                b.animate().alpha(1f).setDuration(150).start()
                scheduleAutoHide()
            }
            RecState.IDLE -> if (revealed) {
                b.animate().alpha(1f).setDuration(150).start()
                scheduleAutoHide()
            }
            else -> Unit
        }
    }
}
