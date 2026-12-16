using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace BetterExplorer;

public sealed partial class MainForm : Form
{
    // ---------- state ----------
    readonly Settings cfg = Settings.Load();
    readonly IconStore icons = new();
    readonly List<TabState> tabs = new();
    readonly RowComparer sorter = new();
    readonly string startPath;
    TabState cur;
    CancellationTokenSource loadCts, searchCts;
    FileSystemWatcher watcher;
    bool searching, editing, syncing, suppressSearch, suppressSel;
    int previewToken;
    Palette pal = Palette.Dark();
    PillBox addrPill, searchPill;
    ToolStripDropDownButton ddTools;
    const string ThisPc = "::ThisPC";
    bool AtPc => cur?.Path == ThisPc;

    // ---------- controls ----------
    TableLayoutPanel root, topBar;
    ToolStrip tabStrip, navStrip, viewStrip;
    ToolStripButton btnBack, btnFwd, btnUp, btnRefresh, btnHidden, btnPreview, btnDark;
    ToolStripDropDownButton ddView, ddNew;
    TextBox address, searchBox;
    BufferedTreeView tree;
    BufferedListView list;
    ColumnHeader colName, colDate, colType, colSize, colLocation;
    SplitContainer splitMain, splitPreview;
    Panel previewHost;
    PictureBox previewPic;
    TextBox previewText;
    Label previewInfo;
    StatusStrip status;
    ToolStripStatusLabel stCount, stSel;
    ContextMenuStrip ctx;
    System.Windows.Forms.Timer previewTimer, watchTimer, searchTimer;
    ToolStripButton tabPlus;

    static readonly string[] ColNames = { "Name", "Date modified", "Type", "Size", "Location" };
    static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".tif", ".tiff" };

    int S(int v) => (int)(v * DeviceDpi / 96f);

    public MainForm(string start)
    {
        startPath = start ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        BuildUi();
        ApplyTheme();
        Application.AddMessageFilter(new MouseNavFilter(this));
    }

    // =====================================================================
    //  UI construction
    // =====================================================================
    void BuildUi()
    {
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        SuspendLayout();
        Text = "Better Explorer";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(cfg.W, cfg.H);
        MinimumSize = new Size(700, 450);
        StartPosition = FormStartPosition.CenterScreen;

        // timers
        previewTimer = new System.Windows.Forms.Timer { Interval = 130 };
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); UpdatePreview(); };
        watchTimer = new System.Windows.Forms.Timer { Interval = 600 };
        watchTimer.Tick += (_, _) =>
        {
            watchTimer.Stop();
            if (!editing && !searching && cur?.Path != null) RefreshList();
        };
        searchTimer = new System.Windows.Forms.Timer { Interval = 450 };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); RunSearch(searchBox.Text); };

        // ----- tab strip -----
        tabStrip = NewStrip();
        tabPlus = new ToolStripButton("  +  ") { ToolTipText = "New tab (Ctrl+T)", DisplayStyle = ToolStripItemDisplayStyle.Text };
        tabPlus.Click += (_, _) => NewTab(cur?.Path ?? startPath);
        tabStrip.Items.Add(tabPlus);

        // ----- navigation strip -----
        navStrip = NewStrip();
        var symFont = new Font("Segoe UI Symbol", 12f);
        btnBack = NavBtn("\u2190", "Back (Alt+Left)", symFont, (_, _) => GoBack());
        btnFwd = NavBtn("\u2192", "Forward (Alt+Right)", symFont, (_, _) => GoForward());
        btnUp = NavBtn("\u2191", "Up (Alt+Up)", symFont, (_, _) => GoUp());
        btnRefresh = NavBtn("\u21BB", "Refresh (F5)", symFont, (_, _) => RefreshList());
        navStrip.Items.AddRange(new ToolStripItem[] { btnBack, btnFwd, btnUp, btnRefresh });

        // ----- address + search -----
        addrPill = new PillBox(new Font("Segoe UI", 10.5f))
        { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 3, 4, 3) };
        address = addrPill.Box;
        address.KeyDown += AddressKeyDown;
        address.GotFocus += (_, _) => Post(() => address.SelectAll());

        searchPill = new PillBox(new Font("Segoe UI", 10.5f), "Search this folder  (Ctrl+F)")
        { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 3, 4, 3) };
        searchBox = searchPill.Box;
        searchBox.TextChanged += (_, _) => { if (!suppressSearch) { searchTimer.Stop(); searchTimer.Start(); } };
        searchBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; searchTimer.Stop(); RunSearch(searchBox.Text); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; ClearSearch(true); list.Focus(); }
            else if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; list.Focus(); }
        };

        // ----- view strip -----
        viewStrip = NewStrip();
        ddNew = new ToolStripDropDownButton("New") { ToolTipText = "Create new item" };
        ddNew.DropDownItems.Add("Folder\tCtrl+Shift+N", null, (_, _) => NewItem(true));
        ddNew.DropDownItems.Add("Text document", null, (_, _) => NewItem(false));

        ddView = new ToolStripDropDownButton("View");
        string[] viewNames = { "Details", "List", "Small icons", "Large icons", "Tiles" };
        View[] viewVals = { View.Details, View.List, View.SmallIcon, View.LargeIcon, View.Tile };
        for (int i = 0; i < viewNames.Length; i++)
        {
            var v = viewVals[i];
            var mi = new ToolStripMenuItem(viewNames[i]) { Tag = v };
            mi.Click += (_, _) => SetView(v);
            ddView.DropDownItems.Add(mi);
        }

        btnHidden = new ToolStripButton("Hidden") { CheckOnClick = true, Checked = cfg.ShowHidden, ToolTipText = "Show hidden files" };
        btnHidden.Click += (_, _) =>
        {
            cfg.ShowHidden = btnHidden.Checked;
            BuildTree();
            if (cur?.Path != null) SyncTree(cur.Path);
            RefreshList();
        };
        btnPreview = new ToolStripButton("Preview") { CheckOnClick = true, Checked = cfg.Preview, ToolTipText = "Toggle preview pane" };
        btnPreview.Click += (_, _) =>
        {
            cfg.Preview = btnPreview.Checked;
            splitPreview.Panel2Collapsed = !cfg.Preview;
            if (cfg.Preview) UpdatePreview();
        };
        btnDark = new ToolStripButton("Dark") { CheckOnClick = true, Checked = cfg.Dark, ToolTipText = "Toggle dark theme" };
        btnDark.Click += (_, _) => { cfg.Dark = btnDark.Checked; ApplyTheme(); };
        ddTools = new ToolStripDropDownButton("Tools");
        ddTools.DropDownItems.Add("This PC", null, (_, _) => Navigate(ThisPc));
        ddTools.DropDownItems.Add("Properties of this folder\tAlt+Enter", null, (_, _) => ShowCurrentProperties());
        ddTools.DropDownItems.Add(new ToolStripSeparator());
        ddTools.DropDownItems.Add("Open terminal here", null, (_, _) => OpenTerminal(false));
        ddTools.DropDownItems.Add("Open PowerShell here", null, (_, _) => OpenTerminal(true));
        ddTools.DropDownItems.Add("Copy path\tCtrl+Shift+C", null, (_, _) => CopyCurrentPath());
        ddTools.DropDownItems.Add(new ToolStripSeparator());
        ddTools.DropDownItems.Add("Calculate size of selection", null, (_, _) => CalcSize());
        ddTools.DropDownItems.Add("Select all\tCtrl+A", null, (_, _) => SelectAll());
        ddTools.DropDownItems.Add("Select none", null, (_, _) => SelectNone());
        ddTools.DropDownItems.Add("Invert selection", null, (_, _) => InvertSelection());
        ddTools.DropDownItems.Add(new ToolStripSeparator());
        ddTools.DropDownItems.Add("Open Recycle Bin", null, (_, _) => OpenRecycleBin());
        ddTools.DropDownItems.Add("Empty Recycle Bin\u2026", null, (_, _) => EmptyRecycleBin());
        viewStrip.Items.AddRange(new ToolStripItem[] { ddNew, ddView, ddTools, new ToolStripSeparator(), btnHidden, btnPreview, btnDark });

        topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1,
            Padding = new Padding(4, 2, 4, 4), Margin = Padding.Empty,
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250f));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        topBar.Controls.Add(navStrip, 0, 0);
        topBar.Controls.Add(addrPill, 1, 0);
        topBar.Controls.Add(searchPill, 2, 0);
        topBar.Controls.Add(viewStrip, 3, 0);

        // ----- tree -----
        tree = new BufferedTreeView
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HideSelection = false,
            ShowLines = false, ShowRootLines = true, ShowPlusMinus = true, FullRowSelect = true,
            ItemHeight = 24, ImageList = icons.Small, AllowDrop = true,
        };
        tree.BeforeExpand += Tree_BeforeExpand;
        tree.AfterSelect += (_, e) =>
        {
            if (syncing) return;
            if (e.Node.Tag is string p) Navigate(p);
        };
        tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Middle && e.Node.Tag is string p) NewTab(p);
        };
        tree.DragOver += (_, e) => SetDragEffect(e, TreeDropTarget(e));
        tree.DragEnter += (_, e) => SetDragEffect(e, TreeDropTarget(e));
        tree.DragDrop += (_, e) => HandleDrop(e, TreeDropTarget(e));

        // ----- list -----
        list = new BufferedListView
        {
            Dock = DockStyle.Fill, View = (View)cfg.View, FullRowSelect = true, MultiSelect = true,
            HideSelection = false, LabelEdit = true, BorderStyle = BorderStyle.None, AllowDrop = true,
            SmallImageList = icons.Small, LargeImageList = icons.Large, ShowItemToolTips = true,
            TileSize = new Size(260, 52),
        };
        colName = new ColumnHeader { Text = "Name", Width = S(340) };
        colDate = new ColumnHeader { Text = "Date modified", Width = S(150) };
        colType = new ColumnHeader { Text = "Type", Width = S(150) };
        colSize = new ColumnHeader { Text = "Size", Width = S(90), TextAlign = HorizontalAlignment.Right };
        colLocation = new ColumnHeader { Text = "Location", Width = 0 };
        list.Columns.AddRange(new[] { colName, colDate, colType, colSize, colLocation });
        UpdateHeaderArrows();

        list.ItemActivate += (_, _) => OpenSelected();
        list.SelectedIndexChanged += (_, _) => OnSelectionChanged();
        list.ColumnClick += (_, e) =>
        {
            if (sorter.Col == e.Column) sorter.Asc = !sorter.Asc; else { sorter.Col = e.Column; sorter.Asc = true; }
            UpdateHeaderArrows();
            list.ListViewItemSorter = null;
            list.ListViewItemSorter = sorter;
        };
        list.KeyDown += ListKeyDown;
        list.BeforeLabelEdit += (_, e) => { if (AtPc) { e.CancelEdit = true; return; } editing = true; };
        list.AfterLabelEdit += List_AfterLabelEdit;
        list.ItemDrag += (_, _) =>
        {
            var paths = SelectedPaths();
            if (paths.Count == 0) return;
            list.DoDragDrop(new DataObject(DataFormats.FileDrop, paths.ToArray()), DragDropEffects.Copy | DragDropEffects.Move);
        };
        list.DragEnter += (_, e) => SetDragEffect(e, ListDropTarget(e));
        list.DragOver += (_, e) => SetDragEffect(e, ListDropTarget(e));
        list.DragDrop += (_, e) => HandleDrop(e, ListDropTarget(e));
        list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Middle)
            {
                var it = list.GetItemAt(e.X, e.Y);
                if (it?.Tag is Row r && r.IsDir) NewTab(r.Path);
            }
        };

        ctx = new ContextMenuStrip();
        ctx.Opening += BuildContextMenu;
        list.ContextMenuStrip = ctx;

        // ----- preview -----
        previewPic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
        previewText = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            WordWrap = false, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f), Visible = false,
        };
        previewInfo = new Label { Dock = DockStyle.Bottom, Height = 120, Padding = new Padding(12, 8, 12, 8), AutoEllipsis = true };
        previewHost = new Panel { Dock = DockStyle.Fill };
        previewHost.Controls.Add(previewPic);
        previewHost.Controls.Add(previewText);
        previewHost.Controls.Add(previewInfo);

        // ----- splits -----
        splitPreview = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, SplitterWidth = 4 };
        splitPreview.Panel1.Controls.Add(list);
        splitPreview.Panel2.Controls.Add(previewHost);
        splitPreview.Panel2Collapsed = !cfg.Preview;

        splitMain = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterWidth = 4 };
        splitMain.Panel1.Controls.Add(tree);
        splitMain.Panel2.Controls.Add(splitPreview);

        // ----- status bar -----
        status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false };
        stCount = new ToolStripStatusLabel("") { AutoSize = false, Width = 170, TextAlign = ContentAlignment.MiddleLeft };
        stSel = new ToolStripStatusLabel("") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        status.Items.AddRange(new ToolStripItem[] { stCount, stSel });

        // ----- root layout -----
        root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty, Padding = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(tabStrip, 0, 0);
        root.Controls.Add(topBar, 0, 1);
        root.Controls.Add(splitMain, 0, 2);
        root.Controls.Add(status, 0, 3);
        Controls.Add(root);

        BuildTree();
        SetViewChecks();
        ResumeLayout(true);
    }

    ToolStrip NewStrip() => new ToolStrip
    {
        GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill, Padding = new Padding(2, 0, 2, 0),
        Margin = Padding.Empty,
    };

    ToolStripButton NavBtn(string text, string tip, Font f, EventHandler click)
    {
        var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Font = f };
        b.Click += click;
        return b;
    }

    void Post(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            splitMain.SplitterDistance = S(250);
            if (cfg.Preview) splitPreview.SplitterDistance = Math.Max(S(300), splitPreview.Width - S(340));
        }
        catch { }
        ApplyNativeTheme();
        NewTab(startPath);
        list.Focus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (WindowState == FormWindowState.Normal) { cfg.W = ClientSize.Width; cfg.H = ClientSize.Height; }
        cfg.View = (int)list.View;
        cfg.Save();
        watcher?.Dispose();
        base.OnFormClosing(e);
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
        root.BackColor = pal.Frame; root.ForeColor = pal.Text;
        topBar.BackColor = pal.Toolbar; topBar.ForeColor = pal.Text;
        tabStrip.BackColor = pal.Frame;
        navStrip.BackColor = pal.Toolbar;
        viewStrip.BackColor = pal.Toolbar;
        status.BackColor = pal.Frame;
        foreach (var st in new ToolStrip[] { tabStrip, navStrip, viewStrip, status }) st.ForeColor = pal.Text;
        foreach (ToolStripItem it in viewStrip.Items)
            if (it is ToolStripDropDownItem dd) { dd.DropDown.BackColor = pal.Menu; dd.DropDown.ForeColor = pal.Text; }
        foreach (var pill in new[] { addrPill, searchPill })
        {
            pill.BackColor = pal.Toolbar; pill.Fill = pal.Field; pill.Ring = pal.Accent;
            pill.Box.BackColor = pal.Field; pill.Box.ForeColor = pal.Text;
            pill.Invalidate();
        }
        tree.BackColor = pal.Side; tree.ForeColor = pal.Text;
        list.BackColor = pal.Back; list.ForeColor = pal.Text;
        previewHost.BackColor = pal.Back; previewPic.BackColor = pal.Back;
        previewText.BackColor = pal.Back; previewText.ForeColor = pal.Text;
        previewInfo.BackColor = pal.Side; previewInfo.ForeColor = pal.Text;
        splitMain.BackColor = pal.Frame; splitPreview.BackColor = pal.Frame;
        splitMain.Panel1.BackColor = pal.Side; splitMain.Panel2.BackColor = pal.Back;
        splitPreview.Panel1.BackColor = pal.Back; splitPreview.Panel2.BackColor = pal.Back;
        ctx.BackColor = pal.Menu; ctx.ForeColor = pal.Text;
        ResumeLayout(true);
        ApplyNativeTheme();
        Invalidate(true);
    }

    void ApplyNativeTheme()
    {
        if (!IsHandleCreated) return;
        bool d = cfg.Dark;
        string t = d ? "DarkMode_Explorer" : "Explorer";
        Native.SetWindowTheme(list.Handle, t, null);
        Native.SetWindowTheme(tree.Handle, t, null);
        Native.SetWindowTheme(previewText.Handle, t, null);
        IntPtr hdr = Native.SendMessage(list.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); // LVM_GETHEADER
        if (hdr != IntPtr.Zero) Native.SetWindowTheme(hdr, d ? "DarkMode_ItemsView" : "ItemsView", null);
        int v = d ? 1 : 0;
        Native.DwmSetWindowAttribute(Handle, 20, ref v, 4); // dark title bar
        list.Invalidate(true);
    }

    ContextMenuStrip ThemedMenu()
    {
        var m = new ContextMenuStrip { BackColor = pal.Menu, ForeColor = pal.Text };
        return m;
    }

    // =====================================================================
    //  Keyboard + mouse
    // =====================================================================
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        switch (k)
        {
            case Keys.Alt | Keys.Left: GoBack(); return true;
            case Keys.Alt | Keys.Right: GoForward(); return true;
            case Keys.Alt | Keys.Up: GoUp(); return true;
            case Keys.F5: RefreshList(); return true;
            case Keys.F4:
                if (cur != null && Directory.Exists(cur.Path))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe") { WorkingDirectory = cur.Path, UseShellExecute = true });
                return true;
            case Keys.Control | Keys.Shift | Keys.T: if (closedTabs.Count > 0) NewTab(closedTabs.Pop()); return true;
            case Keys.Control | Keys.T: NewTab(cur?.Path ?? startPath); return true;
            case Keys.Control | Keys.W: if (cur != null) CloseTab(cur); return true;
            case Keys.Control | Keys.L:
            case Keys.Alt | Keys.D: address.Focus(); address.SelectAll(); return true;
            case Keys.Control | Keys.F:
            case Keys.F3: searchBox.Focus(); searchBox.SelectAll(); return true;
            case Keys.Control | Keys.Tab: CycleTab(1); return true;
            case Keys.Control | Keys.Shift | Keys.Tab: CycleTab(-1); return true;
            case Keys.Control | Keys.Shift | Keys.N: NewItem(true); return true;
            case Keys.Alt | Keys.Enter: ShowCurrentProperties(); return true;
            case Keys.Control | Keys.Shift | Keys.C: CopyCurrentPath(); return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    void AddressKeyDown(object s, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            string t = address.Text.Trim().Equals("This PC", StringComparison.OrdinalIgnoreCase)
                ? ThisPc : NormalizePath(address.Text);
            if (File.Exists(t)) { OpenFile(t); address.Text = cur.Path; }
            else Navigate(t);
            list.Focus();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            address.Text = cur?.Path ?? "";
            list.Focus();
        }
    }

    void ListKeyDown(object s, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.C) { CopyToClipboard(false); e.Handled = e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.X) { CopyToClipboard(true); e.Handled = e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.V) { Paste(); e.Handled = e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.A) { SelectAll(); e.Handled = e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.Delete) { DeleteSelected(e.Shift); e.Handled = e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.F2) { BeginRename(); e.Handled = e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.Back) { GoBack(); e.Handled = e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.Escape && searching) { ClearSearch(true); e.Handled = e.SuppressKeyPress = true; }
    }

    sealed class MouseNavFilter : IMessageFilter
    {
        readonly MainForm f;
        public MouseNavFilter(MainForm f) { this.f = f; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg == 0x020C && Form.ActiveForm == f) // WM_XBUTTONUP
            {
                int btn = (int)(((long)m.WParam >> 16) & 0xFFFF);
                if (btn == 1) { f.GoBack(); return true; }
                if (btn == 2) { f.GoForward(); return true; }
            }
            return false;
        }
    }

    // =====================================================================
    //  Tabs
    // =====================================================================
    void NewTab(string path)
    {
        var t = new TabState();
        var b = new ToolStripButton("Loading")
        {
            Tag = t, DisplayStyle = ToolStripItemDisplayStyle.Text,
            Padding = new Padding(10, 5, 10, 5), Margin = new Padding(1, 2, 1, 0),
            ToolTipText = "Middle-click or Ctrl+W to close",
        };
        b.Click += (_, _) => SwitchTab(t);
        b.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Middle) CloseTab(t);
            else if (e.Button == MouseButtons.Right) ShowTabMenu(t);
        };
        t.Button = b;
        tabStrip.Items.Insert(tabs.Count, b);
        tabs.Add(t);
        SwitchTab(t, path);
    }

    void SwitchTab(TabState t, string go = null)
    {
        cur = t;
        foreach (var x in tabs) x.Button.Checked = x == t;
        Navigate(go ?? t.Path ?? startPath, false);
    }

    readonly Stack<string> closedTabs = new();

    void CloseTab(TabState t)
    {
        if (tabs.Count <= 1) return;
        int i = tabs.IndexOf(t);
        closedTabs.Push(t.Path);
        tabs.Remove(t);
        tabStrip.Items.Remove(t.Button);
        t.Button.Dispose();
        if (cur == t) SwitchTab(tabs[Math.Min(i, tabs.Count - 1)]);
    }

    void CycleTab(int dir)
    {
        if (tabs.Count < 2) return;
        int i = (tabs.IndexOf(cur) + dir + tabs.Count) % tabs.Count;
        SwitchTab(tabs[i]);
    }

    void ShowTabMenu(TabState t)
    {
        var m = ThemedMenu();
        m.Items.Add("Close tab", null, (_, _) => CloseTab(t));
        m.Items.Add("Close other tabs", null, (_, _) =>
        {
            foreach (var x in tabs.Where(x => x != t).ToList()) CloseTab(x);
            SwitchTab(t);
        });
        m.Items.Add("Duplicate tab", null, (_, _) => NewTab(t.Path));
        m.Show(Cursor.Position);
    }

    static string TitleFor(string p)
    {
        if (p == ThisPc) return "This PC";
        string t = Path.GetFileName(p.TrimEnd('\\'));
        return string.IsNullOrEmpty(t) ? p : t;
    }

    // =====================================================================
    //  Navigation
    // =====================================================================
    static string NormalizePath(string p)
    {
        p = Environment.ExpandEnvironmentVariables((p ?? "").Trim().Trim('"'));
        if (p.Length == 2 && p[1] == ':') p += "\\";
        try { p = Path.GetFullPath(p); } catch { }
        return p;
    }

    static bool SamePath(string a, string b) =>
        a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    void Navigate(string path, bool push = true)
    {
        if (path != ThisPc)
        {
            path = NormalizePath(path);
            if (!Directory.Exists(path))
            {
                Error($"Can't find \"{path}\".");
                address.Text = cur?.Path == ThisPc ? "This PC" : cur?.Path ?? "";
                return;
            }
        }
        if (push && cur.Path != null && !SamePath(cur.Path, path))
        {
            cur.Back.Push(cur.Path);
            cur.Fwd.Clear();
        }
        cur.Path = path;
        ClearSearch(false);
        cur.Button.Text = TitleFor(path);
        Text = TitleFor(path) + " \u2014 Better Explorer";
        address.Text = path == ThisPc ? "This PC" : path;
        UpdateNavButtons();
        SyncTree(path);
        WatchFolder(path);
        _ = LoadFolderAsync(path, null);
        ClearPreview();
    }

    void GoBack()
    {
        if (cur == null || cur.Back.Count == 0) return;
        cur.Fwd.Push(cur.Path);
        Navigate(cur.Back.Pop(), false);
    }

    void GoForward()
    {
        if (cur == null || cur.Fwd.Count == 0) return;
        cur.Back.Push(cur.Path);
        Navigate(cur.Fwd.Pop(), false);
    }

    void GoUp()
    {
        if (cur?.Path == null || AtPc) return;
        var parent = Directory.GetParent(cur.Path.TrimEnd('\\') + "\\");
        if (parent == null) { Navigate(ThisPc); return; }
        if (!SamePath(parent.FullName, cur.Path)) Navigate(parent.FullName);
    }

    void UpdateNavButtons()
    {
        btnBack.Enabled = cur.Back.Count > 0;
        btnFwd.Enabled = cur.Fwd.Count > 0;
        btnUp.Enabled = !AtPc;
    }

    void WatchFolder(string path)
    {
        if (path == ThisPc) { watcher?.Dispose(); watcher = null; return; }
        try
        {
            watcher?.Dispose();
            watcher = new FileSystemWatcher(path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                IncludeSubdirectories = false,
            };
            FileSystemEventHandler h = (_, _) => QueueWatch();
            watcher.Created += h; watcher.Deleted += h; watcher.Changed += h;
            watcher.Renamed += (_, _) => QueueWatch();
            watcher.EnableRaisingEvents = true;
        }
        catch { watcher = null; }
    }

    void QueueWatch() => Post(() => { if (!watchTimer.Enabled) watchTimer.Start(); });

    // =====================================================================
    //  Folder tree
    // =====================================================================
    TreeNode MakeNode(string text, string path, string key) =>
        new TreeNode(text) { Tag = path, ImageKey = key, SelectedImageKey = key };

    static TreeNode Dummy() => new TreeNode("\u2026") { Name = "__dummy" };

    static string DriveKind(DriveInfo d) => d.DriveType switch
    {
        DriveType.Fixed => "Local Disk",
        DriveType.Removable => "Removable Disk",
        DriveType.CDRom => "DVD Drive",
        DriveType.Network => "Network Drive",
        _ => "Drive",
    };

    void BuildTree()
    {
        tree.BeginUpdate();
        tree.Nodes.Clear();
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var quick = new List<(string, string)>
        {
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Downloads", Path.Combine(profile, "Downloads")),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            (Path.GetFileName(profile), profile),
        };
        var qa = MakeNode("Quick access", null, icons.KeyFor(profile, true, true));
        foreach (var (name, p) in quick)
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
                qa.Nodes.Add(MakeNode(name, p, icons.KeyFor(p, true, true)));

        var drives = DriveInfo.GetDrives();
        string firstDrive = drives.Length > 0 ? drives[0].Name : profile;
        var pc = MakeNode("This PC", ThisPc, icons.KeyFor(firstDrive, true, true));
        foreach (var d in drives)
        {
            string label = d.Name.TrimEnd('\\');
            string text = $"{DriveKind(d)} ({label})";
            try
            {
                if (d.IsReady && !string.IsNullOrEmpty(d.VolumeLabel)) text = $"{d.VolumeLabel} ({label})";
            }
            catch { }
            var n = MakeNode(text, d.Name, icons.KeyFor(d.Name, true, true));
            n.Nodes.Add(Dummy());
            pc.Nodes.Add(n);
        }
        tree.Nodes.Add(qa);
        tree.Nodes.Add(pc);
        qa.Expand();
        pc.Expand();
        tree.EndUpdate();
    }

    void Tree_BeforeExpand(object s, TreeViewCancelEventArgs e)
    {
        var n = e.Node;
        if (n.Tag is string && n.Nodes.Count == 1 && n.Nodes[0].Name == "__dummy")
        {
            n.Nodes.Clear();
            AddChildren(n);
        }
    }

    void AddChildren(TreeNode n)
    {
        string path = (string)n.Tag;
        var names = new List<string>();
        try
        {
            var opt = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = cfg.ShowHidden ? 0 : FileAttributes.Hidden | FileAttributes.System,
            };
            foreach (var d in new DirectoryInfo(path).EnumerateDirectories("*", opt)) names.Add(d.Name);
        }
        catch { }
        names.Sort((a, b) => Native.StrCmpLogicalW(a, b));
        foreach (var nm in names)
        {
            string full = Path.Combine(path, nm);
            var c = MakeNode(nm, full, icons.KeyFor(full, true));
            c.Nodes.Add(Dummy());
            n.Nodes.Add(c);
        }
    }

    void SyncTree(string path)
    {
        if (path == ThisPc)
        {
            try { syncing = true; if (tree.Nodes.Count > 1) tree.SelectedNode = tree.Nodes[1]; }
            finally { syncing = false; }
            return;
        }
        try
        {
            string rootPath = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(rootPath) || tree.Nodes.Count < 2) return;
            TreeNode node = tree.Nodes[1].Nodes.Cast<TreeNode>()
                .FirstOrDefault(n => SamePath(n.Tag as string, rootPath));
            if (node == null) return;
            var parts = path.Substring(rootPath.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            syncing = true;
            tree.BeginUpdate();
            foreach (var p in parts)
            {
                node.Expand();
                var next = node.Nodes.Cast<TreeNode>().FirstOrDefault(n => string.Equals(n.Text, p, StringComparison.OrdinalIgnoreCase));
                if (next == null) break;
                node = next;
            }
            tree.SelectedNode = node;
            tree.EndUpdate();
            node.EnsureVisible();
        }
        catch { }
        finally { syncing = false; }
    }

    // =====================================================================
    //  Listing
    // =====================================================================
    static Row ToRow(FileSystemInfo f)
    {
        bool dir = (f.Attributes & FileAttributes.Directory) != 0;
        long size = 0;
        if (!dir && f is FileInfo fi) { try { size = fi.Length; } catch { } }
        DateTime mod;
        try { mod = f.LastWriteTime; } catch { mod = DateTime.MinValue; }
        string folder = dir ? (f as DirectoryInfo)?.Parent?.FullName : (f as FileInfo)?.DirectoryName;
        return new Row
        {
            Path = f.FullName, Name = f.Name, IsDir = dir,
            Hidden = (f.Attributes & FileAttributes.Hidden) != 0,
            Modified = mod, Size = size, Folder = folder ?? "",
        };
    }

    static List<Row> Enumerate(string path, bool hidden, CancellationToken ct)
    {
        var rows = new List<Row>();
        var opt = new EnumerationOptions
        {
            IgnoreInaccessible = false,
            AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System,
        };
        foreach (var f in new DirectoryInfo(path).EnumerateFileSystemInfos("*", opt))
        {
            ct.ThrowIfCancellationRequested();
            rows.Add(ToRow(f));
        }
        return rows;
    }

    List<Row> DriveRows()
    {
        var rows = new List<Row>();
        foreach (var d in DriveInfo.GetDrives())
        {
            string label = d.Name.TrimEnd('\\');
            string name = $"{DriveKind(d)} ({label})";
            string info = DriveKind(d);
            long total = 0;
            try
            {
                if (d.IsReady)
                {
                    if (!string.IsNullOrEmpty(d.VolumeLabel)) name = $"{d.VolumeLabel} ({label})";
                    total = d.TotalSize;
                    info = $"{FormatSize(d.AvailableFreeSpace)} free of {FormatSize(total)}";
                }
            }
            catch { }
            rows.Add(new Row { Path = d.Name, Name = name, IsDir = true, Size = total, TypeName = info, Modified = DateTime.MinValue, Folder = "" });
        }
        return rows;
    }

    async Task LoadFolderAsync(string path, HashSet<string> select)
    {
        if (path == ThisPc) { loadCts?.Cancel(); PopulateList(DriveRows(), select); return; }
        loadCts?.Cancel();
        var cts = loadCts = new CancellationTokenSource();
        var ct = cts.Token;
        bool hidden = cfg.ShowHidden;
        List<Row> rows;
        try
        {
            rows = await Task.Run(() => Enumerate(path, hidden, ct), ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            list.Items.Clear();
            stCount.Text = "";
            stSel.Text = ex is UnauthorizedAccessException ? "Access denied" : ex.Message;
            return;
        }
        if (ct.IsCancellationRequested || searching) return;
        PopulateList(rows, select);
    }

    void PopulateList(List<Row> rows, HashSet<string> select)
    {
        suppressSel = true;
        list.BeginUpdate();
        try
        {
            list.ListViewItemSorter = null;
            list.Items.Clear();
            var items = new ListViewItem[rows.Count];
            for (int i = 0; i < rows.Count; i++) items[i] = MakeItem(rows[i]);
            list.Items.AddRange(items);
            list.ListViewItemSorter = sorter;
            ListViewItem first = null;
            if (select != null && select.Count > 0)
                foreach (ListViewItem it in list.Items)
                    if (select.Contains(((Row)it.Tag).Path)) { it.Selected = true; first ??= it; }
            first?.EnsureVisible();
        }
        finally
        {
            list.EndUpdate();
            suppressSel = false;
        }
        stSel.Text = "";
        OnSelectionChanged();
    }

    ListViewItem MakeItem(Row r)
    {
        r.TypeName ??= icons.TypeName(r.Path, r.IsDir);
        bool isRoot = r.IsDir && SamePath(Path.GetPathRoot(r.Path), r.Path);
        var it = new ListViewItem(r.Name, icons.KeyFor(r.Path, r.IsDir, isRoot)) { Tag = r };
        it.SubItems.Add(r.Modified == DateTime.MinValue ? "" : r.Modified.ToString("yyyy-MM-dd HH:mm"));
        it.SubItems.Add(r.TypeName);
        it.SubItems.Add(r.IsDir && r.Size == 0 ? "" : FormatSize(r.Size));
        it.SubItems.Add(searching ? r.Folder : "");
        if (r.Hidden) it.ForeColor = Color.Gray;
        return it;
    }

    void RefreshList(HashSet<string> select = null)
    {
        if (cur?.Path == null) return;
        if (searching) { RunSearch(searchBox.Text); return; }
        select ??= SelectedPaths().ToHashSet(StringComparer.OrdinalIgnoreCase);
        _ = LoadFolderAsync(cur.Path, select);
    }

    void SetView(View v)
    {
        list.View = v;
        SetViewChecks();
    }

    void SetViewChecks()
    {
        foreach (ToolStripItem i in ddView.DropDownItems)
            if (i is ToolStripMenuItem mi) mi.Checked = mi.Tag is View v && v == list.View;
    }

    void UpdateHeaderArrows()
    {
        var cols = new[] { colName, colDate, colType, colSize, colLocation };
        for (int i = 0; i < cols.Length; i++)
            cols[i].Text = ColNames[i] + (i == sorter.Col ? (sorter.Asc ? "  \u25B2" : "  \u25BC") : "");
    }

    static string FormatSize(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double d = b; int i = 0;
        while (d >= 1024 && i < 4) { d /= 1024; i++; }
        return i == 0 ? $"{b} B" : $"{d:0.##} {u[i]}";
    }

    void OnSelectionChanged()
    {
        if (suppressSel) return;
        UpdateStatus();
        previewTimer.Stop();
        previewTimer.Start();
    }

    void UpdateStatus()
    {
        if (!searching)
        {
            stCount.Text = $"{list.Items.Count:N0} items";
        }
        int n = list.SelectedItems.Count;
        if (n == 0) { stSel.Text = ""; return; }
        long size = 0;
        foreach (ListViewItem it in list.SelectedItems) { var r = (Row)it.Tag; if (!r.IsDir) size += r.Size; }
        stSel.Text = $"{n:N0} selected" + (size > 0 ? $"    {FormatSize(size)}" : "");
    }

    // =====================================================================
    //  Search
    // =====================================================================
    async void RunSearch(string q)
    {
        q = (q ?? "").Trim();
        if (q.Length == 0) { ClearSearch(true); return; }
        if (cur?.Path == null || AtPc) return;

        searchCts?.Cancel();
        loadCts?.Cancel();
        var cts = searchCts = new CancellationTokenSource();
        var ct = cts.Token;
        searching = true;

        suppressSel = true;
        list.BeginUpdate();
        list.ListViewItemSorter = null;
        list.Items.Clear();
        list.EndUpdate();
        suppressSel = false;
        colLocation.Width = S(300);
        stCount.Text = "Searching\u2026";
        stSel.Text = "";

        string rootDir = cur.Path;
        bool hidden = cfg.ShowHidden;
        string pattern = q.IndexOfAny(new[] { '*', '?' }) >= 0 ? q : "*" + q + "*";
        int found = 0;
        var batch = new List<Row>();
        var sw = Stopwatch.StartNew();

        await Task.Run(() =>
        {
            var opt = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
                AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System,
            };
            try
            {
                foreach (var f in new DirectoryInfo(rootDir).EnumerateFileSystemInfos(pattern, opt))
                {
                    if (ct.IsCancellationRequested) break;
                    batch.Add(ToRow(f));
                    found++;
                    if (batch.Count >= 200 || (sw.ElapsedMilliseconds > 250 && batch.Count > 0))
                    {
                        var b = batch;
                        batch = new List<Row>();
                        sw.Restart();
                        int n = found;
                        Post(() => AddSearchRows(b, ct, n));
                    }
                    if (found >= 50000) break;
                }
            }
            catch { }
        });

        if (ct.IsCancellationRequested) return;
        AddSearchRows(batch, ct, found);
        list.ListViewItemSorter = null;
        list.ListViewItemSorter = sorter;
        stCount.Text = $"{found:N0} results";
    }

    void AddSearchRows(List<Row> rows, CancellationToken ct, int total)
    {
        if (ct.IsCancellationRequested || !searching) return;
        if (rows.Count > 0)
        {
            var items = rows.Select(MakeItem).ToArray();
            list.BeginUpdate();
            list.Items.AddRange(items);
            list.EndUpdate();
        }
        stCount.Text = $"Searching\u2026 {total:N0}";
    }

    void ClearSearch(bool reload)
    {
        searchCts?.Cancel();
        searchTimer.Stop();
        bool was = searching;
        searching = false;
        if (searchBox.Text.Length > 0)
        {
            suppressSearch = true;
            searchBox.Text = "";
            suppressSearch = false;
        }
        colLocation.Width = 0;
        if (reload && was && cur?.Path != null) _ = LoadFolderAsync(cur.Path, null);
    }

    // =====================================================================
    //  Preview pane
    // =====================================================================
    void ClearPreview()
    {
        previewToken++;
        var old = previewPic.Image;
        previewPic.Image = null;
        old?.Dispose();
        previewPic.Visible = false;
        previewText.Visible = false;
        previewText.Clear();
        previewInfo.Text = "";
    }

    async void UpdatePreview()
    {
        if (!cfg.Preview) return;
        ClearPreview();
        int token = previewToken;
        var sel = list.SelectedItems;
        if (sel.Count == 0) { previewInfo.Text = searching ? "" : $"{list.Items.Count:N0} items"; return; }
        if (sel.Count > 1) { previewInfo.Text = $"{sel.Count:N0} items selected"; return; }

        var r = (Row)sel[0].Tag;
        previewInfo.Text = r.Name + "\r\n" + r.TypeName
            + (r.IsDir ? "" : "\r\n" + FormatSize(r.Size))
            + "\r\nModified: " + r.Modified.ToString("g");
        if (r.IsDir) return;

        string ext = Path.GetExtension(r.Path).ToLowerInvariant();
        try
        {
            if (ImageExts.Contains(ext) && r.Size < 40_000_000)
            {
                var bmp = await Task.Run(() => LoadBitmap(r.Path));
                if (token != previewToken) { bmp?.Dispose(); return; }
                if (bmp != null) { previewPic.Image = bmp; previewPic.Visible = true; }
            }
            else
            {
                var text = await Task.Run(() => ReadTextPreview(r.Path));
                if (token != previewToken) return;
                if (text != null) { previewText.Text = text; previewText.Visible = true; }
            }
        }
        catch { }
    }

    static Bitmap LoadBitmap(string p)
    {
        try
        {
            using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var img = Image.FromStream(fs, false, false);
            return new Bitmap(img);
        }
        catch { return null; }
    }

    static string ReadTextPreview(string p)
    {
        try
        {
            using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buf = new byte[65536];
            int n = fs.Read(buf, 0, buf.Length);
            for (int i = 0; i < Math.Min(n, 8192); i++) if (buf[i] == 0) return null; // binary
            string s = Encoding.UTF8.GetString(buf, 0, n);
            return s.Replace("\r\n", "\n").Replace("\n", "\r\n");
        }
        catch { return null; }
    }
}
