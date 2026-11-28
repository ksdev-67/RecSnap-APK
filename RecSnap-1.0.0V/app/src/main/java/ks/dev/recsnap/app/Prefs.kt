package ks.dev.recsnap.app

import android.content.Context
import android.content.SharedPreferences

/** User settings. Everything is stored as plain ints/booleans in one small SharedPreferences file. */
object Prefs {
    const val AUDIO_OFF = 0
    const val AUDIO_GAME = 1
    const val AUDIO_MIC = 2
    const val AUDIO_BOTH = 3

    private lateinit var sp: SharedPreferences

    fun init(ctx: Context) {
        sp = ctx.applicationContext.getSharedPreferences("recsnap_prefs", Context.MODE_PRIVATE)
    }

    /** Short side of the recorded video in pixels. 0 = native screen resolution. */
    var resolution: Int
        get() = sp.getInt("resolution", 1080)
        set(v) { sp.edit().putInt("resolution", v).apply() }

    /** Target frames per second (30 or 60). */
    var fps: Int
        get() = sp.getInt("fps", 60)
        set(v) { sp.edit().putInt("fps", v).apply() }

    /** 0 = Standard, 1 = High, 2 = Ultra. Controls the bitrate. */
    var quality: Int
        get() = sp.getInt("quality", 1)
        set(v) { sp.edit().putInt("quality", v).apply() }

    /** true = HEVC (smaller files), false = H.264 (works everywhere). */
    var hevc: Boolean
        get() = sp.getBoolean("hevc", false)
        set(v) { sp.edit().putBoolean("hevc", v).apply() }

    var audio: Int
        get() = sp.getInt("audio", AUDIO_GAME)
        set(v) { sp.edit().putInt("audio", v).apply() }

    /** Which bottom corner of the screen holds the swipe trigger. */
    var rightSide: Boolean
        get() = sp.getBoolean("rightSide", true)
        set(v) { sp.edit().putBoolean("rightSide", v).apply() }

    /** Hide the floating button a few seconds after recording starts (keeps clips clean). */
    var hideWhileRecording: Boolean
        get() = sp.getBoolean("hideWhileRec", false)
        set(v) { sp.edit().putBoolean("hideWhileRec", v).apply() }
}
