using System.Diagnostics;
using System.Runtime.InteropServices;
using AltGrAccents;

/// <summary>
/// Drives the real, running app with real key events aimed at this test's own window.
/// Stops at once if that window loses focus, so nothing is typed anywhere else.
/// Usage: Tests --live path\to\AltGrAccents.exe screenshot-folder
/// </summary>
static class LiveTest
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string? cls, string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);

    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);

    sealed class FocusLost : Exception;

    static readonly List<string> Log = [];
    static int _failed, _passed;
    static Form _form = null!;
    static TextBox _box = null!;
    static IntPtr _formHandle, _popup;

    public static int Run(string exe, string shots)
    {
        ApplicationConfiguration.Initialize();
        if (Mutex.TryOpenExisting(@"Local\AltGrAccents", out _))
        {
            Console.WriteLine("Exit the running copy of Alt Gr Accents first (right-click its tray icon).");
            return 1;
        }
        string? original = File.Exists(Settings) ? File.ReadAllText(Settings) : null;
        using (var defaults = new StreamReader(typeof(LiveTest).Assembly.GetManifestResourceStream("AltGrAccents.txt")!))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
            File.WriteAllText(Settings, defaults.ReadToEnd());
        }
        try { return RunWithDefaults(exe, shots); }
        finally
        {
            if (original is null) File.Delete(Settings);
            else File.WriteAllText(Settings, original);
        }
    }

    static readonly string Settings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AltGrAccents", "AltGrAccents.txt");

    static int RunWithDefaults(string exe, string shots)
    {
        using Process app = Process.Start(exe);
        _form = new Form { Text = "Alt Gr Accents live test (closes by itself)", Size = new Size(520, 160), StartPosition = FormStartPosition.CenterScreen, TopMost = true };
        _box = new TextBox { Dock = DockStyle.Fill, Multiline = true, Font = new Font("Segoe UI", 20) };
        _box.KeyDown += (_, e) => Log.Add("+" + e.KeyCode);
        _box.KeyUp += (_, e) => Log.Add("-" + e.KeyCode);
        _form.Controls.Add(_box);
        _form.Shown += (_, _) =>
        {
            _formHandle = _form.Handle;
            new Thread(() =>
            {
                Point cursor = Cursor.Position;
                try { Steps(shots); }
                catch (FocusLost) { _failed++; Console.WriteLine("STOPPED: the test window lost focus"); }
                catch (Exception ex) { _failed++; Console.WriteLine("STOPPED: " + ex); }
                finally
                {
                    foreach (uint vk in new[] { Vk.LControl, Vk.RMenu, Vk.LShift, (uint)'E' })
                        if (Native.IsDown(vk)) Raw(vk, false, default);
                    SetCursorPos(cursor.X, cursor.Y);
                    _form.Invoke(_form.Close);
                }
            }) { IsBackground = true }.Start();
        };
        Application.Run(_form);
        PostMessageW(0xFFFF, Native.RegisterWindowMessageW("AltGrAccents.Quit"), 0, 0);
        Check("closes when the installer asks", app.WaitForExit(5000), true);
        if (!app.HasExited) app.Kill();
        Console.WriteLine($"{_passed} passed, {_failed} failed");
        return _failed;
    }

    static void Steps(string shots)
    {
        for (int i = 0; i < 100 && (_popup = FindWindowW(null, "Alt Gr Accents")) == IntPtr.Zero; i++) Thread.Sleep(50);
        Check("app started", _popup != IntPtr.Zero, true);
        Thread.Sleep(700);
        _form.Invoke(() => { _form.Activate(); SetForegroundWindow(_formHandle); _box.Focus(); });
        Thread.Sleep(300);

        // Quick taps
        AltGr(true); Tap('E'); AltGr(false);
        Check("quick tap", Take(), "é");
        AltGr(true); Tap('4'); AltGr(false);
        Check("quick tap of 4", Take(), "€");
        AltGr(true); Key('E', true); AltGr(false); Key('E', false); Tap('X');
        Check("tap with Alt Gr let go first, then x", Take(), "éx");
        AltGr(true); Key('A', true); Key('E', true); Key('A', false); Key('E', false); AltGr(false);
        Check("overlapping taps", Take(), "áé");

        // Holding
        AltGr(true); Hold('E');
        Check("popup visible", Visible, true);
        Check("typing window keeps focus", Native.GetForegroundWindow(), _formHandle);
        Native.GetWindowRect(_popup, out var r);
        Rectangle area = Screen.PrimaryScreen!.WorkingArea;
        Console.WriteLine($"      popup {r.Left},{r.Top} - {r.Right},{r.Bottom}; work area {area}");
        Check("popup is in the corner above the tray", r.Right <= area.Right && r.Bottom <= area.Bottom && area.Right - r.Right < 40 && area.Bottom - r.Bottom < 40, true);
        Shot(shots, "e.png");
        for (int i = 0; i < 10; i++) { Key('E', true); Thread.Sleep(30); }
        Key('E', false);
        Check("nothing typed while open", Take(), "");
        Tap('3'); AltGr(false);
        Check("hold e, 3, release", Take(), "ê");
        Check("popup gone after insert", Visible, false);
        Tap('E');
        Check("plain e afterwards", Take(), "e");
        AltGr(true); Hold('A'); Tap('A'); Tap('A'); Shot(shots, "a.png"); AltGr(false); Key('A', false);
        Check("hold a, let go, tap a once more: second item", Take(), "à");
        AltGr(true); Hold('N'); AltGr(false);
        for (int i = 0; i < 8; i++) { Key('N', true); Thread.Sleep(30); }
        Key('N', false);
        Check("repeat after release adds nothing", Take(), "ñ");
        Key(Vk.LShift, true); AltGr(true); Hold('E'); AltGr(false); Key('E', false); Key(Vk.LShift, false);
        Check("capital", Take(), "É");
        Key(Vk.LShift, true); AltGr(true); Hold(0xBF); AltGr(false); Key(0xBF, false); Key(Vk.LShift, false);
        Check("Shift + / gives ¿", Take(), "¿");
        Tap(Vk.CapsLock); AltGr(true); Hold('E'); AltGr(false); Key('E', false); Tap(Vk.CapsLock);
        Check("Caps Lock", Take(), Control.IsKeyLocked(Keys.CapsLock) ? "é" : "É");

        // Dismissing
        AltGr(true); Hold('E'); Tap(Vk.Escape);
        Check("Esc closes", Visible, false);
        Key('E', false); AltGr(false);
        Check("Esc types nothing", Take(), "");

        AltGr(true); Hold('E'); Click(_form.Invoke(() => _box.PointToScreen(new Point(200, 40))));
        Check("click elsewhere closes", Visible, false);
        Key('E', false); AltGr(false);
        Check("click elsewhere types nothing", Take(), "");

        AltGr(true); Hold('E'); Native.GetWindowRect(_popup, out r); Click(new Point(r.Right - 22, r.Bottom - 18));
        Check("the x closes", Visible, false);
        Key('E', false); AltGr(false);
        Check("the x types nothing", Take(), "");

        AltGr(true); Hold('E'); Click(new Point(r.Left + 10 + 48 + 20, r.Top + 30));
        Check("clicking a character keeps the popup and focus", Visible && Native.GetForegroundWindow() == _formHandle, true);
        Key('E', false); AltGr(false);
        Check("clicked character is typed", Take(), "è");

        AltGr(true); Hold('E');
        HiddenFromApp(() => Raw(Vk.RMenu, false, default));
        Thread.Sleep(350);
        Check("unseen Alt Gr release closes", Visible, false);
        Check("unseen release types nothing", Take(), "");
        Key('E', false); Tap('E');
        Check("typing is normal afterwards", Take(), "e");

        AltGr(true); Hold('E');
        Form other = _form.Invoke(() => { var f = new Form { Text = "Other", Size = new Size(200, 100), TopMost = true }; f.Show(); f.Activate(); return f; });
        Thread.Sleep(250);
        Check("switching window closes", Visible, false);
        _form.Invoke(() => { other.Close(); _form.Activate(); _box.Focus(); });
        Thread.Sleep(200);
        Key('E', false); AltGr(false); Take();

        // Changing the settings file while running, and the time limit
        string original = File.ReadAllText(Settings);
        try
        {
            File.WriteAllText(Settings, original.Replace("DismissAfterSeconds = 10", "DismissAfterSeconds = 2").Replace("e = é", "e = ⓔ é"));
            Thread.Sleep(900);
            AltGr(true); Hold('E'); Key('E', false);
            Thread.Sleep(900);
            Check("still open before the time limit", Visible, true);
            Thread.Sleep(1500);
            Check("closes at the time limit", Visible, false);
            AltGr(false);
            Check("time limit types nothing", Take(), "");
            AltGr(true); Hold('E'); Key('E', false); AltGr(false);
            Check("edited characters are picked up", Take(), "ⓔ");
        }
        finally { File.WriteAllText(Settings, original); }

        Check("no modifier left down", new[] { Vk.LControl, Vk.RControl, Vk.LShift, Vk.LMenu, Vk.RMenu }.Any(Native.IsDown), false);
        Check("app still running", FindWindowW(null, "Alt Gr Accents") != IntPtr.Zero, true);
    }

    /// <summary>
    /// Mimics a key release the app never hears about (lock screen, UAC prompt): the newest hook runs first,
    /// and by not calling the next one it keeps the event from the app while Windows still processes it.
    /// </summary>
    static void HiddenFromApp(Action action)
    {
        Native.HookProc quiet = (_, _, _) => IntPtr.Zero;
        IntPtr hook = _form.Invoke(() => Native.SetWindowsHookExW(Native.WhKeyboardLl, quiet, Native.GetModuleHandleW(null), 0));
        action();
        Thread.Sleep(50);
        _form.Invoke(() => Native.UnhookWindowsHookEx(hook));
        GC.KeepAlive(quiet);
    }

    static bool Visible => IsWindowVisible(_popup);

    static void Raw(uint vk, bool down, UIntPtr tag)
    {
        uint scan = vk switch { Vk.LControl => 0x1D, Vk.RMenu => 0x38, Vk.LShift => 0x2A, _ => 0 };
        Native.Send([Stroke.Key(vk, down, scan, vk == Vk.RMenu)], tag);
    }

    static void Key(uint vk, bool down)
    {
        if (Native.GetForegroundWindow() != _formHandle) throw new FocusLost();
        Raw(vk, down, default);
        Thread.Sleep(15);
    }

    static void Tap(uint vk) { Key(vk, true); Key(vk, false); Thread.Sleep(20); }
    static void AltGr(bool down) => Key(Vk.RMenu, down);
    static void Hold(uint vk) { Key(vk, true); Thread.Sleep(650); }

    static void Click(Point p)
    {
        SetCursorPos(p.X, p.Y);
        Thread.Sleep(60);
        mouse_event(2, 0, 0, 0, default);
        mouse_event(4, 0, 0, 0, default);
        Thread.Sleep(150);
    }

    static string Take()
    {
        Thread.Sleep(100);
        return _form.Invoke(() => { string t = _box.Text; _box.Clear(); return t; });
    }

    static void Shot(string folder, string name)
    {
        Thread.Sleep(100);
        if (!Visible || !Native.GetWindowRect(_popup, out var r)) return;
        using var bitmap = new Bitmap(r.Right - r.Left, r.Bottom - r.Top);
        using (Graphics g = Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bitmap.Size);
        bitmap.Save(Path.Combine(folder, name));
    }

    static void Check(string name, object? actual, object? expected)
    {
        if (Equals(actual, expected)) { _passed++; Log.Clear(); return; }
        _failed++;
        Console.WriteLine($"FAIL  {name}: expected [{expected}], got [{actual}]; keys seen: {string.Join(" ", Log.ToArray())}");
        Log.Clear();
    }
}
