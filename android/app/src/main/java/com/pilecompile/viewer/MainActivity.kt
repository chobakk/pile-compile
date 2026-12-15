package com.pilecompile.viewer

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.compose.animation.core.*
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CloudDownload
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Menu
import androidx.compose.material.icons.filled.Sync
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.viewmodel.compose.viewModel
import com.pilecompile.viewer.data.Jalali
import com.pilecompile.viewer.data.Repo
import com.pilecompile.viewer.data.Settings
import com.pilecompile.viewer.data.fa
import com.pilecompile.viewer.ui.Menu
import com.pilecompile.viewer.ui.PageScreen
import com.pilecompile.viewer.ui.theme.*
import com.pilecompile.viewer.viewmodel.MainViewModel
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            PileCompileTheme {
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) { App(intent.getStringExtra("page")) }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun App(start: String?, vm: MainViewModel = viewModel()) {
    val sync by vm.sync.collectAsState()
    val version by vm.version.collectAsState()
    val hasData by vm.hasData.collectAsState()
    val update by vm.update.collectAsState()
    val installing by vm.installing.collectAsState()
    val progress by vm.progress.collectAsState()
    var pageId by rememberSaveable { mutableStateOf(start ?: Menu.home.id) }
    val page = Menu.find(pageId)
    val drawer = rememberDrawerState(DrawerValue.Closed)
    val scope = rememberCoroutineScope()
    val snack = remember { SnackbarHostState() }

    val context = androidx.compose.ui.platform.LocalContext.current
    val openEdit = { context.startActivity(android.content.Intent(context, EditActivity::class.java)) }
    // every return to the app asks for the newest copy (the first resume is the start, which the view model already syncs)
    val owner = androidx.lifecycle.compose.LocalLifecycleOwner.current
    DisposableEffect(owner) {
        var started = false
        val obs = androidx.lifecycle.LifecycleEventObserver { _, e ->
            if (e == androidx.lifecycle.Lifecycle.Event.ON_RESUME) { if (started) vm.sync(quiet = true) else started = true }
        }
        owner.lifecycle.addObserver(obs)
        onDispose { owner.lifecycle.removeObserver(obs) }
    }

    LaunchedEffect(sync.message) { sync.message?.let { snack.showSnackbar(it); vm.clearMessage() } }
    BackHandler(enabled = drawer.isOpen || pageId != Menu.home.id) {
        if (drawer.isOpen) scope.launch { drawer.close() } else pageId = Menu.home.id
    }

    ModalNavigationDrawer(drawerState = drawer, drawerContent = {
        ModalDrawerSheet(drawerContainerColor = Surface, modifier = Modifier.width(300.dp)) {
            DrawerHeader(version)
            NavigationDrawerItem(
                label = { Text("ویرایش از گوشی", style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold) },
                icon = { Icon(Icons.Default.Edit, null, tint = Accent) }, selected = false,
                onClick = { scope.launch { drawer.close() }; openEdit() },
                modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp).height(46.dp),
                colors = NavigationDrawerItemDefaults.colors(unselectedContainerColor = Accent.copy(alpha = .10f)),
            )
            LazyColumn(contentPadding = PaddingValues(bottom = 24.dp)) {
                Menu.sections.forEachIndexed { si, (section, pages) ->
                    if (section.isNotEmpty()) item {
                        Text(section, Modifier.padding(start = 24.dp, top = 16.dp, bottom = 4.dp), color = SectionColors[si % SectionColors.size],
                            style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold)
                    }
                    items(pages, key = { it.id }) { p ->
                        NavigationDrawerItem(
                            label = { Text(p.title, style = MaterialTheme.typography.bodyMedium) },
                            icon = { Icon(p.icon, null, tint = if (p.id == pageId) Accent else SectionColors[si % SectionColors.size].copy(alpha = .8f)) },
                            selected = p.id == pageId, onClick = { pageId = p.id; scope.launch { drawer.close() } },
                            modifier = Modifier.padding(horizontal = 10.dp).height(46.dp),
                            colors = NavigationDrawerItemDefaults.colors(selectedContainerColor = Accent.copy(alpha = .16f), unselectedContainerColor = Surface,
                                selectedTextColor = Accent),
                        )
                    }
                }
            }
        }
    }) {
        Scaffold(
            containerColor = Background,
            snackbarHost = { SnackbarHost(snack) },
            topBar = {
                TopAppBar(
                    colors = TopAppBarDefaults.topAppBarColors(containerColor = Background),
                    navigationIcon = { IconButton(onClick = { scope.launch { drawer.open() } }) { Icon(Icons.Default.Menu, "منو") } },
                    title = {
                        Column {
                            Text(page.title, style = MaterialTheme.typography.titleMedium)
                            Text(freshness(version), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
                        }
                    },
                    actions = {
                        IconButton(onClick = openEdit) { Icon(Icons.Default.Edit, "ویرایش از گوشی", tint = Accent) }
                        SyncButton(sync.busy) { vm.sync() }
                    },
                )
            },
        ) { pad ->
            Column(Modifier.padding(pad).fillMaxSize()) {
                progress?.let { (label, f) -> ProgressStrip(label, f) }
                if (update != null) UpdateBanner(installing) { vm.install() }
                Box(Modifier.weight(1f)) {
                    if (hasData) PageScreen(page, version) else Welcome(sync.busy, sync.message) { vm.sync() }
                }
            }
        }
    }
}

/** «اطلاعات ۱۴۰۵/۰۹/۱۹ ۱۴:۳۰ از رایانه محمودی» — when the copy on the phone was uploaded. */
@Composable
private fun freshness(version: Int): String = remember(version) {
    Settings.uploadedAt(Repo.settings.asset)?.let {
        "اطلاعات " + Jalali.format(it.toLocalDate()) + " ساعت " + "%02d:%02d".format(it.hour, it.minute).fa() + " · رایانه محمودی"
    } ?: "هنوز اطلاعاتی دریافت نشده"
}

/** Rounded bar with a glowing fill and the percentage, shown while data or an app update downloads. */
@Composable
private fun ProgressStrip(label: String, f: Float) {
    val shown by animateFloatAsState(f, tween(250), label = "progress")
    Column(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 6.dp).clip(RoundedCornerShape(14.dp)).background(Surface).padding(14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Default.CloudDownload, null, tint = Accent, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Text(label, Modifier.weight(1f), style = MaterialTheme.typography.labelMedium, color = TextMuted)
            Text((shown * 100).toInt().fa() + "٪", style = MaterialTheme.typography.titleSmall, color = Accent, fontWeight = FontWeight.Bold)
        }
        Spacer(Modifier.height(10.dp))
        Box(Modifier.fillMaxWidth().height(10.dp).clip(RoundedCornerShape(5.dp)).background(SurfaceVariant)) {
            Box(Modifier.fillMaxHeight().fillMaxWidth(shown).clip(RoundedCornerShape(5.dp))
                .background(androidx.compose.ui.graphics.Brush.horizontalGradient(listOf(Warning, Accent))))
        }
    }
}

@Composable
private fun UpdateBanner(busy: Boolean, onInstall: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 4.dp).clip(RoundedCornerShape(12.dp)).background(Accent.copy(alpha = .15f))
        .padding(horizontal = 14.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Default.SystemUpdate, null, tint = Accent)
        Spacer(Modifier.width(10.dp))
        Text("نسخه تازه برنامه آمده است", Modifier.weight(1f), style = MaterialTheme.typography.bodyMedium)
        Button(onClick = onInstall, enabled = !busy, colors = ButtonDefaults.buttonColors(containerColor = Accent, contentColor = Background),
            contentPadding = PaddingValues(horizontal = 14.dp)) {
            Text(if (busy) "در حال دریافت…" else "به‌روزرسانی", fontWeight = FontWeight.Bold)
        }
    }
}

@Composable
private fun SyncButton(busy: Boolean, onClick: () -> Unit) {
    val turn = rememberInfiniteTransition(label = "sync")
    val angle by turn.animateFloat(0f, -360f, infiniteRepeatable(tween(900, easing = LinearEasing)), label = "angle")
    IconButton(onClick = onClick, enabled = !busy) {
        Icon(Icons.Default.Sync, "همگام‌سازی", tint = Accent, modifier = if (busy) Modifier.rotate(angle) else Modifier)
    }
}

@Composable
private fun DrawerHeader(version: Int) {
    Row(Modifier.fillMaxWidth().padding(20.dp), verticalAlignment = Alignment.CenterVertically) {
        Image(painterResource(R.drawable.logo), null, Modifier.size(48.dp))
        Spacer(Modifier.width(14.dp))
        Column {
            Text("ساخت شمع", style = MaterialTheme.typography.titleLarge)
            Text("دیدن و ویرایش اطلاعات", color = TextMuted, style = MaterialTheme.typography.labelMedium)
            Text(freshness(version), color = TextSubtle, style = MaterialTheme.typography.labelSmall)
        }
    }
    HorizontalDivider(color = CardBorder)
}

@Composable
private fun Welcome(busy: Boolean, message: String?, onSync: () -> Unit) {
    Column(Modifier.fillMaxSize().padding(32.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
        Box(Modifier.size(96.dp).clip(CircleShape).background(Accent.copy(alpha = .14f)), Alignment.Center) {
            Icon(Icons.Default.CloudDownload, null, tint = Accent, modifier = Modifier.size(48.dp))
        }
        Spacer(Modifier.height(20.dp))
        Text("هنوز اطلاعاتی روی گوشی نیست", style = MaterialTheme.typography.titleLarge)
        Spacer(Modifier.height(10.dp))
        Text("رایانه محمودی هر چند دقیقه اطلاعات را روی گیت‌هاب می‌فرستد. با اینترنت، این برنامه آخرین نسخه را دریافت می‌کند و بعد بدون اینترنت هم همه چیز را نشان می‌دهد.",
            color = TextMuted, style = MaterialTheme.typography.bodyMedium, textAlign = TextAlign.Center)
        message?.let { Spacer(Modifier.height(12.dp)); Text(it, color = Warning, style = MaterialTheme.typography.bodySmall, textAlign = TextAlign.Center) }
        Spacer(Modifier.height(24.dp))
        Button(onClick = onSync, enabled = !busy, colors = ButtonDefaults.buttonColors(containerColor = Accent, contentColor = Background),
            shape = RoundedCornerShape(14.dp)) {
            if (busy) CircularProgressIndicator(Modifier.size(18.dp), color = Background, strokeWidth = 2.dp)
            else Icon(Icons.Default.Sync, null)
            Spacer(Modifier.width(10.dp))
            Text(if (busy) "در حال دریافت…" else "دریافت اطلاعات", fontWeight = FontWeight.Bold)
        }
    }
}
