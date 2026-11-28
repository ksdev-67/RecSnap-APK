package ks.dev.recsnap.app

import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import java.util.concurrent.CopyOnWriteArrayList

/** The single source of truth for "is a recording running?". UI pieces subscribe to changes. */
object RecState {
    const val IDLE = 0
    const val STARTING = 1
    const val RECORDING = 2
    const val STOPPING = 3

    @Volatile
    var state: Int = IDLE
        private set

    /** elapsedRealtime() when the current recording started. */
    @Volatile
    var startedAt: Long = 0L
        private set

    private val main = Handler(Looper.getMainLooper())
    private val listeners = CopyOnWriteArrayList<() -> Unit>()

    fun add(l: () -> Unit) {
        if (!listeners.contains(l)) listeners.add(l)
    }

    fun remove(l: () -> Unit) {
        listeners.remove(l)
    }

    fun set(newState: Int) {
        if (newState == RECORDING && state != RECORDING) startedAt = SystemClock.elapsedRealtime()
        state = newState
        main.post { for (l in listeners) l() }
    }

    fun elapsedMs(): Long =
        if (state == RECORDING) SystemClock.elapsedRealtime() - startedAt else 0L
}
