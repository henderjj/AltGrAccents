using AltGrAccents;

/// <summary>Simulates a UK keyboard in memory: keeps key state, a clock, and what the focused app would have received.</summary>
sealed class FakeKeyboard : IEngineHost
{
    readonly HashSet<uint> _down = [];
    readonly CharacterMap _map;
    public readonly KeyEngine Engine;
    public readonly List<string> Sent = [];   // What the app sees, e.g. "E↓", "E↑", "'é'"
    public PopupState? Popup;
    public bool HoldTimer, Caps;
    public uint Clock = 5000;
    public IntPtr Window = 1;
    public bool UkAltGr = true;

    public FakeKeyboard(CharacterMap map) { _map = map; Engine = new KeyEngine(this); }

    public bool IsDown(uint vk) => _down.Contains(vk);
    public bool IsCapsLockOn() => Caps;
    public IntPtr ForegroundWindow() => Window;
    public void SetHoldTimer(bool running) => HoldTimer = running;
    public void ShowPopup(PopupState? state) => Popup = state;
    public IReadOnlyList<string>? Lookup(uint vk, bool shift, bool caps) => _map.Lookup(vk, shift, caps, 0, FindKey);

    static short FindKey(char c, IntPtr _) => c switch
    {
        >= 'a' and <= 'z' => (short)(c - 32),
        >= 'A' and <= 'Z' => (short)(c | 0x100),
        >= '0' and <= '9' => (short)c,
        '/' => 0xBF, '?' => 0x1BF,
        _ => -1
    };

    public void Send(params Stroke[] strokes)
    {
        foreach (Stroke s in strokes)
        {
            if (s.Text is not null) { Sent.Add($"'{s.Text}'"); continue; }
            Track(s.Vk, s.Down);
        }
    }

    void Track(uint vk, bool down)
    {
        if (down) _down.Add(vk); else _down.Remove(vk);
        if (vk != 0xE8) Sent.Add(Name(vk) + (down ? "↓" : "↑"));
    }

    static string Name(uint vk) => vk switch
    {
        Vk.LControl => "Ctrl", Vk.RMenu => "AltGr", Vk.LShift => "Shift", _ => ((char)vk).ToString()
    };

    void Event(uint vk, bool down, uint scan = 0)
    {
        Clock += 5;
        if (!Engine.OnKey(new KeyEvent(vk, scan, false, down, Clock))) Track(vk, down);
    }

    public void Down(uint vk) => Event(vk, true);
    public void Up(uint vk) => Event(vk, false);
    public void Tap(uint vk) { Down(vk); Up(vk); }
    public void AltGrDown() { if (UkAltGr) Event(Vk.LControl, true, 0x21D); Down(Vk.RMenu); }
    public void AltGrUp() { if (UkAltGr) Event(Vk.LControl, false, 0x21D); Up(Vk.RMenu); }
    /// <summary>Alt Gr let go while we couldn't see it.</summary>
    public void LoseAltGr() { _down.Remove(Vk.RMenu); _down.Remove(Vk.LControl); }

    public void Hold(uint vk) { Down(vk); Clock += 400; if (HoldTimer) Engine.OnHoldElapsed(Clock); }
    public void Watchdog() => Engine.OnWatchdog(Clock);

    public string Text => string.Concat(Sent.Where(s => s[0] == '\'').Select(s => s.Trim('\'')));
    public string Keys => string.Join(" ", Sent);
}

static class EngineTests
{
    static int _failed, _passed;

    static void Check(string name, object? actual, object? expected)
    {
        if (Equals(actual, expected)) { _passed++; return; }
        _failed++;
        Console.WriteLine($"FAIL  {name}\n      expected: {expected ?? "null"}\n      actual:   {actual ?? "null"}");
    }

    public static int Run()
    {
        using var reader = new StreamReader(typeof(EngineTests).Assembly.GetManifestResourceStream("AltGrAccents.txt")!);
        CharacterMap map = CharacterMap.Parse(reader.ReadToEnd());
        FakeKeyboard New() => new(map);

        Check("default file has no problems", string.Join(";", map.Problems), "");

        var k = New();
        k.Tap('E');
        Check("plain typing is untouched", k.Keys, "E↓ E↑");

        k = New(); k.AltGrDown(); k.Tap('E'); k.AltGrUp();
        Check("quick tap gives the normal Alt Gr key", k.Keys, "Ctrl↓ AltGr↓ E↓ E↑ Ctrl↑ AltGr↑");

        k = New(); k.AltGrDown(); k.Down('E'); k.AltGrUp(); k.Up('E');
        Check("tap where Alt Gr is let go first", k.Keys, "Ctrl↓ AltGr↓ E↓ E↑ Ctrl↑ AltGr↑");

        k = New(); k.AltGrDown(); k.Down('E'); k.Down('A'); k.Up('E'); k.Up('A'); k.AltGrUp();
        Check("fast overlapping taps stay in order", k.Keys, "Ctrl↓ AltGr↓ E↓ E↑ A↓ A↑ Ctrl↑ AltGr↑");

        k = New(); k.AltGrDown(); k.Hold('E');
        Check("hold opens popup", k.Popup?.Items[0], "é");
        k.Up('E'); k.AltGrUp();
        Check("release inserts the first item", k.Text, "é");
        Check("popup closed after insert", k.Popup, null);
        Check("Alt Gr is lifted before the text", k.Sent.IndexOf("AltGr↑") < k.Sent.IndexOf("'é'"), true);
        Check("app never sees the held key", k.Sent.Any(s => s[0] == 'E'), false);

        k = New(); k.AltGrDown(); k.Hold('E');
        for (int i = 0; i < 20; i++) { k.Clock += 30; k.Down('E'); }
        Check("auto-repeat doesn't move the highlight", k.Popup?.Selected, 0);
        k.AltGrUp();
        for (int i = 0; i < 20; i++) { k.Clock += 30; k.Down('E'); }
        k.Up('E');
        Check("auto-repeat after insert types nothing extra", k.Text + (k.Sent.Any(s => s[0] == 'E') ? "+E" : ""), "é");
        k.Sent.Clear(); k.Tap('E');
        Check("next plain E works", k.Keys, "E↓ E↑");

        k = New(); k.AltGrDown(); k.Hold('E'); k.Up('E'); k.Tap('E'); k.Tap('E'); k.AltGrUp();
        Check("tapping the key again cycles", k.Text, "ê");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Up('E'); k.Tap('4'); k.AltGrUp();
        Check("number picks", k.Text, "ë");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Up('E'); k.Tap('0'); k.AltGrUp();
        Check("0 picks the tenth", k.Text, "€");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Up('E'); k.Tap(Vk.Left); k.Tap(Vk.Left); k.Tap(Vk.Right); k.AltGrUp();
        Check("arrows move and wrap", k.Text, "η");
        k = new FakeKeyboard(CharacterMap.Parse("a = 1 2 3 4 5 6 7 8 9 10 ª")); k.AltGrDown(); k.Hold('A'); k.Tap(Vk.Down); k.AltGrUp();
        Check("down arrow reaches the second row", k.Text, "ª");
        k = New(); k.AltGrDown(); k.Hold('N'); k.Tap('9'); k.AltGrUp();
        Check("number past the end is ignored", k.Text, "ñ");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Engine.Select(2); k.AltGrUp();
        Check("mouse pick", k.Text, "ê");

        // Dismissing
        k = New(); k.AltGrDown(); k.Hold('E'); k.Tap(Vk.Escape);
        Check("Esc closes", k.Popup, null);
        k.Clock += 30; k.Down('E'); k.Up('E'); k.AltGrUp();
        Check("Esc types nothing and is hidden from the app", k.Keys, "Ctrl↓ AltGr↓ Ctrl↑ AltGr↑");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Tap('Q');
        Check("any other key closes", k.Popup, null);
        k.AltGrUp();
        Check("and types nothing", k.Keys, "Ctrl↓ AltGr↓ Ctrl↑ AltGr↑");
        k = New(); k.AltGrDown(); k.Hold('E'); k.LoseAltGr(); k.Watchdog();
        Check("missed Alt Gr release closes", k.Popup, null);
        k.Up('E'); k.Sent.Clear(); k.Hold('E'); k.Up('E');
        Check("typing is normal after a missed release", k.Keys, "E↓ E↑");
        k = New(); k.AltGrDown(); k.LoseAltGr(); k.Sent.Clear(); k.Hold('E');
        Check("missed release before any key: no popup", k.Popup, null);
        Check("...and the letter is typed", k.Keys, "E↓");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Window = 2; k.Watchdog();
        Check("switching window closes", k.Popup, null);
        k = New(); k.AltGrDown(); k.Hold('E'); k.Clock += 9000; k.Watchdog();
        Check("stays open while within the time limit", k.Popup is not null, true);
        k.Clock += 1500; k.Watchdog();
        Check("closes after the time limit", k.Popup, null);
        k.AltGrUp();
        Check("timed-out popup types nothing", k.Text, "");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Down(Vk.LWin);
        Check("Windows key closes", k.Popup, null);
        k = New(); k.AltGrDown(); k.Hold('E'); k.Clock += 5000; k.AltGrUp(); k.Sent.Clear(); k.Down('E');
        Check("a missed key-up doesn't block that key later", k.Keys, "E↓");

        // Capitals
        k = New(); k.Down(Vk.LShift); k.AltGrDown(); k.Hold('E'); k.Up(Vk.LShift); k.Up('E');
        Check("letting go of Shift keeps capitals", k.Popup?.Items[0], "É");
        k.AltGrUp();
        Check("capital inserted", k.Text, "É");
        k = New(); k.AltGrDown(); k.Hold('E'); k.Down(Vk.LShift); k.Down(Vk.LShift); k.Up(Vk.LShift);
        Check("Shift while open switches to capitals once", k.Popup?.Items[0], "É");
        k = New(); k.Caps = true; k.AltGrDown(); k.Hold('E');
        Check("Caps Lock gives capitals", k.Popup?.Items[0], "É");
        k = New(); k.Down(Vk.LShift); k.AltGrDown(); k.Down('E'); k.Up(Vk.LShift); k.Up('E'); k.AltGrUp();
        Check("Shift let go mid-tap still types a capital", k.Keys, "Shift↓ Ctrl↓ AltGr↓ Shift↑ Shift↓ E↓ E↑ Shift↑ Ctrl↑ AltGr↑");
        k = New(); k.AltGrDown(); k.Down('E'); k.Down(Vk.LShift); k.Up('E'); k.AltGrUp();
        Check("Shift pressed early for the next letter", k.Keys, "Ctrl↓ AltGr↓ Shift↓ Shift↑ E↓ E↑ Shift↓ Ctrl↑ AltGr↑");
        k = New(); k.Down(Vk.LShift); k.AltGrDown(); k.Hold(0xBF); k.AltGrUp();
        Check("? gives ¿", k.Text, "¿");
        k = New(); k.Down(Vk.LShift); k.AltGrDown(); k.Hold('S'); k.AltGrUp();
        Check("capital with its own line", k.Text, "ẞ");

        // Leaving other shortcuts alone
        k = New(); k.Down(Vk.LControl); k.UkAltGr = false; k.AltGrDown(); k.Hold('E');
        Check("real Ctrl + Alt + E is left alone", k.Keys, "Ctrl↓ AltGr↓ E↓");
        k = New(); k.AltGrDown(); k.Hold('V');
        Check("keys not in the list are left alone", k.Keys, "Ctrl↓ AltGr↓ V↓");
        k = New(); k.UkAltGr = false; k.AltGrDown(); k.Hold('E'); k.AltGrUp();
        Check("US-style right Alt works too", k.Text, "é");
        k = New(); k.Down('E'); k.AltGrDown(); k.Clock += 30; k.Down('E');
        Check("key already held before Alt Gr isn't hijacked", k.Popup is null && !k.HoldTimer, true);

        // Greek
        string Offered(bool shift) => string.Concat(Enumerable.Range('A', 26).SelectMany(vk => k.Lookup((uint)vk, shift, false) ?? []));
        Check("missing small Greek letters", string.Concat("αβγδεζηθικλμνξπρστυφχψωϵϑϕ".Except(Offered(false))), "");
        Check("missing distinct Greek capitals", string.Concat("ΓΔΘΛΞΠΣΦΨΩ".Except(Offered(true))), "");
        Check("Greek capitals that look Latin", string.Concat("ΑΒΕΖΗΙΚΜΝΟΡΤΥΧ".Intersect(Offered(true) + Offered(false))), "");
        Check("nothing offered twice on one key", string.Concat(Enumerable.Range('A', 26).Where(vk =>
            new[] { false, true }.Any(s => k.Lookup((uint)vk, s, false) is { } l && l.Distinct().Count() != l.Count)).Select(vk => (char)vk)), "");
        k = New(); k.AltGrDown(); k.Hold('A'); k.Tap(Vk.Down); k.AltGrUp();
        Check("hold a, down arrow gives alpha", k.Text, "α");
        k = New(); k.Down(Vk.LShift); k.AltGrDown(); k.Hold('D'); k.Tap('4'); k.AltGrUp();
        Check("capital delta", k.Text, "Δ");

        // Settings file
        var m = CharacterMap.Parse("HoldMilliseconds = 700\n= = ≠\n/ = ÷\n// note\nHoldMilliseconds = lots\noops\nfoo = x");
        Check("hold time read", m.HoldMs, 700);
        Check("bad lines are reported", m.Problems.Count, 3);
        Check("= can be a key", m.Lookup(1, false, false, 0, (c, _) => c == '=' ? (short)1 : (short)-1)?[0], "≠");

        Console.WriteLine($"{_passed} passed, {_failed} failed");
        return _failed;
    }
}
