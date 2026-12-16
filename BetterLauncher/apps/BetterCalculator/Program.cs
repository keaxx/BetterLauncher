using System.Globalization;
using Better;

static class Program
{
[STAThread]
static void Main()
{
    ApplicationConfiguration.Initialize();
    Application.Run(Build());
}

static Form Build()
{
    Color back = Color.FromArgb(28, 27, 34), key = Color.FromArgb(52, 51, 62), accent = Color.FromArgb(20, 160, 133);
    var form = new Form { Text = "Better Calculator", ClientSize = new Size(640, 500), MinimumSize = new Size(520, 440), BackColor = back, ForeColor = Color.White, Font = new Font("Segoe UI", 11f), AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), StartPosition = FormStartPosition.CenterScreen };
    var input = new TextBox { Dock = DockStyle.Top, Font = new Font("Consolas", 22f), BackColor = back, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Right };
    var preview = new Label { Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.Silver };
    var history = new ListBox { Dock = DockStyle.Right, Width = 220, BackColor = back, ForeColor = Color.White, BorderStyle = BorderStyle.None, HorizontalScrollbar = true };
    var pad = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 6 };
    form.Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
    double ans = 0;

    string Solve() => Formula.Eval(input.Text, n => n == "ANS" ? ans : throw new FormatException($"Unknown name {n}")).ToString("G15", CultureInfo.InvariantCulture);
    void Put(string text)
    {
        input.SelectedText = text;
        int at = input.SelectionStart;
        input.Focus();
        input.Select(at, 0);
    }
    void Set(string text) { input.Text = text; input.Focus(); input.Select(text.Length, 0); }
    void Commit()
    {
        try
        {
            string result = Solve();
            history.Items.Insert(0, $"{input.Text} = {result}");
            ans = double.Parse(result, CultureInfo.InvariantCulture);
            Set(ans < 0 ? $"({result})" : result);
        }
        catch (Exception ex) when (ex is FormatException or ArithmeticException) { preview.Text = ex.Message; }
    }

    input.TextChanged += (_, _) =>
    {
        try { preview.Text = input.Text.Length == 0 ? "" : "= " + Solve(); }
        catch (Exception ex) when (ex is FormatException or ArithmeticException) { preview.Text = ""; }
    };
    input.KeyDown += (_, e) =>
    {
        if (e.KeyCode is not (Keys.Enter or Keys.Escape or Keys.Decimal)) return;
        e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.Enter) Commit();
        else if (e.KeyCode == Keys.Escape) input.Clear();
        else Put(".");
    };
    history.DoubleClick += (_, _) => { if (history.SelectedItem is string line) Set(line[..line.LastIndexOf(" = ")]); };

    string[] keys = { "sin(", "cos(", "tan(", "ln(", "log(", "sqrt(", "^", "(", ")", "%", "7", "8", "9", "/", "C", "4", "5", "6", "*", "⌫", "1", "2", "3", "-", "pi", "0", ".", "ans", "+", "=" };
    for (int c = 0; c < 5; c++) pad.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
    for (int r = 0; r < 6; r++) pad.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 6));
    foreach (string k in keys)
    {
        var b = new Button { Text = k.TrimEnd('('), Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = k == "=" ? accent : key, Margin = new Padding(3) };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) =>
        {
            if (k == "=") Commit();
            else if (k == "C") { input.Clear(); input.Focus(); }
            else if (k == "⌫")
            {
                if (input.SelectionLength == 0 && input.SelectionStart > 0) input.Select(input.SelectionStart - 1, 1);
                Put("");
            }
            else Put(k);
        };
        pad.Controls.Add(b);
    }
    form.Controls.AddRange(new Control[] { pad, history, preview, input });
    form.Shown += (_, _) => input.Focus();
    var historyMenu = new ContextMenuStrip();
    historyMenu.Items.Add("Copy line", null, (_, _) => { if (history.SelectedItem is string line) Clipboard.SetText(line); });
    historyMenu.Items.Add("Clear history", null, (_, _) => history.Items.Clear());
    history.ContextMenuStrip = historyMenu;
    form.KeyPreview = true;
    form.KeyDown += (_, e) =>
    {
        if (!(e.Control && e.Shift && e.KeyCode == Keys.C) || preview.Text.Length < 3 || !preview.Text.StartsWith("= ")) return;
        Clipboard.SetText(preview.Text[2..]);
        e.SuppressKeyPress = true;
    };
    string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterCalculator", "history.txt");
    try { if (File.Exists(store)) history.Items.AddRange(File.ReadAllLines(store).Where(l => l.Contains(" = ")).Take(200).ToArray()); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { preview.Text = "History not loaded"; }
    form.FormClosing += (_, _) =>
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(store));
            File.WriteAllLines(store, history.Items.Cast<string>().Take(200));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(form, ex.Message, form.Text); }
    };
    return form;
}
}
