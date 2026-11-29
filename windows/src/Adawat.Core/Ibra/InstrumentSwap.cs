using System.Globalization;
using System.Text;
using Adawat.Core.Media;
using MeltySynth;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Adawat.Core.Ibra;

/// <summary>
/// "Change instruments": splits a song into six parts with HT-Demucs 6s (MIT, ONNX export by StemSplit), reads the notes of the
/// parts to replace with Basic Pitch (Spotify, Apache 2.0), plays those notes again on another instrument from the
/// GeneralUser GS SoundFont with MeltySynth, and mixes everything back together. The models and the SoundFont download once.
/// </summary>
public static class InstrumentSwap
{
    public const int Rate = 44100;
    private const string DemucsUrl = "https://huggingface.co/StemSplitio/htdemucs-6s-onnx/resolve/main/htdemucs_6s_fp16weights.onnx";
    private const string DemucsName = "htdemucs_6s_fp16weights.onnx";
    private const string SoundFontUrl = "https://raw.githubusercontent.com/mrbumpy409/GeneralUser-GS/main/GeneralUser-GS.sf2";
    private const string SoundFontName = "GeneralUser-GS.sf2";
    private const int Segment = 343980;               // 7.8 s, fixed in the exported graph
    private const int MaxSeconds = 12 * 60;

    /// <summary>A part of the song, in the model's order: drums, bass, other, vocals, guitar, piano.</summary>
    public sealed record PartInfo(string Id, string English, string Arabic, bool Pitched);

    public static readonly IReadOnlyList<PartInfo> Parts =
    [
        new("vocals", "Singer's voice", "صوت المغني", true),
        new("other", "Other instruments (violin, oud, strings, synth…)", "آلات ثانية (كمان، عود، وتريات، سنث…)", true),
        new("guitar", "Guitar", "گيتار", true),
        new("piano", "Piano and keyboards", "بيانو وأورگ", true),
        new("bass", "Bass", "باص", true),
        new("drums", "Drums and percussion", "طبول وإيقاع", false),
    ];

    private static readonly string[] ModelOrder = ["drums", "bass", "other", "vocals", "guitar", "piano"];

    /// <summary>General MIDI instruments offered as replacements (program numbers from 0).</summary>
    public sealed record Instrument(int Program, string English, string Arabic);

    public static readonly IReadOnlyList<Instrument> Instruments =
    [
        new(0, "Piano", "بيانو"), new(4, "Electric piano", "بيانو كهربائي"), new(6, "Harpsichord", "هاربسيكورد"),
        new(10, "Music box", "صندوق موسيقى"), new(12, "Marimba", "ماريمبا"), new(19, "Organ", "أورگ"),
        new(21, "Accordion", "أكورديون"), new(24, "Classical guitar", "گيتار كلاسيك"), new(25, "Acoustic guitar", "گيتار أكوستيك"),
        new(27, "Electric guitar", "گيتار كهربائي"), new(33, "Bass guitar", "باص كهربائي"), new(32, "Double bass", "كونترباص"),
        new(40, "Violin", "كمان"), new(41, "Viola", "فيولا"), new(42, "Cello", "تشيلو"), new(45, "Plucked strings", "وتريات نقر"),
        new(46, "Harp", "هارب"), new(48, "String orchestra", "أوركسترا وتريات"), new(52, "Choir", "كورال"),
        new(56, "Trumpet", "ترومبيت"), new(57, "Trombone", "ترومبون"), new(60, "French horn", "هورن"), new(61, "Brass section", "نحاسيات"),
        new(64, "Soprano saxophone", "ساكسفون سوبرانو"), new(65, "Alto saxophone", "ساكسفون ألتو"), new(66, "Tenor saxophone", "ساكسفون تينور"),
        new(68, "Oboe", "أوبوا"), new(71, "Clarinet", "كلارينيت"), new(73, "Flute", "فلوت"), new(75, "Pan flute (like the ney)", "ناي (فلوت القصب)"),
        new(77, "Shakuhachi", "شاكوهاتشي"), new(104, "Sitar", "سيتار"), new(107, "Koto (like the qanun)", "كوتو (قريب من القانون)"),
        new(108, "Kalimba", "كاليمبا"), new(110, "Folk fiddle", "كمان شعبي"), new(111, "Shanai (like the mizmar)", "زرنة / مزمار"),
        new(109, "Bagpipe", "مزمار القربة"), new(80, "Square synth", "سنث مربع"), new(81, "Saw synth", "سنث حاد"),
        new(88, "Soft synth pad", "سنث ناعم"),
    ];

    /// <summary>What to do with a part.</summary>
    public const int Keep = -1, Remove = -2;

    private static readonly SemaphoreSlim Gate = new(1);
    private static InferenceSession? _demucs, _pitch;
    private static bool _gpu;
    private static SoundFont? _soundFont;

    private static string DemucsPath => Path.Combine(IbraTools.Models, DemucsName);
    private static string SoundFontPath => Path.Combine(IbraTools.Models, SoundFontName);

    // MARK: Analysis

    /// <summary>A song split into parts, kept on disk (raw 44.1 kHz stereo floats) until disposed.</summary>
    public sealed class Analysis : IDisposable
    {
        private readonly TempFolder _temp = Output.Temp();
        internal Analysis(string file, MediaInfo info, int length) { File = file; Info = info; Length = length; }
        public string File { get; }
        public MediaInfo Info { get; }
        public int Length { get; }
        /// <summary>Loudness of each part against the whole song, in dB (0 = as loud as the song).</summary>
        public Dictionary<string, double> Levels { get; } = [];
        internal string StemPath(string id) => _temp.File(id + ".f32");
        internal string Scratch(string name) => _temp.File(name);

        public (float[] Left, float[] Right) Load(string id) => ReadStereo(StemPath(id), Length);

        /// <summary>A 16-bit WAV of one part, for listening before choosing.</summary>
        public string Preview(string id)
        {
            var path = _temp.File($"preview-{id}.wav");
            if (!System.IO.File.Exists(path))
            {
                var (left, right) = Load(id);
                WriteWav(path, left, right);
            }
            return path;
        }

        public void Dispose() => _temp.Dispose();
    }

    public static async Task<Analysis> Analyze(string file, Action<string> report, Action<double> progress, CancellationToken cancellation)
    {
        await Gate.WaitAsync(cancellation);
        try
        {
            if (!System.IO.File.Exists(DemucsPath))
            {
                report(L10n.T("Downloading the instrument separation model (one time only)"));
                await IbraTools.Fetch(DemucsUrl, DemucsPath, f => progress(f * 0.3), cancellation);
            }
            _demucs ??= VocalSeparation.OpenModel(DemucsPath, out _gpu);
            report(L10n.T("Reading the song"));
            var info = await MediaProbe.Info(file);
            if (!info.HasAudio) throw new AdawatException("This file has no sound to separate");
            if (info.Duration > MaxSeconds) throw new AdawatException("Songs up to 12 minutes long can be analysed");
            var raw = await FFmpeg.Capture(["-i", file, "-vn", "-f", "f32le", "-ac", "2", "-ar", Rate.ToString(), "-"], cancellation);
            var n = raw.Length / 8;
            if (n < Rate) throw new AdawatException("This file has no sound to separate");
            var mixL = new float[n];
            var mixR = new float[n];
            for (var i = 0; i < n; i++)
            {
                mixL[i] = BitConverter.ToSingle(raw, i * 8);
                mixR[i] = BitConverter.ToSingle(raw, i * 8 + 4);
            }
            raw = [];
            var analysis = new Analysis(file, info, n);
            try
            {
                report(L10n.T("Separating the instruments"));
                var stems = await Task.Run(() => Separate(mixL, mixR, f => progress(0.3 + f * 0.7), cancellation), cancellation);
                var mixRms = Rms(mixL, mixR);
                foreach (var (id, (left, right)) in stems)
                {
                    WriteStereo(analysis.StemPath(id), left, right);
                    analysis.Levels[id] = 20 * Math.Log10(Math.Max(Rms(left, right), 1e-9) / Math.Max(mixRms, 1e-9));
                }
                return analysis;
            }
            catch
            {
                analysis.Dispose();
                throw;
            }
        }
        finally { Gate.Release(); }
    }

    /// <summary>Overlap-add over 7.8 s segments with a triangular cross-fade, as Demucs itself does.</summary>
    private static Dictionary<string, (float[], float[])> Separate(float[] mixL, float[] mixR, Action<double> progress, CancellationToken cancellation)
    {
        var n = mixL.Length;
        var overlap = Segment / 4;
        var stride = Segment - overlap;
        var chunks = Math.Max(1, (n + stride - 1) / stride);
        var window = new float[Segment];
        for (var i = 0; i < Segment; i++) window[i] = 1;
        for (var i = 0; i < overlap; i++) window[i] = window[Segment - 1 - i] = (float)i / (overlap - 1);
        var outs = ModelOrder.ToDictionary(id => id, _ => (L: new float[n], R: new float[n]));
        var weight = new float[n];
        var inputName = _demucs!.InputMetadata.Keys.First();
        for (var c = 0; c < chunks; c++)
        {
            cancellation.ThrowIfCancellationRequested();
            var start = c * stride;
            var length = Math.Min(Segment, n - start);
            if (length <= 0) break;
            var input = new DenseTensor<float>([1, 2, Segment]);
            var buffer = input.Buffer.Span;
            for (var i = 0; i < length; i++)
            {
                buffer[i] = mixL[start + i];
                buffer[Segment + i] = mixR[start + i];
            }
            float[] result;
            try
            {
                using var results = _demucs.Run([NamedOnnxValue.CreateFromTensor(inputName, input)]);
                result = results.First().AsTensor<float>().ToArray();
            }
            catch (OnnxRuntimeException e) when (_gpu)
            {
                VocalSeparation.Log("Demucs on DirectML failed, using the CPU: " + e.Message);
                _demucs.Dispose();
                _demucs = VocalSeparation.CpuModel(DemucsPath);
                _gpu = false;
                c--;
                continue;
            }
            // result: [1, 6, 2, Segment]
            for (var s = 0; s < ModelOrder.Length; s++)
            {
                var (left, right) = outs[ModelOrder[s]];
                var baseL = (s * 2) * Segment;
                var baseR = (s * 2 + 1) * Segment;
                for (var i = 0; i < length; i++)
                {
                    left[start + i] += result[baseL + i] * window[i];
                    right[start + i] += result[baseR + i] * window[i];
                }
            }
            for (var i = 0; i < length; i++) weight[start + i] += window[i];
            progress((double)(c + 1) / chunks);
        }
        for (var i = 0; i < n; i++)
        {
            var w = Math.Max(weight[i], 1e-8f);
            foreach (var (left, right) in outs.Values) { left[i] /= w; right[i] /= w; }
        }
        return outs.ToDictionary(p => p.Key, p => (p.Value.L, p.Value.R));
    }

    // MARK: Rendering

    /// <summary>Plays the chosen parts again on their new instruments and mixes the song back together.</summary>
    public static async Task<IReadOnlyList<string>> Render(Analysis analysis, IReadOnlyDictionary<string, int> choices, bool saveMidi, OperationContext context)
    {
        await Gate.WaitAsync(context.Cancellation);
        try
        {
            var replaced = choices.Where(c => c.Value >= 0 && Parts.First(p => p.Id == c.Key).Pitched).ToList();
            if (replaced.Count > 0)
            {
                if (!System.IO.File.Exists(SoundFontPath))
                {
                    context.Report("Downloading the instrument sounds (one time only)");
                    await IbraTools.Fetch(SoundFontUrl, SoundFontPath, f => context.Progress(f * 0.15), context.Cancellation);
                }
                _soundFont ??= await Task.Run(() => new SoundFont(SoundFontPath), context.Cancellation);
                _pitch ??= VocalSeparation.CpuModel(PitchModelPath());
            }

            var n = analysis.Length;
            var left = new float[n];
            var right = new float[n];
            var tracks = new List<(string Part, int Program, List<Note> Notes)>();
            var step = 0;
            foreach (var part in Parts)
            {
                context.Progress(0.15 + 0.8 * step++ / Parts.Count);
                var choice = choices.TryGetValue(part.Id, out var c) ? c : Keep;
                if (choice == Remove) continue;
                var (stemL, stemR) = analysis.Load(part.Id);
                if (choice == Keep || !part.Pitched)
                {
                    for (var i = 0; i < n; i++) { left[i] += stemL[i]; right[i] += stemR[i]; }
                    continue;
                }
                // A part that is almost silent in this song (only a little bleed from the others) is not replayed:
                // its "notes" would be the other instruments' notes.
                if (analysis.Levels.TryGetValue(part.Id, out var partLevel) && partLevel < -40) continue;
                var name = L10n.IsArabic ? part.Arabic : part.English;
                context.Report(L10n.IsArabic ? $"قراءة نوتات: {name}" : $"Reading the notes: {name}");
                var notes = await Notes(analysis, part.Id, stemL, stemR, context.Cancellation);
                if (part.Id is "vocals" or "bass") notes = Skyline(notes, part.Id == "bass");
                if (notes.Count == 0) continue;
                context.Report(L10n.IsArabic ? $"عزف: {name}" : $"Playing: {name}");
                var (playL, playR) = await Task.Run(() => Play(notes, choice, n), context.Cancellation);
                // The new instrument as loud as the part it replaces.
                var gain = (float)Math.Clamp(Rms(stemL, stemR) / Math.Max(Rms(playL, playR), 1e-9), 0, 6);
                for (var i = 0; i < n; i++) { left[i] += playL[i] * gain; right[i] += playR[i] * gain; }
                tracks.Add((part.Id, choice, notes));
            }

            var peak = 0f;
            for (var i = 0; i < n; i++) peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
            if (peak > 0.99f)
            {
                var scale = 0.98f / peak;
                for (var i = 0; i < n; i++) { left[i] *= scale; right[i] *= scale; }
            }

            context.Report("Saving the new song");
            var outputs = new List<string>
            {
                await VocalSeparation.Save(analysis.File, analysis.Info, left, right, "instruments", true, f => context.Progress(0.95 + f * 0.05), context),
            };
            if (saveMidi && tracks.Count > 0)
            {
                var midi = Output.PathFor(analysis.File, "mid", "notes");
                await System.IO.File.WriteAllBytesAsync(midi, Midi(tracks), context.Cancellation);
                outputs.Add(midi);
            }
            context.Finish(tracks.Count == 0 ? "Saved the song with the parts you chose" : $"Replaced {tracks.Count} parts with new instruments");
            return outputs;
        }
        finally { Gate.Release(); }
    }

    // MARK: Notes (Basic Pitch)

    public sealed record Note(double Start, double End, int Pitch, double Amplitude);

    private const int PitchRate = 22050, Hop = 256, PitchWindow = PitchRate * 2 - Hop, OverlapFrames = 30;
    private const int Fps = PitchRate / Hop, AnnotFrames = Fps * 2, MidiOffset = 21, MaxFreqIndex = 87;

    private static string PitchModelPath()
    {
        var path = Path.Combine(IbraTools.Models, "basic-pitch-nmp.onnx");
        if (System.IO.File.Exists(path)) return path;
        using var stream = typeof(InstrumentSwap).Assembly.GetManifestResourceStream("basic-pitch-nmp.onnx")
                           ?? throw new AdawatException("The note reader is missing. Reinstall IBMC.");
        using var file = System.IO.File.Create(path);
        stream.CopyTo(file);
        return path;
    }

    private static async Task<List<Note>> Notes(Analysis analysis, string id, float[] left, float[] right, CancellationToken cancellation)
    {
        // Mono at 22.05 kHz, which the model expects; ffmpeg does the resampling.
        var stereo = analysis.Scratch($"{id}-mix.f32");
        if (!System.IO.File.Exists(stereo)) WriteStereo(stereo, left, right);
        var raw = await FFmpeg.Capture(["-f", "f32le", "-ar", Rate.ToString(), "-ac", "2", "-i", stereo, "-ac", "1", "-ar", PitchRate.ToString(), "-f", "f32le", "-"], cancellation);
        var audio = new float[raw.Length / 4];
        Buffer.BlockCopy(raw, 0, audio, 0, audio.Length * 4);
        return await Task.Run(() =>
        {
            var (frames, onsets) = PitchFrames(audio, cancellation);
            return RemoveGhosts(ToNotes(frames, onsets));
        }, cancellation);
    }

    /// <summary>Runs Basic Pitch over 2 s windows overlapping by 30 frames and joins the middle parts.</summary>
    private static (float[,] Frames, float[,] Onsets) PitchFrames(float[] audio, CancellationToken cancellation)
    {
        var overlap = OverlapFrames * Hop;
        var stride = PitchWindow - overlap;
        var padded = new float[overlap / 2 + audio.Length];
        Array.Copy(audio, 0, padded, overlap / 2, audio.Length);
        var total = (int)Math.Floor(audio.Length * ((double)Fps / PitchRate));
        var frames = new float[total, 88];
        var onsets = new float[total, 88];
        var written = 0;
        var half = OverlapFrames / 2;
        for (var start = 0; start < padded.Length && written < total; start += stride)
        {
            cancellation.ThrowIfCancellationRequested();
            var input = new DenseTensor<float>([1, PitchWindow, 1]);
            var span = input.Buffer.Span;
            var count = Math.Min(PitchWindow, padded.Length - start);
            for (var i = 0; i < count; i++) span[i] = padded[start + i];
            using var results = _pitch!.Run([NamedOnnxValue.CreateFromTensor("serving_default_input_2:0", input)]);
            Tensor<float>? note = null, onset = null;
            foreach (var r in results)
            {
                if (r.Name == "StatefulPartitionedCall:1") note = r.AsTensor<float>();
                else if (r.Name == "StatefulPartitionedCall:2") onset = r.AsTensor<float>();
            }
            if (note == null || onset == null) throw new AdawatException("The note reader gave no result");
            var length = note.Dimensions[1];
            for (var t = half; t < length - half && written < total; t++, written++)
                for (var f = 0; f < 88; f++)
                {
                    frames[written, f] = note[0, t, f];
                    onsets[written, f] = onset[0, t, f];
                }
        }
        if (written < total)
        {
            // Shorter than expected at the very end: trim.
            var f2 = new float[written, 88];
            var o2 = new float[written, 88];
            Array.Copy(frames, f2, written * 88);
            Array.Copy(onsets, o2, written * 88);
            return (f2, o2);
        }
        return (frames, onsets);
    }

    /// <summary>Basic Pitch's own note decoding (output_to_notes_polyphonic with inferred onsets and the melodia trick).</summary>
    internal static List<Note> ToNotes(float[,] frames, float[,] onsetsIn, double onsetThreshold = 0.5, double frameThreshold = 0.3,
                                       int minLength = 11, int energyTolerance = 11)
    {
        var nf = frames.GetLength(0);
        const int nb = 88;
        var events = new List<(int Start, int End, int Pitch, double Amp)>();
        if (nf < 3) return [];
        var onsets = (float[,])onsetsIn.Clone();

        // Onsets inferred from sudden rises in the frames, scaled to the predicted onsets.
        var diff = new float[nf, nb];
        float maxDiff = 0, maxOnset = 0;
        for (var t = 0; t < nf; t++)
            for (var f = 0; f < nb; f++)
            {
                maxOnset = Math.Max(maxOnset, onsets[t, f]);
                if (t < 2) continue;
                var d1 = frames[t, f] - frames[t - 1, f];
                var d2 = frames[t, f] - frames[t - 2, f];
                var d = Math.Max(0, Math.Min(d1, d2));
                diff[t, f] = d;
                maxDiff = Math.Max(maxDiff, d);
            }
        if (maxDiff > 0)
            for (var t = 0; t < nf; t++)
                for (var f = 0; f < nb; f++)
                    onsets[t, f] = Math.Max(onsets[t, f], maxOnset * diff[t, f] / maxDiff);

        var peaks = new List<(int T, int F)>();
        for (var t = 1; t < nf - 1; t++)
            for (var f = 0; f < nb; f++)
                if (onsets[t, f] > onsets[t - 1, f] && onsets[t, f] > onsets[t + 1, f] && onsets[t, f] >= onsetThreshold) peaks.Add((t, f));
        peaks.Sort((a, b) => a.T != b.T ? b.T.CompareTo(a.T) : b.F.CompareTo(a.F));

        var remaining = (float[,])frames.Clone();
        double Mean(int start, int end, int f)
        {
            double sum = 0;
            for (var t = start; t < end; t++) sum += frames[t, f];
            return end > start ? sum / (end - start) : 0;
        }
        void Clear(int t, int f)
        {
            remaining[t, f] = 0;
            if (f < MaxFreqIndex) remaining[t, f + 1] = 0;
            if (f > 0) remaining[t, f - 1] = 0;
        }

        foreach (var (start, f) in peaks)
        {
            if (start >= nf - 1) continue;
            int i = start + 1, k = 0;
            while (i < nf - 1 && k < energyTolerance)
            {
                k = remaining[i, f] < frameThreshold ? k + 1 : 0;
                i++;
            }
            i -= k;
            if (i - start <= minLength) continue;
            for (var t = start; t < i; t++) Clear(t, f);
            events.Add((start, i, f + MidiOffset, Mean(start, i, f)));
        }

        // Melodia trick: follow the strongest leftover energy into notes that had no clear onset. Energy is only ever
        // cleared, so visiting the cells from strongest to weakest (skipping cleared ones) is the same as taking the
        // maximum again each time, without rescanning the whole matrix.
        var candidates = new List<(float V, int T, int F)>();
        for (var t = 0; t < nf; t++)
            for (var f = 0; f < nb; f++)
                if (remaining[t, f] > frameThreshold) candidates.Add((remaining[t, f], t, f));
        candidates.Sort((a, b) => b.V.CompareTo(a.V));
        foreach (var (value, bt, bf) in candidates)
        {
            if (remaining[bt, bf] != value || value <= frameThreshold) continue;
            remaining[bt, bf] = 0;
            int i = bt + 1, k = 0;
            while (i < nf - 1 && k < energyTolerance)
            {
                k = remaining[i, bf] < frameThreshold ? k + 1 : 0;
                Clear(i, bf);
                i++;
            }
            var end = i - 1 - k;
            i = bt - 1;
            k = 0;
            while (i > 0 && k < energyTolerance)
            {
                k = remaining[i, bf] < frameThreshold ? k + 1 : 0;
                Clear(i, bf);
                i--;
            }
            var begin = i + 1 + k;
            if (end - begin <= minLength) continue;
            events.Add((begin, end, bf + MidiOffset, Mean(begin, end, bf)));
        }

        // Frame numbers to seconds, with Basic Pitch's per-window correction.
        double Time(int frame)
        {
            var offset = (double)Hop / PitchRate * (AnnotFrames - (double)PitchWindow / Hop) + 0.0018;
            return frame * (double)Hop / PitchRate - offset * Math.Floor((double)frame / AnnotFrames);
        }
        return events.Select(e => new Note(Math.Max(0, Time(e.Start)), Time(e.End), e.Pitch, e.Amp)).OrderBy(e => e.Start).ToList();
    }

    /// <summary>Drops the overtones the reader mistakes for notes: an octave, octave-and-fifth or two octaves over a louder note.</summary>
    internal static List<Note> RemoveGhosts(List<Note> notes) =>
        notes.Where(n => !notes.Any(o => o != n && (n.Pitch - o.Pitch) is 12 or 19 or 24 && o.Amplitude >= n.Amplitude * 1.4 &&
                                         o.Start < n.End && n.Start < o.End)).ToList();

    /// <summary>One note at a time (a voice or a bass line): the highest note for a voice, the lowest for a bass.</summary>
    internal static List<Note> Skyline(List<Note> notes, bool lowest)
    {
        var kept = new List<Note>();
        foreach (var note in notes.OrderByDescending(n => (n.End - n.Start) * n.Amplitude))
        {
            var clash = kept.FirstOrDefault(k => k.Start < note.End - 0.03 && note.Start < k.End - 0.03);
            if (clash == null) { kept.Add(note); continue; }
            var better = lowest ? note.Pitch < clash.Pitch : note.Pitch > clash.Pitch;
            if (better && note.Amplitude >= clash.Amplitude * 0.8) { kept.Remove(clash); kept.Add(note); }
        }
        return kept.OrderBy(n => n.Start).ToList();
    }

    // MARK: Synthesis (MeltySynth)

    private static (float[] Left, float[] Right) Play(List<Note> notes, int program, int length)
    {
        var synth = new Synthesizer(_soundFont!, new SynthesizerSettings(Rate) { EnableReverbAndChorus = true });
        synth.ProcessMidiMessage(0, 0xC0, program, 0);
        var events = new List<(int Sample, bool On, int Key, int Velocity)>();
        foreach (var n in notes)
        {
            var velocity = (int)Math.Clamp(Math.Round(127 * Math.Sqrt(n.Amplitude)), 40, 127);
            events.Add(((int)(n.Start * Rate), true, n.Pitch, velocity));
            events.Add(((int)(n.End * Rate), false, n.Pitch, 0));
        }
        // Note-offs first at the same moment, so a repeated note restarts cleanly.
        events.Sort((a, b) => a.Sample != b.Sample ? a.Sample.CompareTo(b.Sample) : a.On.CompareTo(b.On));
        var left = new float[length];
        var right = new float[length];
        var at = 0;
        events.Add((length, false, -1, 0));
        foreach (var e in events)
        {
            var until = Math.Clamp(e.Sample, at, length);
            if (until > at)
            {
                synth.Render(left.AsSpan(at, until - at), right.AsSpan(at, until - at));
                at = until;
            }
            if (e.Key < 0) break;
            if (e.On) synth.NoteOn(0, e.Key, e.Velocity); else synth.NoteOff(0, e.Key);
        }
        return (left, right);
    }

    /// <summary>A standard MIDI file (format 1, 120 bpm, 480 ticks per beat), one track per replaced part.</summary>
    private static byte[] Midi(List<(string Part, int Program, List<Note> Notes)> tracks)
    {
        using var file = new MemoryStream();
        void Bytes(Stream s, params byte[] b) => s.Write(b);
        void Int(Stream s, int v, int size) { for (var i = size - 1; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i))); }
        void Var(Stream s, int v)
        {
            var buffer = v & 0x7F;
            while ((v >>= 7) > 0) { buffer <<= 8; buffer |= (v & 0x7F) | 0x80; }
            while (true) { s.WriteByte((byte)buffer); if ((buffer & 0x80) != 0) buffer >>= 8; else break; }
        }
        Bytes(file, "MThd"u8.ToArray());
        Int(file, 6, 4); Int(file, 1, 2); Int(file, tracks.Count, 2); Int(file, 480, 2);
        for (var index = 0; index < tracks.Count; index++)
        {
            var (part, program, notes) = tracks[index];
            var channel = index >= 9 ? index + 1 : index;   // channel 10 is drums
            using var track = new MemoryStream();
            var name = Encoding.ASCII.GetBytes(part switch { "vocals" => "Voice", "other" => "Other instruments", "guitar" => "Guitar", "piano" => "Piano", "bass" => "Bass", _ => part });
            Var(track, 0); Bytes(track, 0xFF, 0x03); Var(track, name.Length); track.Write(name);
            if (index == 0) { Var(track, 0); Bytes(track, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20); }
            Var(track, 0); Bytes(track, (byte)(0xC0 | channel), (byte)program);
            var events = notes.SelectMany(n => new[] { ((int)Math.Round(n.Start * 960), true, n), ((int)Math.Round(n.End * 960), false, n) })
                              .OrderBy(e => e.Item1).ThenBy(e => e.Item2).ToList();
            var last = 0;
            foreach (var (tick, on, n) in events)
            {
                Var(track, Math.Max(0, tick - last));
                last = Math.Max(last, tick);
                var velocity = (byte)Math.Clamp(Math.Round(127 * Math.Sqrt(n.Amplitude)), 40, 127);
                Bytes(track, (byte)((on ? 0x90 : 0x80) | channel), (byte)n.Pitch, on ? velocity : (byte)0);
            }
            Var(track, 0); Bytes(track, 0xFF, 0x2F, 0x00);
            Bytes(file, "MTrk"u8.ToArray());
            Int(file, (int)track.Length, 4);
            track.Position = 0;
            track.CopyTo(file);
        }
        return file.ToArray();
    }

    // MARK: Sound files

    private static double Rms(float[] left, float[] right)
    {
        double sum = 0;
        for (var i = 0; i < left.Length; i++) sum += left[i] * left[i] + right[i] * right[i];
        return Math.Sqrt(sum / Math.Max(1, left.Length * 2));
    }

    private static void WriteStereo(string path, float[] left, float[] right)
    {
        using var stream = new BufferedStream(System.IO.File.Create(path), 1 << 20);
        Span<byte> pair = stackalloc byte[8];
        for (var i = 0; i < left.Length; i++)
        {
            BitConverter.TryWriteBytes(pair, left[i]);
            BitConverter.TryWriteBytes(pair[4..], right[i]);
            stream.Write(pair);
        }
    }

    private static (float[], float[]) ReadStereo(string path, int length)
    {
        var left = new float[length];
        var right = new float[length];
        using var stream = new BufferedStream(System.IO.File.OpenRead(path), 1 << 20);
        Span<byte> pair = stackalloc byte[8];
        for (var i = 0; i < length && stream.Read(pair) == 8; i++)
        {
            left[i] = BitConverter.ToSingle(pair);
            right[i] = BitConverter.ToSingle(pair[4..]);
        }
        return (left, right);
    }

    private static void WriteWav(string path, float[] left, float[] right)
    {
        using var stream = new BinaryWriter(new BufferedStream(System.IO.File.Create(path), 1 << 20));
        var data = left.Length * 4;
        stream.Write("RIFF"u8); stream.Write(36 + data); stream.Write("WAVE"u8);
        stream.Write("fmt "u8); stream.Write(16); stream.Write((short)1); stream.Write((short)2); stream.Write(Rate); stream.Write(Rate * 4);
        stream.Write((short)4); stream.Write((short)16);
        stream.Write("data"u8); stream.Write(data);
        for (var i = 0; i < left.Length; i++)
        {
            stream.Write((short)Math.Clamp(left[i] * 32767f, -32768f, 32767f));
            stream.Write((short)Math.Clamp(right[i] * 32767f, -32768f, 32767f));
        }
    }

    public static string Describe(double level) => level.ToString("0", CultureInfo.InvariantCulture) + " dB";
}
