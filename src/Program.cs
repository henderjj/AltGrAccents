namespace AltGrAccents;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, @"Local\AltGrAccents", out bool first);
        if (!first)
        {
            MessageBox.Show("Alt Gr Accents is already running. Look for its é icon in the system tray (it may be behind the ^ arrow).",
                "Alt Gr Accents", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
