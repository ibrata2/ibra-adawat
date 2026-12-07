import AVFoundation

/// Video and audio with AVFoundation: everything stays on the phone.
enum MediaOps {
    /// Runs an export session, passing its progress along, and returns the written file.
    static func export(_ session: AVAssetExportSession, to output: URL, type: AVFileType, metadata: [AVMetadataItem]? = [],
                       progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        session.outputURL = output
        session.outputFileType = type
        session.shouldOptimizeForNetworkUse = true
        // An empty list writes no title, comment, software or location tags at all.
        if let metadata { session.metadata = metadata }
        session.metadataItemFilter = AVMetadataItemFilter.forSharing()
        let ticker = Task {
            while !Task.isCancelled {
                progress(Double(session.progress))
                try? await Task.sleep(nanoseconds: 200_000_000)
            }
        }
        defer { ticker.cancel() }
        await withCheckedContinuation { (done: CheckedContinuation<Void, Never>) in
            session.exportAsynchronously { done.resume() }
        }
        if session.status != .completed {
            try? FileManager.default.removeItem(at: output)
            throw session.error ?? OpError("The export did not finish", "ما كمل الحفظ")
        }
        return output
    }

    private static func session(_ asset: AVAsset, _ preset: String) throws -> AVAssetExportSession {
        guard let session = AVAssetExportSession(asset: asset, presetName: preset) else {
            throw OpError("This file can't be converted here", "ما أگدر أحول هذا الملف هنا")
        }
        return session
    }

    /// Same picture and sound in another container when possible, re-encoded at high quality otherwise.
    static func convert(_ url: URL, to type: AVFileType, ext: String, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        let output = Outputs.path(for: url, ext: ext, suffix: "")
        let compatible = await AVAssetExportSession.compatibility(ofExportPreset: AVAssetExportPresetPassthrough, with: asset, outputFileType: type)
        let preset = compatible ? AVAssetExportPresetPassthrough : AVAssetExportPresetHighestQuality
        return try await export(try session(asset, preset), to: output, type: type, metadata: nil, progress: progress)
    }

    static func compress(_ url: URL, preset: String, tag: String, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let output = Outputs.path(for: url, ext: "mp4", suffix: tag)
        return try await export(try session(AVURLAsset(url: url), preset), to: output, type: .mp4, metadata: nil, progress: progress)
    }

    static func extractAudio(_ url: URL, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        guard try await !asset.loadTracks(withMediaType: .audio).isEmpty else { throw OpError("This file has no sound", "هذا الملف ما بيه صوت") }
        let output = Outputs.path(for: url, ext: "m4a", suffix: "")
        return try await export(try session(asset, AVAssetExportPresetAppleM4A), to: output, type: .m4a, metadata: nil, progress: progress)
    }

    static func mute(_ url: URL, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        let composition = AVMutableComposition()
        let duration = try await asset.load(.duration)
        for track in try await asset.loadTracks(withMediaType: .video) {
            let target = composition.addMutableTrack(withMediaType: .video, preferredTrackID: kCMPersistentTrackID_Invalid)
            try target?.insertTimeRange(CMTimeRange(start: .zero, duration: duration), of: track, at: .zero)
            target?.preferredTransform = try await track.load(.preferredTransform)
        }
        let output = Outputs.path(for: url, ext: "mp4", suffix: "muted")
        return try await export(try session(composition, AVAssetExportPresetHighestQuality), to: output, type: .mp4, progress: progress)
    }

    /// 16-bit PCM WAV, decoded with an asset reader.
    static func toWav(_ url: URL, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else { throw OpError("This file has no sound", "هذا الملف ما بيه صوت") }
        let duration = try await asset.load(.duration).seconds
        let output = Outputs.path(for: url, ext: "wav", suffix: "")
        let reader = try AVAssetReader(asset: asset)
        let settings: [String: Any] = [AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false,
                                       AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false]
        let out = AVAssetReaderTrackOutput(track: track, outputSettings: settings)
        reader.add(out)
        let writer = try AVAssetWriter(outputURL: output, fileType: .wav)
        let descriptions = try await track.load(.formatDescriptions)
        var rate = 44100.0, channels = 2
        if let first = descriptions.first, let basic = CMAudioFormatDescriptionGetStreamBasicDescription(first)?.pointee {
            rate = basic.mSampleRate
            channels = Int(basic.mChannelsPerFrame)
        }
        let input = AVAssetWriterInput(mediaType: .audio, outputSettings: [
            AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: rate, AVNumberOfChannelsKey: channels, AVLinearPCMBitDepthKey: 16,
            AVLinearPCMIsFloatKey: false, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false,
        ])
        writer.add(input)
        reader.startReading()
        writer.startWriting()
        writer.startSession(atSourceTime: .zero)
        while reader.status == .reading {
            if input.isReadyForMoreMediaData {
                guard let buffer = out.copyNextSampleBuffer() else { break }
                let time = CMSampleBufferGetPresentationTimeStamp(buffer).seconds
                if duration > 0 { progress(time / duration) }
                input.append(buffer)
            } else {
                try await Task.sleep(nanoseconds: 5_000_000)
            }
        }
        input.markAsFinished()
        await writer.finishWriting()
        if writer.status != .completed { throw writer.error ?? OpError("The export did not finish", "ما كمل الحفظ") }
        return output
    }

    /// The same streams in a fresh container with no tags at all (MP3 becomes M4A, which iPhone can write).
    static func stripped(_ url: URL, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        let ext = url.pathExtension.lowercased()
        let (type, outExt): (AVFileType, String) = url.kind == .audio
            ? (ext == "m4a" ? (.m4a, "m4a") : ext == "wav" ? (.wav, "wav") : (.m4a, "m4a"))
            : (ext == "mov" ? (.mov, "mov") : (.mp4, "mp4"))
        let output = Outputs.path(for: url, ext: outExt, suffix: "clean")
        let passthrough = await AVAssetExportSession.compatibility(ofExportPreset: AVAssetExportPresetPassthrough, with: asset, outputFileType: type)
        let preset = passthrough ? AVAssetExportPresetPassthrough : (url.kind == .audio ? AVAssetExportPresetAppleM4A : AVAssetExportPresetHighestQuality)
        return try await export(try session(asset, preset), to: output, type: type, metadata: [], progress: progress)
    }

    /// H.264 at a set size and bitrate (never above the original's own bitrate), with AAC sound: a real compression,
    /// unlike the export presets, which keep or even raise the size of an already small video.
    static func shrink(_ url: URL, maxSide: CGFloat, videoBitrate: Int, tag: String,
                       progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let asset = AVURLAsset(url: url)
        guard let video = try await asset.loadTracks(withMediaType: .video).first else { throw OpError("This file has no picture", "هذا الملف ما بيه صورة") }
        let audio = try await asset.loadTracks(withMediaType: .audio).first
        let duration = try await asset.load(.duration)
        let natural = try await video.load(.naturalSize)
        let transform = try await video.load(.preferredTransform)
        let sourceRate = Int(try await video.load(.estimatedDataRate))
        let fps = try await video.load(.nominalFrameRate)
        let scale = min(1, maxSide / max(natural.width, natural.height))
        let width = Int((natural.width * scale / 2).rounded()) * 2
        let height = Int((natural.height * scale / 2).rounded()) * 2
        // Smaller pictures need fewer bits; never ask for more than the video already uses.
        let rate = max(300_000, min(videoBitrate, sourceRate > 0 ? Int(Double(sourceRate) * 0.8) : videoBitrate))

        let output = Outputs.path(for: url, ext: "mp4", suffix: tag)
        let reader = try AVAssetReader(asset: asset)
        let videoOut = AVAssetReaderTrackOutput(track: video, outputSettings: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange])
        videoOut.alwaysCopiesSampleData = false
        reader.add(videoOut)
        var audioOut: AVAssetReaderTrackOutput?
        if let audio {
            let out = AVAssetReaderTrackOutput(track: audio, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM])
            reader.add(out)
            audioOut = out
        }
        let writer = try AVAssetWriter(outputURL: output, fileType: .mp4)
        writer.shouldOptimizeForNetworkUse = true
        let videoIn = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: width, AVVideoHeightKey: height,
            AVVideoScalingModeKey: AVVideoScalingModeResizeAspectFill,
            AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: rate, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel,
                                              AVVideoMaxKeyFrameIntervalKey: max(Int(fps.rounded()) * 2, 30)],
        ])
        videoIn.transform = transform
        videoIn.expectsMediaDataInRealTime = false
        writer.add(videoIn)
        var audioIn: AVAssetWriterInput?
        if audioOut != nil {
            let input = AVAssetWriterInput(mediaType: .audio, outputSettings: [
                AVFormatIDKey: kAudioFormatMPEG4AAC, AVNumberOfChannelsKey: 2, AVSampleRateKey: 44100, AVEncoderBitRateKey: 128_000,
            ])
            input.expectsMediaDataInRealTime = false
            writer.add(input)
            audioIn = input
        }
        guard reader.startReading() else { throw reader.error ?? OpError("This file can't be read", "ما أگدر أقرا هذا الملف") }
        writer.startWriting()
        writer.startSession(atSourceTime: .zero)

        let total = max(duration.seconds, 0.1)
        await withTaskGroup(of: Void.self) { group in
            let queue = DispatchQueue(label: "ibmc.shrink")
            group.addTask {
                await withCheckedContinuation { (done: CheckedContinuation<Void, Never>) in
                    videoIn.requestMediaDataWhenReady(on: queue) {
                        while videoIn.isReadyForMoreMediaData {
                            guard let buffer = videoOut.copyNextSampleBuffer() else { videoIn.markAsFinished(); done.resume(); return }
                            progress(min(CMSampleBufferGetPresentationTimeStamp(buffer).seconds / total, 1))
                            if !videoIn.append(buffer) { videoIn.markAsFinished(); done.resume(); return }
                        }
                    }
                }
            }
            if let audioIn, let audioOut {
                let audioQueue = DispatchQueue(label: "ibmc.shrink.audio")
                group.addTask {
                    await withCheckedContinuation { (done: CheckedContinuation<Void, Never>) in
                        audioIn.requestMediaDataWhenReady(on: audioQueue) {
                            while audioIn.isReadyForMoreMediaData {
                                guard let buffer = audioOut.copyNextSampleBuffer() else { audioIn.markAsFinished(); done.resume(); return }
                                if !audioIn.append(buffer) { audioIn.markAsFinished(); done.resume(); return }
                            }
                        }
                    }
                }
            }
        }
        await writer.finishWriting()
        if writer.status != .completed || reader.status == .failed {
            try? FileManager.default.removeItem(at: output)
            throw writer.error ?? reader.error ?? OpError("The export did not finish", "ما كمل الحفظ")
        }
        return output
    }

    /// Cuts a video into parts of `every` seconds, the last part holding what is left (a tail under a second joins the
    /// part before it). Same picture and sound, no re-encoding when the format allows, so it is quick and loses nothing.
    static func split(_ url: URL, every: Double, progress: @escaping @Sendable (Double) -> Void) async throws -> [URL] {
        guard every >= 1 else { throw OpError("Type a number of seconds", "اكتب عدد الثواني") }
        let asset = AVURLAsset(url: url)
        let total = try await asset.load(.duration).seconds
        guard total > 0 else { throw OpError("This file has no length", "هذا الملف ما بيه مدة") }
        var starts: [Double] = []
        var t = 0.0
        while t < total { starts.append(t); t += every }
        if starts.count > 1, total - starts[starts.count - 1] < 1 { starts.removeLast() }
        guard starts.count > 1 else { throw OpError("The video is shorter than one part", "الفيديو أقصر من مقطع واحد") }
        let passthrough = await AVAssetExportSession.compatibility(ofExportPreset: AVAssetExportPresetPassthrough, with: asset, outputFileType: .mp4)
        let width = String(starts.count).count
        var outputs: [URL] = []
        for (index, start) in starts.enumerated() {
            let end = index + 1 < starts.count ? starts[index + 1] : total
            let number = String(repeating: "0", count: width - String(index + 1).count) + String(index + 1)
            let output = Outputs.path(for: url, ext: "mp4", suffix: L.t("part \(number)", "مقطع \(number)"))
            let cut = try session(asset, passthrough ? AVAssetExportPresetPassthrough : AVAssetExportPresetHighestQuality)
            cut.timeRange = CMTimeRange(start: CMTime(seconds: start, preferredTimescale: 600), end: CMTime(seconds: end, preferredTimescale: 600))
            let base = Double(index) / Double(starts.count)
            outputs.append(try await export(cut, to: output, type: .mp4, metadata: nil) { progress(base + $0 / Double(starts.count)) })
        }
        return outputs
    }
}
