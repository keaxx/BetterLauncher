using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

static class Program
{
    static readonly Stopwatch watch = new Stopwatch();
    static NumericUpDown work, rest;
    static Label phase, time, count;
    static bool resting;
    static int sessions;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        var f = new Form { Text = "Better Focus", ClientSize = new Size(460, 340), BackColor = Color.FromArgb(28, 32, 40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };

        phase = new Label { Location = new Point(20, 16), Size = new Size(420, 30), TextAlign = ContentAlignment.MiddleCenter };
        time = new Label { Location = new Point(20, 50), Size = new Size(420, 90), Font = new Font("Consolas", 48f), TextAlign = ContentAlignment.MiddleCenter };
        count = new Label { Location = new Point(20, 144), Size = new Size(420, 30), TextAlign = ContentAlignment.MiddleCenter };
        work = new NumericUpDown { Location = new Point(140, 188), Width = 70, Minimum = 1, Maximum = 180, Value = 25 };
        rest = new NumericUpDown { Location = new Point(370, 188), Width = 70, Minimum = 1, Maximum = 60, Value = 5 };
        var start = new Button { Text = "Start / Pause", Location = new Point(20, 236), Size = new Size(420, 38), FlatStyle = FlatStyle.Flat };
        var skip = new Button { Text = "Skip", Location = new Point(20, 282), Size = new Size(205, 38), FlatStyle = FlatStyle.Flat };
        var reset = new Button { Text = "Reset", Location = new Point(235, 282), Size = new Size(205, 38), FlatStyle = FlatStyle.Flat };

        start.Click += (sender, e) => { if (watch.IsRunning) watch.Stop(); else watch.Start(); };
        skip.Click += (sender, e) => Next(false);
        reset.Click += (sender, e) => { watch.Reset(); resting = false; sessions = 0; Draw(); };
        work.ValueChanged += (sender, e) => Draw();
        rest.ValueChanged += (sender, e) => Draw();

        var timer = new System.Windows.Forms.Timer { Interval = 200, Enabled = true };
        timer.Tick += (sender, e) =>
        {
            if (watch.IsRunning && Left() <= TimeSpan.Zero)
            {
                Next(true);
                System.Media.SystemSounds.Exclamation.Play();
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                f.Activate();
            }
            Draw();
        };

        f.Controls.AddRange(new Control[] { phase, time, count, work, rest, start, skip, reset,
            new Label { Text = "Focus (min)", Location = new Point(20, 190), AutoSize = true },
            new Label { Text = "Break (min)", Location = new Point(250, 190), AutoSize = true } });
        Draw();
        // Set after the controls exist, so fixed positions follow the display scaling.
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.ResumeLayout(false);
        f.PerformLayout();
        Application.Run(f);
    }

    static TimeSpan Left()
    {
        return TimeSpan.FromMinutes((double)(resting ? rest.Value : work.Value)) - watch.Elapsed;
    }

    // The next phase waits for Start, so a break never runs unnoticed.
    static void Next(bool finished)
    {
        if (finished && !resting) sessions++;
        resting = !resting;
        watch.Reset();
        Draw();
    }

    static void Draw()
    {
        var left = Left() > TimeSpan.Zero ? Left() : TimeSpan.Zero;
        int seconds = (int)Math.Ceiling(left.TotalSeconds);
        phase.Text = resting ? "Break" : "Focus";
        time.Text = string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        count.Text = "Finished focus sessions: " + sessions;
    }
}
