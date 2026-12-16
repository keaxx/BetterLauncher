using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

sealed class Layer
{
    public Bitmap Bmp;
    public string Name;
    public bool Visible = true;
    public int Opacity = 100;
    public Layer Clone() => new() { Bmp = (Bitmap)Bmp.Clone(), Name = Name, Visible = Visible, Opacity = Opacity };
}

sealed record LayerInfo(string Name, bool Visible, int Opacity);

sealed class Document
{
    public const int MaxSide = 8000;
    public List<Layer> Layers = new();
    public int Active;
    public Size Size;
    public Layer Current => Layers[Active];

    public static Bitmap Blank(Size size) => new(size.Width, size.Height, PixelFormat.Format32bppArgb);

    public static Bitmap Redraw(Image source, Size size, Rectangle target)
    {
        var result = Blank(size);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(source, target, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
        return result;
    }

    public static Bitmap Load(Stream stream)
    {
        using var image = Image.FromStream(stream);
        if (image.PropertyIdList.Contains(0x112))
        {
            var flip = image.GetPropertyItem(0x112).Value[0] switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
            };
            image.RotateFlip(flip);
        }
        if (image.Width > MaxSide || image.Height > MaxSide) throw new InvalidDataException($"Images are limited to {MaxSide} pixels per side.");
        return Redraw(image, image.Size, new Rectangle(Point.Empty, image.Size));
    }

    public void Draw(Graphics g, Point activeOffset)
    {
        for (int i = 0; i < Layers.Count; i++)
        {
            var layer = Layers[i];
            if (!layer.Visible) continue;
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = layer.Opacity / 100f });
            var at = i == Active ? activeOffset : Point.Empty;
            g.DrawImage(layer.Bmp, new Rectangle(at, Size), 0, 0, Size.Width, Size.Height, GraphicsUnit.Pixel, attributes);
        }
    }

    public Bitmap Flatten()
    {
        var result = Blank(Size);
        using var g = Graphics.FromImage(result);
        Draw(g, Point.Empty);
        return result;
    }

    public static int[] Read(Bitmap bmp)
    {
        var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new int[bmp.Width * bmp.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bmp.UnlockBits(data);
        return pixels;
    }

    public static void Write(Bitmap bmp, int[] pixels)
    {
        var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bmp.UnlockBits(data);
    }

    public void Save(string path)
    {
        string partial = path + ".part";
        File.Delete(partial);
        using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
        {
            using (var stream = zip.CreateEntry("layers.json").Open())
                JsonSerializer.Serialize(stream, Layers.Select(l => new LayerInfo(l.Name, l.Visible, l.Opacity)).ToArray());
            for (int i = 0; i < Layers.Count; i++)
            {
                using var buffer = new MemoryStream();
                Layers[i].Bmp.Save(buffer, ImageFormat.Png);
                using var stream = zip.CreateEntry($"{i}.png").Open();
                buffer.WriteTo(stream);
            }
        }
        File.Move(partial, path, true);
    }

    public static Document Open(string path)
    {
        var doc = new Document();
        if (!path.EndsWith(".bcanvas", StringComparison.OrdinalIgnoreCase))
        {
            using var file = File.OpenRead(path);
            doc.Layers.Add(new Layer { Bmp = Load(file), Name = Path.GetFileNameWithoutExtension(path) });
        }
        else
        {
            using var zip = ZipFile.OpenRead(path);
            LayerInfo[] infos;
            using (var stream = (zip.GetEntry("layers.json") ?? throw new InvalidDataException("Not a Better Canvas project.")).Open())
                infos = JsonSerializer.Deserialize<LayerInfo[]>(stream);
            for (int i = 0; i < infos.Length; i++)
            {
                using var buffer = new MemoryStream();
                using (var stream = (zip.GetEntry($"{i}.png") ?? throw new InvalidDataException("A layer is missing.")).Open())
                    stream.CopyTo(buffer);
                buffer.Position = 0;
                doc.Layers.Add(new Layer { Bmp = Load(buffer), Name = infos[i].Name, Visible = infos[i].Visible, Opacity = Math.Clamp(infos[i].Opacity, 0, 100) });
            }
            if (doc.Layers.Count == 0) throw new InvalidDataException("The project has no layers.");
        }
        doc.Size = doc.Layers[0].Bmp.Size;
        doc.Active = doc.Layers.Count - 1;
        return doc;
    }
}

static class Filters
{
    static int Pack(int a, float r, float g, float b) =>
        a << 24 | Math.Clamp((int)r, 0, 255) << 16 | Math.Clamp((int)g, 0, 255) << 8 | Math.Clamp((int)b, 0, 255);

    public static int[] Map(int[] source, Func<float, float, float, (float, float, float)> change)
    {
        var result = new int[source.Length];
        Parallel.For(0, source.Length, i =>
        {
            int p = source[i];
            var (r, g, b) = change(p >> 16 & 255, p >> 8 & 255, p & 255);
            result[i] = Pack(p >>> 24, r, g, b);
        });
        return result;
    }

    static float Luma(float r, float g, float b) => .299f * r + .587f * g + .114f * b;

    public static int[] Brightness(int[] s, int v) => Map(s, (r, g, b) => (r + v * 1.5f, g + v * 1.5f, b + v * 1.5f));

    public static int[] Contrast(int[] s, int v)
    {
        float k = (100f + v) / (101f - v);
        return Map(s, (r, g, b) => ((r - 128) * k + 128, (g - 128) * k + 128, (b - 128) * k + 128));
    }

    public static int[] Saturation(int[] s, int v) => Map(s, (r, g, b) =>
    {
        float y = Luma(r, g, b), k = 1 + v / 100f;
        return (y + (r - y) * k, y + (g - y) * k, y + (b - y) * k);
    });

    public static int[] Gray(int[] s) => Saturation(s, -100);
    public static int[] Invert(int[] s) => Map(s, (r, g, b) => (255 - r, 255 - g, 255 - b));
    public static int[] Sepia(int[] s) => Map(s, (r, g, b) =>
        (.393f * r + .769f * g + .189f * b, .349f * r + .686f * g + .168f * b, .272f * r + .534f * g + .131f * b));

    public static int[] Blur(int[] s, int w, int h, int radius) =>
        radius < 1 ? (int[])s.Clone() : Pass(Pass(s, h, w, 1, w, radius), w, h, w, 1, radius);

    static int[] Pass(int[] source, int lines, int length, int step, int lineStep, int radius)
    {
        var result = new int[source.Length];
        Parallel.For(0, lines, line =>
        {
            long a = 0, r = 0, g = 0, b = 0;
            void Add(int i, int sign)
            {
                int p = source[line * lineStep + Math.Clamp(i, 0, length - 1) * step], alpha = p >>> 24;
                a += sign * alpha;
                r += sign * alpha * (p >> 16 & 255);
                g += sign * alpha * (p >> 8 & 255);
                b += sign * alpha * (p & 255);
            }
            for (int i = -radius; i <= radius; i++) Add(i, 1);
            for (int i = 0; i < length; i++)
            {
                if (a > 0) result[line * lineStep + i * step] = Pack((int)(a / (2 * radius + 1)), r / a, g / a, b / a);
                Add(i + radius + 1, 1);
                Add(i - radius, -1);
            }
        });
        return result;
    }

    public static int[] Sharpen(int[] s, int w, int h, int amount)
    {
        var soft = Blur(s, w, h, 1);
        float k = amount / 40f;
        var result = new int[s.Length];
        Parallel.For(0, s.Length, i =>
        {
            int p = s[i], q = soft[i];
            float Edge(int shift) => (p >> shift & 255) + ((p >> shift & 255) - (q >> shift & 255)) * k;
            result[i] = Pack(p >>> 24, Edge(16), Edge(8), Edge(0));
        });
        return result;
    }

    public static void Fill(int[] pixels, int w, int h, Point start, int color, int tolerance)
    {
        int target = pixels[start.Y * w + start.X];
        bool Near(int p)
        {
            for (int shift = 0; shift < 32; shift += 8)
                if (Math.Abs((p >> shift & 255) - (target >> shift & 255)) > tolerance) return false;
            return true;
        }
        var seen = new bool[pixels.Length];
        var open = new Stack<int>();
        void Visit(int i)
        {
            if (seen[i] || !Near(pixels[i])) return;
            seen[i] = true;
            open.Push(i);
        }
        Visit(start.Y * w + start.X);
        while (open.Count > 0)
        {
            int i = open.Pop(), x = i % w;
            pixels[i] = color;
            if (x > 0) Visit(i - 1);
            if (x < w - 1) Visit(i + 1);
            if (i >= w) Visit(i - w);
            if (i < w * (h - 1)) Visit(i + w);
        }
    }
}
