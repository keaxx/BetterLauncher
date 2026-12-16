using System.Runtime.InteropServices;

namespace BetterExplorer;

static class Native
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int StrCmpLogicalW(string a, string b);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

/// <summary>Fetches real Windows shell icons + type names and caches them in ImageLists.</summary>
sealed class IconStore
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO fi, uint cb, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_LARGEICON = 0x0;
    const uint SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_TYPENAME = 0x400;

    public readonly ImageList Small = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = SystemInformation.SmallIconSize };
    public readonly ImageList Large = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = SystemInformation.IconSize };

    readonly HashSet<string> keys = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> typeNames = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> PerFile = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".ico", ".lnk", ".url", ".scr", ".msi", ".cur", ".appref-ms" };

    /// <summary>Returns an ImageList key for the path, adding the icon on first use.</summary>
    public string KeyFor(string path, bool isDir, bool exact = false)
    {
        string key;
        bool real = exact;
        if (exact) key = path;
        else if (isDir) key = "*dir";
        else
        {
            string ext = Path.GetExtension(path);
            if (ext.Length == 0) key = "*noext";
            else if (PerFile.Contains(ext)) { key = path; real = true; }
            else key = ext.ToLowerInvariant();
        }
        if (keys.Contains(key)) return key;
        keys.Add(key);
        Small.Images.Add(key, Grab(path, isDir, real, true));
        Large.Images.Add(key, Grab(path, isDir, real, false));
        return key;
    }

    static Bitmap Grab(string path, bool isDir, bool real, bool small)
    {
        var fi = new SHFILEINFO();
        uint flags = SHGFI_ICON | (small ? SHGFI_SMALLICON : SHGFI_LARGEICON);
        uint attr = 0;
        if (!real) { flags |= SHGFI_USEFILEATTRIBUTES; attr = isDir ? 0x10u : 0x80u; }
        var size = small ? SystemInformation.SmallIconSize : SystemInformation.IconSize;
        IntPtr r = SHGetFileInfo(path, attr, ref fi, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (r == IntPtr.Zero || fi.hIcon == IntPtr.Zero) return new Bitmap(size.Width, size.Height);
        try
        {
            using var ic = Icon.FromHandle(fi.hIcon);
            return ic.ToBitmap();
        }
        finally { DestroyIcon(fi.hIcon); }
    }

    public string TypeName(string path, bool isDir)
    {
        string ext = isDir ? "*dir" : Path.GetExtension(path).ToLowerInvariant();
        if (typeNames.TryGetValue(ext, out var t)) return t;
        var fi = new SHFILEINFO();
        string probe = isDir ? "folder" : "x" + ext;
        uint attr = isDir ? 0x10u : 0x80u;
        SHGetFileInfo(probe, attr, ref fi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES);
        t = fi.szTypeName;
        if (string.IsNullOrEmpty(t))
            t = isDir ? "File folder" : (ext.Length > 1 ? ext.Substring(1).ToUpperInvariant() + " File" : "File");
        typeNames[ext] = t;
        return t;
    }
}
