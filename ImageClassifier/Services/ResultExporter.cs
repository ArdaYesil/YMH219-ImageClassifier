using System.Globalization;
using System.Text;
using ImageClassifier.Models;

namespace ImageClassifier.Services;

/// <summary>Tahmin sonuçlarını Excel'de açılabilen CSV dosyasına kaydeder.</summary>
public static class ResultExporter
{
    public static void SaveCsv(string path, IReadOnlyList<ClassificationResult> results, IReadOnlyList<string> classNames)
    {
        if (results.Count == 0)
            throw new ClassifierException("Kaydedilecek tahmin sonucu yok.");

        var culture = CultureInfo.GetCultureInfo("tr-TR");
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', new[] { "Dosya", "Tarih", "Tahmin", "Güven (%)" }
            .Concat(classNames.Select(c => $"{c} (%)"))));

        foreach (var r in results)
        {
            var cells = new List<string>
            {
                Escape(r.FilePath),
                r.Time.ToString("dd.MM.yyyy HH:mm:ss", culture),
                Escape(r.PredictedLabel),
                (r.Confidence * 100).ToString("0.00", culture)
            };
            foreach (var c in classNames)
            {
                var score = r.Scores.FirstOrDefault(s => s.Label == c);
                cells.Add(((score?.Probability ?? 0f) * 100).ToString("0.00", culture));
            }
            sb.AppendLine(string.Join(';', cells));
        }

        try
        {
            // UTF-8 BOM: Excel'in Türkçe karakterleri doğru göstermesi için.
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ClassifierException($"Sonuç dosyası kaydedilemedi:\n{ex.Message}", ex);
        }
    }

    private static string Escape(string value) =>
        value.Contains(';') || value.Contains('"') ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}
