using System.Collections;
using System.Drawing.Drawing2D;

namespace BetterExplorer;

sealed class Row
{
    public string Path, Name, Folder, TypeName;
    public bool IsDir, Hidden;
    public DateTime Modified;
    public long Size;
}

sealed class TabState
{
    public string Path;
    public readonly Stack<string> Back = new();
    public readonly Stack<string> Fwd = new();
    public ToolStripButton Button;
}

/// <summary>Folders first, natural number-aware sorting like the real Explorer.</summary>
sealed class RowComparer : IComparer
{
    public int Col = 0;
    public bool Asc = true;

    public int Compare(object x, object y)
    {
        var a = (Row)((ListViewItem)x).Tag;
        var b = (Row)((ListViewItem)y).Tag;
        if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
        int r;
        switch (Col)
        {
            case 1: r = a.Modified.CompareTo(b.Modified); break;
            case 2: r = string.Compare(a.TypeName, b.TypeName, StringComparison.CurrentCultureIgnoreCase); break;
            case 3: r = a.Size.CompareTo(b.Size); break;
            case 4: r = Native.StrCmpLogicalW(a.Folder ?? "", b.Folder ?? ""); break;
            default: r = Native.StrCmpLogicalW(a.Name, b.Name); break;
        }
        if (r == 0 && Col != 0) r = Native.StrCmpLogicalW(a.Name, b.Name);
        return Asc ? r : -r;
    }
}

sealed class BufferedListView : ListView
{
    public BufferedListView() { DoubleBuffered = true; }
}

sealed class BufferedTreeView : TreeView
{
    public BufferedTreeView() { DoubleBuffered = true; }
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

/// <summary>Colour palette in the style of a modern browser UI (flat, rounded, soft contrast).</summary>
sealed class Palette
{
    public Color Frame, Toolbar, Field, Back, Side, Text, Sub, Accent, TabSel, Hot, Down, Border, Menu;
    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    public static Palette Dark() => new Palette
    {
        Frame = C(28, 27, 34), Toolbar = C(43, 42, 51), Field = C(28, 27, 34), Back = C(28, 27, 34),
        Side = C(35, 34, 43), Text = C(251, 251, 254), Sub = C(176, 176, 185), Accent = C(0, 221, 255),
        TabSel = C(66, 65, 77), Hot = C(61, 60, 72), Down = C(82, 82, 94), Border = C(82, 82, 94), Menu = C(43, 42, 51),
    };

    public static Palette Light() => new Palette
    {
        Frame = C(240, 240, 244), Toolbar = C(249, 249, 251), Field = C(240, 240, 244), Back = C(255, 255, 255),
        Side = C(249, 249, 251), Text = C(21, 20, 26), Sub = C(91, 91, 102), Accent = C(0, 97, 224),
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

/// <summary>Flat renderer: rounded hover/selected buttons, tabs with an accent line on top.</summary>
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

    void Pill(ToolStripItemRenderEventArgs e, bool chk)
    {
        bool hot = e.Item.Selected || e.Item.Pressed;
        if (!chk && !hot) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, e.Item.Width - 3, e.Item.Height - 3);
        bool isTab = e.Item.Tag is TabState;
        Color c = chk ? p.TabSel : (e.Item.Pressed ? p.Down : p.Hot);
        using (var path = Gfx.RoundRect(r, 6))
        using (var br = new SolidBrush(c))
            g.FillPath(br, path);
        if (isTab && chk)
        {
            using var pen = new Pen(p.Accent, 2f);
            g.DrawLine(pen, r.Left + 7, r.Top + 1, r.Right - 7, r.Top + 1);
        }
    }
}

/// <summary>Rounded search/address field with an accent ring when focused.</summary>
sealed class PillBox : Panel
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None };
    public Color Fill = Color.Gray, Ring = Color.DodgerBlue;
    bool focused;

    public PillBox(Font font, string placeholder = null)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Box.Font = font;
        if (placeholder != null) Box.PlaceholderText = placeholder;
        Controls.Add(Box);
        Box.GotFocus += (_, _) => { focused = true; Invalidate(); };
        Box.LostFocus += (_, _) => { focused = false; Invalidate(); };
        Height = Box.PreferredHeight + 14;
        Click += (_, _) => Box.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int h = Box.PreferredHeight;
        Box.SetBounds(12, (Height - h) / 2, Math.Max(10, Width - 24), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = Gfx.RoundRect(r, 7);
        using (var br = new SolidBrush(Fill)) g.FillPath(br, path);
        if (focused) using (var pen = new Pen(Ring, 2f)) g.DrawPath(pen, path);
    }
}
