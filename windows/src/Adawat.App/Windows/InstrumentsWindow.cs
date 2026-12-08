using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Adawat.Core;
using Adawat.Core.Ibra;

namespace Adawat.App.Windows;

/// <summary>
/// "Change instruments": analyse the song into parts, listen to each, choose for each part to keep it, remove it or play it
/// on another instrument, then start. The analysis happens here; the new song is made as a task in the main window.
/// </summary>
public static class InstrumentsWindow
{
    private static string T(string english, string arabic) => L10n.IsArabic ? arabic : english;

    public static Window? Make(IReadOnlyList<string> files)
    {
        var file = files.FirstOrDefault(f => FileKinds.Of(f) is FileKind.Audio or FileKind.Video);
        if (file == null) return null;
        var window = new ToolWindow(T("Change Instruments", "تبديل الآلات الموسيقية"), 600);
        var stack = new StackPanel();
        var name = UI.Text(Path.GetFileName(file), 12, color: Theme.Muted);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(name);
        stack.Children.Add(UI.Caption(T(
            "Ibra MC splits the song into its parts. Listen to each, then keep it, remove it, or have it played on another instrument (violin → saxophone, guitar → oud-like koto…).",
            "Ibra MC يفصل الأغنية لأجزائها. اسمع كل جزء، وبعدها خليه، أو احذفه، أو خليه ينعزف بآلة ثانية (كمان ← ساكسفون، گيتار ← قانون…).")).Pad(0, 6));

        var status = UI.Text("", 12, color: Theme.Muted, wrap: true);
        var bar = new ProgressBar { Height = 4, Minimum = 0, Maximum = 1, Foreground = Theme.Accent, Background = Theme.ButtonFill, BorderThickness = new Thickness(0),
                                    Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 6) };
        var parts = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        var midi = false;
        var midiBox = UI.Check(T("Also save the notes as a MIDI file", "احفظ النوتات بملف MIDI ويه الأغنية"), midi, v => midi = v);
        midiBox.Visibility = Visibility.Collapsed;
        midiBox.Margin = new Thickness(0, 10, 0, 0);

        InstrumentSwap.Analysis? analysis = null;
        var handedOver = false;
        var cancel = new CancellationTokenSource();
        var player = new MediaPlayer();
        string? playing = null;
        var choices = new Dictionary<string, int>();
        Button? start = null;

        Button analyze = null!;
        analyze = UI.Button(T("Analyse the song", "حلّل الأغنية"), async () =>
        {
            analyze.IsEnabled = false;
            bar.Visibility = Visibility.Visible;
            try
            {
                analysis = await InstrumentSwap.Analyze(file,
                    text => window.Dispatcher.BeginInvoke(() => status.Text = text),
                    f => window.Dispatcher.BeginInvoke(() => bar.Value = f), cancel.Token);
                status.Text = T("Choose what happens to each part, then press Start.", "اختار شنو يصير بكل جزء، وبعدها اضغط «ابدأ».");
                Fill(analysis);
                analyze.Visibility = Visibility.Collapsed;
                bar.Visibility = Visibility.Collapsed;
                parts.Visibility = Visibility.Visible;
                midiBox.Visibility = Visibility.Visible;
                if (start != null) start.IsEnabled = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                status.Text = e is AdawatException ? e.Message : T("Something went wrong: ", "صار خطأ: ") + e.Message;
                status.Foreground = Brushes.IndianRed;
                analyze.IsEnabled = true;
                bar.Visibility = Visibility.Collapsed;
            }
        }, primary: true, icon: "");
        analyze.HorizontalAlignment = HorizontalAlignment.Left;
        analyze.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(analyze);
        stack.Children.Add(bar);
        stack.Children.Add(status);
        stack.Children.Add(parts);
        stack.Children.Add(midiBox);

        void Fill(InstrumentSwap.Analysis result)
        {
            parts.Children.Clear();
            var replace = InstrumentSwap.Instruments.Select(i => (i.Program, T(i.English, i.Arabic))).ToList();
            foreach (var part in InstrumentSwap.Parts)
            {
                var level = result.Levels.TryGetValue(part.Id, out var l) ? l : -99;
                var faint = level < -32;
                choices[part.Id] = InstrumentSwap.Keep;
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4), Opacity = faint ? 0.55 : 1 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });

                Button play = null!;
                play = UI.IconButton("", () =>
                {
                    if (playing == part.Id)
                    {
                        player.Stop();
                        playing = null;
                        play.Content = UI.Icon("", 13);
                        return;
                    }
                    try
                    {
                        player.Open(new Uri(result.Preview(part.Id)));
                        player.Play();
                        playing = part.Id;
                        foreach (var b in parts.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<Button>())) b.Content = UI.Icon("", 13);
                        play.Content = UI.Icon("", 13);
                    }
                    catch (Exception e) { status.Text = e.Message; }
                }, T("Listen", "اسمع"), 30);
                play.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(play);

                var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                label.Children.Add(UI.Text(T(part.English, part.Arabic), 13, FontWeights.SemiBold, wrap: true));
                var meter = new Grid { Height = 4, Margin = new Thickness(0, 4, 24, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
                meter.Children.Add(new Border { Background = Theme.ButtonFill, CornerRadius = new CornerRadius(2) });
                var fill = Math.Clamp((level + 40) / 40, 0.02, 1);
                meter.Children.Add(new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left,
                                                Width = 160 * fill });
                label.Children.Add(meter);
                if (faint) label.Children.Add(UI.Text(T("almost silent in this song", "تقريباً ما موجود بهاي الأغنية"), 11, color: Theme.Muted));
                Grid.SetColumn(label, 1);
                row.Children.Add(label);

                var options = new List<(int, string)> { (InstrumentSwap.Keep, T("Keep as it is", "يبقى مثل ما هو")), (InstrumentSwap.Remove, T("Remove", "احذفه")) };
                if (part.Pitched) options.AddRange(replace.Select(r => (r.Program, T("Play on: ", "ينعزف بـ: ") + r.Item2)));
                var picker = UI.Picker(options, InstrumentSwap.Keep, v => choices[part.Id] = v);
                picker.MaxDropDownHeight = 360;
                Grid.SetColumn(picker, 2);
                row.Children.Add(picker);
                parts.Children.Add(row);
            }
        }

        window.Body = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 620 };
        start = UI.Button(T("Start", "ابدأ"), () =>
        {
            if (analysis == null) return;
            var chosen = new Dictionary<string, int>(choices);
            if (chosen.Values.All(v => v == InstrumentSwap.Keep))
            {
                status.Text = T("Choose at least one part to change or remove.", "اختار جزء واحد على الأقل حتى يتبدل أو ينحذف.");
                return;
            }
            var result = analysis;
            var saveMidi = midi;
            handedOver = true;
            Runner.Run(T("Change Instruments", "تبديل الآلات"), [file], async (_, c) =>
            {
                try { return await InstrumentSwap.Render(result, chosen, saveMidi, c); }
                finally { result.Dispose(); }
            });
            window.Close();
        }, primary: true);
        start.IsEnabled = false;
        window.Trailing(UI.Button(T("Cancel", "إلغاء"), window.Close), start);
        window.Closed += (_, _) =>
        {
            cancel.Cancel();
            player.Close();
            if (!handedOver) analysis?.Dispose();
        };
        return window;
    }
}
