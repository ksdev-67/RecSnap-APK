package ks.dev.recsnap.app

import android.app.AlertDialog
import android.content.Intent
import android.content.pm.PackageManager
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.animation.AnimationUtils
import android.view.animation.LayoutAnimationController
import android.widget.AdapterView
import android.widget.BaseAdapter
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.TextView

/**
 * Games: every game the user played (found automatically) or added by hand, with play time,
 * sessions, how many recordings it has, and a Play button that launches it.
 */
class GamesPage(private val act: MainActivity) : Page {

    private val list = ListView(act)
    private val empty = act.label(
        "No games yet\n\nPlay a game and it shows up here automatically.\nOr tap \"Add game\" to pick one.",
        14f, C.TEXT2
    )
    private val subtitle = act.label("", 12.5f, C.TEXT2)
    private val adapter = GamesAdapter()

    override val view: View by lazy { build() }

    override fun onShow() {
        adapter.items = Library.games()
        adapter.notifyDataSetChanged()
        val n = adapter.items.size
        subtitle.text = if (n == 0) "Games you play are tracked here" else "$n game" + (if (n == 1) "" else "s") + " tracked"
        empty.visibility = if (n == 0) View.VISIBLE else View.GONE
        list.visibility = if (n == 0) View.GONE else View.VISIBLE
        if (n > 0) list.scheduleLayoutAnimation()
    }

    private fun build(): View {
        val root = LinearLayout(act)
        root.orientation = LinearLayout.VERTICAL

        val header = LinearLayout(act)
        header.orientation = LinearLayout.HORIZONTAL
        header.gravity = Gravity.CENTER_VERTICAL
        header.setPadding(act.dp(18), act.dp(14), act.dp(18), act.dp(10))
        val titles = LinearLayout(act)
        titles.orientation = LinearLayout.VERTICAL
        titles.addView(act.label("Games", 24f, C.TEXT, 2))
        titles.add(subtitle, MATCH, WRAP, 0f, 0, act.dp(3), 0, 0)
        header.add(titles, 0, WRAP, 1f)
        val add = act.pill("Add game")
        add.onTap { showPicker() }
        header.add(add, WRAP, WRAP, 0f, act.dp(10), 0, 0, 0)
        root.addView(header)

        val frame = FrameLayout(act)
        list.divider = null
        list.dividerHeight = 0
        list.setSelector(android.R.color.transparent)
        list.isVerticalScrollBarEnabled = false
        list.clipToPadding = false
        list.setPadding(0, 0, 0, act.dp(12))
        list.adapter = adapter
        list.layoutAnimation = LayoutAnimationController(AnimationUtils.loadAnimation(act, R.anim.list_item_in), 0.08f)
        list.onItemLongClickListener = AdapterView.OnItemLongClickListener { _, _, position, _ ->
            confirmRemove(adapter.items[position])
            true
        }
        frame.addView(list, FrameLayout.LayoutParams(MATCH, MATCH))

        empty.gravity = Gravity.CENTER
        frame.addView(empty, FrameLayout.LayoutParams(MATCH, MATCH, Gravity.CENTER).also {
            it.setMargins(act.dp(32), 0, act.dp(32), act.dp(60))
        })
        root.add(frame, MATCH, 0, 1f)
        return root
    }

    // ---------------------------------------------------------------------------- actions

    private fun play(g: Game) {
        val launch: Intent? = act.packageManager.getLaunchIntentForPackage(g.pkg)
        if (launch == null) {
            act.toast("${g.name} isn't installed")
            return
        }
        try {
            act.startActivity(launch)
        } catch (e: Exception) {
            act.toast("Couldn't open ${g.name}")
        }
    }

    private fun confirmRemove(g: Game) {
        AlertDialog.Builder(act, android.R.style.Theme_Material_Dialog_Alert)
            .setTitle("Remove ${g.name}?")
            .setMessage("It leaves this list and its play time is cleared. Your recordings stay in the Gallery.")
            .setNegativeButton("Cancel", null)
            .setPositiveButton("Remove") { _, _ ->
                Library.removeGame(g.pkg)
                onShow()
            }
            .show()
    }

    /** Lets the user add any installed app to the games list. */
    private fun showPicker() {
        val pm = act.packageManager
        val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
        val apps = pm.queryIntentActivities(intent, 0)
            .map { it.activityInfo.packageName to it.loadLabel(pm).toString() }
            .filter { it.first != act.packageName && !Library.hasGame(it.first) }
            .distinctBy { it.first }
            .sortedBy { it.second.lowercase() }
        if (apps.isEmpty()) {
            act.toast("No more apps to add")
            return
        }

        val picker = ListView(act)
        picker.adapter = object : BaseAdapter() {
            override fun getCount() = apps.size
            override fun getItem(position: Int) = apps[position]
            override fun getItemId(position: Int) = position.toLong()
            override fun getView(position: Int, convertView: View?, parent: ViewGroup?): View {
                val row = (convertView as? LinearLayout) ?: LinearLayout(act).also { r ->
                    r.orientation = LinearLayout.HORIZONTAL
                    r.gravity = Gravity.CENTER_VERTICAL
                    r.setPadding(act.dp(20), act.dp(10), act.dp(20), act.dp(10))
                    val ic = ImageView(act)
                    r.addView(ic, LinearLayout.LayoutParams(act.dp(40), act.dp(40)))
                    r.add(act.label("", 15f, C.TEXT, 1), 0, WRAP, 1f, act.dp(14), 0, 0, 0)
                }
                val app = apps[position]
                (row.getChildAt(0) as ImageView).setImageDrawable(AppIcons.get(act, app.first))
                (row.getChildAt(1) as TextView).text = app.second
                return row
            }
        }
        val dialog = AlertDialog.Builder(act, android.R.style.Theme_Material_Dialog_Alert)
            .setTitle("Add a game")
            .setView(picker)
            .setNegativeButton("Close", null)
            .create()
        picker.setOnItemClickListener { _, _, position, _ ->
            val app = apps[position]
            Library.ensureGame(app.first, app.second)
            dialog.dismiss()
            onShow()
        }
        dialog.show()
    }

    // ---------------------------------------------------------------------------- list

    private inner class GamesAdapter : BaseAdapter() {
        var items: List<Game> = emptyList()

        override fun getCount() = items.size
        override fun getItem(position: Int) = items[position]
        override fun getItemId(position: Int) = position.toLong()

        override fun getView(position: Int, convertView: View?, parent: ViewGroup?): View {
            val holder = (convertView?.tag as? Holder) ?: Holder()
            holder.bind(items[position])
            return holder.root
        }
    }

    private inner class Holder {
        val root: FrameLayout = FrameLayout(act)
        private val icon = ImageView(act)
        private val name = act.label("", 16f, C.TEXT, 2)
        private val live = act.label("● Playing now", 11f, C.GREEN, 1)
        private val line1 = act.label("", 12f, C.TEXT2)
        private val line2 = act.label("", 12f, C.TEXT3)
        private val playBtn = act.pill("Play", true, R.drawable.ic_play)
        private var game: Game? = null

        init {
            val row = LinearLayout(act)
            row.orientation = LinearLayout.HORIZONTAL
            row.gravity = Gravity.CENTER_VERTICAL
            row.background = act.rounded(C.SURFACE, 18, C.STROKE, 1)
            row.setPadding(act.dp(14), act.dp(14), act.dp(14), act.dp(14))

            icon.scaleType = ImageView.ScaleType.FIT_CENTER
            row.addView(icon, LinearLayout.LayoutParams(act.dp(54), act.dp(54)))

            val texts = LinearLayout(act)
            texts.orientation = LinearLayout.VERTICAL
            name.maxLines = 1
            name.ellipsize = android.text.TextUtils.TruncateAt.END
            texts.addView(name)
            texts.add(live, MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
            texts.add(line1, MATCH, WRAP, 0f, 0, act.dp(4), 0, 0)
            texts.add(line2, MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
            row.add(texts, 0, WRAP, 1f, act.dp(12), 0, act.dp(8), 0)

            playBtn.onTap { game?.let { play(it) } }
            row.addView(playBtn)

            root.setPadding(act.dp(16), act.dp(6), act.dp(16), act.dp(6))
            root.addView(row, FrameLayout.LayoutParams(MATCH, WRAP))
            root.tag = this
        }

        fun bind(g: Game) {
            game = g
            name.text = g.name
            icon.setImageDrawable(AppIcons.get(act, g.pkg))
            live.visibility = if (GameTracker.currentPkg == g.pkg) View.VISIBLE else View.GONE

            line1.text = if (g.sessions == 0 && g.playMs == 0L) {
                "Not played yet"
            } else {
                "Played " + Fmt.playtime(g.playMs) + "  •  " + g.sessions +
                    (if (g.sessions == 1) " session" else " sessions") + "  •  " + Fmt.ago(g.lastPlayed)
            }

            val n = Library.recordingCount(g.pkg)
            line2.text = if (n == 0) "No recordings yet" else
                "Recorded $n " + (if (n == 1) "video" else "videos") + "  •  " + Fmt.size(Library.recordingBytes(g.pkg))

            val installed = act.packageManager.getLaunchIntentForPackage(g.pkg) != null
            playBtn.alpha = if (installed) 1f else 0.4f
        }
    }
}
