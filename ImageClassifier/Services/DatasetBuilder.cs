using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ImageClassifier.Services;

/// <summary>
/// Beyaz zeminli kaynak meyve fotoğraflarından eğitim veri setini oluşturur (veri çoğaltma / augmentation):
///  1. Meyve beyaz zeminden kesilir (kenarlara bağlı beyaz pikseller saydam yapılır).
///  2. Rastgele bir arka plan (ahşap, örtü, mermer, duvar, karışık sahne) üretilir.
///  3. Meyve rastgele boyut, konum, açı ve parlaklıkla, altına gölge eklenerek arka plana yerleştirilir.
/// Kaynak yapısı:  Kaynak/Train/&lt;Kategori&gt;/*.jpg  ve  Kaynak/Test/&lt;Kategori&gt;/*.jpg
/// Çıktı yapısı:   Dataset/Train/&lt;Kategori&gt;/*.jpg  ve  Dataset/Test/&lt;Kategori&gt;/*.jpg
/// Test görüntüleri yalnızca kaynağın Test klasöründen üretilir; model onları eğitimde hiç görmez.
/// </summary>
public class DatasetBuilder
{
    public const int ImageSize = 224;

    /// <summary>
    /// Meyve başına üretilecek eğitim görüntüsü sayısı (test için bunun dörtte biri).
    /// 400 ile 5 meyvede 2000 eğitim + 500 test görüntüsü oluşur; eğitim CPU'da yaklaşık 2 dakika sürer.
    /// </summary>
    public const int DefaultTrainPerCategory = 400;
    private const int MinImagesPerCategory = 5;

    private readonly Random _random;
    private readonly BackgroundGenerator _backgrounds;

    public DatasetBuilder(int seed = 219)
    {
        _random = new Random(seed);
        _backgrounds = new BackgroundGenerator(_random);
    }

    /// <summary>Kaynak klasörde Train ve Test alt klasörleri olup olmadığını kontrol eder.</summary>
    public static bool IsValidSource(string folder) =>
        Directory.Exists(Path.Combine(folder, "Train")) && Directory.Exists(Path.Combine(folder, "Test"));

    /// <summary>
    /// Veri setini oluşturur. Her kategori için eğitimde <paramref name="trainPerCategory"/>,
    /// testte bunun dörtte biri kadar görüntü üretilir.
    /// </summary>
    public (int Train, int Test) Build(string sourceFolder, string outputFolder, int trainPerCategory,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IsValidSource(sourceFolder))
            throw new ClassifierException($"Kaynak klasörde \"Train\" ve \"Test\" alt klasörleri bulunamadı:\n{sourceFolder}");

        try
        {
            int train = BuildSplit(Path.Combine(sourceFolder, "Train"), Path.Combine(outputFolder, "Train"),
                trainPerCategory, progress, cancellationToken);
            int test = BuildSplit(Path.Combine(sourceFolder, "Test"), Path.Combine(outputFolder, "Test"),
                Math.Max(MinImagesPerCategory, trainPerCategory / 4), progress, cancellationToken);
            return (train, test);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ClassifierException($"Veri seti klasörüne yazılamadı:\n{ex.Message}", ex);
        }
    }

    private int BuildSplit(string sourceSplit, string outputSplit, int perCategory,
        IProgress<string>? progress, CancellationToken cancellationToken)
    {
        string splitName = Path.GetFileName(sourceSplit);
        if (Directory.Exists(outputSplit))
            Directory.Delete(outputSplit, recursive: true);

        int total = 0, categories = 0;
        foreach (var categoryDir in Directory.GetDirectories(sourceSplit).OrderBy(d => d))
        {
            string category = Path.GetFileName(categoryDir);
            var sources = Directory.GetFiles(categoryDir).Where(ImageLoader.IsSupported).OrderBy(f => f).ToList();
            if (sources.Count < MinImagesPerCategory)
            {
                progress?.Report($"\"{category}\" atlandı: en az {MinImagesPerCategory} kaynak görüntü gerekli.");
                continue;
            }

            string target = Path.Combine(outputSplit, category);
            Directory.CreateDirectory(target);
            for (int i = 0; i < perCategory; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string source = sources[i % sources.Count];
                try
                {
                    using var fruit = CutOut(source);
                    using var composite = Compose(fruit);
                    using var file = File.Create(Path.Combine(target, $"{category}_{i + 1:0000}.jpg"));
                    ImageLoader.SaveJpeg(composite, file, 90);
                    total++;
                }
                catch (ClassifierException)
                {
                    // Bozuk kaynak görüntü veri setini durdurmasın.
                }
            }
            categories++;
            progress?.Report($"{splitName}/{category}: {perCategory} görüntü üretildi.");
        }

        if (categories < 2)
            throw new ClassifierException($"\"{splitName}\" klasöründe en az 2 kategori (her birinde en az {MinImagesPerCategory} görüntü) gerekli.");
        return total;
    }

    /// <summary>
    /// Meyveyi beyaz zeminden keser. Kenardan başlayarak birbirine bağlı beyaza yakın pikseller arka plan sayılır;
    /// böylece meyvenin üzerindeki parlak (beyaz) yansımalar silinmez. Kenar 1 piksel yumuşatılır.
    /// </summary>
    public static Bitmap CutOut(string path)
    {
        using var source = ImageLoader.LoadImage(path);
        int w = source.Width, h = source.Height;
        var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap)) g.DrawImage(source, 0, 0, w, h);

        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var px = new byte[data.Stride * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            int Index(int x, int y) => y * data.Stride + x * 4;
            bool IsWhite(int x, int y)
            {
                int i = Index(x, y);
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                return min > 215 && max - min < 30;
            }

            // Kenarlardan taşma (flood fill) ile arka planı bul.
            var background = new bool[w * h];
            var queue = new Queue<(int X, int Y)>();
            void Visit(int x, int y)
            {
                if (x < 0 || y < 0 || x >= w || y >= h || background[y * w + x] || !IsWhite(x, y)) return;
                background[y * w + x] = true;
                queue.Enqueue((x, y));
            }
            for (int x = 0; x < w; x++) { Visit(x, 0); Visit(x, h - 1); }
            for (int y = 0; y < h; y++) { Visit(0, y); Visit(w - 1, y); }
            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
            }

            // Arka plan saydam; arka plana komşu meyve pikselleri yarı saydam (beyaz hale kalmasın).
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = Index(x, y);
                if (background[y * w + x]) { px[i + 3] = 0; continue; }
                bool edge = (x > 0 && background[y * w + x - 1]) || (x < w - 1 && background[y * w + x + 1]) ||
                            (y > 0 && background[(y - 1) * w + x]) || (y < h - 1 && background[(y + 1) * w + x]);
                if (edge) px[i + 3] = 110;
            }
            Marshal.Copy(px, 0, data.Scan0, px.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    /// <summary>Kesilmiş meyveyi rastgele bir sahneye yerleştirir.</summary>
    public Bitmap Compose(Bitmap fruit)
    {
        var canvas = _backgrounds.Create(ImageSize);
        using var g = Graphics.FromImage(canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        // Boyut: uzun kenar görüntünün %40-%90'ı. Konum: meyve çoğunlukla görüntü içinde.
        float scale = (float)(_random.NextDouble() * 0.5 + 0.4) * ImageSize / Math.Max(fruit.Width, fruit.Height);
        float fw = fruit.Width * scale, fh = fruit.Height * scale;
        float cx = (float)(_random.NextDouble() * (ImageSize - fw * 0.8) + fw * 0.4);
        float cy = (float)(_random.NextDouble() * (ImageSize - fh * 0.8) + fh * 0.4);
        float angle = _random.Next(360);

        // Gölge: meyvenin altında, hafif kaydırılmış yumuşak koyu elips.
        using (var path = new GraphicsPath())
        {
            var shadow = new RectangleF(cx - fw * 0.45f + fw * 0.08f, cy - fh * 0.2f + fh * 0.25f, fw * 0.9f, fh * 0.5f);
            path.AddEllipse(shadow);
            using var brush = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb(_random.Next(60, 130), 0, 0, 0),
                SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) }
            };
            g.FillEllipse(brush, shadow);
        }

        // Parlaklık ve renk doygunluğu oynaması (farklı ışık koşulları).
        float brightness = (float)(_random.NextDouble() * 0.4 + 0.8);
        float warm = (float)(_random.NextDouble() * 0.12 - 0.06);
        var matrix = new ColorMatrix(new[]
        {
            new[] { brightness + warm, 0f, 0f, 0f, 0f },
            new[] { 0f, brightness, 0f, 0f, 0f },
            new[] { 0f, 0f, brightness - warm, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f }
        });
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(matrix);

        var state = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angle);
        if (_random.Next(2) == 0) g.ScaleTransform(-1, 1); // Ayna görüntüsü.
        g.DrawImage(fruit, new[] { new PointF(-fw / 2, -fh / 2), new PointF(fw / 2, -fh / 2), new PointF(-fw / 2, fh / 2) },
            new RectangleF(0, 0, fruit.Width, fruit.Height), GraphicsUnit.Pixel, attributes);
        g.Restore(state);
        return canvas;
    }
}
