using System.Windows;
using System.Windows.Markup;
using Adawat.App.Wheel;
using Adawat.Core;

namespace Adawat.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Test and documentation modes render a window to a picture and exit; they never touch the running app.
        if (args.Length > 0 && args[0].StartsWith("--snapshot"))
        {
            var lang = Array.IndexOf(args, "--lang");
            if (lang >= 0 && lang + 1 < args.Length) L10n.Override(args[lang + 1]);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            ModernControls.Install(app);
            return Snapshots.Run(app, args.Where((a, i) => a != "--lang" && (i == 0 || args[i - 1] != "--lang")).ToArray());
        }
        var opened = RightClick.FilesIn(args);
        using var single = new Mutex(true, "Local\\IBMC.SingleInstance", out var first);
        if (!first && args.Contains("--restart"))
        {
            // Restarting (style or language changed): wait for the old copy to let go.
            try { first = single.WaitOne(TimeSpan.FromSeconds(15)); } catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            // Started from the right-click menu while the app runs: pass the files over and leave.
            if (opened.Length > 0) RightClick.Forward(opened);
            else if (!args.Contains("--background")) RightClick.Forward([RightClick.ShowWindowSignal]);
            return 0;
        }
        var main = new AdawatApp(opened, args.Contains("--background"));
        return main.Run();
    }
}

/// <summary>The tray app: watches drags, shows the wheel, and owns the tray icon, Floats and tool windows.</summary>
public sealed class AdawatApp : Application
{
    private readonly DragMonitor _drags = new();
    private WheelWindow? _wheel;
    private Tray? _tray;
    private readonly string[] _opened;
    private bool _dragsStarted;

    private readonly bool _background;

    public AdawatApp(string[]? opened = null, bool background = false)
    {
        _opened = opened ?? [];
        _background = background;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Write($"unhandled: {e.Exception}");
            Hud.Shared.ShowMessage(e.Exception.Message, Hud.Style.Failure);
            e.Handled = true;
        };
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(L10n.IsArabic ? "ar" : "en-US")));
        ModernControls.Install(this);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Write($"started {typeof(AdawatApp).Assembly.GetName().Version} on {Environment.OSVersion}");
        _wheel = new WheelWindow();
        RightClick.Register();
        RightClick.Listen(Dispatcher);
        if (Settings.Current.UseDragWheel) StartDrags();
        FileActions.FloatHandler = files => { Floats.Create(files); return Task.CompletedTask; };
        FileActions.ShareHandler = files => { Dispatcher.Invoke(() => ShareUI.Share(files)); return Task.CompletedTask; };
        FileActions.ChooseFolder = files => Task.FromResult(Dispatcher.Invoke(() =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L10n.T($"Choose where to move {(files.Count == 1 ? Path.GetFileName(files[0]) : L10n.T($"{files.Count} items"))}") };
            return dialog.ShowDialog() == true ? dialog.FolderName : null;
        }));
        _tray = new Tray();
        Updater.CheckOnStart();
        Promo.Refresh();
        if (_opened.Length > 0) RightClick.Add(_opened);
        else if (!_background) HomeWindow.Present();
        if (!Settings.Current.HasSeenWelcome && _opened.Length == 0)
        {
            Settings.Current.HasSeenWelcome = true;
            Settings.Current.Save();
            Hud.Shared.ShowMessage(L10n.T("Right-click any file and choose Ibra MC"), Hud.Style.Success);
        }
    }

    /// <summary>The original drag-and-press-a-key wheel; off unless turned on from the tray menu.</summary>
    public void StartDrags()
    {
        if (_dragsStarted || _wheel is not { } wheel) return;
        _dragsStarted = true;
        _drags.KeyDuringDrag += (key, point) =>
        {
            var settings = Settings.Current;
            WheelMode? mode = key == settings.ConvertKey ? WheelMode.Convert : key == settings.ToolsKey ? WheelMode.Tools : key == settings.ActionsKey ? WheelMode.Actions : null;
            if (mode is { } m) wheel.Show(m, point);
        };
        _drags.DragEnded += () =>
        {
            // The drop handler runs before the button-up is seen; a short delay lets it finish first.
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (_, _) => { timer.Stop(); if (!Native.IsDown(Native.VK_LBUTTON)) wheel.HideWheel(); };
            timer.Start();
        };
        _drags.Start();
    }

    /// <summary>Starts a new copy and closes this one; the new copy waits for this one to finish.</summary>
    public static void Restart()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--restart") { UseShellExecute = false });
        HomeWindow.Quit();
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _drags.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
