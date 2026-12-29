using System.Drawing.Drawing2D;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace AltGrAccents;

/// <summary>The strip of characters above the system tray. It never takes focus from the app being typed in.</summary>
sealed class PopupForm : Form
{
    const string Hint = "Release Alt Gr to insert   ·   Esc to cancel";

    // The installer broadcasts this to close the program before replacing or removing it.
    static readonly uint QuitMessage = Native.RegisterWindowMessageW("AltGrAccents.Quit");

    readonly Timer _guard = new() { Interval = 100 };
    PopupState? _state;
    Rectangle[] _cells = [];
    Rectangle _closeButton, _hintArea;
    Font? _glyphFont, _smallFont;
    int _fontDpi;
    int _guardMisses;
    Color _back, _text, _dim, _cell, _accent, _accentText;

    public event Action<int>? ItemClicked;
    public event Action? DismissClicked;
    public event Action? QuitRequested;

    public PopupForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "Alt Gr Accents";
        _guard.Tick += OnGuard;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            // The tool window style keeps this off the taskbar. ShowInTaskbar = false would too, but it gives the window
            // a hidden owner, and Windows doesn't deliver broadcasts such as QuitMessage to hidden, owned windows.
            const int topmost = 0x8, toolWindow = 0x80, noActivate = 0x08000000, taskbarButton = 0x40000;
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= topmost | toolWindow | noActivate;
            cp.ExStyle &= ~taskbarButton;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const int cornerPreference = 33;
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, cornerPreference, ref round, sizeof(int));
    }

    protected override void WndProc(ref Message m)
    {
        const int mouseActivate = 0x21, noActivate = 3;
        if (m.Msg == mouseActivate) { m.Result = noActivate; return; }
        // Closing this window alone would leave the program running without a popup, so treat both as "exit".
        const int close = 0x10;
        if (m.Msg == close || (QuitMessage != 0 && m.Msg == (int)QuitMessage)) { QuitRequested?.Invoke(); return; }
        base.WndProc(ref m);
    }

    public void Display(PopupState? state)
    {
        _state = state;
        if (state is null) { HidePopup(); return; }

        if (!Visible) PickColours();
        Arrange(state.Items);
        if (!Visible)
        {
            _guardMisses = 0;
            _guard.Start();
            Show();
        }
        const uint noSizeMoveActivate = 0x1 | 0x2 | 0x10;
        Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, noSizeMoveActivate); // Back above other topmost windows.
        Invalidate();
    }

    void HidePopup()
    {
        _guard.Stop();
        Hide();
    }

    /// <summary>
    /// Second line of defence, independent of the keyboard hook: if Alt Gr isn't physically down
    /// the popup has no business being visible, whatever anything else thinks.
    /// </summary>
    void OnGuard(object? sender, EventArgs e)
    {
        _guardMisses = Native.IsDown(Vk.RMenu) ? 0 : _guardMisses + 1;
        if (_guardMisses < 2) return;
        HidePopup();
        DismissClicked?.Invoke();
    }

    void Arrange(IReadOnlyList<string> items)
    {
        Rectangle area = Screen.PrimaryScreen!.WorkingArea;
        if (!Visible) Location = area.Location; // Adopt the primary screen's scaling before measuring.
        int S(int size) => size * DeviceDpi / 96;

        if (_fontDpi != DeviceDpi)
        {
            _glyphFont?.Dispose();
            _smallFont?.Dispose();
            _glyphFont = new Font("Segoe UI", S(24), GraphicsUnit.Pixel);
            _smallFont = new Font("Segoe UI", S(12), GraphicsUnit.Pixel);
            _fontDpi = DeviceDpi;
        }

        int pad = S(10), gap = S(4), footer = S(24);
        int cellW = S(44), cellH = S(58);
        foreach (string item in items)
            cellW = Math.Max(cellW, TextRenderer.MeasureText(item, _glyphFont, Size.Empty, TextFormatFlags.NoPrefix).Width + S(8));

        int columns = Math.Min(items.Count, KeyEngine.Columns);
        int rows = (items.Count + KeyEngine.Columns - 1) / KeyEngine.Columns;
        int hintW = TextRenderer.MeasureText(Hint, _smallFont).Width;
        int inner = Math.Max(columns * (cellW + gap) - gap, hintW + gap + footer);
        var size = new Size(inner + 2 * pad, pad + rows * (cellH + gap) + footer + pad / 2);

        _cells = new Rectangle[items.Count];
        for (int i = 0; i < items.Count; i++)
            _cells[i] = new Rectangle(pad + i % KeyEngine.Columns * (cellW + gap), pad + i / KeyEngine.Columns * (cellH + gap), cellW, cellH);

        int footerTop = pad + rows * (cellH + gap);
        _hintArea = new Rectangle(pad, footerTop, inner - footer, footer);
        _closeButton = new Rectangle(pad + inner - footer, footerTop, footer, footer);
        Bounds = new Rectangle(area.Right - size.Width - S(12), area.Bottom - size.Height - S(12), size.Width, size.Height);
    }

    void PickColours()
    {
        bool light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is 1;
        (_back, _cell, _text, _dim, _accent, _accentText) = light
            ? (Color.FromArgb(243, 243, 243), Color.White, Color.FromArgb(26, 26, 26), Color.FromArgb(95, 95, 95), Color.FromArgb(0, 95, 184), Color.White)
            : (Color.FromArgb(32, 32, 32), Color.FromArgb(50, 50, 50), Color.White, Color.FromArgb(180, 180, 180), Color.FromArgb(96, 205, 255), Color.Black);
        BackColor = _back;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_state is not { } state) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        for (int i = 0; i < _cells.Length; i++)
        {
            Rectangle r = _cells[i];
            bool selected = i == state.Selected;
            using (var path = Rounded(r, r.Height / 10))
            using (var brush = new SolidBrush(selected ? _accent : _cell))
                g.FillPath(brush, path);

            int numberHeight = r.Height / 3;
            var glyphArea = new Rectangle(r.X, r.Y, r.Width, r.Height - numberHeight + numberHeight / 4);
            TextRenderer.DrawText(g, state.Items[i], _glyphFont, glyphArea, selected ? _accentText : _text, centred);
            if (i < 10)
            {
                var numberArea = new Rectangle(r.X, r.Bottom - numberHeight, r.Width, numberHeight);
                TextRenderer.DrawText(g, ((i + 1) % 10).ToString(), _smallFont, numberArea, selected ? _accentText : _dim, centred);
            }
        }
        TextRenderer.DrawText(g, Hint, _smallFont, _hintArea, _dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "✕", _smallFont, _closeButton, _dim, centred);
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        int d = Math.Max(2, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int hit = e.Button == MouseButtons.Left ? Array.FindIndex(_cells, c => c.Contains(e.Location)) : -1;
        if (hit >= 0) ItemClicked?.Invoke(hit);
        else if (e.Button != MouseButtons.Left || _closeButton.Contains(e.Location)) DismissClicked?.Invoke();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _guard.Dispose(); _glyphFont?.Dispose(); _smallFont?.Dispose(); }
        base.Dispose(disposing);
    }
}
