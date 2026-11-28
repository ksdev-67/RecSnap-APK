package ks.dev.recsnap.app

import android.app.Activity
import android.content.ComponentCallbacks2
import android.graphics.drawable.ColorDrawable
import android.os.Build
import android.os.Bundle
import android.view.Gravity
import android.view.View
import android.view.WindowInsets
import android.view.animation.DecelerateInterpolator
import android.view.animation.OvershootInterpolator
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast

/** One of the four tabs. */
interface Page {
    val view: View
    fun onShow()
    fun onHide() {}
}

/** The only visible screen of the app. Plain framework views: no AppCompat/Material, so it stays light on RAM. */
class MainActivity : Activity() {

    private lateinit var root: FrameLayout
    private lateinit var pageHost: FrameLayout
    private lateinit var tabWrap: FrameLayout
    private lateinit var tabRow: LinearLayout
    private lateinit var indicator: View
    private lateinit var pages: List<Page>

    private val tabIcons = ArrayList<ImageView>()
    private val tabLabels = ArrayList<TextView>()
    private var current = -1

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.setBackgroundDrawable(ColorDrawable(C.BG))

        pages = listOf(HomePage(this), GamesPage(this), RecordingsPage(this), SettingsPage(this))

        root = FrameLayout(this)
        root.setBackgroundColor(C.BG)

        val body = LinearLayout(this)
        body.orientation = LinearLayout.VERTICAL
        pageHost = FrameLayout(this)
        body.addView(pageHost, LinearLayout.LayoutParams(MATCH, 0, 1f))
        body.addView(buildTabBar(), LinearLayout.LayoutParams(MATCH, WRAP))
        root.addView(body, FrameLayout.LayoutParams(MATCH, MATCH))

        setContentView(root)
        applyInsets()
        select(0, false)
        if (savedInstanceState == null) showSplash()
    }

    override fun onResume() {
        super.onResume()
        if (current >= 0) pages[current].onShow()
    }

    override fun onPause() {
        if (current >= 0) pages[current].onHide()
        super.onPause()
    }

    override fun onTrimMemory(level: Int) {
        super.onTrimMemory(level)
        if (level >= ComponentCallbacks2.TRIM_MEMORY_UI_HIDDEN) {
            Thumbs.clear()
            AppIcons.clear()
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (current >= 0) pages[current].onShow()
    }

    fun toast(msg: String) = Toast.makeText(this, msg, Toast.LENGTH_SHORT).show()

    // ------------------------------------------------------------------------------ insets

    @Suppress("DEPRECATION")
    private fun applyInsets() {
        root.setOnApplyWindowInsetsListener { _, insets ->
            var l = 0
            var t = 0
            var r = 0
            var b = 0
            if (Build.VERSION.SDK_INT >= 30) {
                val i = insets.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
                l = i.left
                t = i.top
                r = i.right
                b = i.bottom
            } else {
                l = insets.systemWindowInsetLeft
                t = insets.systemWindowInsetTop
                r = insets.systemWindowInsetRight
                b = insets.systemWindowInsetBottom
            }
            pageHost.setPadding(l, t, r, 0)
            tabWrap.setPadding(l, 0, r, b)
            insets
        }
        root.requestApplyInsets()
    }

    // ------------------------------------------------------------------------------ tab bar

    private fun buildTabBar(): View {
        tabWrap = FrameLayout(this)
        tabWrap.setBackgroundColor(C.SURFACE)

        tabRow = LinearLayout(this)
        tabRow.orientation = LinearLayout.HORIZONTAL
        tabWrap.addView(tabRow, FrameLayout.LayoutParams(MATCH, WRAP))

        val defs = listOf(
            Pair("Home", R.drawable.ic_home),
            Pair("Games", R.drawable.ic_games),
            Pair("Recordings", R.drawable.ic_video),
            Pair("Settings", R.drawable.ic_tune)
        )
        defs.forEachIndexed { i, def ->
            val item = LinearLayout(this)
            item.orientation = LinearLayout.VERTICAL
            item.gravity = Gravity.CENTER_HORIZONTAL
            item.setPadding(0, dp(10), 0, dp(8))

            val iconView = icon(def.second, 24, C.TEXT3)
            val text = label(def.first, 11f, C.TEXT3, 1)
            text.gravity = Gravity.CENTER
            item.addView(iconView)
            item.add(text, WRAP, WRAP, 0f, 0, dp(3), 0, 0)

            item.setOnClickListener { select(i, true) }
            tabRow.addView(item, LinearLayout.LayoutParams(0, WRAP, 1f))
            tabIcons.add(iconView)
            tabLabels.add(text)
        }

        indicator = View(this)
        indicator.background = rounded(C.ACCENT2, 2)
        tabWrap.addView(indicator, FrameLayout.LayoutParams(dp(28), dp(3)))

        tabRow.addOnLayoutChangeListener { _, _, _, _, _, _, _, _, _ -> moveIndicator(false) }
        return tabWrap
    }

    private fun moveIndicator(animate: Boolean) {
        if (current < 0) return
        val tabWidth = tabRow.width / 4f
        if (tabWidth <= 0f) return
        val x = current * tabWidth + (tabWidth - dp(28)) / 2f
        indicator.animate().cancel()
        if (animate) indicator.animate().translationX(x).setDuration(260).setInterpolator(OvershootInterpolator(1.1f)).start()
        else indicator.translationX = x
    }

    private fun updateTabs(animate: Boolean) {
        for (i in tabIcons.indices) {
            val on = i == current
            val color = if (on) C.ACCENT2 else C.TEXT3
            tabIcons[i].setColorFilter(color)
            tabLabels[i].setTextColor(if (on) C.TEXT else C.TEXT3)
            if (on && animate) {
                tabIcons[i].scaleX = 0.7f
                tabIcons[i].scaleY = 0.7f
                tabIcons[i].animate().scaleX(1f).scaleY(1f).setDuration(280).setInterpolator(OvershootInterpolator(2f)).start()
            }
        }
        moveIndicator(animate)
    }

    // ------------------------------------------------------------------------------ pages

    fun select(index: Int, animate: Boolean) {
        if (index == current) {
            pages[index].onShow()
            return
        }
        val old = if (current >= 0) pages[current] else null
        current = index
        updateTabs(animate)

        val nv = pages[index].view
        nv.animate().cancel()
        if (nv.parent == null) pageHost.addView(nv, FrameLayout.LayoutParams(MATCH, MATCH))
        nv.visibility = View.VISIBLE
        if (animate) {
            nv.alpha = 0f
            nv.translationY = dp(18).toFloat()
            nv.animate().alpha(1f).translationY(0f).setDuration(240).setInterpolator(DecelerateInterpolator()).start()
        } else {
            nv.alpha = 1f
            nv.translationY = 0f
        }

        if (old != null) {
            old.onHide()
            val ov = old.view
            ov.animate().cancel()
            if (animate) {
                ov.animate().alpha(0f).setDuration(120).withEndAction {
                    if (pages[current].view !== ov) ov.visibility = View.GONE
                    ov.alpha = 1f
                }.start()
            } else {
                ov.visibility = View.GONE
            }
        }
        pages[index].onShow()
    }

    // ------------------------------------------------------------------------------ splash

    private fun showSplash() {
        val splash = FrameLayout(this)
        splash.setBackgroundColor(C.BG)
        splash.isClickable = true

        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.gravity = Gravity.CENTER

        val logo = ImageView(this)
        logo.setImageResource(R.drawable.ks_brand)
        logo.scaleType = ImageView.ScaleType.FIT_CENTER
        col.addView(logo, LinearLayout.LayoutParams(dp(120), dp(120)))

        val name = label("RecSnap", 32f, C.TEXT, 2)
        name.letterSpacing = 0.04f
        name.gravity = Gravity.CENTER
        col.add(name, WRAP, WRAP, 0f, 0, dp(20), 0, 0)

        val by = label("By KS", 14f, C.ACCENT2, 1)
        by.letterSpacing = 0.3f
        by.gravity = Gravity.CENTER
        col.add(by, WRAP, WRAP, 0f, 0, dp(6), 0, 0)

        splash.addView(col, FrameLayout.LayoutParams(MATCH, MATCH, Gravity.CENTER))
        root.addView(splash, FrameLayout.LayoutParams(MATCH, MATCH))

        logo.alpha = 0f
        logo.scaleX = 0.55f
        logo.scaleY = 0.55f
        name.alpha = 0f
        name.translationY = dp(14).toFloat()
        by.alpha = 0f

        logo.animate().alpha(1f).scaleX(1f).scaleY(1f).setDuration(650)
            .setInterpolator(OvershootInterpolator(1.3f)).start()
        name.animate().alpha(1f).translationY(0f).setStartDelay(250).setDuration(450).start()
        by.animate().alpha(1f).setStartDelay(550).setDuration(450).start()

        splash.postDelayed({
            splash.animate().alpha(0f).setDuration(380).withEndAction { root.removeView(splash) }.start()
        }, 1700)
    }
}
