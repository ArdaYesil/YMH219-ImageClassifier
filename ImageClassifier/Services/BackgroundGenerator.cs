using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ImageClassifier.Services;

/// <summary>
/// Eğitim görüntüleri için rastgele, gerçekçi arka planlar üretir: ahşap masa, kareli örtü,
/// mermer tezgah, düz duvar/degrade, karışık nesneli sahne ve beyaz zemin.
/// Model böylece "meyve = beyaz zeminin ortasındaki şey" diye ezberlemek yerine meyvenin kendisine bakmayı öğrenir.
/// </summary>
public class BackgroundGenerator
{
    public enum Kind { Wood, Tablecloth, Marble, Wall, Clutter, White }

    private readonly Random _random;

    public BackgroundGenerator(Random random)
    {
        _random = random;
    }

    /// <summary>Rastgele türde bir arka plan üretir. Beyaz zemin seyrek (%10) seçilir.</summary>
    public Bitmap Create(int size)
    {
        double r = _random.NextDouble();
        var kind = r < 0.10 ? Kind.White
            : r < 0.28 ? Kind.Wood
            : r < 0.46 ? Kind.Tablecloth
            : r < 0.64 ? Kind.Marble
            : r < 0.82 ? Kind.Wall
            : Kind.Clutter;
        return Create(kind, size);
    }

    public Bitmap Create(Kind kind, int size)
    {
        var pixels = new float[size * size * 3];
        switch (kind)
        {
            case Kind.Wood: Wood(pixels, size); break;
            case Kind.Tablecloth: Tablecloth(pixels, size); break;
            case Kind.Marble: Marble(pixels, size); break;
            case Kind.Wall: Wall(pixels, size); break;
            case Kind.Clutter: Wall(pixels, size); break;
            default: Fill(pixels, size, (x, y) => Jitter(Color.FromArgb(245, 245, 245), 8)); break;
        }
        AddNoise(pixels, 6f);
        var bitmap = ToBitmap(pixels, size);
        if (kind == Kind.Clutter) AddClutter(bitmap);
        return bitmap;
    }

    // ---------------- Desenler ----------------

    private void Wood(float[] p, int size)
    {
        var baseColor = Color.FromArgb(_random.Next(110, 200), _random.Next(70, 130), _random.Next(30, 80));
        var noise = new ValueNoise(_random, 8);
        float frequency = (float)(_random.NextDouble() * 0.08 + 0.05);
        bool vertical = _random.Next(2) == 0;
        Fill(p, size, (x, y) =>
        {
            float u = vertical ? x : y, v = vertical ? y : x;
            float grain = MathF.Sin(u * frequency + noise.Get(u / size * 4, v / size * 1.5f) * 6f) * 0.5f + 0.5f;
            float shade = 0.75f + 0.25f * grain;
            return Scale(baseColor, shade);
        });
    }

    private void Tablecloth(float[] p, int size)
    {
        var c1 = RandomColor(); var c2 = Color.FromArgb(240, 240, 235);
        int cell = _random.Next(10, 40);
        Fill(p, size, (x, y) =>
        {
            bool a = (x / cell) % 2 == 0, b = (y / cell) % 2 == 0;
            // Gingham deseni: iki yönün kesiştiği kareler koyu, tek yön açık.
            return a && b ? c1 : a || b ? Blend(c1, c2, 0.5f) : c2;
        });
    }

    private void Marble(float[] p, int size)
    {
        int tone = _random.Next(170, 245);
        var baseColor = Color.FromArgb(tone, tone - _random.Next(0, 10), tone - _random.Next(0, 15));
        var noise = new ValueNoise(_random, 6);
        Fill(p, size, (x, y) =>
        {
            float n = noise.Get(x / (float)size * 5, y / (float)size * 5);
            float vein = MathF.Abs(MathF.Sin((x + y) * 0.03f + n * 8f));
            return Scale(baseColor, 0.8f + 0.2f * vein);
        });
    }

    private void Wall(float[] p, int size)
    {
        var c1 = RandomColor(); var c2 = Jitter(c1, 50);
        bool horizontal = _random.Next(2) == 0;
        Fill(p, size, (x, y) => Blend(c1, c2, (horizontal ? x : y) / (float)size));
    }

    /// <summary>Sahneye bulanık, rastgele renkli nesneler (bardak, tabak, kutu gibi) ekler.</summary>
    private void AddClutter(Bitmap bitmap)
    {
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int count = _random.Next(2, 6);
        for (int i = 0; i < count; i++)
        {
            using var brush = new SolidBrush(Color.FromArgb(_random.Next(150, 255), RandomColor()));
            int w = _random.Next(bitmap.Width / 6, bitmap.Width / 2), h = _random.Next(bitmap.Height / 6, bitmap.Height / 2);
            int x = _random.Next(-w / 2, bitmap.Width - w / 2), y = _random.Next(-h / 2, bitmap.Height - h / 2);
            if (_random.Next(2) == 0) g.FillEllipse(brush, x, y, w, h);
            else g.FillRectangle(brush, x, y, w, h);
        }
    }

    // ---------------- Yardımcılar ----------------

    private Color RandomColor() => Color.FromArgb(_random.Next(30, 240), _random.Next(30, 240), _random.Next(30, 240));

    private Color Jitter(Color c, int amount) => Color.FromArgb(
        Math.Clamp(c.R + _random.Next(-amount, amount + 1), 0, 255),
        Math.Clamp(c.G + _random.Next(-amount, amount + 1), 0, 255),
        Math.Clamp(c.B + _random.Next(-amount, amount + 1), 0, 255));

    private static Color Scale(Color c, float f) => Color.FromArgb(
        Math.Clamp((int)(c.R * f), 0, 255), Math.Clamp((int)(c.G * f), 0, 255), Math.Clamp((int)(c.B * f), 0, 255));

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static void Fill(float[] p, int size, Func<int, int, Color> color)
    {
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var c = color(x, y);
            int i = (y * size + x) * 3;
            p[i] = c.R; p[i + 1] = c.G; p[i + 2] = c.B;
        }
    }

    private void AddNoise(float[] p, float amount)
    {
        for (int i = 0; i < p.Length; i++)
            p[i] += (float)(_random.NextDouble() * 2 - 1) * amount;
    }

    private static Bitmap ToBitmap(float[] p, int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            var raw = new byte[data.Stride * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int s = (y * size + x) * 3, d = y * data.Stride + x * 3;
                raw[d] = (byte)Math.Clamp(p[s + 2], 0, 255);     // B
                raw[d + 1] = (byte)Math.Clamp(p[s + 1], 0, 255); // G
                raw[d + 2] = (byte)Math.Clamp(p[s], 0, 255);     // R
            }
            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    /// <summary>Basit "value noise": rastgele ızgara değerleri arasında yumuşak geçiş (doğal doku için).</summary>
    private sealed class ValueNoise
    {
        private readonly float[,] _grid;
        private readonly int _n;

        public ValueNoise(Random random, int n)
        {
            _n = n;
            _grid = new float[n + 2, n + 2];
            for (int i = 0; i < n + 2; i++)
            for (int j = 0; j < n + 2; j++)
                _grid[i, j] = (float)random.NextDouble();
        }

        public float Get(float x, float y)
        {
            x = Math.Clamp(x, 0, _n); y = Math.Clamp(y, 0, _n);
            int x0 = (int)x, y0 = (int)y;
            float tx = Smooth(x - x0), ty = Smooth(y - y0);
            float a = Lerp(_grid[x0, y0], _grid[x0 + 1, y0], tx);
            float b = Lerp(_grid[x0, y0 + 1], _grid[x0 + 1, y0 + 1], tx);
            return Lerp(a, b, ty);
        }

        private static float Smooth(float t) => t * t * (3 - 2 * t);
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
