static class Program {
[STAThread] static void Main() {
ApplicationConfiguration.Initialize();
var f = new Form { Text = "Better Clock", ClientSize = new Size(460, 300), BackColor = Color.FromArgb(28,32,40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), AutoScaleDimensions = new SizeF(96,96), AutoScaleMode = AutoScaleMode.Dpi, StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };
var p = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), FlowDirection = FlowDirection.TopDown, WrapContents = false };
f.Controls.Add(p);
Button B(string t) => new() { Text = t, Width = 420, Height = 38, FlatStyle = FlatStyle.Flat };
var now = new Label { Width = 420, Height = 70, Font = new Font("Consolas", 30f), TextAlign = ContentAlignment.MiddleCenter };
var watch = new Label { Width = 420, Height = 60, Font = new Font("Consolas", 24f), TextAlign = ContentAlignment.MiddleCenter };
var sw = new System.Diagnostics.Stopwatch();
var start = B("Start / Pause stopwatch"); var reset = B("Reset");
start.Click += (_, _) => { if (sw.IsRunning) sw.Stop(); else sw.Start(); };
reset.Click += (_, _) => sw.Reset();
var t = new System.Windows.Forms.Timer { Interval = 50, Enabled = true };
t.Tick += (_, _) => { now.Text = DateTime.Now.ToString("HH:mm:ss"); watch.Text = sw.Elapsed.ToString(@"hh\:mm\:ss\.ff"); };
p.Controls.AddRange(new Control[] { now, watch, start, reset });
Application.Run(f);
}}
