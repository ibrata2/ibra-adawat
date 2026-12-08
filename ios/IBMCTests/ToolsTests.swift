import XCTest
@testable import IBMC

/// Runs every tool on the sample files (folder in IBMC_SAMPLES) and writes ios-report.md beside them.
final class ToolsTests: XCTestCase {
    private struct Timeout: Error {}

    private func files(for tool: Tool, in folder: URL) -> [String] {
        if tool.minFiles >= 2 { return tool.kinds.contains(.pdf) ? ["doc.pdf", "doc2.pdf"] : ["clip.mp4", "clip2.mp4"] }
        if tool.id.contains("speech") { return [tool.kinds.contains(.video) && !tool.kinds.contains(.audio) ? "clip.mp4" : "speech.wav"] }
        if tool.id == "i.nobg" { return ["person.png"] }
        if tool.id == "i.pdf" { return ["photo.jpg", "person.png"] }
        if tool.kinds.contains(.audio) { return ["song.mp3"] }
        if tool.kinds.contains(.video) { return ["clip.mp4"] }
        if tool.kinds.contains(.image) { return ["photo.jpg"] }
        return ["doc.pdf"]
    }

    /// Resumes only once, whichever of the work and the timer finishes first; the other is left behind.
    private final class Once: @unchecked Sendable {
        private let lock = NSLock()
        private var done = false
        func take() -> Bool { lock.lock(); defer { lock.unlock() }; if done { return false }; done = true; return true }
    }

    private func run(_ tool: Tool, _ urls: [URL], seconds: Double) async throws -> ([URL], String?) {
        let job = await Job(title: tool.title, files: urls)
        let report = Report(job: job, seconds: tool.asksSeconds ? 3 : 0)
        let once = Once()
        let outputs: [URL] = try await withCheckedThrowingContinuation { continuation in
            let work = Task {
                do {
                    let value = try await tool.run(urls, report)
                    if once.take() { continuation.resume(returning: value) }
                } catch {
                    if once.take() { continuation.resume(throwing: error) }
                }
            }
            Task {
                try? await Task.sleep(nanoseconds: UInt64(seconds * 1e9))
                if once.take() { work.cancel(); continuation.resume(throwing: Timeout()) }
            }
        }
        return (outputs, report.finish)
    }

    func testEveryTool() async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["IBMC_SAMPLES"] ?? "/tmp/samples")
        var lines = ["| Section | Tool | Files | Result | Seconds | Output / message |", "|---|---|---|---|---|---|"]
        var bad = 0, count = 0
        // The extra formats the Files picker brings in: each must be recognised as the right kind.
        for (name, kind) in [("song.mp3", Kind.audio), ("song.m4a", .audio), ("song.wav", .audio), ("song.flac", .audio),
                             ("clip.mp4", .video), ("vertical.mov", .video), ("photo.jpg", .image), ("art.webp", .image), ("doc.pdf", .pdf)] {
            let found = folder.appendingPathComponent(name).kind
            lines.append("| Files | kind of \(name) | \(name) | \(found == kind ? "OK" : "FAIL") | 0 | \(found) |")
            if found != kind { bad += 1 }
        }
        for section in Catalog.sections {
            for tool in section.tools {
                count += 1
                let names = files(for: tool, in: folder)
                let urls = names.compactMap { Outputs.stage(folder.appendingPathComponent($0)) }
                let start = Date()
                var result = "OK", message = ""
                do {
                    let (outputs, finish) = try await run(tool, urls, seconds: tool.id.contains("speech") ? 60 : 300)
                    let sizes = outputs.map { url -> String in
                        let size = (try? FileManager.default.attributesOfItem(atPath: url.path)[.size] as? Int) ?? 0
                        return "\(url.lastPathComponent) (\(size / 1024) KB)"
                    }
                    if outputs.contains(where: { ((try? FileManager.default.attributesOfItem(atPath: $0.path)[.size] as? Int) ?? 0) == 0 }) { result = "EMPTY" }
                    message = (finish.map { [$0] } ?? []).joined() + (sizes.isEmpty ? "" : " " + sizes.joined(separator: ", "))
                } catch is Timeout {
                    result = "TIMEOUT"
                } catch {
                    result = "FAIL"
                    message = error.localizedDescription
                }
                if result != "OK" { bad += 1 }
                let seconds = String(format: "%.1f", Date().timeIntervalSince(start))
                let line = "| \(section.english) | \(tool.id) \(tool.english) | \(names.joined(separator: " + ")) | \(result) | \(seconds) | \(message.replacingOccurrences(of: "|", with: "/")) |"
                print("QA " + line)
                lines.append(line)
            }
        }
        lines.insert("Ran \(count) tools, \(bad) checks did not succeed.\n", at: 0)
        try lines.joined(separator: "\n").write(to: folder.deletingLastPathComponent().appendingPathComponent("ios-report.md"), atomically: true, encoding: .utf8)
    }
}
