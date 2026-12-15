package com.pilecompile.viewer

import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import androidx.compose.ui.graphics.asAndroidBitmap
import androidx.compose.ui.test.captureToImage
import androidx.compose.ui.test.junit4.createEmptyComposeRule
import androidx.compose.ui.test.onRoot
import androidx.test.core.app.ActivityScenario
import androidx.test.core.app.ApplicationProvider
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File
import java.time.LocalDateTime
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

/** Renders the real screens to app/build/screenshots (needs PILE_TEST_DB = a local test copy; skipped otherwise). */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w400dp-h860dp-xxhdpi")
class ScreenshotTest {
    @get:Rule val compose = createEmptyComposeRule()

    @Test fun screens() {
        val db = System.getenv("PILE_TEST_DB") ?: return
        val pages = (System.getenv("PILE_PAGES") ?: "dashboard,attendance,payroll,advances,finance,about").split(',')
        val ctx = ApplicationProvider.getApplicationContext<Context>()
        File(db).copyTo(File(ctx.filesDir, "pile.db"), overwrite = true)
        val now = System.currentTimeMillis()
        val asset = "pile-" + LocalDateTime.now(ZoneOffset.UTC).minusMinutes(3).format(DateTimeFormatter.ofPattern("yyyyMMdd-HHmmss")) + ".db.gz"
        ctx.getSharedPreferences("viewer", Context.MODE_PRIVATE).edit().putString("asset", asset).putLong("downloaded_at", now).putLong("checked_at", now).commit()
        val out = File("build/screenshots").apply { mkdirs() }
        pages.forEachIndexed { i, page ->
            ActivityScenario.launch<MainActivity>(Intent(ctx, MainActivity::class.java).putExtra("page", page)).use {
                repeat(12) { Thread.sleep(250); compose.waitForIdle() }  // data loads on a background thread; let the numbers finish animating
                val bmp = compose.onRoot().captureToImage().asAndroidBitmap()
                File(out, "%02d-%s.png".format(i + 1, page)).outputStream().use { bmp.compress(Bitmap.CompressFormat.PNG, 100, it) }
            }
        }
    }
}
