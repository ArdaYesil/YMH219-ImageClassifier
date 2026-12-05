using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ImageClassifier.Services;

/// <summary>
/// Görüntü dosyalarını güvenli biçimde okur ve modele verilecek hale getirir:
/// dosya türünü ve bütünlüğünü kontrol eder, telefon fotoğraflarındaki EXIF yönünü düzeltir,
/// çok büyük fotoğrafları küçültür ve JPEG baytlarına çevirir.
/// </summary>
public static class ImageLoader
{
    /// <summary>Desteklenen görüntü uzantıları.</summary>
    public static readonly string[] SupportedExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };

    private const int ExifOrientationId = 0x0112;

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// Görüntüyü dosyadan okur. Dosya kilitli kalmasın diye bellekteki bir kopyası döner.
    /// </summary>
    public static Bitmap LoadImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new ClassifierException($"Görüntü dosyası bulunamadı:\n{path}");

        if (!IsSupported(path))
            throw new ClassifierException(
                $"Desteklenmeyen dosya türü: {Path.GetExtension(path)}\nDesteklenenler: {string.Join(", ", SupportedExtensions)}");

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var image = Image.FromStream(stream);
            var bitmap = new Bitmap(image);
            ApplyExifOrientation(image, bitmap);
            return bitmap;
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or ExternalException)
        {
            throw new ClassifierException($"Dosya geçerli bir görüntü değil veya bozuk:\n{Path.GetFileName(path)}", ex);
        }
        catch (IOException ex)
        {
            throw new ClassifierException($"Görüntü dosyası okunamadı:\n{ex.Message}", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ClassifierException($"Görüntü dosyasına erişim izni yok:\n{path}", ex);
        }
    }

    /// <summary>
    /// Görüntüyü modele verilecek JPEG baytlarına çevirir. Uzun kenarı <paramref name="maxSide"/>
    /// pikselden büyükse en-boy oranı korunarak küçültülür (model zaten 224x224 ile çalışır).
    /// </summary>
    public static byte[] ToJpegBytes(Bitmap source, int maxSide = 512)
    {
        float ratio = Math.Min(1f, maxSide / (float)Math.Max(source.Width, source.Height));
        int w = Math.Max(1, (int)Math.Round(source.Width * ratio));
        int h = Math.Max(1, (int)Math.Round(source.Height * ratio));

        using var resized = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(resized))
        {
            g.Clear(Color.White); // Saydam PNG'lerde arka plan beyaz olsun.
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, w, h));
        }

        using var memory = new MemoryStream();
        SaveJpeg(resized, memory, 92);
        return memory.ToArray();
    }

    /// <summary>Görüntüyü belirtilen kalitede JPEG olarak kaydeder.</summary>
    public static void SaveJpeg(Image image, Stream stream, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        image.Save(stream, codec, parameters);
    }

    /// <summary>Telefon fotoğraflarında saklanan çekim yönüne göre görüntüyü döndürür.</summary>
    private static void ApplyExifOrientation(Image original, Bitmap bitmap)
    {
        if (!original.PropertyIdList.Contains(ExifOrientationId)) return;

        var value = original.GetPropertyItem(ExifOrientationId)?.Value;
        if (value == null || value.Length == 0) return;

        RotateFlipType? rotate = value[0] switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => null
        };
        if (rotate.HasValue) bitmap.RotateFlip(rotate.Value);
    }
}
