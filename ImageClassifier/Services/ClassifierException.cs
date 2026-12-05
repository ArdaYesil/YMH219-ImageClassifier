namespace ImageClassifier.Services;

/// <summary>
/// Görüntü dosyası, model dosyası veya veri setiyle ilgili, kullanıcıya doğrudan gösterilebilecek anlaşılır hata.
/// </summary>
public class ClassifierException : Exception
{
    public ClassifierException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
