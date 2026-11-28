package ks.dev.recsnap.app

import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.View
import android.view.animation.AccelerateDecelerateInterpolator
import android.view.animation.LinearInterpolator
import kotlin.math.min

/**
 * The round record button. Drawn with plain Canvas calls (no bitmaps) so it costs almost no memory.
 *
 *  - idle:       dark disc, white ring, red record dot
 *  - recording:  red disc, the dot smoothly morphs into a white stop-square, a soft ring pulses outward
 *  - busy:       a spinner arc while the recording is starting or being saved
 */
class RecordButtonView(context: Context) : View(context) {

    var recording: Boolean = false
        set(value) {
            if (field != value) {
                field = value
                animateMorph(value)
                if (value) startPulse() else stopPulse()
            }
        }

    var busy: Boolean = false
        set(value) {
            if (field != value) {
                field = value
                if (value) startSpin() else stopSpin()
                invalidate()
            }
        }

    private var morph = 0f   // 0 = record dot, 1 = stop square
    private var pulse = 0f   // 0..1 repeating while recording
    private var spin = 0f    // degrees

    private var morphAnim: ValueAnimator? = null
    private var pulseAnim: ValueAnimator? = null
    private var spinAnim: ValueAnimator? = null

    private val disc = Paint(Paint.ANTI_ALIAS_FLAG)
    private val ring = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val inner = Paint(Paint.ANTI_ALIAS_FLAG)
    private val pulsePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val spinPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
    }
    private val box = RectF()

    private val idleDisc = 0xF0141B2D.toInt()
    private val red = 0xFFFF3B4E.toInt()

    private fun lerp(a: Float, b: Float, t: Float) = a + (b - a) * t

    private fun lerpColor(a: Int, b: Int, t: Float): Int = Color.argb(
        lerp(Color.alpha(a).toFloat(), Color.alpha(b).toFloat(), t).toInt(),
        lerp(Color.red(a).toFloat(), Color.red(b).toFloat(), t).toInt(),
        lerp(Color.green(a).toFloat(), Color.green(b).toFloat(), t).toInt(),
        lerp(Color.blue(a).toFloat(), Color.blue(b).toFloat(), t).toInt()
    )

    override fun onDraw(canvas: Canvas) {
        val cx = width / 2f
        val cy = height / 2f
        // leave room around the disc for the pulse ring
        val r = min(width, height) / 2f / 1.32f
        if (r <= 0f) return

        // pulse ring (only while recording)
        if (recording && pulse > 0f) {
            pulsePaint.color = red
            pulsePaint.alpha = ((1f - pulse) * 150).toInt()
            pulsePaint.strokeWidth = r * 0.10f
            canvas.drawCircle(cx, cy, r * (1f + 0.32f * pulse), pulsePaint)
        }

        // disc
        disc.color = lerpColor(idleDisc, red, morph)
        canvas.drawCircle(cx, cy, r, disc)

        // ring
        ring.color = 0xE6FFFFFF.toInt()
        ring.strokeWidth = r * 0.09f
        canvas.drawCircle(cx, cy, r - ring.strokeWidth / 2f, ring)

        // inner shape: dot -> rounded square
        val half = lerp(r * 0.42f, r * 0.30f, morph)
        val corner = lerp(half, r * 0.10f, morph)
        inner.color = lerpColor(red, Color.WHITE, morph)
        box.set(cx - half, cy - half, cx + half, cy + half)
        canvas.drawRoundRect(box, corner, corner, inner)

        // spinner
        if (busy) {
            spinPaint.color = Color.WHITE
            spinPaint.strokeWidth = r * 0.12f
            val sr = r * 0.72f
            box.set(cx - sr, cy - sr, cx + sr, cy + sr)
            canvas.drawArc(box, spin, 100f, false, spinPaint)
        }
    }

    // ---------------------------------------------------------------- animations

    private fun animateMorph(toRecording: Boolean) {
        morphAnim?.cancel()
        val anim = ValueAnimator.ofFloat(morph, if (toRecording) 1f else 0f)
        anim.duration = 320
        anim.interpolator = AccelerateDecelerateInterpolator()
        anim.addUpdateListener {
            morph = it.animatedValue as Float
            invalidate()
        }
        morphAnim = anim
        anim.start()
    }

    private fun startPulse() {
        pulseAnim?.cancel()
        val anim = ValueAnimator.ofFloat(0f, 1f)
        anim.duration = 1400
        anim.repeatCount = ValueAnimator.INFINITE
        anim.interpolator = LinearInterpolator()
        anim.addUpdateListener {
            pulse = it.animatedValue as Float
            invalidate()
        }
        pulseAnim = anim
        anim.start()
    }

    private fun stopPulse() {
        pulseAnim?.cancel()
        pulseAnim = null
        pulse = 0f
        invalidate()
    }

    private fun startSpin() {
        spinAnim?.cancel()
        val anim = ValueAnimator.ofFloat(0f, 360f)
        anim.duration = 900
        anim.repeatCount = ValueAnimator.INFINITE
        anim.interpolator = LinearInterpolator()
        anim.addUpdateListener {
            spin = it.animatedValue as Float
            invalidate()
        }
        spinAnim = anim
        anim.start()
    }

    private fun stopSpin() {
        spinAnim?.cancel()
        spinAnim = null
    }

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        morph = if (recording) 1f else 0f
        if (recording && pulseAnim == null) startPulse()
        if (busy && spinAnim == null) startSpin()
    }

    override fun onDetachedFromWindow() {
        // animators are restarted on re-attach; nothing keeps running while the view is gone
        morphAnim?.cancel()
        pulseAnim?.cancel()
        pulseAnim = null
        spinAnim?.cancel()
        spinAnim = null
        super.onDetachedFromWindow()
    }
}
