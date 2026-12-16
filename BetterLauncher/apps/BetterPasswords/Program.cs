static class Program {
[STAThread] static void Main() {
ApplicationConfiguration.Initialize();
var f = new Form { Text = "Better Passwords", ClientSize = new Size(460, 300), BackColor = Color.FromArgb(28,32,40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), AutoScaleDimensions = new SizeF(96,96), AutoScaleMode = AutoScaleMode.Dpi, StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };
var p = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), FlowDirection = FlowDirection.TopDown, WrapContents = false };
f.Controls.Add(p);
Button B(string t) => new() { Text = t, Width = 420, Height = 38, FlatStyle = FlatStyle.Flat };
var label = new Label { AutoSize = true, Text = "Length" };
var len = new NumericUpDown { Width = 420, Minimum = 8, Maximum = 64, Value = 20 };
var symbols = new CheckBox { AutoSize = true, Text = "Include symbols", Checked = true };
var output = new TextBox { Width = 420, ReadOnly = true, Font = new Font("Consolas", 12f), Multiline = true, Height = 56 };
var make = B("Generate"); var copy = B("Copy");
make.Click += (_, _) => {
 var set = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789" + (symbols.Checked ? "!#$%&*+-=?@_" : "");
 output.Text = new string(System.Security.Cryptography.RandomNumberGenerator.GetItems<char>(set, (int)len.Value)); };
copy.Click += (_, _) => { if (output.Text != "") Clipboard.SetText(output.Text); };
make.PerformClick();
p.Controls.AddRange(new Control[] { label, len, symbols, output, make, copy });
Application.Run(f);
}}
