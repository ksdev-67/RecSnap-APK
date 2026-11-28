package ks.dev.recsnap.app

import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager

/**
 * Follows which app is on screen (fed by the accessibility service), turns that into
 * "played games" statistics, and tells a recording which game it was mostly about.
 */
object GameTracker {
    private val lock = Any()

    /** The app currently in the foreground (null when unknown / screen off). */
    @Volatile
    var currentPkg: String? = null
        private set

    private var sessionStart = 0L
    private var sessionPkg: String? = null
    private val gameCache = HashMap<String, Boolean>()

    // recording attribution: how long each app was on screen while recording
    private var recTimes: HashMap<String, Long>? = null
    private var recSince = 0L

    private val ignoredPackages = setOf(
        "com.android.systemui",
        "com.samsung.android.game.gametools",
        "com.samsung.android.game.gos",
        "com.samsung.android.app.cocktailbarservice"
    )

    /** Called for every window-state change reported by the accessibility service. */
    fun onWindowChanged(ctx: Context, pkg: String, cls: String) {
        if (pkg in ignoredPackages) return
        // popups, dialogs, keyboards and toasts report framework class names - they are not a new app
        if (cls.startsWith("android.") && cls != "android.app.NativeActivity") return
        if (cls.startsWith("androidx.")) return
        // our own overlay/permission windows must not count as "RecSnap opened"
        if (pkg == ctx.packageName && !cls.endsWith(".MainActivity")) return

        val app = ctx.applicationContext
        synchronized(lock) {
            if (pkg == currentPkg) return
            val now = System.currentTimeMillis()
            closeSession(now)
            currentPkg = pkg
            openSession(app, pkg, now)
        }
    }

    fun screenOff() {
        synchronized(lock) {
            closeSession(System.currentTimeMillis())
            currentPkg = null
        }
    }

    // ---------------------------------------------------------------- recording attribution

    fun beginRecording() {
        synchronized(lock) {
            recTimes = HashMap()
            recSince = System.currentTimeMillis()
        }
    }

    /** Returns the package that was on screen the longest while recording (games win ties), or null. */
    fun endRecording(ctx: Context): String? {
        val app = ctx.applicationContext
        synchronized(lock) {
            val times = recTimes ?: return null
            accumulateRec(System.currentTimeMillis())
            recTimes = null
            val candidates = times.filter { it.key != app.packageName && it.key !in ignoredPackages && it.value > 0 }
            if (candidates.isEmpty()) return null
            val games = candidates.filter { isTracked(app, it.key) }
            val pool = if (games.isNotEmpty()) games else candidates
            return pool.maxByOrNull { it.value }?.key
        }
    }

    // ---------------------------------------------------------------- helpers

    fun isGamePackage(ctx: Context, pkg: String): Boolean {
        synchronized(lock) {
            gameCache[pkg]?.let { return it }
        }
        val result = try {
            @Suppress("DEPRECATION")
            val ai = ctx.packageManager.getApplicationInfo(pkg, 0)
            ai.category == ApplicationInfo.CATEGORY_GAME || (ai.flags and ApplicationInfo.FLAG_IS_GAME) != 0
        } catch (e: Exception) {
            false
        }
        synchronized(lock) { gameCache[pkg] = result }
        return result
    }

    fun isTracked(ctx: Context, pkg: String): Boolean = Library.hasGame(pkg) || isGamePackage(ctx, pkg)

    fun labelFor(ctx: Context, pkg: String): String = try {
        val pm: PackageManager = ctx.packageManager
        pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)).toString()
    } catch (e: Exception) {
        pkg
    }

    private fun accumulateRec(now: Long) {
        val times = recTimes ?: return
        val p = currentPkg
        if (p != null && recSince > 0) {
            times[p] = (times[p] ?: 0L) + (now - recSince)
        }
        recSince = now
    }

    private fun closeSession(now: Long) {
        accumulateRec(now)
        val p = sessionPkg
        if (p != null && sessionStart > 0) {
            Library.sessionEnded(p, now - sessionStart, now)
        }
        sessionPkg = null
        sessionStart = 0L
    }

    private fun openSession(app: Context, pkg: String, now: Long) {
        if (isTracked(app, pkg)) {
            Library.ensureGame(pkg, labelFor(app, pkg))
            Library.sessionStarted(pkg, now)
            sessionPkg = pkg
            sessionStart = now
        }
    }
}
