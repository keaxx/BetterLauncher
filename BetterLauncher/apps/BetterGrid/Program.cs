using System.Globalization;
using System.Text;
using Better;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new GridForm());
    }
}

sealed class GridForm : Form
{
    const int Cols = 26, Rows = 1000;
    string[,] raw = new string[Cols, Rows];
    readonly Dictionary<string, double?> cache = new();
    readonly HashSet<string> visiting = new();
    readonly DataGridView grid = new() { Dock = DockStyle.Fill, VirtualMode = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, EnableHeadersVisualStyles = false, RowHeadersWidth = 64 };
    readonly TextBox bar = new() { Dock = DockStyle.Top, PlaceholderText = "Value or formula, e.g. =SUM(A1:A10)" };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 28 };
    Point editing = new(-1, -1);
    readonly LinkedList<string[,]> undo = new();
    string path;
    bool dirty;

    public GridForm()
    {
        Color back = Color.FromArgb(28, 27, 34), head = Color.FromArgb(43, 42, 51);
        Text = "Better Grid";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        ClientSize = new Size(1000, 620);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        BackColor = head;
        ForeColor = Color.White;
        bar.BackColor = grid.BackgroundColor = back;
        bar.ForeColor = Color.White;
        grid.GridColor = Color.FromArgb(82, 82, 94);
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = back, ForeColor = Color.White };
        grid.ColumnHeadersDefaultCellStyle = grid.RowHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = head, ForeColor = Color.White };
        for (int c = 0; c < Cols; c++)
        {
            string letter = ((char)('A' + c)).ToString();
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = letter, SortMode = DataGridViewColumnSortMode.NotSortable });
        }
        grid.RowCount = Rows;
        for (int r = 0; r < Rows; r++) grid.Rows[r].HeaderCell.Value = (r + 1).ToString();

        grid.CellValueNeeded += (_, e) => e.Value = editing == new Point(e.ColumnIndex, e.RowIndex) ? raw[e.ColumnIndex, e.RowIndex] : Display(e.ColumnIndex, e.RowIndex);
        grid.CellValuePushed += (_, e) => {
            if ((e.Value?.ToString() ?? "") == (raw[e.ColumnIndex, e.RowIndex] ?? "")) return;
            Snapshot();
            Store(e.ColumnIndex, e.RowIndex, e.Value?.ToString());
            Changed();
        };
        grid.CellBeginEdit += (_, e) => editing = new Point(e.ColumnIndex, e.RowIndex);
        grid.CellEndEdit += (_, _) => { editing = new Point(-1, -1); ShowCell(); grid.Invalidate(); };
        grid.CurrentCellChanged += (_, _) => ShowCell();
        grid.SelectionChanged += (_, _) => Totals();
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                Snapshot();
                foreach (DataGridViewCell cell in grid.SelectedCells) Store(cell.ColumnIndex, cell.RowIndex, null);
                Changed();
            }
            else if (e.Control && e.KeyCode == Keys.V) Paste();
            else if (e.Control && e.KeyCode == Keys.Z)
            {
                if (undo.Last is { } last) { raw = last.Value; undo.RemoveLast(); Changed(); }
            }
            else return;
            e.Handled = true;
        };
        bar.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || grid.CurrentCell == null) return;
            e.SuppressKeyPress = true;
            Snapshot();
            Store(grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex, bar.Text);
            Changed();
            grid.Focus();
        };

        var menu = new MenuStrip { BackColor = head };
        menu.Items.Add("New", null, (_, _) => { if (Discard()) { raw = new string[Cols, Rows]; undo.Clear(); path = null; Changed(); dirty = false; } });
        menu.Items.Add("Open", null, (_, _) => Open());
        menu.Items.Add("Save", null, (_, _) => Save());
        foreach (ToolStripItem item in menu.Items) item.ForeColor = Color.White;
        Controls.AddRange(new Control[] { grid, bar, menu, status });
        MainMenuStrip = menu;
        FormClosing += (_, e) => e.Cancel = !Discard();
    }

    void Snapshot()
    {
        undo.AddLast((string[,])raw.Clone());
        if (undo.Count > 50) undo.RemoveFirst();
    }

    void Store(int c, int r, string text) => raw[c, r] = string.IsNullOrEmpty(text) ? null : text;

    void Changed() { cache.Clear(); dirty = true; ShowCell(); grid.Invalidate(); }

    void ShowCell()
    {
        if (grid.CurrentCell is not { } cell) return;
        bar.Text = raw[cell.ColumnIndex, cell.RowIndex] ?? "";
        status.Text = $"{(char)('A' + cell.ColumnIndex)}{cell.RowIndex + 1}";
        Totals();
    }

    void Totals()
    {
        if (grid.CurrentCell is not { } cell) return;
        var numbers = new List<double>();
        foreach (DataGridViewCell c in grid.SelectedCells)
            if (double.TryParse(Display(c.ColumnIndex, c.RowIndex), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) numbers.Add(n);
        status.Text = $"{(char)('A' + cell.ColumnIndex)}{cell.RowIndex + 1}";
        if (numbers.Count > 1) status.Text += $"    Sum {numbers.Sum():G12}    Average {numbers.Average():G12}    Count {numbers.Count}";
    }

    double? Value(string name)
    {
        var (c, r) = Formula.Cell(name);
        if (c >= Cols || r >= Rows) throw new FormatException($"{name} is outside the sheet");
        if (cache.TryGetValue(name, out var known)) return known;
        string text = raw[c, r];
        if (text == null) return null;
        if (!text.StartsWith('='))
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n : null;
        if (!visiting.Add(name)) throw new FormatException("Circular reference");
        try { return cache[name] = Formula.Eval(text[1..], Value); }
        finally { visiting.Remove(name); }
    }

    string Display(int c, int r)
    {
        string text = raw[c, r];
        if (text == null || !text.StartsWith('=')) return text;
        try { return Value($"{(char)('A' + c)}{r + 1}")?.ToString("G12", CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is FormatException or ArithmeticException) { return "#ERR " + ex.Message; }
    }

    void Paste()
    {
        if (grid.CurrentCell is not { } start || !Clipboard.ContainsText()) return;
        string[] lines = Clipboard.GetText().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        Snapshot();
        for (int r = 0; r < lines.Length && start.RowIndex + r < Rows; r++)
        {
            string[] parts = lines[r].Split('\t');
            for (int c = 0; c < parts.Length && start.ColumnIndex + c < Cols; c++)
                Store(start.ColumnIndex + c, start.RowIndex + r, parts[c]);
        }
        Changed();
    }

    bool Discard()
    {
        grid.EndEdit();
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Save changes?", Text, MessageBoxButtons.YesNoCancel);
        return answer == DialogResult.No || (answer == DialogResult.Yes && Save());
    }

    bool Save()
    {
        grid.EndEdit();
        using var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = path ?? "sheet.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        int lastRow = -1, lastCol = 0;
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                if (raw[c, r] != null) { lastRow = r; lastCol = Math.Max(lastCol, c); }
        var csv = new StringBuilder();
        for (int r = 0; r <= lastRow; r++)
            csv.AppendLine(string.Join(",", Enumerable.Range(0, lastCol + 1).Select(c => "\"" + (raw[c, r] ?? "").Replace("\"", "\"\"") + "\"")));
        try { File.WriteAllText(path = dialog.FileName, csv.ToString(), new UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, Text); return false; }
        dirty = false;
        return true;
    }

    void Open()
    {
        if (!Discard()) return;
        using var dialog = new OpenFileDialog { Filter = "CSV (*.csv)|*.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var loaded = new string[Cols, Rows];
            string text = File.ReadAllText(dialog.FileName);
            var field = new StringBuilder();
            bool quoted = false;
            int c = 0, r = 0;
            void End()
            {
                if (field.Length > 0)
                {
                    if (c >= Cols || r >= Rows) throw new IOException($"File is larger than {Cols} columns by {Rows} rows.");
                    loaded[c, r] = field.ToString();
                }
                field.Clear();
            }
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (quoted)
                {
                    if (ch != '"') field.Append(ch);
                    else if (i + 1 < text.Length && text[i + 1] == '"') field.Append(text[++i]);
                    else quoted = false;
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { End(); c++; }
                else if (ch == '\n') { End(); c = 0; r++; }
                else if (ch != '\r') field.Append(ch);
            }
            End();
            raw = loaded;
            undo.Clear();
            path = dialog.FileName;
            Changed();
            dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, Text); }
    }
}
