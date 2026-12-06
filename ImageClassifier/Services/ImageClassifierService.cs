using System.Text.Json;
using ImageClassifier.Models;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace ImageClassifier.Services;

/// <summary>
/// Kaydedilmiş ML.NET modelini yükler ve görüntüler için tahmin (Predict) yapar.
/// </summary>
public class ImageClassifierService
{
    private readonly MLContext _ml = new();
    private readonly object _lock = new();
    private PredictionEngine<ModelInput, ImagePrediction>? _engine;
    private string[] _classNames = Array.Empty<string>();

    public bool IsLoaded => _engine != null;
    public string? ModelPath { get; private set; }
    public ModelInfo? Info { get; private set; }
    public IReadOnlyList<string> ClassNames => _classNames;

    /// <summary>Model dosyasını yükler. Dosya yoksa veya bozuksa <see cref="ClassifierException"/> fırlatır.</summary>
    public void LoadModel(string modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            throw new ClassifierException($"Model dosyası bulunamadı:\n{modelPath}\n\n\"Modeli Eğit\" ile yeni bir model oluşturabilirsiniz.");

        ITransformer model;
        try
        {
            model = _ml.Model.Load(modelPath, out _);
        }
        catch (Exception ex)
        {
            throw new ClassifierException($"Model dosyası açılamadı, bozuk veya uyumsuz olabilir:\n{Path.GetFileName(modelPath)}", ex);
        }

        PredictionEngine<ModelInput, ImagePrediction> engine;
        try
        {
            engine = _ml.Model.CreatePredictionEngine<ModelInput, ImagePrediction>(model);
        }
        catch (Exception ex)
        {
            throw new ClassifierException("Model bu uygulamanın beklediği giriş/çıkış biçiminde değil.", ex);
        }

        lock (_lock)
        {
            _engine?.Dispose();
            _engine = engine;
            _classNames = ReadClassNames(engine);
            ModelPath = modelPath;
            Info = LoadInfo(modelPath);
        }
    }

    /// <summary>Tek bir görüntü dosyasını sınıflandırır.</summary>
    public ClassificationResult Classify(string imagePath)
    {
        // Dosya önce burada açılıp doğrulanır: bozuk dosya modele hiç ulaşmaz, anlaşılır hata verilir.
        using var bitmap = ImageLoader.LoadImage(imagePath);
        return Classify(imagePath, ImageLoader.ToJpegBytes(bitmap));
    }

    /// <summary>Klasördeki tüm desteklenen görüntüleri sınıflandırır; okunamayan dosyaları hatalar listesine ekler.</summary>
    public (List<ClassificationResult> Results, List<string> Errors) ClassifyFolder(string folder,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(folder))
            throw new ClassifierException($"Klasör bulunamadı:\n{folder}");

        var files = Directory.GetFiles(folder).Where(ImageLoader.IsSupported).OrderBy(f => f).ToList();
        if (files.Count == 0)
            throw new ClassifierException($"Klasörde desteklenen görüntü yok ({string.Join(", ", ImageLoader.SupportedExtensions)}).");

        var results = new List<ClassificationResult>();
        var errors = new List<string>();
        for (int i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                results.Add(Classify(files[i]));
            }
            catch (ClassifierException ex)
            {
                errors.Add($"{Path.GetFileName(files[i])}: {ex.Message.Split('\n')[0]}");
            }
            progress?.Report((i + 1, files.Count));
        }
        return (results, errors);
    }

    private ClassificationResult Classify(string path, byte[] jpeg)
    {
        lock (_lock)
        {
            if (_engine == null)
                throw new ClassifierException("Önce bir model yüklenmeli veya eğitilmeli.");

            // PredictionEngine tek iş parçacığında kullanılmalı; kilit bunu garanti eder.
            ImagePrediction prediction;
            try
            {
                prediction = _engine.Predict(new ModelInput { Image = jpeg });
            }
            catch (Exception ex) when (ex is not ClassifierException)
            {
                throw new ClassifierException($"Model bu görüntü için tahmin üretemedi:\n{ex.Message}", ex);
            }
            var scores = prediction.Score
                .Select((p, i) => new ClassScore(i < _classNames.Length ? _classNames[i] : $"Sınıf {i}", p))
                .ToList();
            return new ClassificationResult(path, scores);
        }
    }

    /// <summary>Score sütunundaki olasılıkların hangi sınıfa ait olduğunu modelin şemasından okur.</summary>
    private static string[] ReadClassNames(PredictionEngine<ModelInput, ImagePrediction> engine)
    {
        var column = engine.OutputSchema["Score"];
        VBuffer<ReadOnlyMemory<char>> names = default;
        column.GetSlotNames(ref names);
        return names.DenseValues().Select(n => n.ToString()).ToArray();
    }

    private static ModelInfo? LoadInfo(string modelPath)
    {
        try
        {
            string infoPath = ModelTrainer.InfoPathFor(modelPath);
            return File.Exists(infoPath)
                ? JsonSerializer.Deserialize<ModelInfo>(File.ReadAllText(infoPath))
                : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null; // Bilgi dosyası isteğe bağlıdır; okunamazsa model yine çalışır.
        }
    }
}
