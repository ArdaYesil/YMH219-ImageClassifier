namespace ImageClassifier.Models;

/// <summary>
/// Eğitim ve test listesindeki tek bir örnek: görüntü dosyasının yolu ve etiketi (kategori adı).
/// Etiket, görüntünün bulunduğu klasörün adından gelir (ör. Dataset/Train/Elma/... → "Elma").
/// </summary>
public class ImageData
{
    public string ImagePath { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}
