using System.Diagnostics;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace AltGrAccents;

/// <summary>The tray icon and its menu; ties the hook, popup and settings file together.</summary>
sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "AltGrAccents";

    const string SettingsFile = "AltGrAccents.txt";

    // %APPDATA% is where Windows expects a user's own settings: always writable, and kept when the program is updated.
    static readonly string SettingsFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AltGrAccents");
    static readonly string SettingsPath = Path.Combine(SettingsFolder, SettingsFile);

    // Version 1.0 kept the file next to the program.
    static readonly string OldSettingsPath = Path.Combine(AppContext.BaseDirectory, SettingsFile);

    readonly PopupForm _popup = new();
    readonly KeyboardHook _hook;
    readonly NotifyIcon _tray;
    readonly FileSystemWatcher? _watcher;
    readonly Timer _reload = new() { Interval = 300 };

    public TrayApp()
    {
        IntPtr popupWindow = _popup.Handle; // Creates the window, still hidden.
        var enabled = new ToolStripMenuItem("Enabled") { Checked = true, CheckOnClick = true };
        var autoStart = new ToolStripMenuItem("Start with Windows") { Checked = AutoStartCommand() is not null };
        var menu = new ContextMenuStrip();
        menu.Items.AddRange([
            enabled,
            autoStart,
            new ToolStripMenuItem("Edit characters and settings…", null, (_, _) => EditSettings()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Exit", null, (_, _) => ExitThread())]);

        _tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "Alt Gr Accents: hold Alt Gr + a key",
            ContextMenuStrip = menu,
            Visible = true
        };

        _hook = new KeyboardHook(LoadSettings(), popupWindow, state => _popup.BeginInvoke(() => _popup.Display(state)));
        _popup.ItemClicked += _hook.Select;
        _popup.DismissClicked += _hook.Dismiss;
        _popup.QuitRequested += ExitThread;

        enabled.CheckedChanged += (_, _) =>
        {
            _hook.SetPaused(!enabled.Checked);
            _tray.Text = enabled.Checked ? "Alt Gr Accents: hold Alt Gr + a key" : "Alt Gr Accents (turned off)";
        };
        autoStart.Click += (_, _) => { SetAutoStart(!autoStart.Checked); autoStart.Checked = AutoStartCommand() is not null; };

        // If the program has been moved, point the start-up entry at its new home. If the entry leads to
        // another copy that still exists, leave it alone.
        if (AutoStartCommand() is { } command && !File.Exists(command.Trim('"'))) SetAutoStart(true);

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _reload.Tick += (_, _) => { _reload.Stop(); _hook.SetMap(LoadSettings()); };
        if (File.Exists(SettingsPath))
        {
            _watcher = new FileSystemWatcher(SettingsFolder, SettingsFile) { SynchronizingObject = _popup };
            _watcher.Changed += OnSettingsChanged;
            _watcher.Created += OnSettingsChanged;
            _watcher.Renamed += OnSettingsChanged;
            _watcher.EnableRaisingEvents = true;
        }
    }

    // Editors often write a file in several steps, so wait for things to settle.
    void OnSettingsChanged(object sender, FileSystemEventArgs e) { _reload.Stop(); _reload.Start(); }

    void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => _hook.Restart();
    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) _hook.Restart(); }

    CharacterMap LoadSettings()
    {
        string text = DefaultSettings();
        try
        {
            if (!File.Exists(SettingsPath))
            {
                Directory.CreateDirectory(SettingsFolder);
                if (File.Exists(OldSettingsPath)) MoveOldSettings();
                else File.WriteAllText(SettingsPath, text);
            }
            text = File.ReadAllText(SettingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify("Using the built-in characters because the settings file couldn't be opened.\n" + ex.Message);
        }
        CharacterMap map = CharacterMap.Parse(text);
        if (map.Problems.Count > 0) Notify("Some lines in the settings file were skipped:\n" + string.Join("\n", map.Problems.Take(3)));
        return map;
    }

    static void MoveOldSettings()
    {
        File.Copy(OldSettingsPath, SettingsPath);
        // Leaving the old file would invite editing the wrong one, but it does no harm if it can't be removed.
        try { File.Delete(OldSettingsPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static string DefaultSettings()
    {
        using var reader = new StreamReader(typeof(TrayApp).Assembly.GetManifestResourceStream("AltGrAccents.txt")!);
        return reader.ReadToEnd();
    }

    void EditSettings()
    {
        try { Process.Start("notepad.exe", $"\"{SettingsPath}\""); }
        catch (Exception ex) { Notify("Couldn't open Notepad: " + ex.Message); }
    }

    void Notify(string message) => _tray.ShowBalloonTip(5000, "Alt Gr Accents", message, ToolTipIcon.Warning);

    static string? AutoStartCommand()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) as string;
    }

    void SetAutoStart(bool on)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(RunName, false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            Notify("Couldn't change the start-up setting: " + ex.Message);
        }
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _watcher?.Dispose();
        _reload.Dispose();
        _hook.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _popup.Dispose();
        base.ExitThreadCore();
    }
}
