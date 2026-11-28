package ks.dev.recsnap.app

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.widget.Toast

/**
 * Invisible helper screen. Android only lets an Activity show the "Start recording?" dialog,
 * so this opens on top of the game for a moment, asks, hands the answer to [RecorderService],
 * and closes itself.
 */
class ProjectionActivity : Activity() {

    private companion object {
        const val REQ_MIC = 21
        const val REQ_CAPTURE = 22
    }

    private val main = Handler(Looper.getMainLooper())
    private var handedOff = false
    private var owner = false
    private val stateListener: () -> Unit = {
        if (RecState.state == RecState.RECORDING) main.postDelayed({ finish() }, 250)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (savedInstanceState != null || RecState.state != RecState.IDLE) {
            finish()
            return
        }
        owner = true
        RecState.set(RecState.STARTING)
        RecState.add(stateListener)

        val needMic = Prefs.audio != Prefs.AUDIO_OFF &&
            checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED
        if (needMic) {
            requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO), REQ_MIC)
        } else {
            askForCapture()
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == REQ_MIC) {
            // Allowed or not, carry on: without the permission the recording simply has no sound.
            askForCapture()
        }
    }

    private fun askForCapture() {
        try {
            val mpm = getSystemService(MediaProjectionManager::class.java)
            val intent = if (Build.VERSION.SDK_INT >= 34) {
                mpm.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay())
            } else {
                mpm.createScreenCaptureIntent()
            }
            startActivityForResult(intent, REQ_CAPTURE)
        } catch (e: Exception) {
            abort("Screen recording isn't available on this device")
        }
    }

    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode != REQ_CAPTURE) return
        if (resultCode == RESULT_OK && data != null) {
            handedOff = true
            val svc = Intent(this, RecorderService::class.java)
                .setAction(RecorderService.ACTION_START)
                .putExtra(RecorderService.EXTRA_CODE, resultCode)
                .putExtra(RecorderService.EXTRA_DATA, data)
            try {
                startForegroundService(svc)
            } catch (e: Exception) {
                abort("Couldn't start the recorder")
                return
            }
            // safety net in case the "recording started" signal never arrives
            main.postDelayed({ finish() }, 3000)
        } else {
            abort("Recording cancelled")
        }
    }

    private fun abort(message: String) {
        Toast.makeText(applicationContext, message, Toast.LENGTH_SHORT).show()
        RecState.set(RecState.IDLE)
        finish()
    }

    override fun onDestroy() {
        RecState.remove(stateListener)
        main.removeCallbacksAndMessages(null)
        if (owner && !handedOff && RecState.state == RecState.STARTING) RecState.set(RecState.IDLE)
        super.onDestroy()
    }
}
