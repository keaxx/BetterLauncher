using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using VB = Microsoft.VisualBasic.FileIO;

namespace BetterExplorer;

public sealed partial class MainForm
{
    // =====================================================================
    //  Selection helpers
    // =====================================================================
    List<Row> SelectedRows() => list.SelectedItems.Cast<ListViewItem>().Select(i => (Row)i.Tag).ToList();
    List<string> SelectedPaths() => SelectedRows().Select(r => r.Path).ToList();

    void SelectAll()
    {
        suppressSel = true;
        list.BeginUpdate();
        foreach (ListViewItem it in list.Items) it.Selected = true;
        list.EndUpdate();
        suppressSel = false;
        OnSelectionChanged();
    }

    void Error(string msg) =>
        MessageBox.Show(this, msg, "Better Explorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    // =====================================================================
    //  Open
    // =====================================================================
    void OpenSelected()
    {
        var sel = SelectedRows();
        if (sel.Count == 0) return;
        if (sel.Count == 1 && sel[0].IsDir) { Navigate(sel[0].Path); return; }
        foreach (var r in sel.Where(x => !x.IsDir).Take(10)) OpenFile(r.Path);
    }

    void OpenFile(string p)
    {
        try
        {
            if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target = ResolveShortcut(p);
                if (!string.IsNullOrEmpty(target) && Directory.Exists(target)) { Navigate(target); return; }
            }
            Process.Start(new ProcessStartInfo(p) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(p) });
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    static string ResolveShortcut(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            dynamic sh = Activator.CreateInstance(t);
            dynamic sc = sh.CreateShortcut(lnk);
            return (string)sc.TargetPath;
        }
        catch { return null; }
    }

    void OpenWith(string p)
    {
        try { Process.Start(new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL \"{p}\"") { UseShellExecute = false }); }
        catch (Exception ex) { Error(ex.Message); }
    }

    void ShowProperties(string p)
    {
        try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true, Verb = "properties" }); }
        catch (Exception ex) { Error(ex.Message); }
    }

    void OpenTerminal(bool powershell = false)
    {
        string dir = cur?.Path;
        if (dir == null || AtPc) return;
        string shell = powershell ? "powershell.exe" : "cmd.exe";
        try { Process.Start(new ProcessStartInfo("wt.exe", $"-d \"{dir}\" {shell}") { UseShellExecute = true }); }
        catch
        {
            try { Process.Start(new ProcessStartInfo(shell) { WorkingDirectory = dir, UseShellExecute = true }); }
            catch (Exception ex) { Error(ex.Message); }
        }
    }

    void RunAsAdmin(string p)
    {
        try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(p) }); }
        catch (Win32Exception) { /* UAC cancelled */ }
        catch (Exception ex) { Error(ex.Message); }
    }

    static bool IsRunnable(string name)
    {
        string e = Path.GetExtension(name).ToLowerInvariant();
        return e is ".exe" or ".bat" or ".cmd" or ".msi" or ".ps1";
    }

    void ShowCurrentProperties()
    {
        var sel = SelectedRows();
        if (sel.Count == 1) ShowProperties(sel[0].Path);
        else if (!AtPc && cur?.Path != null) ShowProperties(cur.Path);
    }

    void CopyCurrentPath()
    {
        var p = SelectedPaths();
        string t = p.Count > 0 ? string.Join("\r\n", p) : (AtPc ? null : cur?.Path);
        if (string.IsNullOrEmpty(t)) return;
        try { Clipboard.SetText(t); stSel.Text = "Path copied"; } catch { }
    }

    void SelectNone()
    {
        suppressSel = true;
        list.SelectedItems.Clear();
        suppressSel = false;
        OnSelectionChanged();
    }

    void InvertSelection()
    {
        suppressSel = true;
        list.BeginUpdate();
        foreach (ListViewItem it in list.Items) it.Selected = !it.Selected;
        list.EndUpdate();
        suppressSel = false;
        OnSelectionChanged();
    }

    void OpenRecycleBin()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); }
        catch (Exception ex) { Error(ex.Message); }
    }

    void EmptyRecycleBin() => Native.SHEmptyRecycleBin(Handle, null, 0);

    async void CalcSize()
    {
        var sel = SelectedRows();
        if (sel.Count == 0) return;
        stSel.Text = "Calculating size\u2026";
        long total = await Task.Run(() => sel.Sum(r => r.IsDir ? DirSize(r.Path) : r.Size));
        stSel.Text = $"{sel.Count:N0} item(s): {FormatSize(total)}";
    }

    static long DirSize(string p)
    {
        long t = 0;
        try
        {
            var o = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(p).EnumerateFiles("*", o)) t += f.Length;
        }
        catch { }
        return t;
    }

    void CreateShortcut(Row r)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            dynamic sh = Activator.CreateInstance(t);
            string stem = r.IsDir ? r.Name : Path.GetFileNameWithoutExtension(r.Name);
            string lnk = UniquePath(Path.GetDirectoryName(r.Path.TrimEnd('\\')), stem + " - Shortcut.lnk");
            dynamic sc = sh.CreateShortcut(lnk);
            sc.TargetPath = r.Path;
            sc.Save();
            RefreshList(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { lnk });
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    void SendToTarget(string entry, List<string> paths)
    {
        try
        {
            if (Directory.Exists(entry)) { TransferInto(entry, paths, false); return; }
            if (!entry.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return;
            var t = Type.GetTypeFromProgID("WScript.Shell");
            dynamic sh = Activator.CreateInstance(t);
            dynamic sc = sh.CreateShortcut(entry);
            string target = (string)sc.TargetPath;
            string args = (string)sc.Arguments;
            if (Directory.Exists(target)) { TransferInto(target, paths, false); return; }
            string all = (args + " " + string.Join(" ", paths.Select(p => "\"" + p + "\""))).Trim();
            Process.Start(new ProcessStartInfo(target, all) { UseShellExecute = true });
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    // =====================================================================
    //  Clipboard: copy / cut / paste
    // =====================================================================
    void CopyToClipboard(bool cut)
    {
        var paths = SelectedPaths();
        if (paths.Count == 0) return;
        try
        {
            var sc = new StringCollection();
            sc.AddRange(paths.ToArray());
            var data = new DataObject();
            data.SetFileDropList(sc);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 1)));
            Clipboard.SetDataObject(data, true);
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    static bool ClipboardIsCut()
    {
        try
        {
            if (Clipboard.GetData("Preferred DropEffect") is MemoryStream ms)
            {
                var b = new byte[4];
                ms.Read(b, 0, 4);
                return (BitConverter.ToInt32(b, 0) & 2) != 0;
            }
        }
        catch { }
        return false;
    }

    void Paste()
    {
        if (cur?.Path == null || AtPc) return;
        ClearSearch(false);
        try
        {
            if (!Clipboard.ContainsFileDropList()) return;
            var files = Clipboard.GetFileDropList().Cast<string>().ToList();
            bool move = ClipboardIsCut();
            var created = TransferInto(cur.Path, files, move);
            if (move) Clipboard.Clear();
            RefreshList(created.ToHashSet(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    static bool IsInside(string child, string parent)
    {
        string c = Path.GetFullPath(child).TrimEnd('\\') + "\\";
        string p = Path.GetFullPath(parent).TrimEnd('\\') + "\\";
        return c.StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    static string UniquePath(string dir, string name)
    {
        string full = Path.Combine(dir, name);
        if (!File.Exists(full) && !Directory.Exists(full)) return full;
        string stem = Path.GetFileNameWithoutExtension(name);
        string ext = Path.GetExtension(name);
        if (Directory.Exists(full)) { stem = name; ext = ""; }
        for (int i = 2; ; i++)
        {
            full = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(full) && !Directory.Exists(full)) return full;
        }
    }

    List<string> TransferInto(string destDir, IEnumerable<string> sources, bool move)
    {
        var created = new List<string>();
        foreach (var raw in sources.ToList())
        {
            string src = raw.TrimEnd('\\');
            try
            {
                bool isDir = Directory.Exists(src);
                string name = Path.GetFileName(src);
                string dst = Path.Combine(destDir, name);
                bool sameFolder = SamePath(Path.GetDirectoryName(src), destDir);
                if (move && sameFolder) continue;
                if (sameFolder) dst = UniquePath(destDir, name);
                if (isDir && IsInside(destDir, src)) { Error($"Can't put \"{name}\" inside itself."); continue; }

                if (isDir)
                {
                    if (move) VB.FileSystem.MoveDirectory(src, dst, VB.UIOption.AllDialogs, VB.UICancelOption.DoNothing);
                    else VB.FileSystem.CopyDirectory(src, dst, VB.UIOption.AllDialogs, VB.UICancelOption.DoNothing);
                }
                else
                {
                    if (move) VB.FileSystem.MoveFile(src, dst, VB.UIOption.AllDialogs, VB.UICancelOption.DoNothing);
                    else VB.FileSystem.CopyFile(src, dst, VB.UIOption.AllDialogs, VB.UICancelOption.DoNothing);
                }
                created.Add(dst);
            }
            catch (Exception ex) { Error(ex.Message); }
        }
        return created;
    }

    // =====================================================================
    //  Delete / rename / new
    // =====================================================================
    void DeleteSelected(bool permanent)
    {
        var sel = SelectedRows();
        if (sel.Count == 0) return;
        if (permanent && MessageBox.Show(this,
                $"Permanently delete {sel.Count} item(s)? This can't be undone.", "Delete",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        var rec = permanent ? VB.RecycleOption.DeletePermanently : VB.RecycleOption.SendToRecycleBin;
        var ui = permanent ? VB.UIOption.OnlyErrorDialogs : VB.UIOption.AllDialogs;
        foreach (var r in sel)
        {
            try
            {
                if (r.IsDir) VB.FileSystem.DeleteDirectory(r.Path, ui, rec, VB.UICancelOption.DoNothing);
                else VB.FileSystem.DeleteFile(r.Path, ui, rec, VB.UICancelOption.DoNothing);
            }
            catch (Exception ex) { Error(ex.Message); }
        }
        RefreshList(new HashSet<string>());
    }

    void BeginRename()
    {
        if (list.SelectedItems.Count == 1) list.SelectedItems[0].BeginEdit();
    }

    void List_AfterLabelEdit(object s, LabelEditEventArgs e)
    {
        editing = false;
        if (e.Label == null) return; // cancelled
        var item = list.Items[e.Item];
        var r = (Row)item.Tag;
        string nn = e.Label.Trim();
        if (nn.Length == 0 || nn == r.Name) { e.CancelEdit = true; return; }
        if (nn.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            e.CancelEdit = true;
            Error("A file name can't contain any of these characters:  \\ / : * ? \" < > |");
            return;
        }
        string dst = Path.Combine(Path.GetDirectoryName(r.Path), nn);
        try
        {
            if (r.IsDir) Directory.Move(r.Path, dst); else File.Move(r.Path, dst);
        }
        catch (Exception ex)
        {
            e.CancelEdit = true;
            Error(ex.Message);
            return;
        }
        r.Path = dst; r.Name = nn;
        if (!searching) Post(() => RefreshList(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dst }));
    }

    async void NewItem(bool folder)
    {
        if (cur?.Path == null || AtPc) return;
        ClearSearch(false);
        string dir = cur.Path;
        string full = UniquePath(dir, folder ? "New folder" : "New text document.txt");
        try
        {
            if (folder) Directory.CreateDirectory(full);
            else File.Create(full).Dispose();
        }
        catch (Exception ex) { Error(ex.Message); return; }

        await LoadFolderAsync(dir, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { full });
        if (list.SelectedItems.Count > 0)
        {
            var it = list.SelectedItems[0];
            it.EnsureVisible();
            list.Focus();
            it.BeginEdit();
        }
    }

    // =====================================================================
    //  Zip
    // =====================================================================
    async void CompressSelection()
    {
        var sel = SelectedRows();
        if (sel.Count == 0 || cur?.Path == null || AtPc) return;
        string dir = cur.Path;
        string baseName = sel.Count == 1 ? (sel[0].IsDir ? sel[0].Name : Path.GetFileNameWithoutExtension(sel[0].Name)) : "Archive";
        string zip = UniquePath(dir, baseName + ".zip");
        Cursor = Cursors.WaitCursor;
        stSel.Text = "Compressing\u2026";
        try
        {
            await Task.Run(() =>
            {
                using var fs = new FileStream(zip, FileMode.CreateNew);
                using var za = new ZipArchive(fs, ZipArchiveMode.Create);
                foreach (var r in sel) AddToZip(za, r.Path, r.Name);
            });
        }
        catch (Exception ex) { Error(ex.Message); }
        finally { Cursor = Cursors.Default; }
        RefreshList(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { zip });
    }

    static void AddToZip(ZipArchive za, string path, string entry)
    {
        if (Directory.Exists(path))
        {
            za.CreateEntry(entry + "/");
            foreach (var f in Directory.EnumerateFileSystemEntries(path))
                AddToZip(za, f, entry + "/" + Path.GetFileName(f));
        }
        else za.CreateEntryFromFile(path, entry);
    }

    async void ExtractZip(string zip)
    {
        if (cur?.Path == null) return;
        string dest = UniquePath(Path.GetDirectoryName(zip), Path.GetFileNameWithoutExtension(zip));
        Cursor = Cursors.WaitCursor;
        stSel.Text = "Extracting\u2026";
        try { await Task.Run(() => ZipFile.ExtractToDirectory(zip, dest)); }
        catch (Exception ex) { Error(ex.Message); }
        finally { Cursor = Cursors.Default; }
        RefreshList(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dest });
    }

    // =====================================================================
    //  Context menu
    // =====================================================================
    void BuildContextMenu(object s, CancelEventArgs e)
    {
        ctx.Items.Clear();
        var sel = SelectedRows();
        if (AtPc)
        {
            if (sel.Count == 1)
            {
                var d = sel[0];
                ctx.Items.Add("Open", null, (_, _) => OpenSelected());
                ctx.Items.Add("Open in new tab", null, (_, _) => NewTab(d.Path));
                ctx.Items.Add("Properties", null, (_, _) => ShowProperties(d.Path));
            }
            else ctx.Items.Add("Refresh\tF5", null, (_, _) => RefreshList());
            return;
        }
        if (sel.Count > 0)
        {
            if (sel.Count == 1)
            {
                var r = sel[0];
                ctx.Items.Add("Open", null, (_, _) => OpenSelected());
                if (r.IsDir) ctx.Items.Add("Open in new tab", null, (_, _) => NewTab(r.Path));
                else ctx.Items.Add("Open with\u2026", null, (_, _) => OpenWith(r.Path));
                if (!r.IsDir && r.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    ctx.Items.Add("Extract here", null, (_, _) => ExtractZip(r.Path));
                if (!r.IsDir && IsRunnable(r.Name))
                    ctx.Items.Add("Run as administrator", null, (_, _) => RunAsAdmin(r.Path));
                ctx.Items.Add(new ToolStripSeparator());
            }
            ctx.Items.Add("Cut\tCtrl+X", null, (_, _) => CopyToClipboard(true));
            ctx.Items.Add("Copy\tCtrl+C", null, (_, _) => CopyToClipboard(false));
            ctx.Items.Add("Copy as path", null, (_, _) =>
            {
                try { Clipboard.SetText(string.Join("\r\n", SelectedPaths().Select(p => "\"" + p + "\""))); } catch { }
            });
            ctx.Items.Add(new ToolStripSeparator());
            if (sel.Count == 1) ctx.Items.Add("Rename\tF2", null, (_, _) => BeginRename());
            ctx.Items.Add("Compress to ZIP", null, (_, _) => CompressSelection());
            if (sel.Count == 1) ctx.Items.Add("Create shortcut", null, (_, _) => CreateShortcut(sel[0]));
            ctx.Items.Add("Calculate size", null, (_, _) => CalcSize());
            var sendTo = new ToolStripMenuItem("Send to");
            sendTo.DropDown.BackColor = pal.Menu; sendTo.DropDown.ForeColor = pal.Text;
            try
            {
                var paths = SelectedPaths();
                string stDir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
                foreach (var entry in Directory.EnumerateFileSystemEntries(stDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (!Directory.Exists(entry) && !entry.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = entry;
                    sendTo.DropDownItems.Add(Path.GetFileNameWithoutExtension(entry), null, (_, _) => SendToTarget(target, paths));
                }
            }
            catch { }
            if (sendTo.DropDownItems.Count > 0) ctx.Items.Add(sendTo);
            ctx.Items.Add("Delete\tDel", null, (_, _) => DeleteSelected(false));
            ctx.Items.Add(new ToolStripSeparator());
            if (sel.Count == 1) ctx.Items.Add("Properties", null, (_, _) => ShowProperties(sel[0].Path));
        }
        else
        {
            ctx.Items.Add("New folder\tCtrl+Shift+N", null, (_, _) => NewItem(true));
            ctx.Items.Add("New text document", null, (_, _) => NewItem(false));
            ctx.Items.Add(new ToolStripSeparator());
            var paste = ctx.Items.Add("Paste\tCtrl+V", null, (_, _) => Paste());
            bool can = false;
            try { can = Clipboard.ContainsFileDropList(); } catch { }
            paste.Enabled = can && !searching;
            ctx.Items.Add(new ToolStripSeparator());
            ctx.Items.Add("Open terminal here", null, (_, _) => OpenTerminal(false));
            ctx.Items.Add("Open PowerShell here", null, (_, _) => OpenTerminal(true));
            ctx.Items.Add("Refresh\tF5", null, (_, _) => RefreshList());
        }
    }

    // =====================================================================
    //  Drag & drop
    // =====================================================================
    string ListDropTarget(DragEventArgs e)
    {
        var pt = list.PointToClient(new Point(e.X, e.Y));
        var it = list.GetItemAt(pt.X, pt.Y);
        if (it?.Tag is Row r && r.IsDir) return r.Path;
        return searching || AtPc ? null : cur?.Path;
    }

    string TreeDropTarget(DragEventArgs e)
    {
        var pt = tree.PointToClient(new Point(e.X, e.Y));
        return tree.GetNodeAt(pt)?.Tag as string;
    }

    void SetDragEffect(DragEventArgs e, string dest)
    {
        if (dest == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.None; return; }
        bool ctrl = (e.KeyState & 8) != 0, shift = (e.KeyState & 4) != 0;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        bool sameDrive = files.Length > 0 &&
            string.Equals(Path.GetPathRoot(files[0]), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase);
        var eff = ctrl ? DragDropEffects.Copy : shift ? DragDropEffects.Move : (sameDrive ? DragDropEffects.Move : DragDropEffects.Copy);
        if ((eff & e.AllowedEffect) == 0)
            eff = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Effect = eff;
    }

    void HandleDrop(DragEventArgs e, string dest)
    {
        if (dest == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        bool move = e.Effect == DragDropEffects.Move;
        Post(() =>
        {
            var created = TransferInto(dest, files, move);
            if (SamePath(dest, cur?.Path)) RefreshList(created.ToHashSet(StringComparer.OrdinalIgnoreCase));
            else RefreshList();
        });
    }
}
