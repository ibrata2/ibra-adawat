using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Adawat.Core;
using Microsoft.Win32;

namespace Adawat.App;

/// <summary>Keys, where results go, compression defaults, startup and language.</summary>
public static class SettingsWindow
{
    private static ToolWindow? _open;

    public static void Present()
    {
        if (_open != null) { _open.Activate(); return; }
        _open = Make();
        _open.Closed += (_, _) => _open = null;
        _open.Present();
    }

    public static ToolWindow Make()
    {
        var settings = Settings.Current;
        var window = new ToolWindow("Ibra MC Settings", 460);
        var stack = new StackPanel();
        void Section(string title) { stack.Children.Add(UI.Text(title, 12, FontWeights.SemiBold, Theme.Muted).Pad(0, 6)); }
        void Save() => settings.Save();
        (ModifierKey, string)[] keys = [(ModifierKey.Shift, "Shift"), (ModifierKey.Ctrl, "Ctrl"), (ModifierKey.Alt, "Alt"), (ModifierKey.None, "None")];

        Section("Shortcuts while dragging");
        // The drag wheel is optional (off by default); its keys only show when it is on.
        var wheelKeys = new StackPanel { Visibility = settings.UseDragWheel ? Visibility.Visible : Visibility.Collapsed };
        stack.Children.Add(UI.Check(L10n.IsArabic ? "عجلة السحب: اضغط مفتاح وانت تسحب الملفات (يشتغل بعد إعادة التشغيل)" : "Drag wheel: press a key while dragging files (after a restart)",
                                    settings.UseDragWheel, v => { settings.UseDragWheel = v; Save(); wheelKeys.Visibility = v ? Visibility.Visible : Visibility.Collapsed; }).Pad(0, 4));
        wheelKeys.Children.Add(UI.Row("Convert wheel", UI.Picker(keys, settings.ConvertKey, k => { settings.ConvertKey = k; Save(); })));
        wheelKeys.Children.Add(UI.Row("Tools wheel", UI.Picker(keys, settings.ToolsKey, k => { settings.ToolsKey = k; Save(); })));
        wheelKeys.Children.Add(UI.Row("Actions wheel", UI.Picker(keys, settings.ActionsKey, k => { settings.ActionsKey = k; Save(); })));
        wheelKeys.Children.Add(UI.Caption("Drag files anywhere, then press the key to open its wheel right away."));
        stack.Children.Add(wheelKeys);
        stack.Children.Add(UI.Divider());

        Section("Results");
        stack.Children.Add(UI.Row("Save results", UI.Picker([(OutputLocation.NextToOriginal, "Next to the original"), (OutputLocation.Downloads, "Downloads folder"), (OutputLocation.Desktop, "Desktop")],
                                                             settings.OutputLocation, v => { settings.OutputLocation = v; Save(); })));
        stack.Children.Add(UI.Check("Show results in a Float", settings.ShowResultsInFloat, v => { settings.ShowResultsInFloat = v; Save(); }).Pad(0, 4));
        stack.Children.Add(UI.Check("Sound and haptic feedback", settings.PlaySounds, v => { settings.PlaySounds = v; Save(); }).Pad(0, 4));
        stack.Children.Add(UI.Divider());

        Section("Compression");
        stack.Children.Add(UI.Row("Default preset", UI.Segmented([(CompressPreset.Light, "Light"), (CompressPreset.Balanced, "Balanced"), (CompressPreset.Strong, "Strong")],
                                                                 settings.CompressPreset, v => { settings.CompressPreset = v; Save(); })));
        stack.Children.Add(UI.Row("Video", UI.Segmented([(VideoQuality.High, "High quality"), (VideoQuality.Balanced, "Balanced"), (VideoQuality.Small, "Smallest file")],
                                                        settings.VideoQuality, v => { settings.VideoQuality = v; Save(); })));
        stack.Children.Add(UI.Divider());

        Section(L10n.IsArabic ? "التحديثات" : "Updates");
        var updateState = UI.Caption(L10n.IsArabic ? $"نسختك الحالية: {Updater.CurrentText}" : $"Current version: {Updater.CurrentText}");
        Button? checkButton = null;
        checkButton = UI.Button(L10n.IsArabic ? "البحث عن تحديث" : "Check for Updates", async () =>
        {
            checkButton!.IsEnabled = false;
            await Updater.CheckNow(text => updateState.Text = text);
            checkButton.IsEnabled = true;
        }, icon: "\uE895");
        stack.Children.Add(UI.Row(L10n.IsArabic ? "التحديث" : "Update", checkButton, 36));
        stack.Children.Add(updateState);
        stack.Children.Add(UI.Check(L10n.IsArabic ? "البحث عن نسخة جديدة عند التشغيل" : "Look for a new version when Ibra MC starts",
                                    settings.AutoCheckUpdates, v => { settings.AutoCheckUpdates = v; Save(); }).Pad(0, 4));
        stack.Children.Add(UI.Divider());

        Section("General");
        stack.Children.Add(UI.Check(L10n.IsArabic ? "ابدأ التحويل فوراً (بدون الضغط على «ابدأ»)" : "Start converting right away (without pressing Start)",
                                    settings.StartRightAway, v => { settings.StartRightAway = v; Save(); HomeWindow.RefreshShared(); }).Pad(0, 4));
        stack.Children.Add(UI.Text(L10n.IsArabic ? "إذا مطفية، كل مهمة تنتظر بقائمة المهام لحد ما تضغط «ابدأ»." : "When off, every task waits in the task list until you press Start.",
                                   11.5, color: Theme.Muted, wrap: true).Pad(0, 2));
        stack.Children.Add(UI.Check("Start Ibra MC when Windows starts", Startup.IsEnabled, Startup.Set).Pad(0, 4));
        var restart = UI.Button("Restart Now", () =>
        {
            AdawatApp.Restart();
        });
        restart.Visibility = Visibility.Collapsed;
        stack.Children.Add(UI.Row("Style", UI.Picker(Theme.Styles.Select(x => (x.Id, L10n.IsArabic ? x.Arabic : x.English)).ToList(), Theme.Style, v =>
        {
            if (v == Theme.Style) return;
            settings.Style = v;
            Save();
            AdawatApp.Restart();
        })));
        stack.Children.Add(UI.Row("Language", UI.Picker([("ar", "العربية"), ("en", "English")], settings.Language, v =>
        {
            settings.Language = v;
            Save();
            restart.Visibility = v != (L10n.IsArabic ? "ar" : "en") ? Visibility.Visible : Visibility.Collapsed;
        })));
        var restartRow = new DockPanel { LastChildFill = false };
        var note = UI.Caption("Ibra MC restarts to change the language.");
        DockPanel.SetDock(restart, Dock.Right);
        restartRow.Children.Add(restart);
        restartRow.Children.Add(note);
        note.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = restart });
        stack.Children.Add(restartRow);
        var ffmpeg = ProcessRunner.Find("ffmpeg");
        stack.Children.Add(UI.Caption(ffmpeg != null ? $"ffmpeg: {ffmpeg}" : "ffmpeg is not installed. Install it with: winget install ffmpeg").Pad(0, 8));

        stack.Children.Add(UI.Divider());
        Section(L10n.IsArabic ? "حول" : "About");
        stack.Children.Add(UI.Text("Ibra MC — Ibrahim Multimedia Converter", 13, FontWeights.SemiBold));
        stack.Children.Add(UI.Text("برمجة وتطوير ابراهيم الخزرجي", 13).Pad(0, 2));
        var links = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { } }
        var site = UI.Button(L10n.IsArabic ? "تطبيقاتي · ibraprogram.netlify.app" : "My apps · ibraprogram.netlify.app", () => Open("https://ibraprogram.netlify.app/"), primary: true, icon: "\uE774");
        site.HorizontalAlignment = HorizontalAlignment.Left;
        site.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(site);
        links.Children.Add(UI.Button("Telegram", () => Open("https://t.me/ibraprogram"), icon: "\uE724"));
        links.Children.Add(new Border { Width = 8 });
        links.Children.Add(UI.Button("TikTok · ibraprogram", () => Open("https://www.tiktok.com/@ibraprogram"), icon: "\uE8B2"));
        stack.Children.Add(links);
        stack.Children.Add(UI.Caption("Based on Adawat by Motalim · GPL v3").Pad(0, 4));

        window.Body = stack;
        window.Leading(UI.Button("Restore Defaults", () =>
        {
            var defaults = new Settings();
            settings.ConvertKey = defaults.ConvertKey; settings.ToolsKey = defaults.ToolsKey; settings.ActionsKey = defaults.ActionsKey;
            settings.OutputLocation = defaults.OutputLocation; settings.ShowResultsInFloat = defaults.ShowResultsInFloat; settings.PlaySounds = defaults.PlaySounds;
            settings.CompressPreset = defaults.CompressPreset; settings.VideoQuality = defaults.VideoQuality;
            Save();
            window.Close();
            Present();
        }));
        window.Trailing(UI.Button("Close", window.Close, primary: true));
        return window;
    }
}

/// <summary>Starting with Windows, through the per-user Run key (no administrator rights needed).</summary>
public static class Startup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled => Registry.CurrentUser.OpenSubKey(Key)?.GetValue("IBMC") != null;

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        key.DeleteValue("IbraAdawat", false);
        if (enabled) key.SetValue("IBMC", $"\"{Environment.ProcessPath}\" --background");
        else key.DeleteValue("IBMC", false);
    }
}
