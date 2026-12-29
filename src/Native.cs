using System.Runtime.InteropServices;

namespace AltGrAccents;

static class Native
{
    public const int WhKeyboardLl = 13, WhMouseLl = 14;
    public const int WmKeyDown = 0x100, WmSysKeyDown = 0x104;
    public const int WmLButtonDown = 0x201, WmRButtonDown = 0x204, WmMButtonDown = 0x207, WmXButtonDown = 0x20B;

    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct KbdLlHook { public uint Vk, Scan, Flags, Time; public UIntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MsLlHook { public Point Pt; public uint MouseData, Flags, Time; public UIntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeybdInput { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public KeybdInput Key;
        [FieldOffset(0)] public MouseInput Mouse; // Only here to give the union its correct size.
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Type; public InputUnion U; }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookExW(int id, HookProc proc, IntPtr module, uint threadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern short VkKeyScanExW(char c, IntPtr layout);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);

    public static bool IsDown(uint vk) => GetAsyncKeyState((int)vk) < 0;
    public static bool IsToggled(uint vk) => (GetKeyState((int)vk) & 1) != 0;
    public static IntPtr ForegroundLayout() => GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));

    public static void Send(IEnumerable<Stroke> strokes, UIntPtr tag)
    {
        const uint extendedKey = 1, keyUp = 2, unicode = 4;
        var inputs = new List<Input>();
        void Add(ushort vk, ushort scan, uint flags) =>
            inputs.Add(new Input { Type = 1, U = new InputUnion { Key = new KeybdInput { Vk = vk, Scan = scan, Flags = flags, Extra = tag } } });

        foreach (Stroke s in strokes)
        {
            if (s.Text is null)
                Add((ushort)s.Vk, (ushort)s.Scan, (s.Extended ? extendedKey : 0) | (s.Down ? 0 : keyUp));
            else
                foreach (char c in s.Text) { Add(0, c, unicode); Add(0, c, unicode | keyUp); }
        }
        SendInput((uint)inputs.Count, [.. inputs], Marshal.SizeOf<Input>());
    }
}
