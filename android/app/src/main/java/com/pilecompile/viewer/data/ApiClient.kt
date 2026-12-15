package com.pilecompile.viewer.data

import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.util.zip.GZIPInputStream

/** Reads the database copy the main PC (MAHMOODI) uploads to the release «viewer-data» of the private usage repository. */
class GitHubClient(private val token: String) {
    data class Asset(val name: String, val url: String, val size: Long)

    private fun open(url: String, auth: Boolean, accept: String): HttpURLConnection =
        (URL(url).openConnection() as HttpURLConnection).apply {
            connectTimeout = 20_000
            readTimeout = 60_000
            instanceFollowRedirects = false  // the asset redirects to signed storage that rejects a second auth header
            setRequestProperty("User-Agent", "PileCompileViewer")
            setRequestProperty("Accept", accept)
            if (auth) setRequestProperty("Authorization", "Bearer $token")
        }

    /** Newest uploaded copy, or null when the main PC has not uploaded anything yet. */
    fun latest(tag: String = TAG, suffix: String = ".db.gz"): Asset? {
        val c = open("https://api.github.com/repos/$REPO/releases/tags/$tag", true, "application/vnd.github+json")
        try {
            when (c.responseCode) {
                200 -> {}
                404 -> return null
                401, 403 -> throw IOException("دسترسی به گیت‌هاب رد شد (کلید برنامه نامعتبر است)")
                else -> throw IOException("گیت‌هاب: خطای ${c.responseCode}")
            }
            val assets = JSONObject(c.inputStream.bufferedReader().readText()).getJSONArray("assets")
            return (0 until assets.length()).map { assets.getJSONObject(it) }
                .filter { it.getString("name").endsWith(suffix) }
                .maxByOrNull { it.getString("name") }  // names sort by time: pile-<utc stamp>.db.gz, pile-viewer-<00000 versionCode>.apk
                ?.let { Asset(it.getString("name"), it.getString("url"), it.getLong("size")) }
        } finally { c.disconnect() }
    }

    /** Downloads the asset into [dest], unzipping .gz. */
    fun download(asset: Asset, dest: File, progress: (Float) -> Unit = {}) {
        var c = open(asset.url, true, "application/octet-stream")
        try {
            var hops = 0
            while (c.responseCode in 301..308) {
                val next = c.getHeaderField("Location") ?: throw IOException("گیت‌هاب: آدرس دانلود نیامد")
                c.disconnect()
                if (++hops > 5) throw IOException("گیت‌هاب: تغییر مسیر زیاد")
                c = open(next, false, "application/octet-stream")
            }
            if (c.responseCode != 200) throw IOException("دانلود نشد: خطای ${c.responseCode}")
            val total = c.contentLengthLong.takeIf { it > 0 } ?: asset.size
            val raw = object : java.io.FilterInputStream(c.inputStream) {  // counts downloaded (still zipped) bytes
                var got = 0L
                override fun read(b: ByteArray, off: Int, len: Int) = super.read(b, off, len).also { if (it > 0) { got += it; progress((got.toFloat() / total).coerceAtMost(1f)) } }
            }
            (if (asset.name.endsWith(".gz")) GZIPInputStream(raw) else raw).use { z -> dest.outputStream().use { z.copyTo(it) } }
        } finally { c.disconnect() }
    }

    companion object {
        const val REPO = "chobakk/pile-compile-usage"
        const val TAG = "viewer-data"
        const val APP_TAG = "viewer-app"  // phone app updates: pile-viewer-<versionCode, 5 digits>.apk
    }
}
