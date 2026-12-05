namespace ImageClassifier.Models;

/// <summary>
/// ML.NET modelinin ham çıktısı: tahmin edilen etiket ve her sınıf için olasılık (Score).
/// </summary>
public class ImagePrediction
{
    /// <summary>En yüksek olasılıklı kategori.</summary>
    public string PredictedLabel { get; set; } = string.Empty;

    /// <summary>Her kategori için olasılık; sıra modelin sınıf sırasıyla aynıdır.</summary>
    public float[] Score { get; set; } = Array.Empty<float>();
}
