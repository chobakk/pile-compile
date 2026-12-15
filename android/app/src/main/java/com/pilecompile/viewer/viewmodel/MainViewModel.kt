package com.pilecompile.viewer.viewmodel

import android.app.Application
import android.content.Intent
import androidx.core.content.FileProvider
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.pilecompile.viewer.data.GitHubClient
import com.pilecompile.viewer.data.Repo
import com.pilecompile.viewer.data.SyncState
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.io.IOException

class MainViewModel(app: Application) : AndroidViewModel(app) {
    init { Repo.init(app) }

    private val _sync = MutableStateFlow(SyncState())
    val sync = _sync.asStateFlow()

    /** Bumped when a new copy is on the phone: every screen reloads. */
    private val _version = MutableStateFlow(0)
    val version = _version.asStateFlow()

    private val _hasData = MutableStateFlow(Repo.local.exists)
    val hasData = _hasData.asStateFlow()

    /** A newer app version on GitHub, like the desktop app's update check. */
    private val _update = MutableStateFlow<GitHubClient.Asset?>(null)
    val update = _update.asStateFlow()
    private val _installing = MutableStateFlow(false)
    val installing = _installing.asStateFlow()

    /** Download progress 0..1 with its label, or null when nothing is downloading. */
    private val _progress = MutableStateFlow<Pair<String, Float>?>(null)
    val progress = _progress.asStateFlow()

    private val _checking = MutableStateFlow(false)
    val checking = _checking.asStateFlow()

    // keep this after every field above: the first sync and update check run right here, during construction
    init {
        viewModelScope.launch {
            while (true) {  // on open, then every 2 minutes while the app is open; MainActivity also asks on every return
                sync(quiet = true)
                checkUpdate(manual = false)
                delay(2 * 60_000L)
            }
        }
    }

    fun sync(quiet: Boolean = false) {
        if (_sync.value.busy) return
        viewModelScope.launch {
            _sync.value = SyncState(busy = true)
            _sync.value = try {
                when (Repo.sync { _progress.value = "دریافت اطلاعات از رایانه محمودی" to it }) {
                    Repo.Outcome.UPDATED -> { _version.value++; SyncState(message = "اطلاعات تازه دریافت شد") }
                    Repo.Outcome.UP_TO_DATE -> SyncState(message = if (quiet) null else "اطلاعات گوشی به‌روز است")
                    Repo.Outcome.NOTHING_UPLOADED -> SyncState(message = "رایانه اصلی (محمودی) هنوز اطلاعاتی نفرستاده است", error = true)
                    Repo.Outcome.NO_KEY -> SyncState(message = "کلید گیت‌هاب در این نسخه برنامه نیست", error = true)
                }
            } catch (e: IOException) {
                SyncState(message = (e.message ?: "اتصال به اینترنت برقرار نشد") + " — اطلاعات قبلی گوشی نمایش داده می‌شود", error = true)
            } catch (e: Exception) {
                SyncState(message = "خطا: ${e.message}", error = true)
            }
            _progress.value = null
            _hasData.value = Repo.local.exists
        }
    }

    /** Downloads the new APK and opens Android's installer (the user taps «نصب»; the first time Android asks to allow this app to install). */
    fun install() {
        val a = _update.value ?: return
        if (_installing.value) return
        viewModelScope.launch {
            _installing.value = true
            try {
                val ctx = getApplication<Application>()
                val f = Repo.downloadApp(ctx, a) { _progress.value = "دریافت نسخه تازه برنامه" to it }
                val uri = FileProvider.getUriForFile(ctx, ctx.packageName + ".files", f)
                ctx.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))
            } catch (e: Exception) {
                _sync.value = SyncState(message = "دانلود نسخه تازه نشد: ${e.message}", error = true)
            } finally { _installing.value = false; _progress.value = null }
        }
    }

    /** Looks for a newer APK on GitHub; on open and every 5 minutes quietly, or from the About page with an answer. */
    private var offered = false
    fun checkUpdate(manual: Boolean = true) {
        if (_checking.value) return
        viewModelScope.launch {
            _checking.value = true
            try {
                _update.value = Repo.appUpdate()
                // 1.2.0: on every start a new version downloads by itself and Android's install screen opens (once per run)
                if (!manual && _update.value != null && !offered) { offered = true; install() }
                if (manual) _sync.value = SyncState(message = if (_update.value != null) "نسخه تازه برنامه پیدا شد" else "برنامه به‌روز است")
            } catch (e: Exception) {
                if (manual) _sync.value = SyncState(message = "بررسی به‌روزرسانی نشد: ${e.message}", error = true)
            } finally { _checking.value = false }
        }
    }

    fun clearMessage() { _sync.value = _sync.value.copy(message = null) }
}
