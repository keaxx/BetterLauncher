using System;
using System.Drawing;
using System.Windows.Forms;

static class Program
{
    static Panel swatch;
    static TextBox hex, rgb, hsl;
    static FlowLayoutPanel recent;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        var f = new Form { Text = "Better Colors", ClientSize = new Size(460, 390), BackColor = Color.FromArgb(28, 32, 40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };

        swatch = new Panel { Location = new Point(20, 20), Size = new Size(420, 90) };
        var pick = new Button { Text = "Pick from screen", Location = new Point(20, 122), Size = new Size(205, 36), FlatStyle = FlatStyle.Flat };
        var choose = new Button { Text = "Choose...", Location = new Point(235, 122), Size = new Size(205, 36), FlatStyle = FlatStyle.Flat };
        hex = Row(f, "HEX", 174);
        rgb = Row(f, "RGB", 214);
        hsl = Row(f, "HSL", 254);
        var label = new Label { Text = "Recent (click to reuse)", Location = new Point(20, 302), AutoSize = true };
        recent = new FlowLayoutPanel { Location = new Point(16, 328), Size = new Size(428, 44), WrapContents = false };

        pick.Click += (sender, e) => PickFromScreen(f);
        choose.Click += (sender, e) =>
        {
            using (var d = new ColorDialog { Color = swatch.BackColor, FullOpen = true })
                if (d.ShowDialog(f) == DialogResult.OK) Show(d.Color, true);
        };

        f.Controls.AddRange(new Control[] { swatch, pick, choose, label, recent });
        Show(Color.FromArgb(55, 197, 158), false);
        // Set after the controls exist, so fixed positions follow the display scaling.
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.ResumeLayout(false);
        f.PerformLayout();
        Application.Run(f);
    }

    static TextBox Row(Form f, string name, int y)
    {
        var box = new TextBox { Location = new Point(80, y), Width = 270, ReadOnly = true, Font = new Font("Consolas", 12f) };
        var copy = new Button { Text = "Copy", Location = new Point(360, y - 2), Size = new Size(80, 30), FlatStyle = FlatStyle.Flat };
        copy.Click += (sender, e) =>
        {
            try { Clipboard.SetText(box.Text); }
            catch (Exception) { MessageBox.Show("The clipboard is busy. Try again.", "Better Colors"); }
        };
        f.Controls.Add(new Label { Text = name, Location = new Point(20, y + 3), AutoSize = true });
        f.Controls.Add(box);
        f.Controls.Add(copy);
        return box;
    }

    static void Show(Color c, bool remember)
    {
        swatch.BackColor = c;
        hex.Text = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        rgb.Text = string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B);
        hsl.Text = string.Format("hsl({0:0}, {1:0}%, {2:0}%)", c.GetHue(), Saturation(c) * 100, c.GetBrightness() * 100);
        if (!remember) return;
        var b = new Button { BackColor = c, Size = new Size(recent.Height - 8, recent.Height - 8), FlatStyle = FlatStyle.Flat };
        b.Click += (sender, e) => Show(c, false);
        recent.Controls.Add(b);
        recent.Controls.SetChildIndex(b, 0);
        if (recent.Controls.Count > 10) recent.Controls[10].Dispose();
    }

    // HSL saturation, which differs from the HSV one.
    static double Saturation(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        if (max == min) return 0;
        return (max - min) / (255.0 - Math.Abs(max + min - 255));
    }

    // Takes a picture of all screens, shows it full screen and reads the clicked pixel.
    static void PickFromScreen(Form owner)
    {
        owner.Opacity = 0;
        Application.DoEvents();
        System.Threading.Thread.Sleep(150);
        var area = SystemInformation.VirtualScreen;
        using (var shot = new Bitmap(area.Width, area.Height))
        {
            try
            {
                using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                using (var over = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = area, TopMost = true, ShowInTaskbar = false, Cursor = Cursors.Cross, KeyPreview = true, BackgroundImage = shot })
                {
                    over.MouseClick += (sender, e) =>
                    {
                        if (e.Button == MouseButtons.Left && e.X >= 0 && e.Y >= 0 && e.X < shot.Width && e.Y < shot.Height)
                            Show(shot.GetPixel(e.X, e.Y), true);
                        over.Close();
                    };
                    over.KeyDown += (sender, e) => { if (e.KeyCode == Keys.Escape) over.Close(); };
                    over.ShowDialog();
                }
            }
            catch (Exception ex) { MessageBox.Show("Could not capture the screen: " + ex.Message, "Better Colors"); }
            finally { owner.Opacity = 1; }
        }
    }
}
