using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Program
{
    static readonly string[] Types = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };
    static Form form;
    static PictureBox view;
    static Panel holder;
    static string[] files = new string[0];
    static int index;
    static bool actualSize;

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        form = new Form { Text = "Better Photos", ClientSize = new Size(900, 620), BackColor = Color.FromArgb(28, 32, 40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath), KeyPreview = true, AllowDrop = true };

        holder = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        view = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
        holder.Controls.Add(view);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(8) };
        Add(bar, "Open", Open);
        Add(bar, "Previous", () => Step(-1));
        Add(bar, "Next", () => Step(1));
        Add(bar, "Rotate", Rotate);
        Add(bar, "Fit / 100%", () => { actualSize = !actualSize; Layout(); });
        form.Controls.Add(holder);
        form.Controls.Add(bar);

        form.KeyDown += (sender, e) =>
        {
            if (e.Control && e.KeyCode == Keys.O) Open();
            else if (e.KeyCode == Keys.Left) Step(-1);
            else if (e.KeyCode == Keys.Right) Step(1);
            else if (e.KeyCode == Keys.R) Rotate();
            else return;
            e.Handled = true;
        };
        form.DragEnter += (sender, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        form.DragDrop += (sender, e) => Load(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
        if (args.Length > 0) Load(args[0]);
        // Set after the controls exist, so fixed positions follow the display scaling.
        form.SuspendLayout();
        form.AutoScaleDimensions = new SizeF(96, 96);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.ResumeLayout(false);
        form.PerformLayout();
        Application.Run(form);
    }

    static void Add(FlowLayoutPanel bar, string text, Action action)
    {
        var b = new Button { Text = text, Size = new Size(110, 34), FlatStyle = FlatStyle.Flat, TabStop = false };
        b.Click += (sender, e) => action();
        bar.Controls.Add(b);
    }

    static void Open()
    {
        using (var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" })
            if (d.ShowDialog(form) == DialogResult.OK) Load(d.FileName);
    }

    // Remembers the other pictures in the same folder for Previous and Next.
    static void Load(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            files = Directory.GetFiles(Path.GetDirectoryName(path))
                .Where(x => Types.Contains(Path.GetExtension(x).ToLowerInvariant()))
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
            index = Math.Max(0, Array.IndexOf(files, path));
            Display(path);
        }
        catch (Exception ex) { MessageBox.Show("Could not open: " + ex.Message, "Better Photos"); }
    }

    static void Step(int by)
    {
        if (files.Length == 0) return;
        index = (index + by + files.Length) % files.Length;
        Display(files[index]);
    }

    static void Display(string path)
    {
        var old = view.Image;
        try
        {
            // The stream stays open for animated GIFs; the file itself is not locked.
            view.Image = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
            form.Text = Path.GetFileName(path) + "  (" + view.Image.Width + " x " + view.Image.Height + ") - Better Photos";
        }
        catch (Exception)
        {
            view.Image = null;
            form.Text = "Cannot show " + Path.GetFileName(path) + " - Better Photos";
        }
        if (old != null) old.Dispose();
        Layout();
    }

    // Turns the view only; the file is not changed.
    static void Rotate()
    {
        if (view.Image == null) return;
        view.Image.RotateFlip(RotateFlipType.Rotate90FlipNone);
        Layout();
        view.Refresh();
    }

    static void Layout()
    {
        holder.AutoScrollPosition = Point.Empty;
        if (actualSize && view.Image != null)
        {
            view.Dock = DockStyle.None;
            view.Location = Point.Empty;
            view.Size = view.Image.Size;
        }
        else view.Dock = DockStyle.Fill;
    }
}
