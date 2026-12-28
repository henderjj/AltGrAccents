static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        return args is ["--live", var exe, var shots] ? LiveTest.Run(exe, shots) : EngineTests.Run();
    }
}
