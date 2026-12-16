namespace BetterExplorer;

sealed class Settings
{
    public bool Dark = true;
    public bool ShowHidden = false;
    public bool Preview = true;
    public int View = 1; // System.Windows.Forms.View.Details
    public int W = 1280, H = 800;

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BetterExplorer", "settings.txt");

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                switch (k)
                {
                    case "dark": s.Dark = v == "1"; break;
                    case "hidden": s.ShowHidden = v == "1"; break;
                    case "preview": s.Preview = v == "1"; break;
                    case "view": int.TryParse(v, out s.View); break;
                    case "w": int.TryParse(v, out s.W); break;
                    case "h": int.TryParse(v, out s.H); break;
                }
            }
        }
        catch { }
        if (s.W < 600) s.W = 1280;
        if (s.H < 400) s.H = 800;
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, new[]
            {
                "dark=" + (Dark ? 1 : 0),
                "hidden=" + (ShowHidden ? 1 : 0),
                "preview=" + (Preview ? 1 : 0),
                "view=" + View,
                "w=" + W,
                "h=" + H,
            });
        }
        catch { }
    }
}
