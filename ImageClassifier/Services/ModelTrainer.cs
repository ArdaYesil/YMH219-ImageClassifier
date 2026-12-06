using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using ImageClassifier.Models;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Vision;

namespace ImageClassifier.Services;

/// <summary>
/// Klasör yapısındaki etiketli görüntülerle ML.NET görüntü sınıflandırma modeli eğitir.
/// Yöntem: transfer learning. Milyonlarca görüntüyle önceden eğitilmiş MobileNetV2 ağının
/// çıkardığı özelliklerin üzerine, bizim kategorilerimizi ayıran son katman eğitilir.
/// Veri yapısı: Dataset/Train/&lt;Kategori&gt;/*.jpg (eğitim), Dataset/Test/&lt;Kategori&gt;/*.jpg (değerlendirme).
/// </summary>
public class ModelTrainer
{
    private const int MinCategories = 2;
    private const int MinImagesPerCategory = 5;

    private readonly MLContext _ml = new(seed: 219);

    /// <summary>Ağın önceden eğitilmiş dosyası ve ara hesapların (bottleneck) önbelleği.</summary>
    public static string WorkspaceFolder => Path.Combine(Path.GetTempPath(), "YMH219-ImageClassifier");

    /// <summary>Veri setini yükler, modeli eğitir, test kümesinde değerlendirir ve kaydeder.</summary>
    public ModelInfo Train(string datasetFolder, string modelPath,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        var watch = Stopwatch.StartNew();

        // 1. Görüntü listelerini klasörlerden oku.
        var train = LoadSplit(Path.Combine(datasetFolder, "Train"));
        var test = LoadSplit(Path.Combine(datasetFolder, "Test"));
        var trainClasses = train.Select(s => s.Label).Distinct().ToHashSet();
        if (!test.Select(s => s.Label).Distinct().All(trainClasses.Contains))
            throw new ClassifierException("Test klasöründe, eğitim klasöründe olmayan bir kategori var.");
        progress?.Report($"{train.Count} eğitim, {test.Count} test görüntüsü, {trainClasses.Count} kategori bulundu.");

        // 2. Hazırlık: etiketi sayısal anahtara çevir ve görüntü dosyasını bayt dizisi olarak yükle.
        IDataView trainView = _ml.Data.ShuffleRows(_ml.Data.LoadFromEnumerable(train), seed: 219);
        IDataView testView = _ml.Data.LoadFromEnumerable(test);
        var preparation = _ml.Transforms.Conversion.MapValueToKey("LabelKey", "Label",
                keyOrdinality: Microsoft.ML.Transforms.ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(_ml.Transforms.LoadRawImageBytes("Image", imageFolder: null, inputColumnName: "ImagePath"));
        var preparationModel = preparation.Fit(trainView);
        IDataView trainData = preparationModel.Transform(trainView);
        IDataView testData = preparationModel.Transform(testView);

        // 3. Transfer learning: MobileNetV2 + yeni sınıflandırma katmanı.
        Directory.CreateDirectory(WorkspaceFolder);
        var options = new ImageClassificationTrainer.Options
        {
            FeatureColumnName = "Image",
            LabelColumnName = "LabelKey",
            Arch = ImageClassificationTrainer.Architecture.MobilenetV2,
            Epoch = 60,
            BatchSize = 16,
            LearningRate = 0.01f,
            ValidationSetFraction = 0.1f,   // Erken durdurma için eğitimin %10'u ayrılır; Test klasörüne dokunulmaz.
            WorkspacePath = WorkspaceFolder,
            ReuseTrainSetBottleneckCachedValues = false,
            ReuseValidationSetBottleneckCachedValues = false,
            MetricsCallback = metrics => ReportMetrics(metrics, progress)
        };
        var pipeline = _ml.MulticlassClassification.Trainers.ImageClassification(options)
            .Append(_ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        EnsurePretrainedNetwork(progress, cancellationToken);
        // Not: TensorFlow eğitimi başladıktan sonra yarıda kesilemez; iptal, eğitim başlamadan önce kontrol edilir.
        cancellationToken.ThrowIfCancellationRequested();
        ITransformer model;
        try
        {
            model = pipeline.Fit(trainData);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("download", StringComparison.OrdinalIgnoreCase))
        {
            throw new ClassifierException(
                $"Önceden eğitilmiş ağ indirilemedi. İnternet bağlantısını kontrol edin.\n" +
                $"Elle indirmek için: {PretrainedUrl}\nKaydedilecek yer: {PretrainedPath}", ex);
        }

        // 4. Modelin hiç görmediği test kümesinde değerlendir.
        progress?.Report("Test kümesinde değerlendiriliyor...");
        IDataView predictions = model.Transform(testData);
        var metrics = _ml.MulticlassClassification.Evaluate(predictions, labelColumnName: "LabelKey");

        // 5. Modeli kaydet. Giriş şeması: "Image" sütunu (JPEG baytları).
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(modelPath))!);
            _ml.Model.Save(model, trainData.Schema, modelPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ClassifierException($"Model dosyası kaydedilemedi:\n{ex.Message}", ex);
        }
        watch.Stop();

        // Karışıklık matrisi ve Score sütunu modelin sınıf (key) sırasını kullanır; adları şemadan okunur.
        VBuffer<ReadOnlyMemory<char>> slotNames = default;
        predictions.Schema["Score"].GetSlotNames(ref slotNames);
        var info = new ModelInfo
        {
            Classes = slotNames.DenseValues().Select(n => n.ToString()).ToList(),
            TrainCount = train.Count,
            TestCount = test.Count,
            MicroAccuracy = metrics.MicroAccuracy,
            MacroAccuracy = metrics.MacroAccuracy,
            LogLoss = metrics.LogLoss,
            TrainingSeconds = watch.Elapsed.TotalSeconds,
            Trainer = "ML.NET ImageClassificationTrainer, transfer learning (MobileNetV2)",
            Environment = $"CPU ({System.Environment.ProcessorCount} mantıksal çekirdek, GPU yok), {RuntimeInformation.OSDescription.Trim()}, .NET {System.Environment.Version}",
            TrainedAt = DateTime.Now,
            ConfusionMatrix = metrics.ConfusionMatrix.Counts.Select(r => r.ToList()).ToList()
        };
        SaveInfo(info, modelPath);
        progress?.Report($"Eğitim tamamlandı. Test doğruluğu: %{info.MicroAccuracy * 100:0.0}");
        return info;
    }

    private const string PretrainedUrl = "https://aka.ms/mlnet-resources/meta/mobilenet_v2.meta";

    /// <summary>ML.NET'in önceden eğitilmiş ağı aradığı yer (%TEMP%\MLNET\mobilenet_v2.meta).</summary>
    public static string PretrainedPath => Path.Combine(Path.GetTempPath(), "MLNET", "mobilenet_v2.meta");

    /// <summary>
    /// Önceden eğitilmiş MobileNetV2 dosyasını (yaklaşık 24 MB, Microsoft) ilk eğitimden önce bir kez indirir.
    /// ML.NET'in kendi indiricisi bağlantı koptuğunda hata verdiği için indirme burada, tekrar denemeli yapılır.
    /// </summary>
    private static void EnsurePretrainedNetwork(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (File.Exists(PretrainedPath) && new FileInfo(PretrainedPath).Length > 1_000_000) return;

        Directory.CreateDirectory(Path.GetDirectoryName(PretrainedPath)!);
        string partial = PretrainedPath + ".part";
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"Önceden eğitilmiş ağ indiriliyor (yaklaşık 24 MB, yalnızca ilk eğitimde)... deneme {attempt}/4");
            try
            {
                using var response = http.GetAsync(PretrainedUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                long? expected = response.Content.Headers.ContentLength;
                using (var input = response.Content.ReadAsStream(cancellationToken))
                using (var output = File.Create(partial))
                    input.CopyTo(output);

                if (expected == null || new FileInfo(partial).Length == expected)
                {
                    File.Move(partial, PretrainedPath, overwrite: true);
                    return;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                // Bağlantı koptu: tekrar dene.
            }
        }
        throw new ClassifierException(
            $"Önceden eğitilmiş ağ indirilemedi. İnternet bağlantısını kontrol edin.\n" +
            $"Elle indirmek için: {PretrainedUrl}\nKaydedilecek yer: {PretrainedPath}");
    }

    /// <summary>Bir klasördeki alt klasörleri kategori, içindeki görüntüleri örnek olarak listeler.</summary>
    public static List<ImageData> LoadSplit(string folder)
    {
        if (!Directory.Exists(folder))
            throw new ClassifierException($"Veri seti klasörü bulunamadı:\n{folder}\n\nÖnce \"Veri Seti Oluştur\" ile veri setini hazırlayın.");

        var samples = new List<ImageData>();
        int categories = 0;
        foreach (var categoryDir in Directory.GetDirectories(folder).OrderBy(d => d))
        {
            var files = Directory.GetFiles(categoryDir).Where(ImageLoader.IsSupported).OrderBy(f => f).ToList();
            if (files.Count < MinImagesPerCategory) continue;
            string label = Path.GetFileName(categoryDir);
            samples.AddRange(files.Select(f => new ImageData { ImagePath = f, Label = label }));
            categories++;
        }

        if (categories < MinCategories)
            throw new ClassifierException(
                $"Eğitim için en az {MinCategories} kategori (her birinde en az {MinImagesPerCategory} görüntü) gerekli.\nKlasör: {folder}\nBulunan: {categories}");
        return samples;
    }

    /// <summary>Model dosyasının yanındaki bilgi dosyasının yolu (FruitModel.zip -> FruitModel.json).</summary>
    public static string InfoPathFor(string modelPath) => Path.ChangeExtension(modelPath, ".json");

    private static void ReportMetrics(ImageClassificationTrainer.ImageClassificationMetrics metrics, IProgress<string>? progress)
    {
        if (progress == null) return;
        if (metrics.Bottleneck != null)
            progress.Report($"Özellikler çıkarılıyor ({metrics.Bottleneck.DatasetUsed}): {metrics.Bottleneck.Index + 1} görüntü");
        else if (metrics.Train != null)
            progress.Report($"Eğitim turu {metrics.Train.Epoch + 1}: doğruluk %{metrics.Train.Accuracy * 100:0.0}, kayıp {metrics.Train.CrossEntropy:0.000} ({metrics.Train.DatasetUsed})");
    }

    private static void SaveInfo(ModelInfo info, string modelPath)
    {
        var json = JsonSerializer.Serialize(info, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Türkçe karakterler okunur kalsın.
        });
        File.WriteAllText(InfoPathFor(modelPath), json);
    }
}
