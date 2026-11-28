package ks.dev.recsnap.app

import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** Small text formatting helpers. */
object Fmt {
    fun duration(ms: Long): String {
        val total = (ms / 1000).coerceAtLeast(0)
        val h = total / 3600
        val m = (total % 3600) / 60
        val s = total % 60
        return if (h > 0) String.format(Locale.US, "%d:%02d:%02d", h, m, s)
        else String.format(Locale.US, "%d:%02d", m, s)
    }

    fun size(bytes: Long): String {
        val kb = 1024.0
        val mb = kb * 1024
        val gb = mb * 1024
        return when {
            bytes >= gb -> String.format(Locale.US, "%.2f GB", bytes / gb)
            bytes >= mb -> String.format(Locale.US, "%.1f MB", bytes / mb)
            bytes >= kb -> String.format(Locale.US, "%.0f KB", bytes / kb)
            else -> "$bytes B"
        }
    }

    fun playtime(ms: Long): String {
        val minutes = ms / 60_000
        return when {
            minutes >= 60 -> "${minutes / 60}h ${minutes % 60}m"
            minutes >= 1 -> "${minutes}m"
            ms >= 1000 -> "<1m"
            else -> "0m"
        }
    }

    fun ago(ts: Long): String {
        if (ts <= 0) return "never"
        val diff = System.currentTimeMillis() - ts
        val min = diff / 60_000
        return when {
            min < 1 -> "just now"
            min < 60 -> "${min}m ago"
            min < 60 * 24 -> "${min / 60}h ago"
            min < 60 * 24 * 2 -> "yesterday"
            min < 60 * 24 * 14 -> "${min / (60 * 24)}d ago"
            else -> SimpleDateFormat("d MMM yyyy", Locale.getDefault()).format(Date(ts))
        }
    }

    fun date(ts: Long): String =
        SimpleDateFormat("d MMM yyyy, h:mm a", Locale.getDefault()).format(Date(ts))

    fun stamp(ts: Long): String =
        SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date(ts))
}
