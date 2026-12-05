using System.Text;

namespace ImageClassifier.Models;

/// <summary>
/// Eğitilen modelle ilgili özet bilgiler. Model dosyasının yanına JSON olarak kaydedilir
/// ve arayüzde gösterilir.
/// </summary>
public class ModelInfo
{
    public List<string> Classes { get; set; } = new();
    public int TrainCount { get; set; }
    public int TestCount { get; set; }
    public double MicroAccuracy { get; set; }
    public double MacroAccuracy { get; set; }
    public double LogLoss { get; set; }
    public double TrainingSeconds { get; set; }
    public string Trainer { get; set; } = string.Empty;
    public string Environment { get; set; } = string.Empty;
    public DateTime TrainedAt { get; set; }

    /// <summary>Test kümesindeki karışıklık matrisi: [gerçek sınıf][tahmin edilen sınıf] = adet.</summary>
    public List<List<double>> ConfusionMatrix { get; set; } = new();

    /// <summary>Arayüzde gösterilecek okunur rapor.</summary>
    public string ToReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Sınıflar        : {string.Join(", ", Classes)} ({Classes.Count} kategori)");
        sb.AppendLine($"Eğitim / Test   : {TrainCount} / {TestCount} görüntü");
        sb.AppendLine($"Doğruluk        : %{MicroAccuracy * 100:0.0} (sınıf ortalaması %{MacroAccuracy * 100:0.0})");
        sb.AppendLine($"Log-loss        : {LogLoss:0.000}");
        sb.AppendLine($"Eğitim süresi   : {TrainingSeconds / 60:0.0} dk ({TrainingSeconds:0} sn)");
        sb.AppendLine($"Algoritma       : {Trainer}");
        sb.AppendLine($"Ortam           : {Environment}");
        sb.AppendLine($"Eğitim tarihi   : {TrainedAt:dd.MM.yyyy HH:mm}");

        if (ConfusionMatrix.Count == Classes.Count && Classes.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Karışıklık matrisi (satır = gerçek, sütun = tahmin):");
            sb.AppendLine("".PadRight(10) + string.Concat(Classes.Select(c => c.PadLeft(10))));
            for (int i = 0; i < Classes.Count; i++)
            {
                sb.AppendLine(Classes[i].PadRight(10) +
                              string.Concat(ConfusionMatrix[i].Select(v => v.ToString("0").PadLeft(10))));
            }
        }
        return sb.ToString();
    }
}
