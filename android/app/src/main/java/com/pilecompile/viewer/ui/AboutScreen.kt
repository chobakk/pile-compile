package com.pilecompile.viewer.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.viewmodel.compose.viewModel
import com.pilecompile.viewer.BuildConfig
import com.pilecompile.viewer.R
import com.pilecompile.viewer.data.fa
import com.pilecompile.viewer.ui.theme.*
import com.pilecompile.viewer.viewmodel.MainViewModel

/** درباره: version, check for updates (also checked every time the app opens), and the data info. */
@Composable
fun AboutScreen(version: Int, vm: MainViewModel = viewModel()) {
    val checking by vm.checking.collectAsState()
    val update by vm.update.collectAsState()
    val installing by vm.installing.collectAsState()
    Column(Modifier.verticalScroll(rememberScrollState()).padding(vertical = 8.dp)) {
        Column(Modifier.fillMaxWidth().padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Image(painterResource(R.drawable.logo), null, Modifier.size(84.dp))
            Spacer(Modifier.height(10.dp))
            Text("ساخت شمع", style = MaterialTheme.typography.titleLarge)
            Text("نسخه " + BuildConfig.VERSION_NAME.fa(), color = TextMuted, style = MaterialTheme.typography.bodyMedium)
            Text("دیدن و ویرایش اطلاعات رایانه محمودی", color = TextSubtle, style = MaterialTheme.typography.labelMedium)
            Spacer(Modifier.height(16.dp))
            if (update != null) {
                Text("نسخه تازه برنامه آمده است", color = Accent, fontWeight = FontWeight.Bold)
                Spacer(Modifier.height(8.dp))
                Button(onClick = { vm.install() }, enabled = !installing, shape = RoundedCornerShape(14.dp),
                    colors = ButtonDefaults.buttonColors(containerColor = Accent, contentColor = Background)) {
                    Text(if (installing) "در حال دریافت…" else "دریافت و نصب نسخه تازه", fontWeight = FontWeight.Bold)
                }
            } else OutlinedButton(onClick = { vm.checkUpdate() }, enabled = !checking, shape = RoundedCornerShape(14.dp)) {
                if (checking) CircularProgressIndicator(Modifier.size(18.dp), color = Accent, strokeWidth = 2.dp)
                else Icon(Icons.Default.SystemUpdate, null, tint = Accent)
                Spacer(Modifier.width(10.dp))
                Text(if (checking) "در حال بررسی…" else "بررسی به‌روزرسانی", color = Accent)
            }
            Text("هر بار که برنامه باز می‌شود خودش نسخه تازه را از گیت‌هاب بررسی می‌کند.", color = TextSubtle,
                style = MaterialTheme.typography.labelSmall, modifier = Modifier.padding(top = 8.dp))
        }
        DataInfoScreen(version)
    }
}
