using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Program
{
    static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterCalendar", "events.txt");
    static readonly SortedDictionary<DateTime, List<string>> events = new SortedDictionary<DateTime, List<string>>();
    static readonly Button[] days = new Button[42];
    static DateTime selected = DateTime.Today;
    static Label month, dayTitle;
    static ListBox list;
    static TextBox input;
    static bool readFailed;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        var f = new Form { Text = "Better Calendar", ClientSize = new Size(760, 440), BackColor = Color.FromArgb(28, 32, 40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };

        var previous = Make("<", 20, 16, 44, 34);
        var next = Make(">", 396, 16, 44, 34);
        var today = Make("Today", 20, 392, 420, 32);
        month = new Label { Location = new Point(70, 16), Size = new Size(320, 34), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 14f) };
        previous.Click += (sender, e) => Select(selected.AddMonths(-1));
        next.Click += (sender, e) => Select(selected.AddMonths(1));
        today.Click += (sender, e) => Select(DateTime.Today);
        f.Controls.AddRange(new Control[] { previous, month, next, today });

        // Week starts on the day set in Windows (Monday in Germany, Sunday in the US).
        var culture = CultureInfo.CurrentCulture;
        for (int i = 0; i < 7; i++)
        {
            var name = culture.DateTimeFormat.AbbreviatedDayNames[((int)culture.DateTimeFormat.FirstDayOfWeek + i) % 7];
            f.Controls.Add(new Label { Text = name, Location = new Point(20 + i * 60, 60), Size = new Size(60, 24), TextAlign = ContentAlignment.MiddleCenter });
        }
        for (int i = 0; i < 42; i++)
        {
            var b = Make("", 20 + i % 7 * 60, 88 + i / 7 * 50, 58, 48);
            b.Click += (sender, e) => Select((DateTime)((Button)sender).Tag);
            days[i] = b;
            f.Controls.Add(b);
        }

        dayTitle = new Label { Location = new Point(460, 22), Size = new Size(280, 26) };
        list = new ListBox { Location = new Point(460, 60), Size = new Size(280, 280), IntegralHeight = false, HorizontalScrollbar = true, BackColor = Color.FromArgb(38, 44, 54), ForeColor = Color.White, BorderStyle = BorderStyle.None };
        input = new TextBox { Location = new Point(460, 352), Width = 200 };
        var add = Make("Add", 668, 350, 72, 32);
        var delete = Make("Delete event", 460, 392, 280, 32);
        add.Click += (sender, e) => AddEvent();
        delete.Click += (sender, e) => DeleteEvent();
        f.Controls.AddRange(new Control[] { dayTitle, list, input, add, delete });
        f.AcceptButton = add;

        Read();
        Select(DateTime.Today);

        // Set after the controls exist, so fixed positions follow the display scaling.
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.ResumeLayout(false);
        f.PerformLayout();
        Application.Run(f);
    }

    static Button Make(string text, int x, int y, int w, int h)
    {
        return new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat };
    }

    // Shows the month of the given day. A dot marks days that have events.
    static void Select(DateTime day)
    {
        selected = day.Date;
        var first = new DateTime(selected.Year, selected.Month, 1);
        int lead = ((int)first.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        month.Text = first.ToString("MMMM yyyy");
        for (int i = 0; i < 42; i++)
        {
            var d = first.AddDays(i - lead);
            days[i].Tag = d;
            days[i].Text = d.Day + (events.ContainsKey(d) ? "\n•" : "");
            days[i].ForeColor = d.Month == selected.Month ? Color.White : Color.Gray;
            days[i].BackColor = d == selected ? Color.FromArgb(42, 151, 123) : d == DateTime.Today ? Color.FromArgb(60, 70, 86) : Color.FromArgb(28, 32, 40);
        }
        dayTitle.Text = selected.ToString("D");
        list.Items.Clear();
        if (events.ContainsKey(selected)) list.Items.AddRange(events[selected].ToArray());
    }

    static void AddEvent()
    {
        var text = input.Text.Trim();
        if (text.Length == 0) return;
        if (!events.ContainsKey(selected)) events[selected] = new List<string>();
        events[selected].Add(text);
        input.Clear();
        Save();
        Select(selected);
    }

    static void DeleteEvent()
    {
        if (list.SelectedIndex < 0) return;
        events[selected].RemoveAt(list.SelectedIndex);
        if (events[selected].Count == 0) events.Remove(selected);
        Save();
        Select(selected);
    }

    // One event per line: "2026-12-24|text".
    static void Read()
    {
        try
        {
            if (!File.Exists(Store)) return;
            foreach (var line in File.ReadAllLines(Store))
            {
                DateTime day;
                if (line.Length < 12 || !DateTime.TryParseExact(line.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) continue;
                if (!events.ContainsKey(day)) events[day] = new List<string>();
                events[day].Add(line.Substring(11));
            }
        }
        catch (Exception ex)
        {
            readFailed = true; // never overwrite a file that could not be read
            MessageBox.Show("Could not read your events, so changes will not be saved: " + ex.Message, "Better Calendar");
        }
    }

    static void Save()
    {
        if (readFailed) return;
        try
        {
            var lines = events.SelectMany(day => day.Value.Select(text => day.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + text));
            Directory.CreateDirectory(Path.GetDirectoryName(Store));
            File.WriteAllLines(Store + ".tmp", lines);
            if (File.Exists(Store)) File.Replace(Store + ".tmp", Store, null);
            else File.Move(Store + ".tmp", Store);
        }
        catch (Exception ex) { MessageBox.Show("Could not save your events: " + ex.Message, "Better Calendar"); }
    }
}
