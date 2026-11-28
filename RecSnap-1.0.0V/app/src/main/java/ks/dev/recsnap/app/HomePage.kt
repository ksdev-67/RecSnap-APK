package ks.dev.recsnap.app

import android.annotation.SuppressLint
import android.content.Intent
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/** Home: the big record button, live status, quick stats, setup checklist and a how-to. */
class HomePage(private val act: MainActivity) : Page {

    private val handler = Handler(Looper.getMainLooper())
    private val button = RecordButtonView(act)
    private val statusText = act.label("Ready to record", 21f, C.TEXT, 2)
    private val subText = act.label("Tap the button, then open your game.", 13f, C.TEXT2)
    private val recsValue = act.label("0", 22f, C.TEXT, 2)
    private val sizeValue = act.label("0 B", 22f, C.TEXT, 2)
    private val gamesValue = act.label("0", 22f, C.TEXT, 2)
    private val setupBox = LinearLayout(act)

    private val stateListener: () -> Unit = {
        refreshState()
        refreshStats()
    }
    private val ticker = Runnable { refreshState() }

    override val view: View by lazy { build() }

    override fun onShow() {
        RecState.add(stateListener)
        refreshState()
        refreshStats()
        refreshSetup()
    }

    override fun onHide() {
        RecState.remove(stateListener)
        handler.removeCallbacks(ticker)
    }

    // ---------------------------------------------------------------------------- layout

    private fun build(): View {
        val scroll = ScrollView(act)
        scroll.isVerticalScrollBarEnabled = false
        scroll.overScrollMode = View.OVER_SCROLL_NEVER

        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(act.dp(18), act.dp(14), act.dp(18), act.dp(28))
        scroll.addView(col, FrameLayout.LayoutParams(MATCH, WRAP))

        col.addView(header())
        col.add(recordCard(), MATCH, WRAP, 0f, 0, act.dp(20), 0, 0)
        col.add(statsRow(), MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)

        val setupCard = act.card()
        setupCard.add(act.label("Setup", 16f, C.TEXT, 2))
        setupBox.orientation = LinearLayout.VERTICAL
        setupCard.add(setupBox, MATCH, WRAP, 0f, 0, act.dp(6), 0, 0)
        col.add(setupCard, MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)

        col.add(howToCard(), MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)
        col.add(footer(), MATCH, WRAP, 0f, 0, act.dp(22), 0, 0)
        return scroll
    }

    private fun header(): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.gravity = Gravity.CENTER_VERTICAL

        val logo = ImageView(act)
        logo.setImageResource(R.drawable.ks_brand)
        row.addView(logo, LinearLayout.LayoutParams(act.dp(44), act.dp(44)))

        val texts = LinearLayout(act)
        texts.orientation = LinearLayout.VERTICAL
        texts.add(act.label("RecSnap", 24f, C.TEXT, 2))
        texts.add(act.label("By KS", 12f, C.ACCENT2, 1), WRAP, WRAP, 0f, 0, act.dp(2), 0, 0)
        row.add(texts, 0, WRAP, 1f, act.dp(12), 0, 0, 0)

        val version = act.label(versionName(), 11.5f, C.TEXT2, 1)
        version.setPadding(act.dp(10), act.dp(5), act.dp(10), act.dp(5))
        version.background = act.rounded(C.SURFACE2, 12, C.STROKE, 1)
        row.addView(version)
        return row
    }

    @SuppressLint("ClickableViewAccessibility")
    private fun recordCard(): View {
        val card = LinearLayout(act)
        card.orientation = LinearLayout.VERTICAL
        card.gravity = Gravity.CENTER_HORIZONTAL
        card.setPadding(act.dp(16), act.dp(26), act.dp(16), act.dp(24))
        val bg = GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM, intArrayOf(0xFF182648.toInt(), C.SURFACE))
        bg.cornerRadius = act.dp(26).toFloat()
        bg.setStroke(act.dp(1), C.STROKE)
        card.background = bg

        button.setOnTouchListener { v, e ->
            when (e.actionMasked) {
                MotionEvent.ACTION_DOWN -> v.animate().scaleX(0.92f).scaleY(0.92f).setDuration(90).start()
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> v.animate().scaleX(1f).scaleY(1f).setDuration(160).start()
            }
            false
        }
        button.setOnClickListener { Recorder.toggle(act) }
        card.addView(button, LinearLayout.LayoutParams(act.dp(150), act.dp(150)))

        statusText.gravity = Gravity.CENTER
        subText.gravity = Gravity.CENTER
        card.add(statusText, WRAP, WRAP, 0f, 0, act.dp(8), 0, 0)
        card.add(subText, MATCH, WRAP, 0f, act.dp(12), act.dp(6), act.dp(12), 0)
        return card
    }

    private fun statsRow(): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.add(statCard(recsValue, "Recordings"), 0, WRAP, 1f)
        row.add(statCard(sizeValue, "Storage used"), 0, WRAP, 1f, act.dp(10), 0, 0, 0)
        row.add(statCard(gamesValue, "Games"), 0, WRAP, 1f, act.dp(10), 0, 0, 0)
        return row
    }

    private fun statCard(value: TextView, caption: String): View {
        val c = LinearLayout(act)
        c.orientation = LinearLayout.VERTICAL
        c.setPadding(act.dp(12), act.dp(14), act.dp(12), act.dp(14))
        c.background = act.rounded(C.SURFACE, 18, C.STROKE, 1)
        value.maxLines = 1
        value.textSize = 19f
        c.addView(value)
        c.add(act.label(caption, 11.5f, C.TEXT2), MATCH, WRAP, 0f, 0, act.dp(4), 0, 0)
        return c
    }

    private fun howToCard(): View {
        val c = act.card()
        c.add(act.label("How to record", 16f, C.TEXT, 2))
        c.add(step(1, "Turn on the swipe trigger above (one time)."), MATCH, WRAP, 0f, 0, act.dp(12), 0, 0)
        c.add(
            step(2, "In any game, swipe up on the bottom corner of the navigation bar, to the right of the Back button. The red record button pops out."),
            MATCH, WRAP, 0f, 0, act.dp(10), 0, 0
        )
        c.add(
            step(3, "Tap it to start. It turns into a recording button - tap it again to stop. Your clip is saved to Gallery > ${Storage.ROOT_FOLDER} > ${Storage.SUB_FOLDER}."),
            MATCH, WRAP, 0f, 0, act.dp(10), 0, 0
        )
        return c
    }

    private fun step(n: Int, text: String): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        val badge = act.label(n.toString(), 12f, Color.WHITE, 2)
        badge.gravity = Gravity.CENTER
        badge.background = act.accentGradient(12)
        row.addView(badge, LinearLayout.LayoutParams(act.dp(24), act.dp(24)))
        row.add(act.label(text, 13f, C.TEXT2), 0, WRAP, 1f, act.dp(12), 0, 0, 0)
        return row
    }

    private fun footer(): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.gravity = Gravity.CENTER
        val logo = ImageView(act)
        logo.setImageResource(R.drawable.ks_brand)
        row.addView(logo, LinearLayout.LayoutParams(act.dp(20), act.dp(20)))
        row.add(act.label("By KS  •  Developer Kaviru Sadil", 12f, C.TEXT3, 1), WRAP, WRAP, 0f, act.dp(8), 0, 0, 0)
        return row
    }

    // ---------------------------------------------------------------------------- state

    private fun refreshState() {
        val s = RecState.state
        button.recording = s == RecState.RECORDING
        button.busy = s == RecState.STARTING || s == RecState.STOPPING
        handler.removeCallbacks(ticker)
        when (s) {
            RecState.RECORDING -> {
                statusText.text = "Recording  " + Fmt.duration(RecState.elapsedMs())
                statusText.setTextColor(C.RED)
                subText.text = "Tap the button again to stop and save to your Gallery."
                handler.postDelayed(ticker, 500)
            }
            RecState.STARTING -> {
                statusText.text = "Starting..."
                statusText.setTextColor(C.TEXT)
                subText.text = "Allow screen recording in the system dialog."
            }
            RecState.STOPPING -> {
                statusText.text = "Saving..."
                statusText.setTextColor(C.TEXT)
                subText.text = "Finishing your video."
            }
            else -> {
                statusText.text = "Ready to record"
                statusText.setTextColor(C.TEXT)
                subText.text = "Tap the button, then open your game."
            }
        }
    }

    private fun refreshStats() {
        recsValue.text = Library.totalRecordings().toString()
        sizeValue.text = Fmt.size(Library.totalBytes())
        gamesValue.text = Library.gameCount().toString()
    }

    private fun refreshSetup() {
        setupBox.removeAllViews()
        val a11y = Perms.accessibilityEnabled(act)
        setupBox.add(
            setupRow(
                "Swipe trigger",
                "Accessibility service that shows the record button on the navigation bar corner",
                a11y, "Enable"
            ) { act.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)) },
            MATCH, WRAP, 0f, 0, act.dp(10), 0, 0
        )
        if (!a11y) {
            val tip = LinearLayout(act)
            tip.orientation = LinearLayout.HORIZONTAL
            tip.gravity = Gravity.CENTER_VERTICAL
            tip.setPadding(act.dp(12), act.dp(10), act.dp(12), act.dp(10))
            tip.background = act.rounded(C.SURFACE2, 14)
            tip.add(
                act.label("Switch greyed out? Open App info, tap the three dots and choose \"Allow restricted settings\", then try again.", 12f, C.TEXT2),
                0, WRAP, 1f
            )
            val btn = act.pill("App info", false)
            btn.onTap { act.startActivity(Perms.appInfoIntent(act)) }
            tip.add(btn, WRAP, WRAP, 0f, act.dp(10), 0, 0, 0)
            setupBox.add(tip, MATCH, WRAP, 0f, 0, act.dp(10), 0, 0)
        }
        if (Build.VERSION.SDK_INT >= 33) {
            setupBox.add(
                setupRow(
                    "Notifications",
                    "Shows the recording timer and a Stop button",
                    Perms.notificationsGranted(act), "Allow"
                ) { act.requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 31) },
                MATCH, WRAP, 0f, 0, act.dp(12), 0, 0
            )
        }
        if (Prefs.audio != Prefs.AUDIO_OFF) {
            setupBox.add(
                setupRow(
                    "Sound",
                    "Microphone permission is needed to capture game audio and your voice",
                    Perms.micGranted(act), "Allow"
                ) { act.requestPermissions(arrayOf(android.Manifest.permission.RECORD_AUDIO), 32) },
                MATCH, WRAP, 0f, 0, act.dp(12), 0, 0
            )
        }
    }

    private fun setupRow(title: String, desc: String, done: Boolean, actionText: String, action: () -> Unit): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.gravity = Gravity.CENTER_VERTICAL

        val texts = LinearLayout(act)
        texts.orientation = LinearLayout.VERTICAL
        texts.addView(act.label(title, 14f, C.TEXT, 1))
        texts.add(act.label(desc, 12f, C.TEXT2), MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
        row.add(texts, 0, WRAP, 1f)

        if (done) {
            val ok = act.label("On", 12.5f, C.GREEN, 1)
            ok.setPadding(act.dp(14), act.dp(7), act.dp(14), act.dp(7))
            ok.background = act.rounded(0x1F2ED573, 16, C.GREEN, 1)
            row.add(ok, WRAP, WRAP, 0f, act.dp(12), 0, 0, 0)
        } else {
            val btn = act.pill(actionText)
            btn.onTap(action)
            row.add(btn, WRAP, WRAP, 0f, act.dp(12), 0, 0, 0)
        }
        return row
    }

    private fun versionName(): String = try {
        "v" + act.packageManager.getPackageInfo(act.packageName, 0).versionName
    } catch (e: Exception) {
        "v1.0.0"
    }
}
