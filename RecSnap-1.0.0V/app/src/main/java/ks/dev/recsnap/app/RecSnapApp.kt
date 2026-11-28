package ks.dev.recsnap.app

import android.app.Application

/** Runs once per process: prepares the tiny settings + library stores used by every component. */
class RecSnapApp : Application() {
    override fun onCreate() {
        super.onCreate()
        Prefs.init(this)
        Library.init(this)
    }
}
