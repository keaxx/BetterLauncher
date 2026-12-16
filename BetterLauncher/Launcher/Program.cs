using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Security.Cryptography;

namespace BetterLauncher;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new LibraryForm());
    }
}

sealed record AppInfo(string Title, string Exe, string About, Color Top, Color Bottom, bool IsFolder, string Glyph = null);

sealed class LibraryForm : Form
{
    static readonly Color Back = Color.FromArgb(14, 20, 24), Bar = Color.FromArgb(22, 31, 37), Accent = Color.FromArgb(20, 160, 133);
    static readonly string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterLauncher", "apps");

    readonly FlowLayoutPanel shelf = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24) };
    readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Margin = new Padding(12, 6, 12, 6) };
    readonly Label status = new() { Text = "Ready", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Button downloadAll;
    readonly List<(AppInfo App, Panel Card, Button Main)> entries = new();

    public LibraryForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Better Library";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        BackColor = Back;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(1500, 630);
        MinimumSize = new Size(640, 600);
        StartPosition = FormStartPosition.CenterScreen;

        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Bar };
        var search = new TextBox { PlaceholderText = "Search library", Width = 260, Location = new Point(620, 19), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = Back, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        search.TextChanged += (_, _) =>
        {
            foreach (var e in entries) e.Card.Visible = Catalog.Apps[e.App.Exe].Features.Prepend(e.App.Title).Any(t => t.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        };
        header.Size = new Size(900, 64);
        header.Controls.Add(new Label { Text = "BETTER LIBRARY", AutoSize = true, Location = new Point(24, 18), Font = new Font("Segoe UI Semibold", 15f) });
        header.Controls.Add(search);

        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 60, BackColor = Bar, ColumnCount = 3, RowCount = 1, Padding = new Padding(18, 8, 18, 8) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        downloadAll = MakeButton("Install all", Accent, async () =>
        {
            foreach (var e in entries)
                if (!await IsInstalledAsync(e.App)) await InstallAsync(e.App, e.Main);
        });
        downloadAll.Dock = DockStyle.Fill;
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(progress, 1, 0);
        footer.Controls.Add(downloadAll, 2, 0);

        AddCard(new AppInfo("Better Notepad", "BetterNotepad.exe", "Tabbed editor with autosave", Color.FromArgb(242, 166, 90), Color.FromArgb(120, 52, 70), false));
        AddCard(new AppInfo("Better Explorer", "BetterExplorer.exe", "Tabbed file explorer", Color.FromArgb(72, 190, 170), Color.FromArgb(28, 58, 94), true));

        AddCard(new AppInfo("Better Calculator", "BetterCalculator.exe", "Scientific calculator", Color.FromArgb(150, 120, 230), Color.FromArgb(48, 36, 96), false, "±"));
        AddCard(new AppInfo("Better Grid", "BetterGrid.exe", "Spreadsheet", Color.FromArgb(110, 190, 90), Color.FromArgb(24, 74, 58), false, "Σ"));

        AddCard(new AppInfo("Better Deck", "BetterDeck.exe", "Presentations", Color.FromArgb(232, 112, 96), Color.FromArgb(96, 28, 48), false, "▶"));

        AddCard(new AppInfo("Better Canvas", "BetterCanvas.exe", "Photo editor", Color.FromArgb(80, 140, 220), Color.FromArgb(28, 44, 86), false));

        Controls.Add(shelf);
        Controls.Add(header);
        Controls.Add(footer);
        ResumeLayout(false);
        PerformLayout();

        Shown += async (_, _) =>
        {
            foreach (var e in entries)
                if (await IsInstalledAsync(e.App)) e.Main.Text = "Open";
        };
    }

    void AddCard(AppInfo app)
    {
        var card = new Panel { Size = new Size(220, 446), Margin = new Padding(0, 0, 20, 20) };
        var cover = new Panel { Bounds = new Rectangle(0, 0, 220, 290) };
        cover.Paint += (_, e) => PaintCover(e.Graphics, cover.ClientRectangle, app);

        Button main = null;
        main = MakeButton("Install", Accent, async () =>
        {
            if (await IsInstalledAsync(app)) AddShortcuts(app);
            else await InstallAsync(app, main);
            Process.Start(new ProcessStartInfo(Path.Combine(InstallDir, app.Exe)) { UseShellExecute = true });
            status.Text = $"Opened {app.Title}";
        });
        main.Bounds = new Rectangle(0, 328, 220, 36);

        var save = MakeButton("Save a copy", Bar, () => SaveCopyAsync(app));
        save.Bounds = new Rectangle(0, 372, 220, 32);

        var details = MakeButton("Details && updates", Bar, async () => await ShowDetailsAsync(app));
        details.Bounds = new Rectangle(0, 410, 220, 32);
        card.Controls.Add(details);
        card.Controls.Add(cover);
        card.Controls.Add(new Label { Text = app.About, ForeColor = Color.Silver, Bounds = new Rectangle(0, 298, 220, 24) });
        card.Controls.Add(main);
        card.Controls.Add(save);
        shelf.Controls.Add(card);
        entries.Add((app, card, main));
    }

    async Task ShowDetailsAsync(AppInfo app)
    {
        var info = Catalog.Apps[app.Exe];
        string path = Path.Combine(InstallDir, app.Exe);
        string state = await IsInstalledAsync(app) ? "Installed, up to date" : File.Exists(path) ? "Update available" : "Not installed";
        using var source = Payload(app);
        using var form = new Form { Text = app.Title, ClientSize = new Size(620, 460), StartPosition = FormStartPosition.CenterParent, BackColor = Back, ForeColor = Color.White, Font = Font, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), MinimizeBox = false };
        var head = new Label { Dock = DockStyle.Top, Height = 64, BackColor = app.Bottom, Padding = new Padding(16, 8, 16, 8), Text = $"{app.Title}  {info.Version}\n{state}  |  {source.Length / 1048576.0:0.0} MB" };
        var tabs = new TabControl { Dock = DockStyle.Fill };
        foreach (var (name, lines) in new[] { ("Features", info.Features), ("Update log", info.Log), ("Shortcuts", info.Keys) })
        {
            var page = new TabPage(name) { BackColor = Bar, Padding = new Padding(8) };
            var items = new ListBox { Dock = DockStyle.Fill, BackColor = Bar, ForeColor = Color.White, BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true };
            items.Items.AddRange(lines);
            page.Controls.Add(items);
            tabs.TabPages.Add(page);
        }
        form.Controls.Add(tabs);
        form.Controls.Add(head);
        var remove = new Button { Text = "Uninstall", Dock = DockStyle.Bottom, Height = 36, FlatStyle = FlatStyle.Flat, Enabled = File.Exists(path) };
        remove.Click += (_, _) =>
        {
            if (MessageBox.Show(form, $"Uninstall {app.Title}?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                File.Delete(path);
                foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
                    File.Delete(Path.Combine(Environment.GetFolderPath(folder), app.Title + ".lnk"));
                entries.First(x => x.App == app).Main.Text = "Install";
                status.Text = $"{app.Title} removed";
                form.Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(form, "Close the app first.\n" + ex.Message, Text); }
        };
        form.Controls.Add(remove);
        form.ShowDialog(this);
    }

    static void PaintCover(Graphics g, Rectangle area, AppInfo app)
    {
        using var gradient = new LinearGradientBrush(area, app.Top, app.Bottom, 65f);
        g.FillRectangle(gradient, area);
        float unit = area.Width / 220f;
        g.ScaleTransform(unit, unit);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var light = new SolidBrush(Color.FromArgb(230, 255, 255, 255));
        using var ink = new Pen(app.Bottom, 6);
        using var art = Assembly.GetExecutingAssembly().GetManifestResourceStream(Path.ChangeExtension(app.Exe, ".png"));
        if (art != null)
        {
            using var icon = Image.FromStream(art);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, 30, 35, 160, 160);
        }
        else if (app.Glyph != null)
        {
            using var glyphFont = new Font("Segoe UI", 120f, GraphicsUnit.Pixel);
            using var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(app.Glyph, glyphFont, light, new RectangleF(0, 30, 220, 170), middle);
        }
        else if (app.IsFolder)
        {
            g.FillRectangle(light, 50, 70, 55, 20);
            g.FillRectangle(light, 50, 85, 120, 90);
            g.DrawLine(ink, 50, 105, 170, 105);
        }
        else
        {
            g.FillRectangle(light, 62, 50, 96, 128);
            for (int y = 74; y <= 146; y += 24) g.DrawLine(ink, 76, y, 144, y);
        }
        using var titleFont = new Font("Segoe UI Black", 22f, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center };
        g.DrawString(app.Title.ToUpperInvariant(), titleFont, Brushes.White, new RectangleF(10, 205, 200, 70), center);
    }

    Button MakeButton(string text, Color color, Func<Task> action)
    {
        var button = new Button { Text = text, BackColor = color, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.Click += async (_, _) =>
        {
            shelf.Enabled = downloadAll.Enabled = false;
            try { await action(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
            {
                status.Text = "Failed";
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { shelf.Enabled = downloadAll.Enabled = true; }
        };
        return button;
    }

    static Stream Payload(AppInfo app) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(app.Exe)
        ?? throw new IOException($"{app.Exe} is not embedded. Rebuild with build.ps1.");

    static Task<bool> IsInstalledAsync(AppInfo app) => Task.Run(() =>
    {
        string path = Path.Combine(InstallDir, app.Exe);
        if (!File.Exists(path)) return false;
        using var source = Payload(app);
        using var file = File.OpenRead(path);
        return source.Length == file.Length && SHA256.HashData(source).SequenceEqual(SHA256.HashData(file));
    });

    async Task WriteAsync(AppInfo app, string target)
    {
        string partial = target + ".part";
        using (var source = Payload(app))
        using (var file = File.Create(partial))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                progress.Value = (int)(done * 100 / source.Length);
                status.Text = $"{app.Title}: {progress.Value}%";
            }
        }
        File.Move(partial, target, true);
    }

    async Task InstallAsync(AppInfo app, Button main)
    {
        Directory.CreateDirectory(InstallDir);
        await WriteAsync(app, Path.Combine(InstallDir, app.Exe));
        AddShortcuts(app);
        main.Text = "Open";
        status.Text = $"{app.Title} is ready";
    }

    static void AddShortcuts(AppInfo app)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
        {
            dynamic link = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(folder), app.Title + ".lnk"));
            link.TargetPath = Path.Combine(InstallDir, app.Exe);
            link.WorkingDirectory = InstallDir;
            link.Save();
        }
    }

    async Task SaveCopyAsync(AppInfo app)
    {
        using var dialog = new SaveFileDialog
        {
            FileName = app.Exe,
            Filter = "Application (*.exe)|*.exe",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await WriteAsync(app, dialog.FileName);
        status.Text = $"Saved {Path.GetFileName(dialog.FileName)}";
    }
}
