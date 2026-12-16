using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new CanvasForm(args.FirstOrDefault()));
    }
}

enum Tool { Move, Brush, Eraser, Fill, Picker, Line, Rectangle, Ellipse, Text, Crop, Select, Gradient, Hand, Zoom }

sealed class Surface : Panel
{
    public Surface() { DoubleBuffered = true; ResizeRedraw = true; }
}

sealed record Snapshot(List<Layer> Layers, int Active, Size Size, string Label)
{
    public long Bytes => 4L * Size.Width * Size.Height * Layers.Count;
    public void Dispose() => Layers.ForEach(l => l.Bmp.Dispose());
}

sealed class CanvasForm : Form
{
    static readonly Color Back = Color.FromArgb(40, 40, 40), Bar = Color.FromArgb(58, 58, 58), Accent = Color.FromArgb(70, 140, 230);
    static readonly Keys[] ToolKeys = { Keys.V, Keys.B, Keys.E, Keys.G, Keys.I, Keys.L, Keys.R, Keys.O, Keys.T, Keys.C, Keys.M, Keys.J, Keys.H, Keys.Z };

    Document doc;
    string projectPath;
    bool dirty, dragging, refreshing;
    float zoom = 1;
    Tool tool = Tool.Brush;
    Color color = Color.Black;
    Point start, last, panMouse, panScroll;
    Color background = Color.White;
    Rectangle selection;
    readonly Button swatch2 = new() { Width = 40, Height = 28, FlatStyle = FlatStyle.Flat, BackColor = Color.White };
    readonly ListBox history = new() { Dock = DockStyle.Top, Height = 170, IntegralHeight = false, BackColor = Bar, ForeColor = Color.White, BorderStyle = BorderStyle.None };
    readonly List<Snapshot> undo = new(), redo = new();

    readonly Panel viewport = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Back };
    readonly Surface surface = new() { Cursor = Cursors.Cross };
    readonly ToolStrip tools = new() { Dock = DockStyle.Left, GripStyle = ToolStripGripStyle.Hidden };
    readonly NumericUpDown brushSize = new() { Minimum = 1, Maximum = 300, Value = 12, Width = 70 };
    readonly Button swatch = new() { Width = 60, Height = 28, FlatStyle = FlatStyle.Flat, BackColor = Color.Black };
    readonly CheckedListBox list = new() { Dock = DockStyle.Fill, IntegralHeight = false, BackColor = Bar, ForeColor = Color.White, BorderStyle = BorderStyle.None };
    readonly TrackBar opacity = new() { Dock = DockStyle.Bottom, Maximum = 100, TickStyle = TickStyle.None };
    readonly ToolStripStatusLabel status = new();
    readonly Bitmap checker = new(16, 16);

    public CanvasForm(string path)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ToolStripManager.Renderer = new DarkRenderer();
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(1200, 760);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        using (var g = Graphics.FromImage(checker))
        {
            g.Clear(Color.White);
            g.FillRectangle(Brushes.LightGray, 0, 0, 8, 8);
            g.FillRectangle(Brushes.LightGray, 8, 8, 8, 8);
        }

        var menu = new MenuStrip();
        var file = AddMenu(menu, "&File");
        Item(file, "New...", Keys.Control | Keys.N, NewImage);
        Item(file, "Open...", Keys.Control | Keys.O, OpenDialog);
        Item(file, "Save project", Keys.Control | Keys.S, () => SaveProject(false));
        Item(file, "Save project as...", Keys.Control | Keys.Shift | Keys.S, () => SaveProject(true));
        Item(file, "Export...", Keys.Control | Keys.E, Export);
        var edit = AddMenu(menu, "&Edit");
        Item(edit, "Undo", Keys.Control | Keys.Z, () => Step(undo, redo));
        Item(edit, "Redo", Keys.Control | Keys.Y, () => Step(redo, undo));
        Item(edit, "Copy merged", Keys.Control | Keys.C, () => { using var flat = doc.Flatten(); Clipboard.SetImage(flat); });
        Item(edit, "Paste as layer", Keys.Control | Keys.V, Paste);
        var image = AddMenu(menu, "&Image");
        Item(image, "Resize...", Keys.None, ResizeImage);
        Item(image, "Rotate right", Keys.None, () => Turn(RotateFlipType.Rotate90FlipNone));
        Item(image, "Rotate left", Keys.None, () => Turn(RotateFlipType.Rotate270FlipNone));
        Item(image, "Flip horizontal", Keys.None, () => Turn(RotateFlipType.RotateNoneFlipX));
        Item(image, "Flip vertical", Keys.None, () => Turn(RotateFlipType.RotateNoneFlipY));
        var adjust = AddMenu(menu, "&Adjust");
        Item(adjust, "Brightness...", Keys.None, () => Adjust("Brightness", -100, 100, Filters.Brightness));
        Item(adjust, "Contrast...", Keys.None, () => Adjust("Contrast", -100, 100, Filters.Contrast));
        Item(adjust, "Saturation...", Keys.None, () => Adjust("Saturation", -100, 100, Filters.Saturation));
        Item(adjust, "Blur...", Keys.None, () => Adjust("Blur", 0, 40, (p, v) => Filters.Blur(p, doc.Size.Width, doc.Size.Height, v)));
        Item(adjust, "Sharpen...", Keys.None, () => Adjust("Sharpen", 0, 100, (p, v) => Filters.Sharpen(p, doc.Size.Width, doc.Size.Height, v)));
        Item(adjust, "Grayscale", Keys.None, () => Apply(Filters.Gray));
        Item(adjust, "Sepia", Keys.None, () => Apply(Filters.Sepia));
        Item(adjust, "Invert", Keys.Control | Keys.I, () => Apply(Filters.Invert));
        var view = AddMenu(menu, "&View");
        Item(view, "Zoom in", Keys.Control | Keys.Oemplus, () => SetZoom(zoom * 1.25f));
        Item(view, "Zoom out", Keys.Control | Keys.OemMinus, () => SetZoom(zoom / 1.25f));
        Item(view, "Fit window", Keys.Control | Keys.D0, Fit);
        Item(view, "Actual size", Keys.Control | Keys.D1, () => SetZoom(1));

        foreach (var t in Enum.GetValues<Tool>())
            tools.Items.Add(new ToolStripButton($"{t}  {ToolKeys[(int)t]}", null, (_, _) => Pick(t)) { Tag = t, Checked = t == tool, TextAlign = ContentAlignment.MiddleLeft });

        var options = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 4, 8, 4) };
        swatch.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = color, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) color = swatch.BackColor = dialog.Color;
        };
        swatch2.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = background, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) background = swatch2.BackColor = dialog.Color;
        };
        options.BackColor = Bar;
        options.ForeColor = Color.White;
        options.Controls.AddRange(new Control[] { new Label { Text = "Color", AutoSize = true, Margin = new Padding(3, 7, 3, 0) }, swatch, swatch2, new Label { Text = "Size", AutoSize = true, Margin = new Padding(16, 7, 3, 0) }, brushSize });

        var side = new Panel { Dock = DockStyle.Right, Width = 240, BackColor = Bar, ForeColor = Color.White };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 108 };
        LayerButton(buttons, "Add", () => Insert(new Layer { Bmp = Document.Blank(doc.Size), Name = $"Layer {doc.Layers.Count + 1}" }));
        LayerButton(buttons, "Duplicate", () => { var copy = doc.Current.Clone(); copy.Name += " copy"; Insert(copy); });
        LayerButton(buttons, "Delete", DeleteLayer);
        LayerButton(buttons, "Up", () => Reorder(1));
        LayerButton(buttons, "Down", () => Reorder(-1));
        LayerButton(buttons, "Merge down", MergeDown);
        side.Controls.Add(list);
        side.Controls.Add(new Label { Dock = DockStyle.Top, Height = 28, Text = "LAYERS", TextAlign = ContentAlignment.MiddleLeft });
        side.Controls.Add(history);
        side.Controls.Add(new Label { Dock = DockStyle.Top, Height = 28, Text = "HISTORY", TextAlign = ContentAlignment.MiddleLeft });
        side.Controls.Add(opacity);
        side.Controls.Add(new Label { Dock = DockStyle.Bottom, Height = 22, Text = "Opacity" });
        side.Controls.Add(buttons);

        history.SelectedIndexChanged += (_, _) =>
        {
            int target = history.SelectedIndex;
            if (refreshing || dragging || target < 0) return;
            while (undo.Count > target) Step(undo, redo);
            while (undo.Count < target && redo.Count > 0) Step(redo, undo);
        };
        viewport.Resize += (_, _) => Center();
        list.SelectedIndexChanged += (_, _) =>
        {
            if (refreshing || dragging || list.SelectedIndex < 0) return;
            doc.Active = doc.Layers.Count - 1 - list.SelectedIndex;
            refreshing = true;
            opacity.Value = doc.Current.Opacity;
            refreshing = false;
        };
        list.ItemCheck += (_, e) =>
        {
            if (refreshing) return;
            Push("Visibility");
            doc.Layers[doc.Layers.Count - 1 - e.Index].Visible = e.NewValue == CheckState.Checked;
            surface.Invalidate();
        };
        opacity.MouseDown += (_, _) => Push("Opacity");
        opacity.KeyDown += (_, _) => Push("Opacity");
        opacity.ValueChanged += (_, _) => { if (!refreshing) { doc.Current.Opacity = opacity.Value; dirty = true; surface.Invalidate(); } };

        surface.Paint += PaintSurface;
        surface.MouseDown += Down;
        surface.MouseMove += Drag;
        surface.MouseUp += Up;
        surface.MouseWheel += (_, e) =>
        {
            if (ModifierKeys != Keys.Control) return;
            ((HandledMouseEventArgs)e).Handled = true;
            SetZoom(e.Delta > 0 ? zoom * 1.25f : zoom / 1.25f);
        };
        viewport.Controls.Add(surface);

        var bar = new StatusStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode };
        bar.Items.Add(status);
        Controls.Add(viewport);
        Controls.Add(side);
        Controls.Add(tools);
        Controls.Add(options);
        Controls.Add(menu);
        Controls.Add(bar);
        MainMenuStrip = menu;
        ResumeLayout(false);
        PerformLayout();

        DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files && ConfirmDiscard()) Guard(() => OpenPath(files[0])); };
        FormClosing += (_, e) => e.Cancel = !ConfirmDiscard();

        SetDocument(Fresh(new Size(1280, 720)), null);
        Shown += (_, _) => { if (path != null) Guard(() => OpenPath(path)); else Fit(); };
    }

    static ToolStripMenuItem AddMenu(MenuStrip strip, string text)
    {
        var menu = new ToolStripMenuItem(text);
        strip.Items.Add(menu);
        return menu;
    }

    void Item(ToolStripMenuItem menu, string text, Keys keys, Action action) =>
        menu.DropDownItems.Add(new ToolStripMenuItem(text, null, (_, _) => { if (!dragging) Guard(action); }) { ShortcutKeys = keys });

    void LayerButton(Control parent, string text, Action action)
    {
        var button = new Button { Text = text, Width = 110, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = Back };
        button.Click += (_, _) => Guard(action);
        parent.Controls.Add(button);
    }

    void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or JsonException or ExternalException or OutOfMemoryException)
        {
            MessageBox.Show(this, ex.Message, "Better Canvas", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (!dragging && key == Keys.X)
        {
            (color, background) = (background, color);
            (swatch.BackColor, swatch2.BackColor) = (color, background);
            return true;
        }
        if (!dragging && key == Keys.D)
        {
            color = swatch.BackColor = Color.Black;
            background = swatch2.BackColor = Color.White;
            return true;
        }
        if (!dragging && key == (Keys.Control | Keys.D)) { selection = Rectangle.Empty; surface.Invalidate(); return true; }
        if (!dragging && key == Keys.Delete && !selection.IsEmpty)
        {
            Push("Clear");
            var before = Document.Read(doc.Current.Bmp);
            Document.Write(doc.Current.Bmp, Mask(before, new int[before.Length]));
            surface.Invalidate();
            return true;
        }
        int index = Array.IndexOf(ToolKeys, key);
        if (index >= 0 && !dragging) { Pick((Tool)index); return true; }
        if (key is Keys.OemOpenBrackets or Keys.OemCloseBrackets)
        {
            brushSize.Value = Math.Clamp(brushSize.Value + (key == Keys.OemOpenBrackets ? -2 : 2), brushSize.Minimum, brushSize.Maximum);
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    void Pick(Tool next)
    {
        tool = next;
        foreach (ToolStripButton b in tools.Items) b.Checked = (Tool)b.Tag == next;
    }

    static Document Fresh(Size size)
    {
        var fresh = new Document { Size = size };
        var background = Document.Blank(size);
        using (var g = Graphics.FromImage(background)) g.Clear(Color.White);
        fresh.Layers.Add(new Layer { Bmp = background, Name = "Background" });
        return fresh;
    }

    void SetDocument(Document next, string path)
    {
        doc?.Layers.ForEach(l => l.Bmp.Dispose());
        undo.ForEach(s => s.Dispose());
        redo.ForEach(s => s.Dispose());
        undo.Clear();
        redo.Clear();
        doc = next;
        projectPath = path;
        selection = Rectangle.Empty;
        dirty = false;
        RefreshAll();
    }

    void RefreshHistory()
    {
        bool was = refreshing;
        refreshing = true;
        history.Items.Clear();
        history.Items.Add("Start");
        foreach (var step in undo) history.Items.Add(step.Label);
        for (int i = redo.Count - 1; i >= 0; i--) history.Items.Add(redo[i].Label);
        history.SelectedIndex = undo.Count;
        refreshing = was;
    }

    void Center() => surface.Location = new Point(
        Math.Max(0, (viewport.ClientSize.Width - surface.Width) / 2) + viewport.AutoScrollPosition.X,
        Math.Max(0, (viewport.ClientSize.Height - surface.Height) / 2) + viewport.AutoScrollPosition.Y);

    // Puts back every pixel outside the selection.
    int[] Mask(int[] before, int[] after)
    {
        if (selection.IsEmpty) return after;
        var result = (int[])before.Clone();
        for (int y = selection.Top; y < selection.Bottom; y++)
            Array.Copy(after, y * doc.Size.Width + selection.Left, result, y * doc.Size.Width + selection.Left, selection.Width);
        return result;
    }

    void Gradient()
    {
        var before = Document.Read(doc.Current.Bmp);
        var after = new int[before.Length];
        float dx = last.X - start.X, dy = last.Y - start.Y, length = dx * dx + dy * dy;
        for (int i = 0; i < after.Length; i++)
        {
            float t = Math.Clamp(((i % doc.Size.Width - start.X) * dx + (i / doc.Size.Width - start.Y) * dy) / length, 0f, 1f);
            after[i] = Color.FromArgb((int)(color.R + (background.R - color.R) * t), (int)(color.G + (background.G - color.G) * t), (int)(color.B + (background.B - color.B) * t)).ToArgb();
        }
        Document.Write(doc.Current.Bmp, Mask(before, after));
    }

    void RefreshAll()
    {
        refreshing = true;
        list.Items.Clear();
        for (int i = doc.Layers.Count - 1; i >= 0; i--) list.Items.Add(doc.Layers[i].Name, doc.Layers[i].Visible);
        list.SelectedIndex = doc.Layers.Count - 1 - doc.Active;
        opacity.Value = doc.Current.Opacity;
        refreshing = false;
        Text = $"{(projectPath == null ? "Untitled" : Path.GetFileName(projectPath))} - Better Canvas";
        status.Text = $"{doc.Size.Width} x {doc.Size.Height}   {zoom:P0}";
        surface.Size = new Size(Math.Max(1, (int)(doc.Size.Width * zoom)), Math.Max(1, (int)(doc.Size.Height * zoom)));
        selection.Intersect(new Rectangle(Point.Empty, doc.Size));
        Center();
        RefreshHistory();
        surface.Invalidate();
    }

    void SetZoom(float value)
    {
        zoom = Math.Clamp(value, .02f, Math.Min(16f, 30000f / Math.Max(doc.Size.Width, doc.Size.Height)));
        viewport.AutoScrollPosition = Point.Empty;
        surface.Location = Point.Empty;
        RefreshAll();
    }

    void Fit() => SetZoom(Math.Min(1f, Math.Min((viewport.Width - 20f) / doc.Size.Width, (viewport.Height - 20f) / doc.Size.Height)));

    Snapshot Capture(string label) => new(doc.Layers.Select(l => l.Clone()).ToList(), doc.Active, doc.Size, label);

    void Push(string label = null)
    {
        undo.Add(Capture(label ?? tool.ToString()));
        while (undo.Count > 1 && (undo.Count > 40 || undo.Sum(s => s.Bytes) > 600_000_000))
        {
            undo[0].Dispose();
            undo.RemoveAt(0);
        }
        redo.ForEach(s => s.Dispose());
        redo.Clear();
        dirty = true;
        RefreshHistory();
    }

    void Step(List<Snapshot> from, List<Snapshot> to)
    {
        if (from.Count == 0) return;
        var state = from[^1];
        to.Add(Capture(state.Label));
        from.RemoveAt(from.Count - 1);
        doc.Layers.ForEach(l => l.Bmp.Dispose());
        (doc.Layers, doc.Active, doc.Size) = (state.Layers, state.Active, state.Size);
        dirty = true;
        RefreshAll();
    }

    void Insert(Layer layer)
    {
        Push("New layer");
        doc.Layers.Insert(++doc.Active, layer);
        RefreshAll();
    }

    void DeleteLayer()
    {
        if (doc.Layers.Count == 1) return;
        Push("Delete layer");
        doc.Current.Bmp.Dispose();
        doc.Layers.RemoveAt(doc.Active);
        doc.Active = Math.Max(0, doc.Active - 1);
        RefreshAll();
    }

    void Reorder(int by)
    {
        int to = doc.Active + by;
        if (to < 0 || to >= doc.Layers.Count) return;
        Push("Reorder");
        (doc.Layers[to], doc.Layers[doc.Active]) = (doc.Layers[doc.Active], doc.Layers[to]);
        doc.Active = to;
        RefreshAll();
    }

    void MergeDown()
    {
        if (doc.Active == 0) return;
        Push("Merge down");
        var top = doc.Current;
        var below = doc.Layers[doc.Active - 1];
        var pair = new Document { Size = doc.Size, Layers = new() { below, top } };
        var merged = pair.Flatten();
        below.Bmp.Dispose();
        top.Bmp.Dispose();
        (below.Bmp, below.Opacity, below.Visible) = (merged, 100, true);
        doc.Layers.RemoveAt(doc.Active--);
        RefreshAll();
    }

    Point ToImage(Point p) => new((int)Math.Floor(p.X / zoom), (int)Math.Floor(p.Y / zoom));

    static Rectangle Box(Point a, Point b) => Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    Pen Stroke(Color ink) => new(ink, (float)brushSize.Value) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    void Dab(Point a, Point b)
    {
        using var g = Graphics.FromImage(doc.Current.Bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!selection.IsEmpty) g.SetClip(selection);
        if (tool == Tool.Eraser) g.CompositingMode = CompositingMode.SourceCopy;
        var ink = tool == Tool.Eraser ? Color.Transparent : color;
        float width = (float)brushSize.Value;
        using var pen = Stroke(ink);
        using var brush = new SolidBrush(ink);
        if (a == b) g.FillEllipse(brush, a.X - width / 2, a.Y - width / 2, width, width);
        else g.DrawLine(pen, a, b);
        surface.Invalidate();
    }

    void DrawShape(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = Stroke(color);
        if (tool == Tool.Line) g.DrawLine(pen, start, last);
        else if (tool == Tool.Rectangle) g.DrawRectangle(pen, Box(start, last));
        else if (tool == Tool.Ellipse) g.DrawEllipse(pen, Box(start, last));
    }

    void PaintSurface(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var tiles = new TextureBrush(checker)) g.FillRectangle(tiles, surface.ClientRectangle);
        g.ScaleTransform(zoom, zoom);
        g.InterpolationMode = zoom >= 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        bool moving = dragging && tool == Tool.Move;
        doc.Draw(g, moving ? new Point(last.X - start.X, last.Y - start.Y) : Point.Empty);
        var shown = dragging && tool == Tool.Select ? Box(start, last) : selection;
        if (!shown.IsEmpty)
        {
            using var black = new Pen(Color.Black, 1 / zoom);
            using var white = new Pen(Color.White, 1 / zoom) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(black, shown);
            g.DrawRectangle(white, shown);
        }
        if (!dragging) return;
        if (tool == Tool.Crop)
        {
            using var dash = new Pen(Accent, 2 / zoom) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(dash, Box(start, last));
        }
        else DrawShape(g);
    }

    void Down(object sender, MouseEventArgs e)
    {
        surface.Focus();
        if (e.Button != MouseButtons.Left) return;
        start = last = ToImage(e.Location);
        bool inside = new Rectangle(Point.Empty, doc.Size).Contains(start);
        if (tool == Tool.Zoom) { SetZoom(ModifierKeys == Keys.Alt ? zoom / 1.25f : zoom * 1.25f); return; }
        if (tool == Tool.Hand)
        {
            panMouse = Cursor.Position;
            panScroll = new Point(-viewport.AutoScrollPosition.X, -viewport.AutoScrollPosition.Y);
            dragging = true;
            return;
        }
        if (tool == Tool.Select) { dragging = true; return; }
        if (tool == Tool.Picker)
        {
            if (!inside) return;
            using var flat = doc.Flatten();
            var picked = flat.GetPixel(start.X, start.Y);
            if (picked.A > 0) color = swatch.BackColor = Color.FromArgb(255, picked);
            return;
        }
        if (!doc.Current.Visible && tool != Tool.Crop) { status.Text = "The active layer is hidden"; return; }
        if (tool == Tool.Text) { AddText(); return; }
        if (tool == Tool.Fill)
        {
            if (!inside) return;
            Push();
            var pixels = Document.Read(doc.Current.Bmp);
            var before = (int[])pixels.Clone();
            Filters.Fill(pixels, doc.Size.Width, doc.Size.Height, start, color.ToArgb(), 32);
            Document.Write(doc.Current.Bmp, Mask(before, pixels));
            surface.Invalidate();
            return;
        }
        dragging = true;
        if (tool is Tool.Brush or Tool.Eraser) { Push(); Dab(start, start); }
    }

    void Drag(object sender, MouseEventArgs e)
    {
        if (dragging && tool == Tool.Hand)
        {
            var now = Cursor.Position;
            viewport.AutoScrollPosition = new Point(panScroll.X + panMouse.X - now.X, panScroll.Y + panMouse.Y - now.Y);
            return;
        }
        var at = ToImage(e.Location);
        status.Text = $"{doc.Size.Width} x {doc.Size.Height}   {zoom:P0}   {at.X}, {at.Y}";
        if (!dragging) return;
        if (tool is Tool.Brush or Tool.Eraser) Dab(last, at);
        last = at;
        surface.Invalidate();
    }

    void Up(object sender, MouseEventArgs e)
    {
        if (!dragging || e.Button != MouseButtons.Left) return;
        dragging = false;
        if (tool == Tool.Select)
        {
            selection = Rectangle.Intersect(Box(start, last), new Rectangle(Point.Empty, doc.Size));
            if (selection.Width < 2 || selection.Height < 2) selection = Rectangle.Empty;
        }
        else if (tool == Tool.Gradient && start != last) { Push(); Gradient(); }
        else if (tool == Tool.Move && start != last)
        {
            Push();
            var moved = Document.Blank(doc.Size);
            using (var g = Graphics.FromImage(moved)) g.DrawImageUnscaled(doc.Current.Bmp, last.X - start.X, last.Y - start.Y);
            doc.Current.Bmp.Dispose();
            doc.Current.Bmp = moved;
        }
        else if (tool is Tool.Line or Tool.Rectangle or Tool.Ellipse && start != last)
        {
            Push();
            using var g = Graphics.FromImage(doc.Current.Bmp);
            if (!selection.IsEmpty) g.SetClip(selection);
            DrawShape(g);
        }
        else if (tool == Tool.Crop)
        {
            var area = Rectangle.Intersect(Box(start, last), new Rectangle(Point.Empty, doc.Size));
            if (area.Width > 0 && area.Height > 0)
            {
                Push();
                foreach (var layer in doc.Layers)
                {
                    var cut = layer.Bmp.Clone(area, PixelFormat.Format32bppArgb);
                    layer.Bmp.Dispose();
                    layer.Bmp = cut;
                }
                doc.Size = area.Size;
                RefreshAll();
            }
        }
        surface.Invalidate();
    }

    static bool Confirm(Form dialog, Control body)
    {
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 34 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Dock = DockStyle.Bottom, Height = 34 };
        dialog.AutoScaleDimensions = new SizeF(96, 96);
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.ClientSize = new Size(340, 150);
        dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
        dialog.MaximizeBox = dialog.MinimizeBox = false;
        dialog.StartPosition = FormStartPosition.CenterParent;
        body.Dock = DockStyle.Fill;
        dialog.Controls.AddRange(new[] { body, ok, cancel });
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog() == DialogResult.OK;
    }

    void AddText()
    {
        using var dialog = new Form { Text = "Add text" };
        var input = new TextBox { Multiline = true, AcceptsReturn = true };
        if (!Confirm(dialog, input) || input.Text.Length == 0) return;
        var bmp = Document.Blank(doc.Size);
        using (var g = Graphics.FromImage(bmp))
        {
            using var font = new Font("Segoe UI", Math.Max(12, (float)brushSize.Value * 4), GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.DrawString(input.Text, font, brush, start);
        }
        Insert(new Layer { Bmp = bmp, Name = input.Text.Split('\n')[0].Trim() });
    }

    void Apply(Func<int[], int[]> filter)
    {
        Push("Filter");
        var before = Document.Read(doc.Current.Bmp);
        Document.Write(doc.Current.Bmp, Mask(before, filter((int[])before.Clone())));
        surface.Invalidate();
    }

    void Adjust(string name, int min, int max, Func<int[], int, int[]> filter)
    {
        var original = Document.Read(doc.Current.Bmp);
        using var dialog = new Form { Text = name };
        var slider = new TrackBar { Minimum = min, Maximum = max, Value = 0, TickStyle = TickStyle.None };
        slider.ValueChanged += (_, _) =>
        {
            Document.Write(doc.Current.Bmp, slider.Value == 0 ? original : Mask(original, filter(original, slider.Value)));
            surface.Invalidate();
        };
        bool accepted = Confirm(dialog, slider);
        Document.Write(doc.Current.Bmp, original);
        if (accepted && slider.Value != 0) Apply(p => filter(p, slider.Value));
        surface.Invalidate();
    }

    static Size? AskSize(string title, Size current)
    {
        using var dialog = new Form { Text = title };
        var width = new NumericUpDown { Minimum = 1, Maximum = Document.MaxSide, Value = current.Width };
        var height = new NumericUpDown { Minimum = 1, Maximum = Document.MaxSide, Value = current.Height };
        var body = new FlowLayoutPanel { Padding = new Padding(12) };
        body.Controls.AddRange(new Control[] { new Label { Text = "Width", Width = 80 }, width, new Label { Text = "Height", Width = 80 }, height });
        body.SetFlowBreak(width, true);
        return Confirm(dialog, body) ? new Size((int)width.Value, (int)height.Value) : null;
    }

    void NewImage()
    {
        if (!ConfirmDiscard() || AskSize("New image", doc.Size) is not Size size) return;
        SetDocument(Fresh(size), null);
        Fit();
    }

    void ResizeImage()
    {
        if (AskSize("Resize image", doc.Size) is not Size size || size == doc.Size) return;
        Push("Resize");
        selection = Rectangle.Empty;
        foreach (var layer in doc.Layers)
        {
            var scaled = Document.Redraw(layer.Bmp, size, new Rectangle(Point.Empty, size));
            layer.Bmp.Dispose();
            layer.Bmp = scaled;
        }
        doc.Size = size;
        Fit();
    }

    void Turn(RotateFlipType type)
    {
        Push("Rotate / flip");
        selection = Rectangle.Empty;
        doc.Layers.ForEach(l => l.Bmp.RotateFlip(type));
        doc.Size = doc.Layers[0].Bmp.Size;
        RefreshAll();
    }

    void Paste()
    {
        using var clip = Clipboard.GetImage();
        if (clip == null) return;
        Insert(new Layer { Bmp = Document.Redraw(clip, doc.Size, new Rectangle(Point.Empty, clip.Size)), Name = "Pasted" });
    }

    void OpenDialog()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog { Filter = "Images and projects|*.bcanvas;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenPath(dialog.FileName);
    }

    void OpenPath(string path)
    {
        var next = Document.Open(path);
        SetDocument(next, path.EndsWith(".bcanvas", StringComparison.OrdinalIgnoreCase) ? path : null);
        Fit();
    }

    bool SaveProject(bool choose)
    {
        string path = projectPath;
        if (choose || path == null)
        {
            using var dialog = new SaveFileDialog { Filter = "Better Canvas project|*.bcanvas", DefaultExt = "bcanvas" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            path = dialog.FileName;
        }
        doc.Save(path);
        projectPath = path;
        dirty = false;
        RefreshAll();
        return true;
    }

    void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "PNG|*.png|JPEG|*.jpg|Bitmap|*.bmp", DefaultExt = "png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var format = dialog.FilterIndex switch { 2 => ImageFormat.Jpeg, 3 => ImageFormat.Bmp, _ => ImageFormat.Png };
        using var flat = doc.Flatten();
        if (format.Equals(ImageFormat.Png)) { flat.Save(dialog.FileName, format); return; }
        using var solid = new Bitmap(flat.Width, flat.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(solid))
        {
            g.Clear(Color.White);
            g.DrawImage(flat, new Rectangle(Point.Empty, flat.Size));
        }
        solid.Save(dialog.FileName, format);
    }

    bool ConfirmDiscard()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Save changes first?", "Better Canvas", MessageBoxButtons.YesNoCancel);
        if (answer != DialogResult.Yes) return answer == DialogResult.No;
        bool saved = false;
        Guard(() => saved = SaveProject(false));
        return saved;
    }
}

sealed class DarkRenderer : ToolStripRenderer
{
    static readonly Color Panel = Color.FromArgb(58, 58, 58), Hover = Color.FromArgb(90, 90, 90);
    static void Fill(Graphics g, Color c, Rectangle r) { using var b = new SolidBrush(c); g.FillRectangle(b, r); }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => Fill(e.Graphics, Panel, e.AffectedBounds);
    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Selected || e.Item is ToolStripButton { Checked: true }) Fill(e.Graphics, Hover, new Rectangle(Point.Empty, e.Item.Size));
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Selected) Fill(e.Graphics, Hover, new Rectangle(Point.Empty, e.Item.Size));
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Color.White;
        base.OnRenderItemText(e);
    }
}
