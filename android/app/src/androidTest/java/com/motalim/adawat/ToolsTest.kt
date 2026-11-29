package com.motalim.adawat

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.motalim.adawat.core.Catalog
import com.motalim.adawat.core.OperationContext
import com.motalim.adawat.core.WheelMode
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/** Runs every tool the wheel offers on the sample files and writes qa-report.md into the app's external files folder. */
@RunWith(AndroidJUnit4::class)
class ToolsTest {
    private val groups = listOf(
        listOf("clip.mp4"), listOf("vertical.mov"), listOf("song.mp3"), listOf("song.m4a"), listOf("song.wav"), listOf("song.flac"),
        listOf("speech.wav"), listOf("photo.jpg"), listOf("person.png"), listOf("art.webp"), listOf("doc.pdf"), listOf("notes.md"),
        listOf("table.csv"), listOf("text.txt"), listOf("bundle.zip"),
        listOf("clip.mp4", "clip2.mp4"), listOf("doc.pdf", "doc2.pdf"), listOf("photo.jpg", "person.png"),
    )

    @Test
    fun everyTool() {
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        val app = instrumentation.targetContext
        val samples = File(app.cacheDir, "qa-samples").apply { deleteRecursively(); mkdirs() }
        val assets = instrumentation.context.assets
        for (name in assets.list("")!!.filter { it.contains('.') }) {
            assets.open(name).use { input -> File(samples, name).outputStream().use { input.copyTo(it) } }
        }
        val lines = mutableListOf("| Files | Tool | Result | Seconds | Output / message |", "|---|---|---|---|---|")
        var count = 0
        var bad = 0
        for (group in groups) {
            val files = group.map { File(samples, it) }
            val ops = Catalog.forMode(WheelMode.Convert, files) + Catalog.forMode(WheelMode.Tools, files)
            for (op in ops) {
                count++
                val out = File(app.cacheDir, "qa-out/$count").apply { deleteRecursively(); mkdirs() }
                var message = ""
                val context = OperationContext(out, onReport = { message = it })
                val start = System.currentTimeMillis()
                var result: String
                try {
                    val outputs = runBlocking { withTimeout(600_000) { op.run(files, context) } }
                    result = if (outputs.any { it.length() == 0L }) "EMPTY" else "OK"
                    message = listOfNotNull(context.message).joinToString("") + " " +
                        outputs.joinToString(", ") { "${it.name} (${it.length() / 1024} KB)" }
                } catch (e: Throwable) {
                    result = if (e is kotlinx.coroutines.TimeoutCancellationException) "TIMEOUT" else "FAIL"
                    message = "${e.javaClass.simpleName}: ${e.message}"
                }
                if (result != "OK") bad++
                val seconds = "%.1f".format((System.currentTimeMillis() - start) / 1000.0)
                val line = "| ${group.joinToString(" + ")} | ${op.id} | $result | $seconds | ${message.replace("|", "/").take(300)} |"
                android.util.Log.i("IBMC-QA", line)
                lines += line
                out.deleteRecursively()
            }
        }
        lines.add(0, "Ran $count tools, $bad did not succeed.\n")
        val report = File(app.getExternalFilesDir(null), "qa-report.md")
        report.writeText(lines.joinToString("\n"))
    }
}
