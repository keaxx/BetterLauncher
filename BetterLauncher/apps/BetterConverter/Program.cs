static class Program {
[STAThread] static void Main() {
ApplicationConfiguration.Initialize();
var f = new Form { Text = "Better Converter", ClientSize = new Size(460, 300), BackColor = Color.FromArgb(28,32,40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), AutoScaleDimensions = new SizeF(96,96), AutoScaleMode = AutoScaleMode.Dpi, StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };
var p = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), FlowDirection = FlowDirection.TopDown, WrapContents = false };
f.Controls.Add(p);
Button B(string t) => new() { Text = t, Width = 420, Height = 38, FlatStyle = FlatStyle.Flat };
var units = new (string Name, Func<double,double> Do)[] {
 ("km to miles", v => v / 1.609344), ("miles to km", v => v * 1.609344),
 ("kg to pounds", v => v / 0.45359237), ("pounds to kg", v => v * 0.45359237),
 ("cm to inches", v => v / 2.54), ("inches to cm", v => v * 2.54),
 ("Celsius to Fahrenheit", v => v * 9 / 5 + 32), ("Fahrenheit to Celsius", v => (v - 32) * 5 / 9) };
var kind = new ComboBox { Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
foreach (var u in units) kind.Items.Add(u.Name);
var input = new TextBox { Width = 420, Text = "1" };
var result = new Label { Width = 420, Height = 70, Font = new Font("Consolas", 24f), TextAlign = ContentAlignment.MiddleCenter };
void Run() => result.Text = double.TryParse(input.Text, out var v) ? units[kind.SelectedIndex].Do(v).ToString("0.######") : "Enter a number";
kind.SelectedIndexChanged += (_, _) => Run(); input.TextChanged += (_, _) => Run(); kind.SelectedIndex = 0;
p.Controls.AddRange(new Control[] { kind, input, result });
Application.Run(f);
}}
