package ks.dev.recsnap.app

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Environment
import android.os.ParcelFileDescriptor
import android.provider.MediaStore

/**
 * Saves recordings through MediaStore so they show up in the Gallery.
 * Result on the phone:  Movies / RecSnap / Gaming Recodings / RecSnap_<date>.mp4
 */
object Storage {
    const val ROOT_FOLDER = "RecSnap"
    const val SUB_FOLDER = "Gaming Recodings"

    val relativePath: String
        get() = "${Environment.DIRECTORY_MOVIES}/$ROOT_FOLDER/$SUB_FOLDER"

    class Out(val uri: Uri, val pfd: ParcelFileDescriptor)

    /** Creates an empty, hidden (pending) video entry and opens it for writing. */
    fun create(ctx: Context, startedAt: Long): Out {
        val values = ContentValues().apply {
            put(MediaStore.Video.Media.DISPLAY_NAME, "RecSnap_${Fmt.stamp(startedAt)}.mp4")
            put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
            put(MediaStore.Video.Media.RELATIVE_PATH, relativePath)
            put(MediaStore.Video.Media.IS_PENDING, 1)
        }
        val collection = MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
        val uri = ctx.contentResolver.insert(collection, values)
            ?: throw IllegalStateException("Could not create the video file")
        val pfd = try {
            ctx.contentResolver.openFileDescriptor(uri, "rw")
        } catch (e: Exception) {
            null
        }
        if (pfd == null) {
            ctx.contentResolver.delete(uri, null, null)
            throw IllegalStateException("Could not open the video file for writing")
        }
        return Out(uri, pfd)
    }

    /** Makes the finished video visible in the Gallery. */
    fun publish(ctx: Context, uri: Uri) {
        val values = ContentValues().apply { put(MediaStore.Video.Media.IS_PENDING, 0) }
        ctx.contentResolver.update(uri, values, null, null)
    }

    fun delete(ctx: Context, uri: Uri): Boolean = try {
        ctx.contentResolver.delete(uri, null, null) > 0
    } catch (e: Exception) {
        false
    }

    fun idOf(uri: Uri): String = ContentUris.parseId(uri).toString()

    /** Ids of every video that still exists inside the RecSnap folder, or null if the lookup failed. */
    fun existingIds(ctx: Context): Set<String>? {
        val out = HashSet<String>()
        try {
            val projection = arrayOf(MediaStore.Video.Media._ID)
            val selection = "${MediaStore.Video.Media.RELATIVE_PATH} LIKE ?"
            val args = arrayOf("${Environment.DIRECTORY_MOVIES}/$ROOT_FOLDER/%")
            ctx.contentResolver.query(
                MediaStore.Video.Media.EXTERNAL_CONTENT_URI, projection, selection, args, null
            )?.use { c ->
                while (c.moveToNext()) out.add(c.getLong(0).toString())
            }
        } catch (e: Exception) {
            // if the query fails the caller keeps everything
            return null
        }
        return out
    }
}
