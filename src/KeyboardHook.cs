using System.ComponentModel;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace AltGrAccents;

/// <summary>
/// Runs the engine on its own thread. Windows drops keyboard hooks that respond slowly, so nothing
/// the popup or tray menu does is allowed to hold this thread up.
/// </summary>
sealed class KeyboardHook : IEngineHost, IDisposable
{
    // Marks our own key presses so we don't react to them.
    static readonly UIntPtr OurTag = 0x41474143;

    readonly KeyEngine _engine;
    readonly Action<PopupState?> _showPopup;
    readonly IntPtr _popupWindow;
    readonly Native.HookProc _keyProc, _mouseProc; // Fields, so they aren't garbage collected while Windows holds them.
    readonly Thread _thread;
    readonly ManualResetEventSlim _started = new();
    Exception? _startError;
    SynchronizationContext _context = null!;
    Timer _holdTimer = null!, _watchdog = null!;
    IntPtr _keyHook, _mouseHook;
    CharacterMap _map;
    bool _paused;

    public KeyboardHook(CharacterMap map, IntPtr popupWindow, Action<PopupState?> showPopup)
    {
        _map = map;
        _popupWindow = popupWindow;
        _showPopup = showPopup;
        _engine = new KeyEngine(this);
        _keyProc = OnKeyboard;
        _mouseProc = OnMouse;
        _thread = new Thread(Run) { IsBackground = true, Name = "Keyboard hook", Priority = ThreadPriority.Highest };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _started.Wait();
        if (_startError is not null) throw _startError;
    }

    void Run()
    {
        try
        {
            _context = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_context);
            _holdTimer = new Timer();
            _holdTimer.Tick += (_, _) => _engine.OnHoldElapsed(Now);
            _watchdog = new Timer { Interval = 50 };
            _watchdog.Tick += (_, _) => _engine.OnWatchdog(Now);
            ApplySettings();
            InstallKeyHook();
        }
        catch (Exception ex) { _startError = ex; return; }
        finally { _started.Set(); }

        Application.Run();
        RemoveMouseHook();
        Native.UnhookWindowsHookEx(_keyHook);
    }

    static uint Now => (uint)Environment.TickCount;

    void InstallKeyHook()
    {
        IntPtr hook = Native.SetWindowsHookExW(Native.WhKeyboardLl, _keyProc, Native.GetModuleHandleW(null), 0);
        if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (_keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyHook);
        _keyHook = hook;
    }

    void ApplySettings()
    {
        _holdTimer.Interval = _map.HoldMs;
        _engine.DismissAfterMs = (uint)_map.DismissAfterSeconds * 1000;
    }

    // Called from the UI thread; the work happens on the hook thread.
    public void SetMap(CharacterMap map) => _context.Post(_ => { _engine.Cancel(); _map = map; ApplySettings(); }, null);
    public void SetPaused(bool paused) => _context.Post(_ => { _engine.Reset(); _paused = paused; }, null);
    public void Select(int index) => _context.Post(_ => _engine.Select(index), null);
    public void Dismiss() => _context.Post(_ => _engine.Cancel(), null);

    /// <summary>Starts afresh after sleep or the lock screen, where key releases go unseen and hooks can be dropped.</summary>
    public void Restart() => _context.Post(_ =>
    {
        _engine.Reset();
        try { InstallKeyHook(); } catch (Win32Exception) { } // The existing hook stays in place.
    }, null);

    public void Dispose()
    {
        _context.Post(_ => { _engine.Reset(); Application.ExitThread(); }, null);
        _thread.Join(2000);
    }

    IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && !_paused)
        {
            var k = Marshal.PtrToStructure<Native.KbdLlHook>(lParam);
            if (k.Extra != OurTag)
            {
                bool down = wParam is Native.WmKeyDown or Native.WmSysKeyDown;
                try
                {
                    if (_engine.OnKey(new KeyEvent(k.Vk, k.Scan, (k.Flags & 1) != 0, down, k.Time))) return 1;
                }
                catch (Exception) { _engine.Reset(); } // Never let a fault here block the keyboard.
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && wParam is Native.WmLButtonDown or Native.WmRButtonDown or Native.WmMButtonDown or Native.WmXButtonDown)
        {
            Point p = Marshal.PtrToStructure<Native.MsLlHook>(lParam).Pt;
            bool inside = Native.GetWindowRect(_popupWindow, out var r)
                && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
            if (!inside) Dismiss();
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    void RemoveMouseHook()
    {
        if (_mouseHook == IntPtr.Zero) return;
        Native.UnhookWindowsHookEx(_mouseHook);
        _mouseHook = IntPtr.Zero;
    }

    bool IEngineHost.IsDown(uint vk) => Native.IsDown(vk);
    bool IEngineHost.IsCapsLockOn() => Native.IsToggled(Vk.CapsLock);
    IntPtr IEngineHost.ForegroundWindow() => Native.GetForegroundWindow();
    void IEngineHost.SetHoldTimer(bool running) => _holdTimer.Enabled = running;
    void IEngineHost.Send(params Stroke[] strokes) => Native.Send(strokes, OurTag);

    IReadOnlyList<string>? IEngineHost.Lookup(uint vk, bool shift, bool capsLock) =>
        _map.Lookup(vk, shift, capsLock, Native.ForegroundLayout(), Native.VkKeyScanExW);

    void IEngineHost.ShowPopup(PopupState? state)
    {
        // The watchdog and the click-outside check only run while the popup is up.
        _watchdog.Enabled = state is not null;
        if (state is null) RemoveMouseHook();
        else if (_mouseHook == IntPtr.Zero)
            _mouseHook = Native.SetWindowsHookExW(Native.WhMouseLl, _mouseProc, Native.GetModuleHandleW(null), 0);
        _showPopup(state);
    }
}
