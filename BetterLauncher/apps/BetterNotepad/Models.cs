using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace BetterNotepad;

static class Paths
{
    public static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BetterNotepad");
    public static readonly string Drafts = Path.Combine(Data, "drafts");
    public static readonly string SessionFile = Path.Combine(Data, "session.json");
    public static readonly string SettingsFile = Path.Combine(Data, "settings.json");
}

static class Native
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr hWnd, string subApp, string subIdList);
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

sealed class Settings
{
    public bool Dark { get; set; } = true;
    public bool Wrap { get; set; } = true;
    public bool Autosave { get; set; } = true;
    public double AutosaveSeconds { get; set; } = 2;
    public bool LineNumbers { get; set; } = true;
    public bool StatusBar { get; set; } = true;
    public bool OnTop { get; set; } = false;
    public string FontName { get; set; } = "Consolas";
    public float FontSize { get; set; } = 11f;
    public float Zoom { get; set; } = 1f;
    public int W { get; set; } = 1100;
    public int H { get; set; } = 750;
    public List<string> Recent { get; set; } = new();

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile));
            if (s != null)
            {
                if (s.W < 500) s.W = 1100;
                if (s.H < 350) s.H = 750;
                if (s.AutosaveSeconds < 0.5) s.AutosaveSeconds = 2;
                s.Recent ??= new();
                return s;
            }
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.Data);
            File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

sealed class SessionDoc
{
    public string Path { get; set; }
    public string Draft { get; set; }
    public bool Dirty { get; set; }
    public string Title { get; set; }
    public string Eol { get; set; }
    public string Enc { get; set; }
    public long DiskTicks { get; set; }
    public int Sel { get; set; }
}

sealed class Session
{
    public List<SessionDoc> Docs { get; set; } = new();
    public int Active { get; set; }
}

/// <summary>One open tab.</summary>
sealed class Doc
{
    public string Path;            // real file, or null for untitled
    public string Title = "Untitled";
    public string DraftFile;       // crash-recovery copy of unsaved text
    public bool Dirty;
    public bool Loading;
    public bool Conflict;          // file changed on disk while we had unsaved edits
    public Encoding Enc = new UTF8Encoding(false);
    public string Eol = "\r\n";
    public DateTime DiskUtc;
    public RichTextBox Editor;
    public ToolStripButton Tab;
}

static class Enc
{
    public static string Key(Encoding e)
    {
        if (e is UTF8Encoding) return e.GetPreamble().Length > 0 ? "utf8bom" : "utf8";
        if (e.CodePage == 1200) return "utf16le";
        if (e.CodePage == 1201) return "utf16be";
        return "ansi";
    }

    public static Encoding FromKey(string k) => k switch
    {
        "utf8bom" => new UTF8Encoding(true),
        "utf16le" => new UnicodeEncoding(false, true),
        "utf16be" => new UnicodeEncoding(true, true),
        "ansi" => Encoding.GetEncoding(1252),
        _ => new UTF8Encoding(false),
    };

    public static string Label(Encoding e) => Key(e) switch
    {
        "utf8bom" => "UTF-8 with BOM",
        "utf16le" => "UTF-16 LE",
        "utf16be" => "UTF-16 BE",
        "ansi" => "ANSI",
        _ => "UTF-8",
    };

    public static byte[] GetBytes(Encoding e, string text)
    {
        var pre = e.GetPreamble();
        var body = e.GetBytes(text);
        if (pre.Length == 0) return body;
        var all = new byte[pre.Length + body.Length];
        Buffer.BlockCopy(pre, 0, all, 0, pre.Length);
        Buffer.BlockCopy(body, 0, all, pre.Length, body.Length);
        return all;
    }

    /// <summary>Reads a file, detecting encoding and line endings. Returned text uses \n only.</summary>
    public static (string text, Encoding enc, string eol) Read(byte[] b)
    {
        Encoding enc; int skip = 0; string text;
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { enc = new UTF8Encoding(true); skip = 3; text = enc.GetString(b, skip, b.Length - skip); }
        else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { enc = new UnicodeEncoding(false, true); skip = 2; text = enc.GetString(b, skip, b.Length - skip); }
        else if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { enc = new UnicodeEncoding(true, true); skip = 2; text = enc.GetString(b, skip, b.Length - skip); }
        else
        {
            try { text = new UTF8Encoding(false, true).GetString(b); enc = new UTF8Encoding(false); }
            catch { enc = Encoding.GetEncoding(1252); text = enc.GetString(b); }
        }
        string eol = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : "\r\n";
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        return (text, enc, eol);
    }
}

static class Gfx
{
    public static GraphicsPath RoundRect(Rectangle r, int rad)
    {
        int d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }
}

sealed class Palette
{
    public Color Frame, Toolbar, Field, Back, Side, Text, Sub, Accent, TabSel, Hot, Down, Border, Menu;
    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    public static Palette Dark() => new Palette
    {
        Frame = C(28, 27, 34), Toolbar = C(43, 42, 51), Field = C(28, 27, 34), Back = C(28, 27, 34),
        Side = C(35, 34, 43), Text = C(251, 251, 254), Sub = C(130, 130, 142), Accent = C(0, 221, 255),
        TabSel = C(66, 65, 77), Hot = C(61, 60, 72), Down = C(82, 82, 94), Border = C(82, 82, 94), Menu = C(43, 42, 51),
    };

    public static Palette Light() => new Palette
    {
        Frame = C(240, 240, 244), Toolbar = C(249, 249, 251), Field = C(255, 255, 255), Back = C(255, 255, 255),
        Side = C(249, 249, 251), Text = C(21, 20, 26), Sub = C(140, 140, 152), Accent = C(0, 97, 224),
        TabSel = C(255, 255, 255), Hot = C(224, 224, 230), Down = C(207, 207, 216), Border = C(207, 207, 216), Menu = C(255, 255, 255),
    };
}

sealed class FxColors : ProfessionalColorTable
{
    readonly Palette p;
    public FxColors(Palette p) { this.p = p; UseSystemColors = false; }
    public override Color ToolStripDropDownBackground => p.Menu;
    public override Color ImageMarginGradientBegin => p.Menu;
    public override Color ImageMarginGradientMiddle => p.Menu;
    public override Color ImageMarginGradientEnd => p.Menu;
    public override Color ImageMarginRevealedGradientBegin => p.Menu;
    public override Color ImageMarginRevealedGradientMiddle => p.Menu;
    public override Color ImageMarginRevealedGradientEnd => p.Menu;
    public override Color MenuBorder => p.Border;
    public override Color MenuItemBorder => p.Hot;
    public override Color MenuItemSelected => p.Hot;
    public override Color MenuItemSelectedGradientBegin => p.Hot;
    public override Color MenuItemSelectedGradientEnd => p.Hot;
    public override Color MenuItemPressedGradientBegin => p.Hot;
    public override Color MenuItemPressedGradientMiddle => p.Hot;
    public override Color MenuItemPressedGradientEnd => p.Hot;
    public override Color MenuStripGradientBegin => p.Toolbar;
    public override Color MenuStripGradientEnd => p.Toolbar;
    public override Color CheckBackground => p.Hot;
    public override Color CheckSelectedBackground => p.Hot;
    public override Color CheckPressedBackground => p.Down;
    public override Color ToolStripGradientBegin => p.Toolbar;
    public override Color ToolStripGradientMiddle => p.Toolbar;
    public override Color ToolStripGradientEnd => p.Toolbar;
    public override Color ToolStripBorder => p.Toolbar;
    public override Color ToolStripContentPanelGradientBegin => p.Toolbar;
    public override Color ToolStripContentPanelGradientEnd => p.Toolbar;
    public override Color ToolStripPanelGradientBegin => p.Toolbar;
    public override Color ToolStripPanelGradientEnd => p.Toolbar;
    public override Color OverflowButtonGradientBegin => p.Toolbar;
    public override Color OverflowButtonGradientMiddle => p.Toolbar;
    public override Color OverflowButtonGradientEnd => p.Toolbar;
    public override Color RaftingContainerGradientBegin => p.Toolbar;
    public override Color RaftingContainerGradientEnd => p.Toolbar;
    public override Color SeparatorDark => p.Border;
    public override Color SeparatorLight => p.Border;
    public override Color StatusStripGradientBegin => p.Frame;
    public override Color StatusStripGradientEnd => p.Frame;
    public override Color GripDark => p.Border;
    public override Color GripLight => p.Border;
}

sealed class FxRenderer : ToolStripProfessionalRenderer
{
    readonly Palette p;
    public FxRenderer(Palette p) : base(new FxColors(p)) { this.p = p; RoundedEdges = false; }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
        using var br = new SolidBrush(e.ToolStrip.BackColor);
        e.Graphics.FillRectangle(br, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) base.OnRenderToolStripBorder(e);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) =>
        Pill(e, e.Item is ToolStripButton b && b.Checked);

    protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) => Pill(e, false);

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        // Top-level menu bar items get a rounded hover; dropdown items use the default flat look.
        if (e.Item.Owner is MenuStrip) Pill(e, false);
        else base.OnRenderMenuItemBackground(e);
    }

    void Pill(ToolStripItemRenderEventArgs e, bool chk)
    {
        bool hot = e.Item.Selected || e.Item.Pressed;
        if (!chk && !hot) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, e.Item.Width - 3, e.Item.Height - 3);
        Color c = chk ? p.TabSel : (e.Item.Pressed ? p.Down : p.Hot);
        using (var path = Gfx.RoundRect(r, 6))
        using (var br = new SolidBrush(c))
            g.FillPath(br, path);
        if (chk && e.Item.Tag is Doc)
        {
            using var pen = new Pen(p.Accent, 2f);
            g.DrawLine(pen, r.Left + 7, r.Top + 1, r.Right - 7, r.Top + 1);
        }
    }
}

/// <summary>Line-number gutter. Numbers real (logical) lines, even with word wrap on.</summary>
sealed class Gutter : Control
{
    public Func<RichTextBox> GetEditor;
    public Func<string> GetText;
    public Color Fore = Color.Gray, Back = Color.Black, Active = Color.White;

    public Gutter()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = 56;
        Dock = DockStyle.Left;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Back);
        var ed = GetEditor?.Invoke();
        if (ed == null || !ed.IsHandleCreated || !ed.Visible) return;
        try
        {
            string text = GetText();
            int first = (int)Native.SendMessage(ed.Handle, 0x00CE, IntPtr.Zero, IntPtr.Zero); // EM_GETFIRSTVISIBLELINE
            int idx = ed.GetFirstCharIndexFromLine(first);
            if (idx < 0) return;
            int logical = 1 + text.AsSpan(0, Math.Min(idx, text.Length)).Count('\n');
            int caretLine = 1 + text.AsSpan(0, Math.Min(ed.SelectionStart, text.Length)).Count('\n');
            float size = Math.Max(6f, ed.Font.Size * ed.ZoomFactor);
            using var font = new Font(ed.Font.FontFamily, size, FontStyle.Regular, GraphicsUnit.Point);
            for (int line = first; ; line++)
            {
                int ci = ed.GetFirstCharIndexFromLine(line);
                if (ci < 0) break;
                var pt = ed.GetPositionFromCharIndex(ci);
                if (pt.Y > Height) break;
                bool start = ci == 0 || (ci - 1 < text.Length && text[ci - 1] == '\n');
                if (line != first && start) logical++;
                if (!start) continue;
                TextRenderer.DrawText(g, logical.ToString(), font,
                    new Rectangle(0, pt.Y, Width - 10, font.Height + 4),
                    logical == caretLine ? Active : Fore,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
        catch { }
    }
}
