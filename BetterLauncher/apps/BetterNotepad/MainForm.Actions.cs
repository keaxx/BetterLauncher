using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace BetterNotepad;

public sealed partial class MainForm
{
    // =====================================================================
    //  Tabs / documents
    // =====================================================================
    Doc NewDoc() => AddDoc(new Doc(), "");

    Doc AddDoc(Doc d, string text)
    {
        d.Editor = MakeEditor(d);
        d.Loading = true;
        d.Editor.Text = text;
        d.Editor.ClearUndo();
        d.Editor.Select(0, 0);
        d.Loading = false;

        var b = new ToolStripButton
        {
            Tag = d, DisplayStyle = ToolStripItemDisplayStyle.Text,
            Padding = new Padding(10, 5, 10, 5), Margin = new Padding(1, 2, 1, 0),
            ToolTipText = "Middle-click or Ctrl+W to close",
        };
        b.Click += (_, _) => SwitchTo(d);
        b.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseDoc(d); };
        d.Tab = b;
        tabStrip.Items.Insert(docs.Count, b);
        docs.Add(d);
        UpdateTabText(d);
        SwitchTo(d);
        return d;
    }

    void SwitchTo(Doc d)
    {
        cur = d;
        textStale = true;
        foreach (var x in docs) { x.Editor.Visible = x == d; x.Tab.Checked = x == d; }
        d.Editor.Focus();
        gutter.Invalidate();
        UpdateTitle();
        UpdatePos();
        UpdateStats();
        UpdateFormatStatus();
        if (!restoring) SaveSession();
    }

    bool CloseDoc(Doc d)
    {
        if (d == null) return false;
        if (d.Dirty)
        {
            bool auto = d.Path != null && cfg.Autosave && !d.Conflict;
            if (auto) { if (!WriteFile(d, true)) return false; }
            else if (d.Path != null || d.Editor.TextLength > 0)
            {
                var r = MessageBox.Show(this, $"Save changes to \"{d.Title}\"?", "Better Notepad",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return false;
                if (r == DialogResult.Yes && !SaveDoc(d, false)) return false;
            }
        }
        DeleteDraft(d);
        int i = docs.IndexOf(d);
        docs.Remove(d);
        tabStrip.Items.Remove(d.Tab);
        d.Tab.Dispose();
        editorHost.Controls.Remove(d.Editor);
        d.Editor.Dispose();
        if (docs.Count == 0) NewDoc();
        else if (cur == d) SwitchTo(docs[Math.Min(i, docs.Count - 1)]);
        SaveSession();
        return true;
    }

    void UpdateTabText(Doc d)
    {
        string t = d.Title.Length > 26 ? d.Title.Substring(0, 25) + "\u2026" : d.Title;
        d.Tab.Text = (d.Dirty ? "\u25CF " : "") + t;
        d.Tab.ToolTipText = (d.Path ?? "Untitled (kept as a draft until you save it)") + "  \u2022  middle-click to close";
    }

    void UpdateTitle()
    {
        if (cur == null) return;
        Text = (cur.Dirty ? "\u25CF " : "") + cur.Title + " \u2014 Better Notepad";
    }

    void OnEditorChanged(Doc d)
    {
        if (d.Loading) return;
        d.Dirty = true;
        UpdateTabText(d);
        if (d != cur) return;
        textStale = true;
        UpdateTitle();
        UpdatePos();
        gutter.Invalidate();
        statsTimer.Stop(); statsTimer.Start();
        SetSaveStatus("Unsaved changes\u2026");
        // throttle: save at most once per interval while typing, and always after the last keystroke
        if (!autosaveTimer.Enabled)
        {
            autosaveTimer.Interval = (int)(Math.Max(0.5, cfg.AutosaveSeconds) * 1000);
            autosaveTimer.Start();
        }
    }

    // =====================================================================
    //  Open / save
    // =====================================================================
    void OpenDialog()
    {
        using var dlg = new OpenFileDialog { Multiselect = true, Filter = "All files|*.*|Text files|*.txt|Markdown|*.md" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        foreach (var f in dlg.FileNames) OpenFile(f);
    }

    Doc OpenFile(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            var existing = docs.FirstOrDefault(x => x.Path != null && string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null) { SwitchTo(existing); return existing; }

            // reuse an empty untitled tab instead of piling up blanks
            Doc blank = docs.Count == 1 && docs[0].Path == null && !docs[0].Dirty && docs[0].Editor.TextLength == 0 ? docs[0] : null;

            if (!File.Exists(path))
            {
                if (!Directory.Exists(Path.GetDirectoryName(path))) { Err($"Can't find \"{path}\"."); return null; }
                var nd = new Doc { Path = path, Title = Path.GetFileName(path) };
                var created = AddDoc(nd, "");
                if (blank != null) CloseBlank(blank);
                return created;
            }

            var fi = new FileInfo(path);
            if (fi.Length > 60_000_000 &&
                MessageBox.Show(this, $"\"{fi.Name}\" is {fi.Length / 1048576} MB. Opening it may be slow. Continue?", "Better Notepad",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return null;

            byte[] bytes = File.ReadAllBytes(path);
            var (text, enc, eol) = Enc.Read(bytes);
            if (enc is not UnicodeEncoding && Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8000)) >= 0 &&
                MessageBox.Show(this, $"\"{fi.Name}\" looks like a binary file. Open it anyway?", "Better Notepad",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return null;

            var d = new Doc { Path = path, Title = fi.Name, Enc = enc, Eol = eol, DiskUtc = File.GetLastWriteTimeUtc(path) };
            var doc = AddDoc(d, text);
            if (blank != null) CloseBlank(blank);
            AddRecent(path);
            return doc;
        }
        catch (Exception ex) { Err(ex.Message); return null; }
    }

    void CloseBlank(Doc blank)
    {
        if (docs.Count < 2) return;
        int cr = docs.IndexOf(cur);
        docs.Remove(blank);
        tabStrip.Items.Remove(blank.Tab);
        blank.Tab.Dispose();
        editorHost.Controls.Remove(blank.Editor);
        blank.Editor.Dispose();
        if (cur == blank) SwitchTo(docs[^1]);
    }

    bool SaveDoc(Doc d, bool saveAs)
    {
        if (d == null) return false;
        if (d.Path == null || saveAs)
        {
            using var dlg = new SaveFileDialog
            {
                Filter = "Text files|*.txt|Markdown|*.md|All files|*.*",
                FileName = d.Path != null ? Path.GetFileName(d.Path) : (d.Title == "Untitled" ? "Untitled.txt" : d.Title),
                OverwritePrompt = true,
            };
            if (d.Path != null) dlg.InitialDirectory = Path.GetDirectoryName(d.Path);
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            d.Path = dlg.FileName;
            d.Title = Path.GetFileName(d.Path);
            d.Conflict = false;
        }
        else if (d.Conflict && File.Exists(d.Path))
        {
            if (MessageBox.Show(this, $"\"{d.Title}\" was changed on disk by something else.\nOverwrite it with your version?",
                    "Better Notepad", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
            d.Conflict = false;
        }
        bool ok = WriteFile(d, false);
        if (ok) { AddRecent(d.Path); UpdateTabText(d); UpdateTitle(); }
        return ok;
    }

    void SaveAll()
    {
        foreach (var d in docs.Where(x => x.Dirty).ToList()) SaveDoc(d, false);
    }

    /// <summary>Atomic write: temp file, then swap, so a crash can never leave a half-written file.</summary>
    bool WriteFile(Doc d, bool silent)
    {
        try
        {
            string text = d.Editor.Text.Replace("\n", d.Eol);
            byte[] bytes = Enc.GetBytes(d.Enc, text);
            string tmp = d.Path + ".~tmp";
            File.WriteAllBytes(tmp, bytes);
            try
            {
                if (File.Exists(d.Path)) File.Replace(tmp, d.Path, null);
                else File.Move(tmp, d.Path);
            }
            catch
            {
                File.WriteAllBytes(d.Path, bytes); // e.g. network share without Replace support
                try { File.Delete(tmp); } catch { }
            }
            d.DiskUtc = File.GetLastWriteTimeUtc(d.Path);
            d.Dirty = false;
            d.Conflict = false;
            DeleteDraft(d);
            UpdateTabText(d);
            if (d == cur) { UpdateTitle(); SetSaveStatus((silent ? "Autosaved " : "Saved ") + DateTime.Now.ToString("HH:mm:ss")); }
            return true;
        }
        catch (Exception ex)
        {
            WriteDraft(d);
            if (silent) SetSaveStatus("Could not save: " + ex.Message + " (draft kept)");
            else Err("Could not save:\n" + ex.Message);
            return false;
        }
    }

    // =====================================================================
    //  Autosave, drafts, session
    // =====================================================================
    void WriteDraft(Doc d)
    {
        try
        {
            d.DraftFile ??= Path.Combine(Paths.Drafts, Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(d.DraftFile, d.Editor.Text, new UTF8Encoding(false));
        }
        catch { }
    }

    void DeleteDraft(Doc d)
    {
        try { if (d.DraftFile != null && File.Exists(d.DraftFile)) File.Delete(d.DraftFile); } catch { }
        d.DraftFile = null;
    }

    void AutosaveNow()
    {
        autosaveTimer.Stop();
        AutosaveTick();
    }

    void AutosaveTick()
    {
        autosaveTimer.Stop();
        foreach (var d in docs.Where(x => x.Dirty).ToList())
        {
            if (d.Path != null && cfg.Autosave)
            {
                if (File.Exists(d.Path) && File.GetLastWriteTimeUtc(d.Path) != d.DiskUtc)
                {
                    d.Conflict = true; // never silently overwrite someone else's change
                    WriteDraft(d);
                    if (d == cur) SetSaveStatus("File changed on disk \u2013 your edits are kept as a draft. Ctrl+S to overwrite.");
                    continue;
                }
                if (!WriteFile(d, true)) continue;
            }
            else
            {
                WriteDraft(d);
                if (d == cur) SetSaveStatus("Draft saved " + DateTime.Now.ToString("HH:mm:ss"));
            }
        }
        SaveSession();
    }

    void SaveSession()
    {
        if (restoring) return;
        try
        {
            var s = new Session { Active = Math.Max(0, docs.IndexOf(cur)) };
            foreach (var d in docs)
            {
                s.Docs.Add(new SessionDoc
                {
                    Path = d.Path, Draft = d.DraftFile, Dirty = d.Dirty, Title = d.Title,
                    Eol = d.Eol, Enc = Enc.Key(d.Enc), DiskTicks = d.DiskUtc.Ticks,
                    Sel = d.Editor.SelectionStart,
                });
            }
            Directory.CreateDirectory(Paths.Data);
            string tmp = Paths.SessionFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s));
            File.Move(tmp, Paths.SessionFile, true);
        }
        catch { }
    }

    void RestoreSession()
    {
        Session s = null;
        try { s = JsonSerializer.Deserialize<Session>(File.ReadAllText(Paths.SessionFile)); } catch { }
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int active = -1;
        if (s?.Docs != null)
        {
            for (int i = 0; i < s.Docs.Count; i++)
            {
                var e = s.Docs[i];
                Doc d = null;
                try
                {
                    bool hasDraft = !string.IsNullOrEmpty(e.Draft) && File.Exists(e.Draft);
                    if (e.Dirty && hasDraft)
                    {
                        string text = File.ReadAllText(e.Draft, Encoding.UTF8);
                        d = new Doc
                        {
                            Path = e.Path, Title = e.Title ?? "Untitled", DraftFile = e.Draft,
                            Enc = Enc.FromKey(e.Enc), Eol = e.Eol ?? "\r\n",
                        };
                        AddDoc(d, text);
                        d.Dirty = true;
                        if (e.Path != null && File.Exists(e.Path))
                        {
                            d.DiskUtc = new DateTime(e.DiskTicks, DateTimeKind.Utc);
                            if (File.GetLastWriteTimeUtc(e.Path) != d.DiskUtc) d.Conflict = true;
                        }
                        UpdateTabText(d);
                        used.Add(e.Draft);
                    }
                    else if (e.Path != null && File.Exists(e.Path))
                    {
                        d = OpenFile(e.Path);
                    }
                    if (d != null)
                    {
                        d.Editor.Select(Math.Clamp(e.Sel, 0, d.Editor.TextLength), 0);
                        if (i == s.Active) active = docs.IndexOf(d);
                    }
                }
                catch { }
            }
        }
        // remove orphaned drafts
        try
        {
            foreach (var f in Directory.GetFiles(Paths.Drafts))
                if (!used.Contains(f)) File.Delete(f);
        }
        catch { }
        if (active >= 0 && active < docs.Count) SwitchTo(docs[active]);
    }

    /// <summary>When the window is activated: pick up changes made to the file by other programs.</summary>
    void CheckExternal()
    {
        var d = cur;
        if (d?.Path == null || restoring || !File.Exists(d.Path)) return;
        var t = File.GetLastWriteTimeUtc(d.Path);
        if (t == d.DiskUtc) return;
        if (!d.Dirty)
        {
            try
            {
                var (text, enc, eol) = Enc.Read(File.ReadAllBytes(d.Path));
                int sel = d.Editor.SelectionStart;
                d.Loading = true;
                d.Editor.Text = text;
                d.Loading = false;
                d.Editor.Select(Math.Min(sel, d.Editor.TextLength), 0);
                d.Enc = enc; d.Eol = eol; d.DiskUtc = t;
                textStale = true;
                SetSaveStatus("Reloaded \u2013 file changed on disk");
                UpdateFormatStatus();
            }
            catch { }
        }
        else if (!d.Conflict)
        {
            d.Conflict = true;
            SetSaveStatus("File changed on disk \u2013 your edits are kept. Ctrl+S to overwrite.");
        }
    }

    // =====================================================================
    //  Recent files, misc file commands
    // =====================================================================
    void AddRecent(string path)
    {
        cfg.Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        cfg.Recent.Insert(0, path);
        if (cfg.Recent.Count > 12) cfg.Recent.RemoveRange(12, cfg.Recent.Count - 12);
    }

    void BuildRecent()
    {
        miRecent.DropDownItems.Clear();
        foreach (var p in cfg.Recent.Where(File.Exists).ToList())
        {
            string path = p;
            miRecent.DropDownItems.Add(path, null, (_, _) => OpenFile(path));
        }
        if (miRecent.DropDownItems.Count == 0) miRecent.DropDownItems.Add(new ToolStripMenuItem("(empty)") { Enabled = false });
        else
        {
            miRecent.DropDownItems.Add(new ToolStripSeparator());
            miRecent.DropDownItems.Add("Clear list", null, (_, _) => cfg.Recent.Clear());
        }
        ThemeItems(miRecent.DropDownItems);
    }

    void ShowInExplorer()
    {
        if (cur?.Path == null || !File.Exists(cur.Path)) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{cur.Path}\"") { UseShellExecute = true }); } catch { }
    }

    void Err(string msg) => MessageBox.Show(this, msg, "Better Notepad", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    // =====================================================================
    //  Status bar
    // =====================================================================
    void SetSaveStatus(string s) { stSave.Text = s; }

    void UpdatePos()
    {
        if (cur == null) return;
        string t = GetText();
        int s = Math.Min(cur.Editor.SelectionStart, t.Length);
        var sp = t.AsSpan(0, s);
        int line = sp.Count('\n') + 1;
        int col = s - sp.LastIndexOf('\n');
        int len = cur.Editor.SelectionLength;
        stPos.Text = len > 0 ? $"Ln {line}, Col {col}  ({len:N0} sel.)" : $"Ln {line}, Col {col}";
    }

    void UpdateStats()
    {
        if (cur == null) return;
        string t = GetText();
        int words = 0; bool inWord = false;
        foreach (char c in t)
        {
            if (char.IsWhiteSpace(c)) inWord = false;
            else if (!inWord) { inWord = true; words++; }
        }
        stStats.Text = $"{words:N0} words  {t.Length:N0} chars";
    }

    void UpdateFormatStatus()
    {
        if (cur == null) return;
        stEnc.Text = Enc.Label(cur.Enc);
        stEol.Text = cur.Eol == "\n" ? "LF" : "CRLF";
    }

    void UpdateFormatChecks()
    {
        if (cur == null) return;
        string key = Enc.Key(cur.Enc);
        foreach (ToolStripMenuItem mi in miEnc.DropDownItems) mi.Checked = (string)mi.Tag == key;
        foreach (ToolStripMenuItem mi in miEol.DropDownItems) mi.Checked = (string)mi.Tag == cur.Eol;
        foreach (ToolStripMenuItem mi in miDelay.DropDownItems) mi.Checked = Math.Abs((double)mi.Tag - cfg.AutosaveSeconds) < 0.01;
        miWrap.Checked = cfg.Wrap;
    }

    // =====================================================================
    //  Format / view
    // =====================================================================
    void SetEncoding(Encoding e)
    {
        if (cur == null) return;
        cur.Enc = e;
        cur.Dirty = true;
        UpdateTabText(cur); UpdateTitle(); UpdateFormatStatus();
        autosaveTimer.Stop(); autosaveTimer.Interval = 300; autosaveTimer.Start();
    }

    void SetEol(string eol)
    {
        if (cur == null) return;
        cur.Eol = eol;
        cur.Dirty = true;
        UpdateTabText(cur); UpdateTitle(); UpdateFormatStatus();
        autosaveTimer.Stop(); autosaveTimer.Interval = 300; autosaveTimer.Start();
    }

    void SetWrap(bool v)
    {
        cfg.Wrap = v;
        foreach (var d in docs) d.Editor.WordWrap = v;
        gutter.Invalidate();
    }

    void ChooseFont()
    {
        using var dlg = new FontDialog { Font = editorFont, FixedPitchOnly = false, ShowEffects = false, MinSize = 6, MaxSize = 72 };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        cfg.FontName = dlg.Font.FontFamily.Name;
        cfg.FontSize = dlg.Font.Size;
        editorFont = MakeFont();
        foreach (var d in docs) d.Editor.Font = editorFont;
        ApplyZoom();
    }

    void Zoom(float delta)
    {
        cfg.Zoom = Math.Clamp(cfg.Zoom + delta, 0.5f, 5f);
        ApplyZoom();
    }

    void ApplyZoom()
    {
        foreach (var d in docs)
            if (Math.Abs(d.Editor.ZoomFactor - cfg.Zoom) > 0.001f) d.Editor.ZoomFactor = cfg.Zoom;
        gutter.Invalidate();
    }

    // =====================================================================
    //  Editing commands
    // =====================================================================
    TextBoxBase Target() => ActiveControl as TextBoxBase ?? cur?.Editor;

    void DoUndo() { var t = Target(); if (t != null && t.CanUndo) t.Undo(); }

    void DoRedo()
    {
        if (Target() is RichTextBox rtb && rtb.CanRedo) rtb.Redo();
    }

    void DoPaste()
    {
        var t = Target();
        if (t == null) return;
        if (t is RichTextBox rtb)
        {
            try { if (Clipboard.ContainsText()) rtb.SelectedText = Clipboard.GetText(); } catch { }
        }
        else t.Paste();
    }

    static (int start, int end) LineRange(string text, int selStart, int selEnd)
    {
        int s = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) + 1 : 0;
        int probe = Math.Max(selEnd > selStart && selEnd > 0 && selEnd <= text.Length && text[selEnd - 1] == '\n' ? selEnd - 1 : selEnd, s);
        int e = text.IndexOf('\n', Math.Min(probe, text.Length));
        if (e < 0) e = text.Length;
        return (s, e);
    }

    void DuplicateLine()
    {
        if (cur == null) return;
        var ed = cur.Editor;
        string t = ed.Text;
        var (s, e) = LineRange(t, ed.SelectionStart, ed.SelectionStart + ed.SelectionLength);
        string block = t.Substring(s, e - s);
        ed.Select(e, 0);
        ed.SelectedText = "\n" + block;
    }

    void DeleteLine()
    {
        if (cur == null) return;
        var ed = cur.Editor;
        string t = ed.Text;
        var (s, e) = LineRange(t, ed.SelectionStart, ed.SelectionStart + ed.SelectionLength);
        int rs = s, re = e;
        if (e < t.Length) re = e + 1;          // take the line break after it
        else if (s > 0) rs = s - 1;            // last line: take the one before it
        ed.Select(rs, re - rs);
        ed.SelectedText = "";
    }

    void InsertDateTime()
    {
        if (cur == null) return;
        var n = DateTime.Now;
        cur.Editor.SelectedText = n.ToString("t") + " " + n.ToString("d");
    }

    void Transform(Func<string, string> f)
    {
        if (cur == null) return;
        var ed = cur.Editor;
        if (ed.SelectionLength == 0) ed.SelectAll();
        int start = ed.SelectionStart;
        string result = f(ed.SelectedText);
        ed.SelectedText = result;
        ed.Select(start, result.Length);
    }

    static string SortLines(string t)
    {
        var parts = t.Split('\n').ToList();
        bool trail = parts.Count > 1 && parts[^1] == "";
        if (trail) parts.RemoveAt(parts.Count - 1);
        parts.Sort(StringComparer.CurrentCultureIgnoreCase);
        return string.Join("\n", parts) + (trail ? "\n" : "");
    }

    static string DedupeLines(string t)
    {
        var seen = new HashSet<string>();
        var parts = t.Split('\n');
        return string.Join("\n", parts.Where(p => p.Length == 0 || seen.Add(p)));
    }

    static string TrimTrailing(string t) =>
        string.Join("\n", t.Split('\n').Select(l => l.TrimEnd(' ', '\t')));

    void GoToLine()
    {
        if (cur == null) return;
        string r = Prompt("Go to line", "Line number:", "1");
        if (r == null || !int.TryParse(r.Trim(), out int n) || n < 1) return;
        string t = cur.Editor.Text;
        int idx = 0;
        for (int i = 1; i < n; i++)
        {
            int j = t.IndexOf('\n', idx);
            if (j < 0) break;
            idx = j + 1;
        }
        cur.Editor.Select(idx, 0);
        cur.Editor.ScrollToCaret();
        cur.Editor.Focus();
    }

    string Prompt(string title, string label, string def)
    {
        using var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ClientSize = new Size(300, 104),
            BackColor = pal.Toolbar, ForeColor = pal.Text, Font = Font,
        };
        var l = new Label { Text = label, Left = 12, Top = 12, AutoSize = true };
        var tb = new TextBox { Left = 12, Top = 36, Width = 276, Text = def, BorderStyle = BorderStyle.FixedSingle, BackColor = pal.Field, ForeColor = pal.Text };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 132, Top = 68, Width = 75, FlatStyle = FlatStyle.Flat, BackColor = pal.Hot };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 213, Top = 68, Width = 75, FlatStyle = FlatStyle.Flat, BackColor = pal.Hot };
        ok.FlatAppearance.BorderSize = 0; cancel.FlatAppearance.BorderSize = 0;
        f.AcceptButton = ok; f.CancelButton = cancel;
        f.Controls.AddRange(new Control[] { l, tb, ok, cancel });
        f.Shown += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
    }

    // =====================================================================
    //  Find / replace
    // =====================================================================
    void ShowFind(bool replace)
    {
        if (cur == null) return;
        findPanel.Visible = true;
        replRow.Visible = replace;
        var ed = cur.Editor;
        if (ed.SelectionLength > 0 && !ed.SelectedText.Contains('\n')) findBox.Text = ed.SelectedText;
        findBox.Focus();
        findBox.SelectAll();
        FindLive();
    }

    void HideFind()
    {
        findPanel.Visible = false;
        cur?.Editor.Focus();
    }

    StringComparison Cmp => chkCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    void FindLive()
    {
        if (cur == null) return;
        string q = findBox.Text;
        if (q.Length == 0) { lblFound.Text = ""; return; }
        string t = GetText();
        int n = 0, pos = 0;
        while (n < 100000 && (pos = t.IndexOf(q, pos, Cmp)) >= 0) { n++; pos += q.Length; }
        lblFound.Text = n == 0 ? "No matches" : $"{n:N0} match" + (n == 1 ? "" : "es");
        if (n > 0) FindNext(true, true);
    }

    /// <param name="fromSelStart">true = a match at the current selection start counts (used while typing)</param>
    bool FindNext(bool forward, bool fromSelStart)
    {
        if (cur == null) return false;
        string q = findBox.Text;
        if (q.Length == 0) return false;
        var ed = cur.Editor;
        string t = ed.Text;
        int idx;
        if (forward)
        {
            int start = fromSelStart ? ed.SelectionStart : ed.SelectionStart + ed.SelectionLength;
            idx = start <= t.Length ? t.IndexOf(q, start, Cmp) : -1;
            if (idx < 0) idx = t.IndexOf(q, 0, Cmp);
        }
        else
        {
            int end = ed.SelectionStart;
            idx = end > 0 ? t.LastIndexOf(q, end - 1, Cmp) : -1;
            if (idx < 0 && t.Length > 0) idx = t.LastIndexOf(q, t.Length - 1, Cmp);
        }
        if (idx < 0) { lblFound.Text = "No matches"; return false; }
        ed.Select(idx, q.Length);
        ed.ScrollToCaret();
        return true;
    }

    void ReplaceOne()
    {
        if (cur == null || findBox.Text.Length == 0) return;
        var ed = cur.Editor;
        if (string.Equals(ed.SelectedText, findBox.Text, Cmp)) ed.SelectedText = replBox.Text;
        FindNext(true, false);
    }

    void ReplaceAll()
    {
        if (cur == null || findBox.Text.Length == 0) return;
        var ed = cur.Editor;
        string q = findBox.Text, rep = replBox.Text, t = ed.Text;
        var sb = new StringBuilder();
        int pos = 0, count = 0;
        while (true)
        {
            int i = t.IndexOf(q, pos, Cmp);
            if (i < 0) break;
            sb.Append(t, pos, i - pos).Append(rep);
            pos = i + q.Length;
            count++;
        }
        if (count == 0) { lblFound.Text = "No matches"; return; }
        sb.Append(t, pos, t.Length - pos);
        int caret = ed.SelectionStart;
        ed.SelectAll();
        ed.SelectedText = sb.ToString(); // one undo step
        ed.Select(Math.Min(caret, ed.TextLength), 0);
        lblFound.Text = $"Replaced {count:N0}";
    }
}
