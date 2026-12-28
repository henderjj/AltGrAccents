namespace AltGrAccents;

/// <summary>One physical key event as seen by the keyboard hook.</summary>
readonly record struct KeyEvent(uint Vk, uint Scan, bool Extended, bool Down, uint Time);

/// <summary>What the popup should show. Null (no state) means hidden.</summary>
sealed record PopupState(IReadOnlyList<string> Items, int Selected);

/// <summary>One thing to send to the focused app: a key going down or up, or a piece of text.</summary>
readonly record struct Stroke(uint Vk, uint Scan, bool Extended, bool Down, string? Text = null)
{
    public static Stroke Key(uint vk, bool down, uint scan = 0, bool extended = false) => new(vk, scan, extended, down);
    public static Stroke Type(string text) => new(0, 0, false, true, text);
}

/// <summary>Everything the engine needs from Windows. Faked in the tests.</summary>
interface IEngineHost
{
    bool IsDown(uint vk);
    bool IsCapsLockOn();
    IReadOnlyList<string>? Lookup(uint vk, bool shift, bool capsLock);
    IntPtr ForegroundWindow();
    void SetHoldTimer(bool running);
    void Send(params Stroke[] strokes);
    void ShowPopup(PopupState? state);
}

/// <summary>
/// Decides what each key press means. Contains no Windows calls, so it can be tested directly.
///
/// Idle    -> Alt Gr + a listed key goes down -> Waiting (the key is held back from the app)
/// Waiting -> key released early              -> the normal Alt Gr character is typed, Idle
///         -> hold time passes                -> Open (popup visible)
/// Open    -> Alt Gr released                 -> the highlighted character is typed, Idle
///         -> anything that dismisses         -> Idle, nothing typed
///
/// Modifier releases are never held back, so Ctrl/Alt can't get stuck down.
/// </summary>
sealed class KeyEngine(IEngineHost host)
{
    enum Mode { Idle, Waiting, Open }

    public const int Columns = 10;

    // Windows marks the Ctrl press it invents for Alt Gr with this scan code.
    const uint AltGrCtrlScan = 0x21D;

    // Longest possible gap between two auto-repeats of a held key (the slowest Windows setting is about 1 s).
    const uint RepeatGapMs = 1200;

    // An unassigned key. Pressing it before Alt goes up stops apps treating a lone Alt tap as "open the menu bar".
    const uint MaskVk = 0xE8;

    Mode _mode;
    bool _altGr;
    bool _altGrHasCtrl;
    bool _needMask;
    KeyEvent _baseKey;
    bool _shift;
    IReadOnlyList<string> _items = [];
    int _selected;
    IntPtr _window;
    uint _lastActivity;

    // Keys currently held, by whether the app was told about them. Value = time of the last press or repeat.
    readonly Dictionary<uint, uint> _heldBack = [];
    readonly Dictionary<uint, uint> _passedOn = [];

    public uint DismissAfterMs { get; set; } = 10_000;

    public bool IsOpen => _mode == Mode.Open;

    /// <summary>Returns true if the key must be kept from the focused app.</summary>
    public bool OnKey(KeyEvent e)
    {
        if (e.Vk == Vk.LControl && e.Scan == AltGrCtrlScan)
        {
            if (e.Down) _altGrHasCtrl = true;
            else { ReleaseAltGr(); _altGrHasCtrl = false; }
            return false;
        }
        if (e.Vk == Vk.RMenu)
        {
            if (!e.Down) ReleaseAltGr();
            else if (!_altGr) { _altGr = true; _needMask = false; }
            return false;
        }
        if (e.Vk is Vk.LShift or Vk.RShift or Vk.Shift)
        {
            if (e.Down && _mode == Mode.Open && !host.IsDown(e.Vk)) ToggleCase(e.Time);
            return false;
        }
        if (IsOtherModifier(e.Vk))
        {
            if (e.Down) DropWhateverIsPending();
            return false;
        }
        return e.Down ? OnDown(e) : OnUp(e);
    }

    bool OnDown(KeyEvent e)
    {
        if (IsRepeat(_heldBack, e))
        {
            if (_mode == Mode.Open && IsArrow(e.Vk)) OnOpenKey(e);
            return true;
        }
        if (IsRepeat(_passedOn, e)) return false;
        _heldBack.Remove(e.Vk);

        // Alt Gr may have been released where we couldn't see it (lock screen, UAC prompt, admin window).
        if (_altGr && !host.IsDown(Vk.RMenu)) ForgetAltGr();

        if (_mode == Mode.Open)
        {
            _heldBack[e.Vk] = e.Time;
            OnOpenKey(e);
            return true;
        }

        // A second key arrived before the hold time: that's normal fast typing, so the first was a tap.
        if (_mode == Mode.Waiting) TypeNormally();

        if (_altGr && !OtherModifierHeld())
        {
            bool shift = ShiftHeld();
            if (host.Lookup(e.Vk, shift, host.IsCapsLockOn()) is { Count: > 0 } items)
            {
                _mode = Mode.Waiting;
                _baseKey = e;
                _shift = shift;
                _items = items;
                _needMask = true;
                _heldBack[e.Vk] = e.Time;
                host.SetHoldTimer(true);
                return true;
            }
        }
        _passedOn[e.Vk] = e.Time;
        return false;
    }

    bool OnUp(KeyEvent e)
    {
        _passedOn.Remove(e.Vk);
        if (!_heldBack.Remove(e.Vk)) return false;
        if (_mode == Mode.Waiting && e.Vk == _baseKey.Vk) TypeNormally();
        return true;
    }

    void OnOpenKey(KeyEvent e)
    {
        _lastActivity = e.Time;
        int n = _items.Count;
        if (e.Vk == _baseKey.Vk || e.Vk == Vk.Space || e.Vk == Vk.Right) Select((_selected + 1) % n);
        else if (e.Vk == Vk.Left) Select((_selected + n - 1) % n);
        else if (e.Vk == Vk.Down) Select(_selected + Columns);
        else if (e.Vk == Vk.Up) Select(_selected - Columns);
        else if (e.Vk == Vk.Return) { } // Already highlighted; letting go of Alt Gr inserts it.
        else if (DigitIndex(e.Vk) is int i) Select(i);
        else Cancel();
    }

    /// <summary>Highlights an item. Out-of-range positions are ignored.</summary>
    public void Select(int index)
    {
        if (_mode != Mode.Open || index < 0 || index >= _items.Count) return;
        _selected = index;
        host.ShowPopup(new PopupState(_items, _selected));
    }

    public void OnHoldElapsed(uint now)
    {
        host.SetHoldTimer(false);
        if (_mode != Mode.Waiting) return;
        if (!host.IsDown(Vk.RMenu)) { ForgetAltGr(); return; }
        _mode = Mode.Open;
        _selected = 0;
        _window = host.ForegroundWindow();
        _lastActivity = now;
        host.ShowPopup(new PopupState(_items, _selected));
    }

    /// <summary>Runs a few times a second while the popup is open and closes it if it has no reason to be there.</summary>
    public void OnWatchdog(uint now)
    {
        if (_mode != Mode.Open) return;
        if (!host.IsDown(Vk.RMenu)) ForgetAltGr();
        else if (host.ForegroundWindow() != _window || now - _lastActivity > DismissAfterMs) Cancel();
    }

    /// <summary>Closes the popup (or abandons a hold in progress) without typing anything.</summary>
    public void Cancel()
    {
        if (_mode == Mode.Waiting) host.SetHoldTimer(false);
        _mode = Mode.Idle;
        host.ShowPopup(null);
    }

    public void Reset()
    {
        ForgetAltGr();
        _heldBack.Clear();
        _passedOn.Clear();
    }

    void ForgetAltGr()
    {
        Cancel();
        _altGr = _altGrHasCtrl = _needMask = false;
    }

    void ReleaseAltGr()
    {
        if (!_altGr) return;
        _altGr = false;

        if (_mode == Mode.Waiting) TypeNormally();
        else if (_mode == Mode.Open)
        {
            string text = _items[_selected];
            Cancel();
            // Lift Alt Gr first so the app sees plain text rather than a Ctrl+Alt shortcut.
            var strokes = new List<Stroke> { Stroke.Key(MaskVk, true), Stroke.Key(MaskVk, false) };
            if (_altGrHasCtrl) strokes.Add(Stroke.Key(Vk.LControl, false, 0x1D));
            strokes.Add(Stroke.Key(Vk.RMenu, false, 0x38, true));
            strokes.Add(Stroke.Type(text));
            host.Send([.. strokes]);
        }
        else if (_needMask) host.Send(Stroke.Key(MaskVk, true), Stroke.Key(MaskVk, false));
        _needMask = false;
    }

    /// <summary>Replays the held-back key so the app gets whatever the keyboard layout normally gives.</summary>
    void TypeNormally()
    {
        host.SetHoldTimer(false);
        _mode = Mode.Idle;
        _needMask = false;

        // Shift may have changed since the key went down; replay with the Shift state from that moment.
        var before = new List<Stroke>();
        var after = new List<Stroke>();
        if (_shift && !ShiftHeld())
        {
            before.Add(Stroke.Key(Vk.LShift, true, 0x2A));
            after.Add(Stroke.Key(Vk.LShift, false, 0x2A));
        }
        else if (!_shift)
        {
            foreach (var (vk, scan) in new[] { (Vk.LShift, 0x2Au), (Vk.RShift, 0x36u) })
            {
                if (!host.IsDown(vk)) continue;
                before.Add(Stroke.Key(vk, false, scan));
                after.Add(Stroke.Key(vk, true, scan));
            }
        }
        host.Send([
            .. before,
            Stroke.Key(_baseKey.Vk, true, _baseKey.Scan, _baseKey.Extended),
            Stroke.Key(_baseKey.Vk, false, _baseKey.Scan, _baseKey.Extended),
            .. after]);
    }

    void DropWhateverIsPending()
    {
        if (_mode == Mode.Waiting) TypeNormally();
        else if (_mode == Mode.Open) Cancel();
    }

    void ToggleCase(uint now)
    {
        _lastActivity = now;
        if (host.Lookup(_baseKey.Vk, !_shift, host.IsCapsLockOn()) is not { Count: > 0 } items) return;
        _shift = !_shift;
        _items = items;
        Select(Math.Min(_selected, items.Count - 1));
    }

    bool ShiftHeld() => host.IsDown(Vk.LShift) || host.IsDown(Vk.RShift);

    bool OtherModifierHeld() =>
        host.IsDown(Vk.RControl) || (host.IsDown(Vk.LControl) && !_altGrHasCtrl) ||
        host.IsDown(Vk.LMenu) || host.IsDown(Vk.LWin) || host.IsDown(Vk.RWin);

    static bool IsOtherModifier(uint vk) =>
        vk is Vk.LControl or Vk.RControl or Vk.LMenu or Vk.LWin or Vk.RWin or Vk.CapsLock;

    static bool IsArrow(uint vk) => vk is Vk.Left or Vk.Right or Vk.Up or Vk.Down;

    static bool IsRepeat(Dictionary<uint, uint> held, KeyEvent e)
    {
        if (!held.TryGetValue(e.Vk, out uint last)) return false;
        if (e.Time - last > RepeatGapMs) { held.Remove(e.Vk); return false; }
        held[e.Vk] = e.Time;
        return true;
    }

    /// <summary>1-9 pick items 1-9 and 0 picks the tenth, on the main row or the number pad.</summary>
    static int? DigitIndex(uint vk) => vk switch
    {
        0x30 or 0x60 => 9,
        > 0x30 and <= 0x39 => (int)(vk - 0x31),
        > 0x60 and <= 0x69 => (int)(vk - 0x61),
        _ => null
    };
}

static class Vk
{
    public const uint Return = 0x0D, Shift = 0x10, CapsLock = 0x14, Escape = 0x1B, Space = 0x20;
    public const uint Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28;
    public const uint LWin = 0x5B, RWin = 0x5C;
    public const uint LShift = 0xA0, RShift = 0xA1, LControl = 0xA2, RControl = 0xA3, LMenu = 0xA4, RMenu = 0xA5;
}
