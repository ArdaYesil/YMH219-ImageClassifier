namespace ImageClassifier.Models;

/// <summary>Bir sınıfın adı ve olasılığı.</summary>
public record ClassScore(string Label, float Probability);

/// <summary>
/// Bir görüntü için kullanıcıya gösterilen sonuç: dosya, tahmin, güven skoru ve tüm sınıfların skorları.
/// </summary>
public class ClassificationResult
{
    public ClassificationResult(string filePath, IReadOnlyList<ClassScore> scores)
    {
        if (scores.Count == 0)
            throw new ArgumentException("En az bir sınıf skoru gerekli.", nameof(scores));

        FilePath = filePath;
        // Skorları büyükten küçüğe sırala; ilk eleman tahmindir.
        Scores = scores.OrderByDescending(s => s.Probability).ToList();
        Time = DateTime.Now;
    }

    public string FilePath { get; }
    public string FileName => Path.GetFileName(FilePath);
    public DateTime Time { get; }

    /// <summary>Büyükten küçüğe sıralı sınıf skorları.</summary>
    public IReadOnlyList<ClassScore> Scores { get; }

    public string PredictedLabel => Scores[0].Label;

    /// <summary>Tahmin edilen sınıfın olasılığı (0-1).</summary>
    public float Confidence => Scores[0].Probability;

    public override string ToString() => $"{FileName}: {PredictedLabel} (%{Confidence * 100:0.0})";
}
