using System.IO.Pipes;
using System.Text;

namespace BetterNotepad;

static class Program
{
    public static string PipeName => "BetterNotepad_" + Environment.UserName;

    [STAThread]
    static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        // Single instance: a second launch hands its files to the running window and exits.
        using var mutex = new Mutex(true, "BetterNotepad.SingleInstance." + Environment.UserName, out bool first);
        if (!first) { SendToRunning(args); return; }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args));
    }

    static void SendToRunning(string[] args)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            c.Connect(2000);
            using var w = new StreamWriter(c) { AutoFlush = true };
            if (args.Length == 0) w.WriteLine("*");
            foreach (var a in args)
            {
                try { w.WriteLine(Path.GetFullPath(a)); } catch { }
            }
        }
        catch { }
    }
}
