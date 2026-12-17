using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Program
{
    static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterTasks", "tasks.txt");
    static CheckedListBox list;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        var f = new Form { Text = "Better Tasks", ClientSize = new Size(460, 480), BackColor = Color.FromArgb(28, 32, 40), ForeColor = Color.White, Font = new Font("Segoe UI", 11f), StartPosition = FormStartPosition.CenterScreen, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath) };

        var input = new TextBox { Location = new Point(20, 20), Width = 320 };
        var add = new Button { Text = "Add", Location = new Point(350, 18), Size = new Size(90, 32), FlatStyle = FlatStyle.Flat };
        list = new CheckedListBox { Location = new Point(20, 64), Size = new Size(420, 350), IntegralHeight = false, CheckOnClick = true, BackColor = Color.FromArgb(38, 44, 54), ForeColor = Color.White, BorderStyle = BorderStyle.None };
        var delete = new Button { Text = "Delete selected", Location = new Point(20, 428), Size = new Size(205, 34), FlatStyle = FlatStyle.Flat };
        var clear = new Button { Text = "Clear finished", Location = new Point(235, 428), Size = new Size(205, 34), FlatStyle = FlatStyle.Flat };

        Load();
        add.Click += (sender, e) =>
        {
            var text = input.Text.Trim();
            if (text.Length == 0) return;
            list.Items.Add(text);
            input.Clear();
            Save(-1, false);
        };
        // ItemCheck runs before the box changes, so the new state is passed along.
        list.ItemCheck += (sender, e) => Save(e.Index, e.NewValue == CheckState.Checked);
        delete.Click += (sender, e) =>
        {
            if (list.SelectedIndex < 0) return;
            list.Items.RemoveAt(list.SelectedIndex);
            Save(-1, false);
        };
        clear.Click += (sender, e) =>
        {
            for (int i = list.Items.Count - 1; i >= 0; i--)
                if (list.GetItemChecked(i)) list.Items.RemoveAt(i);
            Save(-1, false);
        };

        f.Controls.AddRange(new Control[] { input, add, list, delete, clear });
        f.AcceptButton = add;
        // Set after the controls exist, so fixed positions follow the display scaling.
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.ResumeLayout(false);
        f.PerformLayout();
        Application.Run(f);
    }

    // One task per line: "1|text" when finished, "0|text" when open.
    static void Load()
    {
        try
        {
            if (!File.Exists(Store)) return;
            foreach (var line in File.ReadAllLines(Store))
                if (line.Length > 2) list.Items.Add(line.Substring(2), line[0] == '1');
        }
        catch (Exception ex) { MessageBox.Show("Could not read your tasks: " + ex.Message, "Better Tasks"); }
    }

    static void Save(int changed, bool state)
    {
        try
        {
            var lines = new List<string>();
            for (int i = 0; i < list.Items.Count; i++)
            {
                bool done = i == changed ? state : list.GetItemChecked(i);
                lines.Add((done ? "1|" : "0|") + list.Items[i]);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Store));
            File.WriteAllLines(Store + ".tmp", lines);
            if (File.Exists(Store)) File.Replace(Store + ".tmp", Store, null);
            else File.Move(Store + ".tmp", Store);
        }
        catch (Exception ex) { MessageBox.Show("Could not save your tasks: " + ex.Message, "Better Tasks"); }
    }
}
