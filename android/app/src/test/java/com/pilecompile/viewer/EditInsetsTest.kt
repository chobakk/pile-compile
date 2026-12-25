package com.pilecompile.viewer

import android.graphics.Insets
import android.view.View
import android.view.WindowInsets
import org.junit.Assert.assertEquals
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

/** The edit page stays between the status bar and the navigation buttons, and above the keyboard. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class EditInsetsTest {
    @Test fun pageClearsSystemBars() {
        val box = Robolectric.buildActivity(EditActivity::class.java).setup().get().web.parent as View
        fun insets(keyboard: Int) = WindowInsets.Builder()
            .setInsets(WindowInsets.Type.statusBars(), Insets.of(0, 90, 0, 0))
            .setInsets(WindowInsets.Type.navigationBars(), Insets.of(0, 0, 0, 130))
            .setInsets(WindowInsets.Type.ime(), Insets.of(0, 0, 0, keyboard)).build()
        box.dispatchApplyWindowInsets(insets(0))
        assertEquals(90 to 130, box.paddingTop to box.paddingBottom)
        box.dispatchApplyWindowInsets(insets(800))
        assertEquals(90 to 800, box.paddingTop to box.paddingBottom)
    }
}
