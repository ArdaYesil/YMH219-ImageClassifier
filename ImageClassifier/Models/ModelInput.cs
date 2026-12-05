namespace ImageClassifier.Models;

/// <summary>
/// Tahmin sırasında modele verilen giriş: görüntünün JPEG baytları.
/// Görüntüyü çözme ve 224x224'e getirme işini modelin içindeki TensorFlow ağı yapar.
/// </summary>
public class ModelInput
{
    public byte[] Image { get; set; } = Array.Empty<byte>();
}
