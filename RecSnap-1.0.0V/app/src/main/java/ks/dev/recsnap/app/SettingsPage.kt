package ks.dev.recsnap.app

import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch

/** Settings: video quality, sound, trigger side, plus an About card for KS. */
class SettingsPage(private val act: MainActivity) : Page {

    private val resolutions = listOf(0, 1080, 720, 480)
    private val fpsOptions = listOf(30, 60)
    private val audioOptions = listOf(Prefs.AUDIO_OFF, Prefs.AUDIO_GAME, Prefs.AUDIO_MIC, Prefs.AUDIO_BOTH)

    override val view: View by lazy { build() }

    override fun onShow() {
        // nothing to refresh: controls write straight into Prefs
    }

    private fun build(): View {
        val scroll = ScrollView(act)
        scroll.isVerticalScrollBarEnabled = false
        scroll.overScrollMode = View.OVER_SCROLL_NEVER

        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(act.dp(18), act.dp(14), act.dp(18), act.dp(28))
        scroll.addView(col, FrameLayout.LayoutParams(MATCH, WRAP))

        col.addView(act.label("Settings", 24f, C.TEXT, 2))
        col.add(
            act.label("Changes apply to your next recording.", 12.5f, C.TEXT2),
            MATCH, WRAP, 0f, 0, act.dp(3), 0, 0
        )

        // ---- video
        val video = act.card()
        video.add(act.label("Video", 16f, C.TEXT, 2))
        video.add(
            option(
                "Resolution", "Short side of the video. Native keeps your screen's full size.",
                listOf("Native", "1080p", "720p", "480p"), resolutions.indexOf(Prefs.resolution).coerceAtLeast(0)
            ) { Prefs.resolution = resolutions[it] },
            MATCH, WRAP, 0f, 0, act.dp(14), 0, 0
        )
        video.add(
            option(
                "Frame rate", "60 fps is smoother for fast games. 30 fps makes smaller files.",
                listOf("30 fps", "60 fps"), fpsOptions.indexOf(Prefs.fps).coerceAtLeast(0)
            ) { Prefs.fps = fpsOptions[it] },
            MATCH, WRAP, 0f, 0, act.dp(16), 0, 0
        )
        video.add(
            option(
                "Quality", "Higher quality uses a higher bitrate and bigger files.",
                listOf("Standard", "High", "Ultra"), Prefs.quality.coerceIn(0, 2)
            ) { Prefs.quality = it },
            MATCH, WRAP, 0f, 0, act.dp(16), 0, 0
        )
        video.add(
            option(
                "Video format", "H.264 plays everywhere. HEVC makes files about 30% smaller (if your phone supports it).",
                listOf("H.264", "HEVC"), if (Prefs.hevc) 1 else 0
            ) { Prefs.hevc = it == 1 },
            MATCH, WRAP, 0f, 0, act.dp(16), 0, 0
        )
        col.add(video, MATCH, WRAP, 0f, 0, act.dp(16), 0, 0)

        // ---- sound
        val sound = act.card()
        sound.add(act.label("Sound", 16f, C.TEXT, 2))
        sound.add(
            option(
                "Audio source", "Game audio is captured from the game itself, not through the microphone.",
                listOf("Off", "Game", "Mic", "Game + Mic"), audioOptions.indexOf(Prefs.audio).coerceAtLeast(0)
            ) { Prefs.audio = audioOptions[it] },
            MATCH, WRAP, 0f, 0, act.dp(14), 0, 0
        )
        col.add(sound, MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)

        // ---- trigger
        val trigger = act.card()
        trigger.add(act.label("Record button", 16f, C.TEXT, 2))
        trigger.add(
            option(
                "Trigger corner", "Which bottom corner of the screen reacts to the swipe.",
                listOf("Right (next to Back)", "Left"), if (Prefs.rightSide) 0 else 1
            ) {
                Prefs.rightSide = it == 0
                TriggerService.refreshLayout()
            },
            MATCH, WRAP, 0f, 0, act.dp(14), 0, 0
        )
        trigger.add(
            toggle(
                "Hide button while recording",
                "Keeps clips clean. Swipe the corner again to bring the stop button back.",
                Prefs.hideWhileRecording
            ) { Prefs.hideWhileRecording = it },
            MATCH, WRAP, 0f, 0, act.dp(16), 0, 0
        )
        col.add(trigger, MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)

        col.add(aboutCard(), MATCH, WRAP, 0f, 0, act.dp(14), 0, 0)
        return scroll
    }

    private fun option(
        title: String,
        desc: String,
        labels: List<String>,
        selected: Int,
        onChange: (Int) -> Unit
    ): View {
        val box = LinearLayout(act)
        box.orientation = LinearLayout.VERTICAL
        box.addView(act.label(title, 14f, C.TEXT, 1))
        box.add(act.label(desc, 12f, C.TEXT2), MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
        val seg = Segmented(act)
        seg.setup(labels, selected, onChange)
        box.add(seg, MATCH, WRAP, 0f, 0, act.dp(10), 0, 0)
        return box
    }

    private fun toggle(title: String, desc: String, on: Boolean, onChange: (Boolean) -> Unit): View {
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.gravity = Gravity.CENTER_VERTICAL
        val texts = LinearLayout(act)
        texts.orientation = LinearLayout.VERTICAL
        texts.addView(act.label(title, 14f, C.TEXT, 1))
        texts.add(act.label(desc, 12f, C.TEXT2), MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
        row.add(texts, 0, WRAP, 1f)
        val sw = Switch(act)
        sw.isChecked = on
        sw.setOnCheckedChangeListener { _, checked -> onChange(checked) }
        row.add(sw, WRAP, WRAP, 0f, act.dp(12), 0, 0, 0)
        return row
    }

    private fun aboutCard(): View {
        val card = act.card()
        card.gravity = Gravity.CENTER_HORIZONTAL

        val logo = ImageView(act)
        logo.setImageResource(R.drawable.ks_brand)
        card.addView(logo, LinearLayout.LayoutParams(act.dp(72), act.dp(72)))

        card.add(act.label("RecSnap", 20f, C.TEXT, 2), WRAP, WRAP, 0f, 0, act.dp(10), 0, 0)
        card.add(act.label(versionLine(), 12.5f, C.TEXT2, 1), WRAP, WRAP, 0f, 0, act.dp(2), 0, 0)
        card.add(act.label("By KS", 13f, C.ACCENT2, 1), WRAP, WRAP, 0f, 0, act.dp(8), 0, 0)
        card.add(act.label("Developer: Kaviru Sadil", 12.5f, C.TEXT2), WRAP, WRAP, 0f, 0, act.dp(2), 0, 0)
        card.add(act.label(act.packageName, 11.5f, C.TEXT3), WRAP, WRAP, 0f, 0, act.dp(8), 0, 0)

        val path = act.label(
            "Recordings are saved to Gallery > ${Storage.ROOT_FOLDER} > ${Storage.SUB_FOLDER}\n(${Storage.relativePath})",
            11.5f, C.TEXT3
        )
        path.gravity = Gravity.CENTER
        card.add(path, MATCH, WRAP, 0f, 0, act.dp(12), 0, 0)
        return card
    }

    private fun versionLine(): String = try {
        "Version " + act.packageManager.getPackageInfo(act.packageName, 0).versionName
    } catch (e: Exception) {
        "Version 1.0.0"
    }
}
