namespace BetterLauncher;

sealed record Details(string Version, string[] Features, string[] Log, string[] Keys);

static class Catalog
{
    public static readonly Dictionary<string, Details> Apps = new()
    {
        ["BetterNotepad.exe"] = new("2.3.0",
            new[] { "Tabs, autosave, session restore", "Find, replace, go to line", "Encoding and line ending control", "Text transforms, including reverse lines and Title Case" },
            new[] { "2.3.0: New app icon", "2.2.0: Document statistics under View", "2.1.0: Reverse lines and Title Case transforms" },
            new[] { "Ctrl+N  New tab", "Ctrl+H  Replace", "Ctrl+D  Duplicate line", "View menu  Document statistics" }),
        ["BetterExplorer.exe"] = new("1.4.0",
            new[] { "Tabbed browsing with history", "Search, rename, properties", "Reopen closed tabs" },
            new[] { "1.4.0: New app icon", "1.3.0: F4 opens PowerShell in the current folder", "1.2.0: Ctrl+Shift+T reopens the last closed tab" },
            new[] { "Ctrl+T  New tab", "Ctrl+Shift+T  Reopen tab", "Ctrl+L  Address bar", "F4  PowerShell here" }),
        ["BetterCalculator.exe"] = new("1.3.0",
            new[] { "Scientific functions with live preview", "History saved between sessions", "Median, product, floor, ceiling, inverse trig" },
            new[] { "1.3.0: New app icon", "1.2.0: Copy result, copy or clear history", "1.1.0: Saved history and seven new functions (type them)" },
            new[] { "Enter  Solve", "Esc  Clear", "Ctrl+Shift+C  Copy result" }),
        ["BetterGrid.exe"] = new("1.3.0",
            new[] { "26 x 1000 sheet, formulas, CSV", "Live sum, average and count of a selection", "MEDIAN, PRODUCT, FLOOR, CEILING, ASIN, ACOS, ATAN" },
            new[] { "1.3.0: New app icon", "1.2.0: Undo, up to 50 steps", "1.1.0: Selection totals and seven new functions" },
            new[] { "Ctrl+V  Paste", "Delete  Clear cells", "Ctrl+Z  Undo" }),
        ["BetterCanvas.exe"] = new("1.0.0",
            new[] { "Layers with opacity, undo and redo", "Brush, eraser, fill, shapes, text, move, crop", "Brightness, contrast, saturation, blur, sharpen", "Opens photos, saves projects, exports PNG, JPEG, BMP" },
            new[] { "1.0.0: First release" },
            new[] { "B  Brush", "E  Eraser", "[ ]  Brush size", "Ctrl+V  Paste as layer", "Ctrl+E  Export" }),
        ["BetterDeck.exe"] = new("1.3.0",
            new[] { "Slides with bullets, pictures, three themes", "Full screen presenting", "Export every slide as a 1920x1080 PNG" },
            new[] { "1.3.0: New app icon", "1.2.0: Presenter clock and slide counter", "1.1.0: PNG export" },
            new[] { "F5  Present", "Ctrl+M  Add slide", "Ctrl+E  Export PNG", "T  Clock while presenting" }),
    };
}
