using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace BetterNotepad;

public sealed partial class MainForm : Form
{
    // ---------- state ----------
    readonly Settings cfg = Settings.Load();
    readonly List<Doc> docs = new();
    readonly string[] startupArgs;
    Doc cur;
    Palette pal = Palette.Dark();
    Font editorFont;
    string cachedText = "";
    bool textStale = true;
    Doc cachedFor;
    bool restoring;
    readonly System.Windows.Forms.Timer autosaveTimer = new();
    readonly System.Windows.Forms.Timer statsTimer = new();

    // ---------- controls ----------
    TableLayoutPanel root;
    MenuStrip menu;
    ToolStrip tabStrip;
    ToolStripButton tabPlus;
    Panel editorHost;
    Gutter gutter;
    FlowLayoutPanel findPanel, rowFind, replRow;
    TextBox findBox, replBox;
    CheckBox chkCase;
    Label lblFound;
    readonly List<Button> flatButtons = new();
    StatusStrip status;
    ToolStripStatusLabel stPos, stStats, stSave, stEnc, stEol;
    ContextMenuStrip editorMenu;
    ToolStripMenuItem miRecent, miWrap, miLines, miStatus, miDark, miTop, miAuto, miEnc, miEol, miDelay;

    public MainForm(string[] args)
    {
        startupArgs = args ?? Array.Empty<string>();
        Directory.CreateDirectory(Paths.Drafts);
        BuildUi();
        ApplyTheme();

        autosaveTimer.Tick += (_, _) => AutosaveTick();
        statsTimer.Interval = 300;
        statsTimer.Tick += (_, _) => { statsTimer.Stop(); UpdateStats(); };
        StartPipeServer();
    }

    void Post(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
    }

    string GetText()
    {
        if (cur == null) return "";
        if (textStale || cachedFor != cur) { cachedText = cur.Editor.Text; textStale = false; cachedFor = cur; }
        return cachedText;
    }

    // =====================================================================
    //  UI
    // =====================================================================
    ToolStripMenuItem Item(string text, Keys keys, Action act)
    {
        var m = new ToolStripMenuItem(text);
        if (keys != Keys.None) m.ShortcutKeys = keys;
        m.Click += (_, _) => act();
        return m;
    }

    ToolStripMenuItem Check(string text, Keys keys, bool init, Action<bool> act)
    {
        var m = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = init };
        if (keys != Keys.None) m.ShortcutKeys = keys;
        m.Click += (_, _) => act(m.Checked);
        return m;
    }

    Button FlatBtn(string text, string tip, Action act, int width = 34)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Width = width, Height = 28,
            Margin = new Padding(2, 4, 2, 2), TabStop = false, UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => act();
        new ToolTip().SetToolTip(b, tip);
        flatButtons.Add(b);
        return b;
    }

    void BuildUi()
    {
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        SuspendLayout();
        Text = "Better Notepad";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(cfg.W, cfg.H);
        MinimumSize = new Size(560, 380);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        TopMost = cfg.OnTop;
        DragEnter += OnFileDragEnter;
        DragDrop += OnFileDrop;

        editorFont = MakeFont();

        // ----- menu -----
        menu = new MenuStrip { Dock = DockStyle.Fill, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 2, 4, 2) };

        miRecent = new ToolStripMenuItem("Open &recent");
        miRecent.DropDownOpening += (_, _) => BuildRecent();
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("&New tab", Keys.Control | Keys.N, () => NewDoc()),
            Item("&Open\u2026", Keys.Control | Keys.O, OpenDialog),
            miRecent,
            new ToolStripSeparator(),
            Item("&Save", Keys.Control | Keys.S, () => SaveDoc(cur, false)),
            Item("Save &as\u2026", Keys.Control | Keys.Shift | Keys.S, () => SaveDoc(cur, true)),
            Item("Save a&ll", Keys.Control | Keys.Alt | Keys.S, SaveAll),
            new ToolStripSeparator(),
            Item("Show in &Explorer", Keys.None, ShowInExplorer),
            Item("&Close tab", Keys.Control | Keys.W, () => CloseDoc(cur)),
            Item("E&xit", Keys.Alt | Keys.F4, Close),
        });

        var edit = new ToolStripMenuItem("&Edit");
        var transform = new ToolStripMenuItem("&Transform");
        transform.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("UPPERCASE", Keys.None, () => Transform(t => t.ToUpperInvariant())),
            Item("lowercase", Keys.None, () => Transform(t => t.ToLowerInvariant())),
            Item("Sort lines", Keys.None, () => Transform(SortLines)),
            Item("Reverse lines", Keys.None, () => Transform(t => string.Join("\n", t.Split('\n').AsEnumerable().Reverse()))),
            Item("Title Case", Keys.None, () => Transform(t => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(t.ToLower()))),
            Item("Remove duplicate lines", Keys.None, () => Transform(DedupeLines)),
            Item("Trim trailing spaces", Keys.None, () => Transform(TrimTrailing)),
        });
        edit.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("&Undo", Keys.Control | Keys.Z, DoUndo),
            Item("&Redo", Keys.Control | Keys.Y, DoRedo),
            new ToolStripSeparator(),
            Item("Cu&t", Keys.Control | Keys.X, () => Target().Cut()),
            Item("&Copy", Keys.Control | Keys.C, () => Target().Copy()),
            Item("&Paste", Keys.Control | Keys.V, DoPaste),
            Item("Select &all", Keys.Control | Keys.A, () => Target().SelectAll()),
            new ToolStripSeparator(),
            Item("&Find\u2026", Keys.Control | Keys.F, () => ShowFind(false)),
            Item("Find &next", Keys.F3, () => FindNext(true, false)),
            Item("Find pre&vious", Keys.Shift | Keys.F3, () => FindNext(false, false)),
            Item("R&eplace\u2026", Keys.Control | Keys.H, () => ShowFind(true)),
            Item("&Go to line\u2026", Keys.Control | Keys.G, GoToLine),
            new ToolStripSeparator(),
            Item("&Duplicate line", Keys.Control | Keys.D, DuplicateLine),
            Item("Delete &line", Keys.Control | Keys.Shift | Keys.K, DeleteLine),
            Item("Insert date/&time", Keys.F5, InsertDateTime),
            transform,
        });

        miEnc = new ToolStripMenuItem("&Encoding");
        foreach (var (label, key) in new[] { ("UTF-8", "utf8"), ("UTF-8 with BOM", "utf8bom"), ("UTF-16 LE", "utf16le"), ("UTF-16 BE", "utf16be"), ("ANSI (Windows-1252)", "ansi") })
        {
            var k = key;
            var mi = new ToolStripMenuItem(label) { Tag = k };
            mi.Click += (_, _) => SetEncoding(Enc.FromKey(k));
            miEnc.DropDownItems.Add(mi);
        }
        miEol = new ToolStripMenuItem("Line &endings");
        foreach (var (label, eol) in new[] { ("Windows (CRLF)", "\r\n"), ("Unix (LF)", "\n") })
        {
            var e2 = eol;
            var mi = new ToolStripMenuItem(label) { Tag = e2 };
            mi.Click += (_, _) => SetEol(e2);
            miEol.DropDownItems.Add(mi);
        }
        var format = new ToolStripMenuItem("F&ormat");
        miWrap = Check("&Word wrap", Keys.Alt | Keys.Z, cfg.Wrap, v => SetWrap(v));
        format.DropDownItems.AddRange(new ToolStripItem[]
        {
            miWrap,
            Item("&Font\u2026", Keys.None, ChooseFont),
            new ToolStripSeparator(),
            miEnc, miEol,
        });
        format.DropDownOpening += (_, _) => UpdateFormatChecks();

        var view = new ToolStripMenuItem("&View");
        miLines = Check("&Line numbers", Keys.None, cfg.LineNumbers, v => { cfg.LineNumbers = v; gutter.Visible = v; });
        miStatus = Check("&Status bar", Keys.None, cfg.StatusBar, v => { cfg.StatusBar = v; status.Visible = v; });
        miDark = Check("&Dark theme", Keys.None, cfg.Dark, v => { cfg.Dark = v; ApplyTheme(); });
        miTop = Check("Always on &top", Keys.None, cfg.OnTop, v => { cfg.OnTop = v; TopMost = v; });
        view.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("Document statisti&cs", Keys.None, () =>
            {
                if (cur == null) return;
                string t = cur.Editor.Text;
                MessageBox.Show(this, $"Words: {t.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length}\nCharacters: {t.Length}\nLines: {t.Split('\n').Length}", "Statistics");
            }),
            Item("Zoom &in", Keys.Control | Keys.Oemplus, () => Zoom(0.1f)),
            Item("Zoom &out", Keys.Control | Keys.OemMinus, () => Zoom(-0.1f)),
            Item("&Reset zoom", Keys.Control | Keys.D0, () => { cfg.Zoom = 1f; ApplyZoom(); }),
            new ToolStripSeparator(),
            miLines, miStatus, miDark, miTop,
        });

        var auto = new ToolStripMenuItem("&Autosave");
        miAuto = Check("&Autosave enabled", Keys.None, cfg.Autosave, v =>
        {
            cfg.Autosave = v;
            if (v) { AutosaveNow(); }
            SetSaveStatus(v ? "Autosave on" : "Autosave off \u2013 drafts are still kept");
        });
        miDelay = new ToolStripMenuItem("Save &after");
        foreach (var secs in new[] { 1.0, 2.0, 5.0, 10.0, 30.0 })
        {
            double s = secs;
            var mi = new ToolStripMenuItem($"{s:0} second" + (s == 1 ? "" : "s")) { Tag = s };
            mi.Click += (_, _) => { cfg.AutosaveSeconds = s; UpdateFormatChecks(); };
            miDelay.DropDownItems.Add(mi);
        }
        auto.DropDownItems.AddRange(new ToolStripItem[]
        {
            miAuto, miDelay, new ToolStripSeparator(),
            Item("Open &drafts folder", Keys.None, () => { try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Paths.Drafts}\"") { UseShellExecute = true }); } catch { } }),
        });
        auto.DropDownOpening += (_, _) => UpdateFormatChecks();

        menu.Items.AddRange(new ToolStripItem[] { file, edit, format, view, auto });
        MainMenuStrip = menu;

        // ----- tabs -----
        tabStrip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill, Padding = new Padding(4, 2, 4, 0), Margin = Padding.Empty };
        tabPlus = new ToolStripButton("  +  ") { ToolTipText = "New tab (Ctrl+N)", DisplayStyle = ToolStripItemDisplayStyle.Text };
        tabPlus.Click += (_, _) => NewDoc();
        tabStrip.Items.Add(tabPlus);

        // ----- find / replace bar -----
        findBox = new TextBox { Width = 260, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(6, 7, 4, 2), PlaceholderText = "Find" };
        findBox.TextChanged += (_, _) => FindLive();
        findBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FindNext(!e.Shift, false); }
        };
        chkCase = new CheckBox { Text = "Match case", AutoSize = true, Margin = new Padding(8, 9, 4, 2) };
        chkCase.CheckedChanged += (_, _) => FindLive();
        lblFound = new Label { AutoSize = true, Margin = new Padding(8, 10, 4, 2) };
        rowFind = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };
        rowFind.Controls.AddRange(new Control[]
        {
            findBox,
            FlatBtn("\u25B2", "Previous (Shift+F3)", () => FindNext(false, false)),
            FlatBtn("\u25BC", "Next (F3)", () => FindNext(true, false)),
            chkCase, lblFound,
            FlatBtn("\u2715", "Close (Esc)", HideFind),
        });
        replBox = new TextBox { Width = 260, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(6, 7, 4, 2), PlaceholderText = "Replace with" };
        replBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ReplaceOne(); }
        };
        replRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty, Visible = false };
        replRow.Controls.AddRange(new Control[]
        {
            replBox,
            FlatBtn("Replace", "Replace this match", ReplaceOne, 72),
            FlatBtn("Replace all", "Replace every match", ReplaceAll, 90),
        });
        findPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Visible = false, Padding = new Padding(4, 2, 4, 4), Margin = Padding.Empty,
        };
        findPanel.Controls.Add(rowFind);
        findPanel.Controls.Add(replRow);

        // ----- editor host + gutter -----
        editorHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        gutter = new Gutter { GetEditor = () => cur?.Editor, GetText = GetText, Visible = cfg.LineNumbers };
        editorHost.Controls.Add(gutter);

        editorMenu = new ContextMenuStrip();
        editorMenu.Items.Add("Undo", null, (_, _) => DoUndo());
        editorMenu.Items.Add(new ToolStripSeparator());
        editorMenu.Items.Add("Cut", null, (_, _) => Target().Cut());
        editorMenu.Items.Add("Copy", null, (_, _) => Target().Copy());
        editorMenu.Items.Add("Paste", null, (_, _) => DoPaste());
        editorMenu.Items.Add("Select all", null, (_, _) => Target().SelectAll());
        editorMenu.Items.Add(new ToolStripSeparator());
        editorMenu.Items.Add("Find\u2026", null, (_, _) => ShowFind(false));

        // ----- status -----
        status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, Visible = cfg.StatusBar };
        stSave = new ToolStripStatusLabel("") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        stPos = new ToolStripStatusLabel("Ln 1, Col 1") { AutoSize = false, Width = 190, TextAlign = ContentAlignment.MiddleLeft };
        stStats = new ToolStripStatusLabel("") { AutoSize = false, Width = 170, TextAlign = ContentAlignment.MiddleLeft };
        stEol = new ToolStripStatusLabel("CRLF") { AutoSize = false, Width = 50 };
        stEnc = new ToolStripStatusLabel("UTF-8") { AutoSize = false, Width = 110 };
        status.Items.AddRange(new ToolStripItem[] { stSave, stPos, stStats, stEol, stEnc });

        // ----- layout -----
        root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty, Padding = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(menu, 0, 0);
        root.Controls.Add(tabStrip, 0, 1);
        root.Controls.Add(findPanel, 0, 2);
        root.Controls.Add(editorHost, 0, 3);
        root.Controls.Add(status, 0, 4);
        Controls.Add(root);
        ResumeLayout(true);
    }

    Font MakeFont()
    {
        string name = cfg.FontName;
        bool ok = FontFamily.Families.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (!ok) name = "Consolas";
        return new Font(name, Math.Clamp(cfg.FontSize, 6f, 72f));
    }

    RichTextBox MakeEditor(Doc d)
    {
        var ed = new RichTextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, AcceptsTab = true, DetectUrls = false,
            WordWrap = cfg.Wrap, HideSelection = false, RichTextShortcutsEnabled = false,
            ShowSelectionMargin = false, Font = editorFont, Visible = false, AllowDrop = true,
            ContextMenuStrip = editorMenu, ForeColor = pal.Text, BackColor = pal.Back,
        };
        ed.TextChanged += (_, _) => OnEditorChanged(d);
        ed.SelectionChanged += (_, _) => { if (d == cur) { UpdatePos(); gutter.Invalidate(); } };
        ed.VScroll += (_, _) => gutter.Invalidate();
        ed.Resize += (_, _) => gutter.Invalidate();
        ed.MouseWheel += (_, _) =>
        {
            if ((ModifierKeys & Keys.Control) != 0)
                Post(() => { cfg.Zoom = Math.Clamp(ed.ZoomFactor, 0.5f, 5f); ApplyZoom(); });
            else Post(() => gutter.Invalidate());
        };
        ed.DragEnter += OnFileDragEnter;
        ed.DragDrop += OnFileDrop;
        ed.HandleCreated += (_, _) => ApplyNativeTheme(ed);
        ed.ZoomFactor = Math.Clamp(cfg.Zoom, 0.5f, 5f);
        editorHost.Controls.Add(ed);
        ed.BringToFront(); // Fill-docked controls must be in front so the gutter docks first
        return ed;
    }

    // =====================================================================
    //  Theme
    // =====================================================================
    void ApplyTheme()
    {
        pal = cfg.Dark ? Palette.Dark() : Palette.Light();
        ToolStripManager.Renderer = new FxRenderer(pal);
        SuspendLayout();
        BackColor = pal.Frame; ForeColor = pal.Text;
        root.BackColor = pal.Frame;
        menu.BackColor = pal.Toolbar; menu.ForeColor = pal.Text;
        tabStrip.BackColor = pal.Frame; tabStrip.ForeColor = pal.Text;
        status.BackColor = pal.Frame; status.ForeColor = pal.Sub;
        findPanel.BackColor = pal.Toolbar; findPanel.ForeColor = pal.Text;
        rowFind.BackColor = pal.Toolbar; replRow.BackColor = pal.Toolbar;
        foreach (var tb in new[] { findBox, replBox }) { tb.BackColor = pal.Field; tb.ForeColor = pal.Text; }
        foreach (var b in flatButtons)
        {
            b.BackColor = pal.Toolbar; b.ForeColor = pal.Text;
            b.FlatAppearance.MouseOverBackColor = pal.Hot;
            b.FlatAppearance.MouseDownBackColor = pal.Down;
        }
        gutter.Back = pal.Side; gutter.Fore = pal.Sub; gutter.Active = pal.Text;
        editorHost.BackColor = pal.Back;
        foreach (var d in docs) { d.Editor.BackColor = pal.Back; d.Editor.ForeColor = pal.Text; ApplyNativeTheme(d.Editor); }
        editorMenu.BackColor = pal.Menu; editorMenu.ForeColor = pal.Text;
        ThemeItems(menu.Items);
        ThemeItems(editorMenu.Items);
        ResumeLayout(true);
        if (IsHandleCreated)
        {
            int v = cfg.Dark ? 1 : 0;
            Native.DwmSetWindowAttribute(Handle, 20, ref v, 4);
        }
        Invalidate(true);
    }

    void ThemeItems(ToolStripItemCollection items)
    {
        foreach (ToolStripItem i in items)
        {
            i.ForeColor = pal.Text;
            if (i is ToolStripDropDownItem dd)
            {
                dd.DropDown.BackColor = pal.Menu; dd.DropDown.ForeColor = pal.Text;
                ThemeItems(dd.DropDownItems);
            }
        }
    }

    void ApplyNativeTheme(RichTextBox ed)
    {
        try
        {
            if (ed.IsHandleCreated)
                Native.SetWindowTheme(ed.Handle, cfg.Dark ? "DarkMode_Explorer" : "Explorer", null);
        }
        catch { }
    }

    // =====================================================================
    //  Lifecycle
    // =====================================================================
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyTheme(); // now the window handle exists: dark title bar
        restoring = true;
        try
        {
            RestoreSession();
            foreach (var a in startupArgs) { try { OpenFile(Path.GetFullPath(a)); } catch { } }
            if (docs.Count == 0) NewDoc();
        }
        finally { restoring = false; }
        if (cur != null) SwitchTo(cur);
        cur?.Editor.Focus();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        CheckExternal();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (cur != null && !restoring) AutosaveTick(); // flush whenever you leave the window
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        autosaveTimer.Stop();
        try { AutosaveTick(); } catch { }
        if (WindowState == FormWindowState.Normal) { cfg.W = ClientSize.Width; cfg.H = ClientSize.Height; }
        cfg.Save();
        SaveSession();
        base.OnFormClosing(e);
    }

    // ----- keyboard -----
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        switch (k)
        {
            case Keys.Escape:
                if (findPanel.Visible) { HideFind(); return true; }
                break;
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.PageDown: CycleTab(1); return true;
            case Keys.Control | Keys.Shift | Keys.Tab:
            case Keys.Control | Keys.PageUp: CycleTab(-1); return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    void CycleTab(int dir)
    {
        if (docs.Count < 2 || cur == null) return;
        SwitchTo(docs[(docs.IndexOf(cur) + dir + docs.Count) % docs.Count]);
    }

    // ----- drag & drop of files -----
    void OnFileDragEnter(object s, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
    }

    void OnFileDrop(object s, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        Post(() => { foreach (var f in files) if (File.Exists(f)) OpenFile(f); });
    }

    // ----- single instance: files sent by later launches -----
    void StartPipeServer()
    {
        Task.Run(async () =>
        {
            while (!IsDisposed)
            {
                try
                {
                    using var s = new NamedPipeServerStream(Program.PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await s.WaitForConnectionAsync();
                    using var r = new StreamReader(s);
                    var paths = new List<string>();
                    string line;
                    while ((line = await r.ReadLineAsync()) != null) paths.Add(line);
                    Post(() =>
                    {
                        foreach (var p in paths) if (p != "*") OpenFile(p);
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        Activate();
                    });
                }
                catch { await Task.Delay(500); }
            }
        });
    }
}
