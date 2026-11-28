package ks.dev.recsnap.app

import android.app.AlertDialog
import android.content.Intent
import android.graphics.Outline
import android.net.Uri
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.ViewOutlineProvider
import android.view.animation.AnimationUtils
import android.view.animation.LayoutAnimationController
import android.widget.AdapterView
import android.widget.BaseAdapter
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.PopupMenu
import kotlin.math.min

/** Recordings: every clip made with RecSnap, with game, date, quality details, play / share / delete. */
class RecordingsPage(private val act: MainActivity) : Page {

    private val list = ListView(act)
    private val empty = act.label(
        "No recordings yet\n\nSwipe up on the navigation bar corner in a game,\nthen tap the red button to record.",
        14f, C.TEXT2
    )
    private val subtitle = act.label("", 12.5f, C.TEXT2)
    private val adapter = RecAdapter()

    override val view: View by lazy { build() }

    override fun onShow() {
        // forget clips that were deleted from the Gallery
        val existing = Storage.existingIds(act)
        if (existing != null) Library.retainRecordings(existing)

        adapter.items = Library.recordings()
        adapter.notifyDataSetChanged()
        val n = adapter.items.size
        subtitle.text = if (n == 0) "Saved in ${Storage.ROOT_FOLDER} / ${Storage.SUB_FOLDER}"
        else "$n " + (if (n == 1) "video" else "videos") + "  •  " + Fmt.size(Library.totalBytes())
        empty.visibility = if (n == 0) View.VISIBLE else View.GONE
        list.visibility = if (n == 0) View.GONE else View.VISIBLE
        if (n > 0) list.scheduleLayoutAnimation()
    }

    private fun build(): View {
        val root = LinearLayout(act)
        root.orientation = LinearLayout.VERTICAL

        val header = LinearLayout(act)
        header.orientation = LinearLayout.VERTICAL
        header.setPadding(act.dp(18), act.dp(14), act.dp(18), act.dp(10))
        header.addView(act.label("Recordings", 24f, C.TEXT, 2))
        header.add(subtitle, MATCH, WRAP, 0f, 0, act.dp(3), 0, 0)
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
        list.onItemClickListener = AdapterView.OnItemClickListener { _, _, position, _ ->
            watch(adapter.items[position])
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

    private fun watch(r: Rec) {
        val i = Intent(Intent.ACTION_VIEW)
            .setDataAndType(Uri.parse(r.uri), "video/mp4")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        try {
            act.startActivity(i)
        } catch (e: Exception) {
            act.toast("No video player found")
        }
    }

    private fun share(r: Rec) {
        val i = Intent(Intent.ACTION_SEND)
            .setType("video/mp4")
            .putExtra(Intent.EXTRA_STREAM, Uri.parse(r.uri))
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        try {
            act.startActivity(Intent.createChooser(i, "Share recording"))
        } catch (e: Exception) {
            act.toast("Couldn't share this video")
        }
    }

    private fun openGame(r: Rec) {
        val launch = if (r.pkg.isEmpty()) null else act.packageManager.getLaunchIntentForPackage(r.pkg)
        if (launch == null) {
            act.toast("This game isn't installed")
            return
        }
        try {
            act.startActivity(launch)
        } catch (e: Exception) {
            act.toast("Couldn't open the game")
        }
    }

    private fun confirmDelete(r: Rec) {
        AlertDialog.Builder(act, android.R.style.Theme_Material_Dialog_Alert)
            .setTitle("Delete this recording?")
            .setMessage("${r.app}  •  ${Fmt.date(r.startedAt)}\n\nIt will be removed from your Gallery too.")
            .setNegativeButton("Cancel", null)
            .setPositiveButton("Delete") { _, _ ->
                val ok = Storage.delete(act, Uri.parse(r.uri))
                if (ok) {
                    Library.removeRecording(r.id)
                    Thumbs.clear()
                    onShow()
                } else {
                    act.toast("Couldn't delete it - remove it from the Gallery instead")
                }
            }
            .show()
    }

    private fun menu(anchor: View, r: Rec) {
        val pm = PopupMenu(act, anchor)
        pm.menu.add(0, 1, 0, "Play")
        pm.menu.add(0, 2, 1, "Share")
        if (r.pkg.isNotEmpty() && act.packageManager.getLaunchIntentForPackage(r.pkg) != null) {
            pm.menu.add(0, 3, 2, "Open " + r.app)
        }
        pm.menu.add(0, 4, 3, "Delete")
        pm.setOnMenuItemClickListener { item ->
            when (item.itemId) {
                1 -> watch(r)
                2 -> share(r)
                3 -> openGame(r)
                4 -> confirmDelete(r)
            }
            true
        }
        pm.show()
    }

    // ---------------------------------------------------------------------------- list

    private inner class RecAdapter : BaseAdapter() {
        var items: List<Rec> = emptyList()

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
        private val thumb = ImageView(act)
        private val duration = act.label("", 10.5f, android.graphics.Color.WHITE, 1)
        private val title = act.label("", 15f, C.TEXT, 2)
        private val line1 = act.label("", 12f, C.TEXT2)
        private val line2 = act.label("", 11.5f, C.TEXT3)
        private val more = act.icon(R.drawable.ic_more, 22, C.TEXT2)
        private var rec: Rec? = null

        init {
            val row = LinearLayout(act)
            row.orientation = LinearLayout.HORIZONTAL
            row.gravity = Gravity.CENTER_VERTICAL
            row.background = act.rounded(C.SURFACE, 18, C.STROKE, 1)
            row.setPadding(act.dp(10), act.dp(10), act.dp(6), act.dp(10))

            val thumbBox = FrameLayout(act)
            thumb.scaleType = ImageView.ScaleType.CENTER_CROP
            thumb.setBackgroundColor(C.SURFACE2)
            thumb.clipToOutline = true
            thumb.outlineProvider = object : ViewOutlineProvider() {
                override fun getOutline(v: View, outline: Outline) {
                    outline.setRoundRect(0, 0, v.width, v.height, act.dp(12).toFloat())
                }
            }
            thumbBox.addView(thumb, FrameLayout.LayoutParams(MATCH, MATCH))
            duration.setPadding(act.dp(6), act.dp(2), act.dp(6), act.dp(2))
            duration.background = act.rounded(0xB3000000.toInt(), 6)
            thumbBox.addView(duration, FrameLayout.LayoutParams(WRAP, WRAP, Gravity.BOTTOM or Gravity.END).also {
                it.setMargins(0, 0, act.dp(6), act.dp(6))
            })
            row.addView(thumbBox, LinearLayout.LayoutParams(act.dp(122), act.dp(70)))

            val texts = LinearLayout(act)
            texts.orientation = LinearLayout.VERTICAL
            title.maxLines = 1
            title.ellipsize = TextUtils.TruncateAt.END
            texts.addView(title)
            texts.add(line1, MATCH, WRAP, 0f, 0, act.dp(4), 0, 0)
            texts.add(line2, MATCH, WRAP, 0f, 0, act.dp(2), 0, 0)
            row.add(texts, 0, WRAP, 1f, act.dp(12), 0, act.dp(4), 0)

            more.setPadding(act.dp(8), act.dp(8), act.dp(8), act.dp(8))
            more.onTap { rec?.let { menu(more, it) } }
            row.addView(more, LinearLayout.LayoutParams(act.dp(40), act.dp(40)))

            root.setPadding(act.dp(16), act.dp(6), act.dp(16), act.dp(6))
            root.addView(row, FrameLayout.LayoutParams(MATCH, WRAP))
            root.tag = this
        }

        fun bind(r: Rec) {
            rec = r
            title.text = r.app
            duration.text = Fmt.duration(r.durationMs)
            line1.text = Fmt.date(r.startedAt)
            val quality = if (r.width > 0) min(r.width, r.height).toString() + "p" else ""
            val fps = if (r.fps > 0) r.fps.toString() + " fps" else ""
            line2.text = listOf(quality, fps, r.codec, Fmt.size(r.size)).filter { it.isNotEmpty() }.joinToString("  •  ")
            Thumbs.load(act, r.uri, thumb)
        }
    }
}
