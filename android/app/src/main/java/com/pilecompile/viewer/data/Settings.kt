package com.pilecompile.viewer.data

import android.content.Context
import java.time.LocalDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

class Settings(context: Context) {
    private val prefs = context.getSharedPreferences("viewer", Context.MODE_PRIVATE)

    /** Name of the copy on the phone, e.g. pile-20261209-212207.db.gz (UTC upload time). */
    var asset: String?
        get() = prefs.getString("asset", null)
        set(v) = prefs.edit().putString("asset", v).apply()

    /** When the phone last reached GitHub successfully (epoch ms). */
    var checkedAt: Long
        get() = prefs.getLong("checked_at", 0)
        set(v) = prefs.edit().putLong("checked_at", v).apply()

    /** When the current copy was saved on this phone (epoch ms). */
    var downloadedAt: Long
        get() = prefs.getLong("downloaded_at", 0)
        set(v) = prefs.edit().putLong("downloaded_at", v).apply()

    companion object {
        fun local(ms: Long): LocalDateTime? = if (ms == 0L) null else LocalDateTime.ofInstant(java.time.Instant.ofEpochMilli(ms), ZoneId.systemDefault())

        private val stamp = DateTimeFormatter.ofPattern("yyyyMMdd-HHmmss")

        /** Upload time of a copy, in this phone's time zone, from its file name. */
        fun uploadedAt(asset: String?): LocalDateTime? = try {
            asset?.removePrefix("pile-")?.removeSuffix(".db.gz")?.let {
                LocalDateTime.parse(it, stamp).atOffset(ZoneOffset.UTC).atZoneSameInstant(ZoneId.systemDefault()).toLocalDateTime()
            }
        } catch (_: Exception) { null }
    }
}
