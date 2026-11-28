package ks.dev.recsnap.app

import android.Manifest
import android.annotation.SuppressLint
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.util.LruCache
import android.util.Size
import android.util.TypedValue
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.ThreadPoolExecutor
import java.util.concurrent.TimeUnit

const val MATCH = ViewGroup.LayoutParams.MATCH_PARENT
const val WRAP = ViewGroup.LayoutParams.WRAP_CONTENT

/** The app palette (dark, gaming look, blue taken from the KS emblem). */
object C {
    val BG = 0xFF090D18.toInt()
    val SURFACE = 0xFF121A2B.toInt()
    val SURFACE2 = 0xFF1A2540.toInt()
    val STROKE = 0xFF24324F.toInt()
    val ACCENT = 0xFF2F80FF.toInt()
    val ACCENT2 = 0xFF1ED6FF.toInt()
    val RED = 0xFFFF3B4E.toInt()
    val GREEN = 0xFF2ED573.toInt()
    val TEXT = 0xFFF1F5FF.toInt()
    val TEXT2 = 0xFF93A0BF.toInt()
    val TEXT3 = 0xFF5F6C8A.toInt()
}

fun Context.dp(v: Int): Int = (v * resources.displayMetrics.density + 0.5f).toInt()

fun View.dp(v: Int): Int = context.dp(v)

fun Context.rounded(color: Int, radiusDp: Int, strokeColor: Int = 0, strokeDp: Int = 0): GradientDrawable {
    val g = GradientDrawable()
    g.setColor(color)
    g.cornerRadius = dp(radiusDp).toFloat()
    if (strokeDp > 0) g.setStroke(dp(strokeDp), strokeColor)
    return g
}

fun Context.accentGradient(radiusDp: Int): GradientDrawable {
    val g = GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT, intArrayOf(C.ACCENT, 0xFF19B8F0.toInt()))
    g.cornerRadius = dp(radiusDp).toFloat()
    return g
}

/** weight: 0 = regular, 1 = medium, 2 = bold */
fun Context.label(text: CharSequence, sp: Float, color: Int, weight: Int = 0): TextView {
    val t = TextView(this)
    t.text = text
    t.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp)
    t.setTextColor(color)
    t.typeface = when (weight) {
        2 -> Typeface.DEFAULT_BOLD
        1 -> Typeface.create("sans-serif-medium", Typeface.NORMAL)
        else -> Typeface.DEFAULT
    }
    return t
}

fun Context.pill(text: String, filled: Boolean = true, iconRes: Int = 0): TextView {
    val t = label(text, 13f, if (filled) Color.WHITE else C.ACCENT2, 1)
    t.gravity = Gravity.CENTER
    t.setPadding(dp(16), dp(9), dp(16), dp(9))
    t.background = if (filled) accentGradient(20) else rounded(0, 20, C.ACCENT2, 1)
    if (iconRes != 0) {
        t.setCompoundDrawablesRelativeWithIntrinsicBounds(iconRes, 0, 0, 0)
        t.compoundDrawablePadding = dp(6)
    }
    return t
}

fun Context.card(): LinearLayout {
    val c = LinearLayout(this)
    c.orientation = LinearLayout.VERTICAL
    c.background = rounded(C.SURFACE, 20, C.STROKE, 1)
    c.setPadding(dp(16), dp(16), dp(16), dp(16))
    return c
}

fun Context.icon(res: Int, sizeDp: Int, tint: Int): ImageView {
    val v = ImageView(this)
    v.setImageResource(res)
    v.setColorFilter(tint)
    v.layoutParams = LinearLayout.LayoutParams(dp(sizeDp), dp(sizeDp))
    return v
}

/** Adds a child to a LinearLayout with optional margins (in pixels). */
fun LinearLayout.add(
    child: View,
    w: Int = MATCH,
    h: Int = WRAP,
    weight: Float = 0f,
    l: Int = 0,
    t: Int = 0,
    r: Int = 0,
    b: Int = 0
): View {
    val p = LinearLayout.LayoutParams(w, h, weight)
    p.setMargins(l, t, r, b)
    addView(child, p)
    return child
}

/** Click handler with a soft "press down" animation. */
@SuppressLint("ClickableViewAccessibility")
fun View.onTap(action: () -> Unit) {
    isClickable = true
    setOnTouchListener { v, e ->
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> v.animate().scaleX(0.94f).scaleY(0.94f).setDuration(90).start()
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> v.animate().scaleX(1f).scaleY(1f).setDuration(140).start()
        }
        false
    }
    setOnClickListener { action() }
}

/** A row of options where exactly one is selected (like a segmented control). */
class Segmented(context: Context) : LinearLayout(context) {
    private val items = ArrayList<TextView>()

    fun setup(options: List<String>, selected: Int, onChange: (Int) -> Unit) {
        removeAllViews()
        items.clear()
        orientation = LinearLayout.HORIZONTAL
        background = context.rounded(C.SURFACE2, 12)
        setPadding(dp(3), dp(3), dp(3), dp(3))
        options.forEachIndexed { i, text ->
            val t = context.label(text, 12.5f, C.TEXT2, 1)
            t.gravity = Gravity.CENTER
            t.setPadding(dp(4), dp(9), dp(4), dp(9))
            t.maxLines = 1
            addView(t, LinearLayout.LayoutParams(0, WRAP, 1f))
            t.setOnClickListener {
                select(i, true)
                onChange(i)
            }
            items.add(t)
        }
        select(selected, false)
    }

    private fun select(index: Int, animate: Boolean) {
        items.forEachIndexed { i, t ->
            val on = i == index
            t.background = if (on) context.accentGradient(10) else null
            t.setTextColor(if (on) Color.WHITE else C.TEXT2)
            if (on && animate) {
                t.scaleX = 0.92f
                t.scaleY = 0.92f
                t.animate().scaleX(1f).scaleY(1f).setDuration(180).start()
            }
        }
    }
}

/** Permission / setup checks shared by the screens. */
object Perms {
    fun accessibilityEnabled(ctx: Context): Boolean {
        val enabled = Settings.Secure.getString(ctx.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES)
            ?: return false
        val me = ComponentName(ctx, TriggerService::class.java)
        return enabled.split(':').any { ComponentName.unflattenFromString(it) == me }
    }

    fun notificationsGranted(ctx: Context): Boolean =
        Build.VERSION.SDK_INT < 33 ||
            ctx.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    fun micGranted(ctx: Context): Boolean =
        ctx.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED

    fun appInfoIntent(ctx: Context): android.content.Intent =
        android.content.Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + ctx.packageName))
}

/** Video thumbnails, loaded one at a time in the background and kept in a small cache. */
object Thumbs {
    private val cache = object : LruCache<String, Bitmap>(5 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }
    private val main = Handler(Looper.getMainLooper())

    // core size 0: the worker thread disappears when there is nothing to load
    private val pool = ThreadPoolExecutor(0, 1, 5, TimeUnit.SECONDS, LinkedBlockingQueue())

    fun load(ctx: Context, uri: String, into: ImageView) {
        into.tag = uri
        val hit = cache.get(uri)
        if (hit != null) {
            into.setImageBitmap(hit)
            return
        }
        into.setImageDrawable(null)
        val app = ctx.applicationContext
        pool.execute {
            val bmp = try {
                app.contentResolver.loadThumbnail(Uri.parse(uri), Size(320, 180), null)
            } catch (e: Exception) {
                null
            }
            if (bmp != null) {
                cache.put(uri, bmp)
                main.post { if (into.tag == uri) into.setImageBitmap(bmp) }
            }
        }
    }

    fun clear() = cache.evictAll()
}

/** App icons for the game list. */
object AppIcons {
    private val cache = LruCache<String, Drawable>(48)

    fun get(ctx: Context, pkg: String): Drawable? {
        val cached = cache.get(pkg)
        if (cached != null) return cached.constantState?.newDrawable(ctx.resources) ?: cached
        val d = try {
            ctx.packageManager.getApplicationIcon(pkg)
        } catch (e: Exception) {
            null
        }
        if (d != null) cache.put(pkg, d)
        return d
    }

    fun clear() = cache.evictAll()
}
