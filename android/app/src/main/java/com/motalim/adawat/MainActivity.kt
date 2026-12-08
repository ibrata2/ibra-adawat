package com.motalim.adawat

import android.content.ClipData
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.motalim.adawat.core.Catalog
import com.motalim.adawat.core.L10n
import com.motalim.adawat.core.Settings
import com.motalim.adawat.core.WheelMode
import com.motalim.adawat.ui.AdawatTheme
import com.motalim.adawat.ui.Look
import com.motalim.adawat.wheel.Wheel
import java.io.File

/** The app's own screen: what Adawat does, a way to pick files here, and the language. */
class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        setContent { AdawatTheme { Home(::openWheel, ::setLanguage) } }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
    }

    private fun openWheel(uris: List<Uri>) {
        if (uris.isEmpty()) return
        val intent = Intent(this, WheelActivity::class.java)
            .setAction(Intent.ACTION_SEND_MULTIPLE)
            .setType("*/*")
            .putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(uris))
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        // Debug builds pass a tool to run along, for tests driven over adb.
        if (BuildConfig.DEBUG) this.intent.getStringExtra("adawat.test.operation")?.let { intent.putExtra("adawat.test.operation", it) }
        intent.clipData = ClipData.newRawUri(null, uris[0]).apply { uris.drop(1).forEach { addItem(ClipData.Item(it)) } }
        startActivity(intent)
    }

    private fun setLanguage(value: String) {
        Settings.setLanguage(this, value)
        L10n.load(this)
        recreate()
    }
}

@Composable
private fun Home(onFiles: (List<Uri>) -> Unit, onLanguage: (String) -> Unit) {
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { onFiles(it) }
    val sample = remember { Catalog.forMode(WheelMode.Convert, listOf(File("photo.heic"))) }
    Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
        Column(
            Modifier.fillMaxSize().systemBarsPadding().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 20.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            Text("Ibra MC", style = MaterialTheme.typography.headlineMedium, color = MaterialTheme.colorScheme.onBackground)
            Spacer(Modifier.height(6.dp))
            Text(L10n.t("Share any file to Ibra MC"), style = MaterialTheme.typography.bodyLarge, color = Look.Muted)
            Spacer(Modifier.height(18.dp))
            Wheel(sample, L10n.upper(L10n.t("Convert")), size = 260.dp, enabled = false, initiallyHovered = 1)
            Spacer(Modifier.height(20.dp))
            Button(onClick = { picker.launch(arrayOf("*/*")) }, modifier = Modifier.fillMaxWidth().height(52.dp), shape = RoundedCornerShape(16.dp)) {
                Text(L10n.t("Choose Files"), fontSize = 16.sp)
            }
            Spacer(Modifier.height(24.dp))
            Step(1, "Share any file to Ibra MC", "In any app, tap Share and choose IBMC. Or open a file with IBMC.")
            Step(2, "Pick Convert, Tools or Actions", "Tap the label in the middle, or the tabs under the wheel.")
            Step(3, "Tap a petal, or slide your finger to it and let go", "Results are saved in an Ibra MC folder in Pictures, Movies, Music or Download.")
            Spacer(Modifier.height(12.dp))
            Text(L10n.t("Everything happens on this phone. No file leaves it unless you share it."),
                 style = MaterialTheme.typography.bodySmall, color = Look.Muted)
            Spacer(Modifier.height(24.dp))
            LanguagePicker(onLanguage)
            Spacer(Modifier.height(28.dp))
            MyApps()
            Spacer(Modifier.height(16.dp))
            About()
        }
    }
}

@Composable
private fun Step(number: Int, title: String, body: String) {
    Row(Modifier.fillMaxWidth().padding(vertical = 8.dp), verticalAlignment = Alignment.Top) {
        Box(Modifier.size(28.dp).clip(CircleShape).background(Look.AccentSoft), contentAlignment = Alignment.Center) {
            Text(number.toString(), color = Look.Accent, fontWeight = FontWeight.Bold)
        }
        Spacer(Modifier.width(12.dp))
        Column {
            Text(L10n.t(title), style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.onBackground)
            Text(L10n.t(body), style = MaterialTheme.typography.bodyMedium, color = Look.Muted)
        }
    }
}

@Composable
private fun LanguagePicker(onLanguage: (String) -> Unit) {
    val context = androidx.compose.ui.platform.LocalContext.current
    val current = Settings.language(context)
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Text(L10n.t("Language"), style = MaterialTheme.typography.labelLarge, color = Look.Muted)
        Spacer(Modifier.height(8.dp))
        Row(Modifier.clip(RoundedCornerShape(50)).background(Color(0x14000000)).padding(4.dp), horizontalArrangement = Arrangement.spacedBy(2.dp)) {
            listOf("system" to L10n.t("System"), "ar" to "العربية", "en" to "English").forEach { (value, title) ->
                val selected = value == current
                Text(
                    title, color = if (selected) Color.White else MaterialTheme.colorScheme.onBackground, style = MaterialTheme.typography.labelLarge,
                    modifier = Modifier.clip(RoundedCornerShape(50)).background(if (selected) Look.Accent else Color.Transparent)
                        .clickable { onLanguage(value) }.padding(horizontal = 14.dp, vertical = 8.dp),
                )
            }
        }
    }
}



/** حول: who made Ibra MC and where to follow. */
@Composable
private fun About() {
    val context = androidx.compose.ui.platform.LocalContext.current
    fun open(url: String) = runCatching { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url))) }
    Column(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(18.dp)).background(Look.AccentSoft).padding(16.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Text(if (L10n.isArabic) "حول" else "About", style = MaterialTheme.typography.titleSmall, color = Look.Accent, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(6.dp))
        Text("Ibra MC — Ibrahim Multimedia Converter", style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onBackground)
        Text("برمجة وتطوير ابراهيم الخزرجي", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.onBackground)
        Spacer(Modifier.height(10.dp))
        Text(if (L10n.isArabic) "تطبيقاتي · ibraprogram.netlify.app" else "My apps · ibraprogram.netlify.app", color = Color.White,
             fontWeight = FontWeight.SemiBold, modifier = Modifier.clip(RoundedCornerShape(50)).background(Look.Accent)
                .clickable { open("https://ibraprogram.netlify.app/") }.padding(horizontal = 18.dp, vertical = 9.dp))
        Spacer(Modifier.height(8.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Text("Telegram", color = Color.White, modifier = Modifier.clip(RoundedCornerShape(50)).background(Color(0xFF229ED9))
                .clickable { open("https://t.me/ibraprogram") }.padding(horizontal = 16.dp, vertical = 8.dp))
            Text("TikTok", color = Color.White, modifier = Modifier.clip(RoundedCornerShape(50)).background(Color(0xFF111111))
                .clickable { open("https://www.tiktok.com/@ibraprogram") }.padding(horizontal = 16.dp, vertical = 8.dp))
        }
        Spacer(Modifier.height(6.dp))
        Text("t.me/ibraprogram · TikTok: ibraprogram", style = MaterialTheme.typography.bodySmall, color = Look.Muted)
        Text("Based on Adawat by Motalim · GPL v3", style = MaterialTheme.typography.bodySmall, color = Look.Muted)
    }
}


private data class PromoApp(val name: String, val text: String, val link: String, val color: Long, val badge: String?)

private fun parsePromo(json: String): List<PromoApp> = runCatching {
    val apps = org.json.JSONObject(json).getJSONArray("apps")
    (0 until apps.length()).mapNotNull { i ->
        val app = apps.getJSONObject(i)
        val name = app.optString("name").takeIf { it.isNotBlank() } ?: return@mapNotNull null
        val text = if (L10n.isArabic) app.optString("ar", app.optString("en")) else app.optString("en", app.optString("ar"))
        val color = runCatching { android.graphics.Color.parseColor(app.optString("color", "#E3192B")).toLong() and 0xFFFFFFFFL }.getOrDefault(0xFFE3192BL)
        PromoApp(name, text, app.optString("link", "https://ibraprogram.netlify.app/"), color, app.optString("badge").takeIf { it.isNotBlank() })
    }
}.getOrDefault(emptyList())

/** "My apps": adverts for Ibrahim's other apps, read from promo/apps.json in the repository and kept for offline use. */
@Composable
private fun MyApps() {
    val context = androidx.compose.ui.platform.LocalContext.current
    val prefs = remember { context.getSharedPreferences("promo", android.content.Context.MODE_PRIVATE) }
    var apps by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(parsePromo(prefs.getString("json", "") ?: "")) }
    androidx.compose.runtime.LaunchedEffect(Unit) {
        val json = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) {
            runCatching {
                val connection = java.net.URL("https://raw.githubusercontent.com/ibrata2/ibra-adawat/main/promo/apps.json?t=${System.currentTimeMillis()}")
                    .openConnection() as java.net.HttpURLConnection
                connection.connectTimeout = 8000
                connection.readTimeout = 8000
                connection.inputStream.bufferedReader().use { it.readText() }
            }.getOrNull()
        }
        if (json != null && parsePromo(json).isNotEmpty()) {
            prefs.edit().putString("json", json).apply()
            apps = parsePromo(json)
        }
    }
    if (apps.isEmpty()) return
    fun open(url: String) = runCatching { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url))) }
    Column(Modifier.fillMaxWidth()) {
        Text(if (L10n.isArabic) "تطبيقاتي" else "My apps", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.Bold,
             color = MaterialTheme.colorScheme.onBackground)
        Spacer(Modifier.height(8.dp))
        apps.forEach { app ->
            Row(
                Modifier.fillMaxWidth().padding(vertical = 4.dp).clip(RoundedCornerShape(14.dp)).background(Color(0x14000000))
                    .clickable { open(app.link) }.padding(10.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Box(Modifier.size(42.dp).clip(RoundedCornerShape(10.dp)).background(Color(app.color)), contentAlignment = Alignment.Center) {
                    Text(app.name.replace("IBRA", "").replace("iBRA", "").trim().filter { it.isLetterOrDigit() }.take(2).uppercase().ifEmpty { "IB" },
                         color = Color.White, fontWeight = FontWeight.Bold)
                }
                Spacer(Modifier.width(10.dp))
                Column(Modifier.weight(1f)) {
                    Text(if (app.badge != null) "${app.name} · ${app.badge}" else app.name, fontWeight = FontWeight.SemiBold,
                         color = MaterialTheme.colorScheme.onBackground)
                    Text(app.text, style = MaterialTheme.typography.bodySmall, color = Look.Muted)
                }
            }
        }
    }
}
