package ks.dev.recsnap.app

import android.content.Context
import android.content.SharedPreferences
import org.json.JSONArray
import org.json.JSONObject

/** One saved recording. [id] is the MediaStore row id. */
data class Rec(
    val id: String,
    val uri: String,
    val pkg: String,
    val app: String,
    val startedAt: Long,
    val durationMs: Long,
    val size: Long,
    val width: Int,
    val height: Int,
    val fps: Int,
    val codec: String
)

/** One game the user has played or added by hand. */
data class Game(
    val pkg: String,
    val name: String,
    val addedAt: Long,
    val lastPlayed: Long,
    val playMs: Long,
    val sessions: Int
)

/**
 * The app's small database: the list of recordings and the list of games.
 * Both are kept as JSON in SharedPreferences (tiny, no extra libraries, nothing heavy in RAM).
 */
object Library {
    private val lock = Any()
    private lateinit var sp: SharedPreferences
    private var recs = ArrayList<Rec>()
    private var games = LinkedHashMap<String, Game>()

    fun init(ctx: Context) {
        sp = ctx.applicationContext.getSharedPreferences("recsnap_library", Context.MODE_PRIVATE)
        synchronized(lock) {
            recs = readRecs(sp.getString("recs", null))
            games = readGames(sp.getString("games", null))
        }
    }

    // ---------------------------------------------------------------- recordings

    fun recordings(): List<Rec> = synchronized(lock) { recs.sortedByDescending { it.startedAt } }

    fun addRecording(r: Rec) {
        synchronized(lock) {
            recs.removeAll { it.id == r.id }
            recs.add(r)
            saveRecs()
        }
    }

    fun removeRecording(id: String) {
        synchronized(lock) {
            if (recs.removeAll { it.id == id }) saveRecs()
        }
    }

    /** Drops entries whose video no longer exists (deleted from the Gallery, for example). */
    fun retainRecordings(validIds: Set<String>): Boolean {
        synchronized(lock) {
            val changed = recs.removeAll { it.id !in validIds }
            if (changed) saveRecs()
            return changed
        }
    }

    fun recordingCount(pkg: String): Int = synchronized(lock) { recs.count { it.pkg == pkg } }

    fun recordingBytes(pkg: String): Long = synchronized(lock) { recs.filter { it.pkg == pkg }.sumOf { it.size } }

    fun totalBytes(): Long = synchronized(lock) { recs.sumOf { it.size } }

    fun totalRecordings(): Int = synchronized(lock) { recs.size }

    // ---------------------------------------------------------------- games

    fun games(): List<Game> = synchronized(lock) {
        games.values.sortedWith(
            compareByDescending<Game> { it.lastPlayed }.thenByDescending { it.addedAt }
        )
    }

    fun gameCount(): Int = synchronized(lock) { games.size }

    fun hasGame(pkg: String): Boolean = synchronized(lock) { games.containsKey(pkg) }

    fun ensureGame(pkg: String, name: String) {
        synchronized(lock) {
            if (games.containsKey(pkg)) return
            games[pkg] = Game(pkg, name, System.currentTimeMillis(), 0L, 0L, 0)
            saveGames()
        }
    }

    fun removeGame(pkg: String) {
        synchronized(lock) {
            if (games.remove(pkg) != null) saveGames()
        }
    }

    fun sessionStarted(pkg: String, now: Long) {
        synchronized(lock) {
            val g = games[pkg] ?: return
            games[pkg] = g.copy(lastPlayed = now, sessions = g.sessions + 1)
            saveGames()
        }
    }

    fun sessionEnded(pkg: String, playedMs: Long, now: Long) {
        if (playedMs <= 0) return
        synchronized(lock) {
            val g = games[pkg] ?: return
            games[pkg] = g.copy(playMs = g.playMs + playedMs, lastPlayed = now)
            saveGames()
        }
    }

    // ---------------------------------------------------------------- storage

    private fun saveRecs() {
        val arr = JSONArray()
        for (r in recs) {
            arr.put(
                JSONObject()
                    .put("id", r.id).put("uri", r.uri).put("pkg", r.pkg).put("app", r.app)
                    .put("at", r.startedAt).put("dur", r.durationMs).put("size", r.size)
                    .put("w", r.width).put("h", r.height).put("fps", r.fps).put("codec", r.codec)
            )
        }
        sp.edit().putString("recs", arr.toString()).apply()
    }

    private fun saveGames() {
        val arr = JSONArray()
        for (g in games.values) {
            arr.put(
                JSONObject()
                    .put("pkg", g.pkg).put("name", g.name).put("added", g.addedAt)
                    .put("last", g.lastPlayed).put("play", g.playMs).put("sessions", g.sessions)
            )
        }
        sp.edit().putString("games", arr.toString()).apply()
    }

    private fun readRecs(json: String?): ArrayList<Rec> {
        val out = ArrayList<Rec>()
        if (json.isNullOrEmpty()) return out
        try {
            val arr = JSONArray(json)
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                out.add(
                    Rec(
                        id = o.getString("id"),
                        uri = o.getString("uri"),
                        pkg = o.optString("pkg", ""),
                        app = o.optString("app", "Screen recording"),
                        startedAt = o.optLong("at", 0L),
                        durationMs = o.optLong("dur", 0L),
                        size = o.optLong("size", 0L),
                        width = o.optInt("w", 0),
                        height = o.optInt("h", 0),
                        fps = o.optInt("fps", 0),
                        codec = o.optString("codec", "H.264")
                    )
                )
            }
        } catch (e: Exception) {
            // corrupted data: start fresh rather than crash
        }
        return out
    }

    private fun readGames(json: String?): LinkedHashMap<String, Game> {
        val out = LinkedHashMap<String, Game>()
        if (json.isNullOrEmpty()) return out
        try {
            val arr = JSONArray(json)
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                val pkg = o.getString("pkg")
                out[pkg] = Game(
                    pkg = pkg,
                    name = o.optString("name", pkg),
                    addedAt = o.optLong("added", 0L),
                    lastPlayed = o.optLong("last", 0L),
                    playMs = o.optLong("play", 0L),
                    sessions = o.optInt("sessions", 0)
                )
            }
        } catch (e: Exception) {
            // corrupted data: start fresh rather than crash
        }
        return out
    }
}
