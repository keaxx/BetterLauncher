using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Text.Json;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new DeckForm());
    }
}

sealed class Slide
{
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public byte[] Image { get; set; }
}

sealed class Deck
{
    public int Theme { get; set; }
    public List<Slide> Slides { get; set; } = new() { new Slide { Title = "New presentation" } };
}

static class Render
{
    static readonly (Color Back, Color Ink, Color Accent)[] Themes =
    {
        (Color.FromArgb(20, 24, 34), Color.White, Color.FromArgb(20, 160, 133)),
        (Color.White, Color.FromArgb(28, 27, 34), Color.FromArgb(0, 97, 224)),
        (Color.FromArgb(48, 36, 96), Color.White, Color.FromArgb(242, 166, 90)),
    };
    public static int Count => Themes.Length;
    static readonly ConditionalWeakTable<byte[], Image> pictures = new();

    public static Image Picture(byte[] bytes) =>
        pictures.GetValue(bytes, b => System.Drawing.Image.FromStream(new MemoryStream(b)));

    public static Rectangle Fit(Size box)
    {
        int w = Math.Min(box.Width, box.Height * 16 / 9), h = w * 9 / 16;
        return new Rectangle((box.Width - w) / 2, (box.Height - h) / 2, w, h);
    }

    public static void Draw(Graphics g, Size box, Slide slide, int theme)
    {
        var area = Fit(box);
        if (area.Width < 16) return;
        var (back, ink, accent) = Themes[theme];
        var state = g.Save();
        g.TranslateTransform(area.X, area.Y);
        g.ScaleTransform(area.Width / 1280f, area.Width / 1280f);
        g.SetClip(new Rectangle(0, 0, 1280, 720));
        g.Clear(back);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using var bar = new SolidBrush(accent);
        using var brush = new SolidBrush(ink);
        g.FillRectangle(bar, 80, 190, 160, 8);
        Text(g, slide.Title, brush, new RectangleF(80, 40, 1120, 140), 64, FontStyle.Bold);
        var lines = slide.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool picture = slide.Image != null;
        Text(g, string.Join("\n", lines.Select(l => "•  " + l)), brush, new RectangleF(80, 230, picture ? 540 : 1120, 440), 36, FontStyle.Regular);
        if (picture)
        {
            var image = Picture(slide.Image);
            float scale = Math.Min(540f / image.Width, 440f / image.Height);
            float w = image.Width * scale, h = image.Height * scale;
            g.DrawImage(image, 660 + (540 - w) / 2, 230 + (440 - h) / 2, w, h);
        }
        g.Restore(state);
    }

    static void Text(Graphics g, string text, Brush brush, RectangleF box, float size, FontStyle style)
    {
        var font = new Font("Segoe UI", size, style, GraphicsUnit.Pixel);
        while (size > 14 && g.MeasureString(text, font, (int)box.Width).Height > box.Height)
        {
            font.Dispose();
            font = new Font("Segoe UI", size -= 2, style, GraphicsUnit.Pixel);
        }
        g.DrawString(text, font, brush, box);
        font.Dispose();
    }
}

sealed class Canvas : Panel
{
    public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
}

sealed class Show : Form
{
    readonly Deck deck;
    int index;
    bool clock;
    readonly DateTime started = DateTime.Now;
    readonly System.Windows.Forms.Timer tick = new() { Interval = 1000, Enabled = true };

    public Show(Deck deck, int start)
    {
        this.deck = deck;
        tick.Tick += (_, _) => { if (clock) Invalidate(); };
        FormClosed += (_, _) => tick.Dispose();
        index = start;
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
        BackColor = Color.Black;
        DoubleBuffered = true;
        ResizeRedraw = true;
        MouseClick += (_, e) => Step(e.Button == MouseButtons.Right ? -1 : 1);
    }

    void Step(int by)
    {
        if (index + by >= deck.Slides.Count) { Close(); return; }
        index = Math.Max(0, index + by);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Render.Draw(e.Graphics, ClientSize, deck.Slides[index], deck.Theme);
        if (clock) TextRenderer.DrawText(e.Graphics, $"{index + 1}/{deck.Slides.Count}   {DateTime.Now - started:hh\\:mm\\:ss}", Font, new Point(16, 16), Color.White, Color.Black);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key is Keys.Right or Keys.Down or Keys.Space or Keys.Enter or Keys.PageDown) Step(1);
        else if (key is Keys.Left or Keys.Up or Keys.Back or Keys.PageUp) Step(-1);
        else if (key == Keys.Escape) Close();
        else if (key == Keys.T) { clock = !clock; Invalidate(); }
        else return base.ProcessCmdKey(ref msg, key);
        return true;
    }
}

sealed class DeckForm : Form
{
    Deck deck = new();
    string path;
    bool dirty, loading;
    readonly ListBox list = new() { Dock = DockStyle.Left, Width = 220, IntegralHeight = false };
    readonly Canvas canvas = new() { Dock = DockStyle.Fill };
    readonly TextBox title = new() { Dock = DockStyle.Top, PlaceholderText = "Slide title" };
    readonly TextBox body = new() { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "One bullet per line" };

    Slide Current => deck.Slides[Math.Max(0, list.SelectedIndex)];

    public DeckForm()
    {
        Color back = Color.FromArgb(28, 27, 34), bar = Color.FromArgb(43, 42, 51);
        Text = "Better Deck";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        ClientSize = new Size(1100, 700);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10.5f);
        BackColor = back;
        foreach (Control c in new Control[] { list, title, body }) { c.BackColor = bar; c.ForeColor = Color.White; }

        var menu = new MenuStrip { BackColor = bar };
        void Item(string text, Action action, Keys keys = Keys.None)
        {
            var item = new ToolStripMenuItem(text, null, (_, _) => action()) { ForeColor = Color.White, ShortcutKeys = keys };
            menu.Items.Add(item);
        }
        Item("New", () => { if (Discard()) Adopt(new Deck(), null); }, Keys.Control | Keys.N);
        Item("Open", Open, Keys.Control | Keys.O);
        Item("Save", () => Save(), Keys.Control | Keys.S);
        Item("Add slide", () => Insert(new Slide()), Keys.Control | Keys.M);
        Item("Duplicate", () => Insert(new Slide { Title = Current.Title, Body = Current.Body, Image = Current.Image }));
        Item("Delete", Delete);
        Item("Up", () => Shift(-1));
        Item("Down", () => Shift(1));
        Item("Picture", AddPicture);
        Item("Remove picture", () => { Current.Image = null; Changed(); });
        Item("Theme", () => { deck.Theme = (deck.Theme + 1) % Render.Count; Changed(); });
        Item("Present", () => { using var show = new Show(deck, list.SelectedIndex); show.ShowDialog(this); }, Keys.F5);

        Item("Export PNG", Export, Keys.Control | Keys.E);

        var editors = new Panel { Dock = DockStyle.Bottom, Height = 190 };
        editors.Controls.Add(body);
        editors.Controls.Add(title);
        Controls.AddRange(new Control[] { canvas, editors, list, menu });
        MainMenuStrip = menu;

        canvas.Paint += (_, e) => Render.Draw(e.Graphics, canvas.ClientSize, Current, deck.Theme);
        list.SelectedIndexChanged += (_, _) => { if (!loading) ShowSlide(); };
        title.TextChanged += (_, _) => { if (!loading) { Current.Title = title.Text; Changed(); } };
        body.TextChanged += (_, _) => { if (!loading) { Current.Body = body.Text; Changed(); } };
        FormClosing += (_, e) => e.Cancel = !Discard();
        Adopt(deck, null);
    }

    string Label(int i) => $"{i + 1}.  {deck.Slides[i].Title}";

    void Fill(int select)
    {
        loading = true;
        list.Items.Clear();
        for (int i = 0; i < deck.Slides.Count; i++) list.Items.Add(Label(i));
        list.SelectedIndex = select;
        loading = false;
        ShowSlide();
    }

    void ShowSlide()
    {
        loading = true;
        title.Text = Current.Title;
        body.Text = Current.Body;
        loading = false;
        canvas.Invalidate();
    }

    void Changed()
    {
        dirty = true;
        int i = list.SelectedIndex;
        loading = true;
        if ((string)list.Items[i] != Label(i)) list.Items[i] = Label(i);
        loading = false;
        canvas.Invalidate();
    }

    void Adopt(Deck next, string file)
    {
        deck = next;
        path = file;
        dirty = false;
        Fill(0);
    }

    void Insert(Slide slide)
    {
        int at = list.SelectedIndex + 1;
        deck.Slides.Insert(at, slide);
        dirty = true;
        Fill(at);
    }

    void Delete()
    {
        if (deck.Slides.Count == 1 || MessageBox.Show(this, "Delete this slide?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        int at = list.SelectedIndex;
        deck.Slides.RemoveAt(at);
        dirty = true;
        Fill(Math.Min(at, deck.Slides.Count - 1));
    }

    void Shift(int by)
    {
        int from = list.SelectedIndex, to = from + by;
        if (to < 0 || to >= deck.Slides.Count) return;
        (deck.Slides[from], deck.Slides[to]) = (deck.Slides[to], deck.Slides[from]);
        dirty = true;
        Fill(to);
    }

    void Export()
    {
        using var dialog = new FolderBrowserDialog { Description = "Folder for slide images" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(dialog.SelectedPath, $"slides-{DateTime.Now:yyyyMMdd-HHmmss}")).FullName;
            for (int i = 0; i < deck.Slides.Count; i++)
            {
                using var shot = new Bitmap(1920, 1080);
                using (var g = Graphics.FromImage(shot)) Render.Draw(g, shot.Size, deck.Slides[i], deck.Theme);
                shot.Save(Path.Combine(folder, $"slide-{i + 1:00}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            MessageBox.Show(this, $"Saved {deck.Slides.Count} images to {folder}", Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { MessageBox.Show(this, ex.Message, Text); }
    }

    void AddPicture()
    {
        using var dialog = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            byte[] bytes = File.ReadAllBytes(dialog.FileName);
            Render.Picture(bytes);
            Current.Image = bytes;
            Changed();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { MessageBox.Show(this, ex.Message, Text); }
    }

    bool Discard()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Save changes?", Text, MessageBoxButtons.YesNoCancel);
        return answer == DialogResult.No || (answer == DialogResult.Yes && Save());
    }

    bool Save()
    {
        using var dialog = new SaveFileDialog { Filter = "Better Deck (*.bdeck)|*.bdeck", FileName = path ?? "presentation.bdeck" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        try { File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(deck)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, Text); return false; }
        path = dialog.FileName;
        dirty = false;
        return true;
    }

    void Open()
    {
        if (!Discard()) return;
        using var dialog = new OpenFileDialog { Filter = "Better Deck (*.bdeck)|*.bdeck" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var next = JsonSerializer.Deserialize<Deck>(File.ReadAllText(dialog.FileName));
            if (next?.Slides is not { Count: > 0 } || next.Slides.Any(s => s?.Title == null || s.Body == null) || next.Theme < 0 || next.Theme >= Render.Count)
                throw new JsonException("This is not a valid deck.");
            foreach (var slide in next.Slides)
                if (slide.Image != null) Render.Picture(slide.Image);
            Adopt(next, dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { MessageBox.Show(this, ex.Message, Text); }
    }
}
