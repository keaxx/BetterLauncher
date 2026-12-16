namespace BetterExplorer;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string start = null;
        if (args.Length > 0 && Directory.Exists(args[0])) start = args[0];
        Application.Run(new MainForm(start));
    }
}
