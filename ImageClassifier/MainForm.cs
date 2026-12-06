using ImageClassifier.Models;
using ImageClassifier.Services;

namespace ImageClassifier;

/// <summary>
/// Ana pencere: görüntü seçme, tahmin sonucunu gösterme, toplu tahmin, CSV'ye kaydetme,
/// veri seti üretme ve model eğitme işlemlerini yönetir.
/// </summary>
public partial class MainForm : Form
{
    private static readonly string DefaultModelPath = Path.Combine(AppContext.BaseDirectory, "Model", "FruitModel.zip");
    private static readonly string DatasetFolder = Path.Combine(AppContext.BaseDirectory, "Dataset");
    private const string ImageFilter = "Görüntü dosyaları|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tüm dosyalar|*.*";

    private readonly ImageClassifierService _classifier = new();
    private readonly List<ClassificationResult> _history = new();
    private CancellationTokenSource? _cts;

    public MainForm()
    {
        InitializeComponent();

        btnSelectImage.Click += (_, _) => SelectImage();
        btnBatch.Click += async (_, _) => await ClassifyFolderAsync();
        btnSaveCsv.Click += (_, _) => SaveResults();
        btnClear.Click += (_, _) => ClearHistory();
        btnGenerate.Click += async (_, _) => await GenerateDatasetAsync();
        btnTrain.Click += async (_, _) => await TrainModelAsync();
        btnLoadModel.Click += (_, _) => SelectModelFile();
        btnReport.Click += (_, _) => ShowReport();
        btnCancel.Click += (_, _) => _cts?.Cancel();
        lvHistory.SelectedIndexChanged += (_, _) => ShowHistoryItem();
        lvScores.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        lvScores.DrawSubItem += DrawScoreBar;

        // Sürükle-bırak: hem görüntü alanına hem forma bırakılabilir.
        foreach (Control target in new Control[] { this, picImage, lblHint })
        {
            target.AllowDrop = true;
            target.DragEnter += OnDragEnter;
            target.DragDrop += OnDragDrop;
        }
        lblHint.Click += (_, _) => SelectImage();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        TryLoadModel(DefaultModelPath, showError: false);
        UpdateButtons();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.O)) { SelectImage(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { SaveResults(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ================= Model =================

    private bool TryLoadModel(string path, bool showError)
    {
        try
        {
            _classifier.LoadModel(path);
            var info = _classifier.Info;
            lblModelStatus.ForeColor = Color.DarkGreen;
            lblModelStatus.Text = $"Model yüklendi: {Path.GetFileName(path)}\n" +
                                  $"Sınıflar: {string.Join(", ", _classifier.ClassNames)}" +
                                  (info != null ? $"\nTest doğruluğu: %{info.MicroAccuracy * 100:0.0} ({info.TestCount} görüntü)" : "");
            SetStatus($"Model yüklendi ({_classifier.ClassNames.Count} kategori). Bir görüntü seçin.");
            return true;
        }
        catch (ClassifierException ex)
        {
            lblModelStatus.ForeColor = Color.Firebrick;
            lblModelStatus.Text = "Model yüklenmedi. Önce veri seti oluşturup modeli eğitin\nveya bir model dosyası yükleyin.";
            SetStatus("Model bulunamadı: \"1) Veri Seti Oluştur\" ve \"2) Modeli Eğit\" adımlarını izleyin.");
            if (showError) ShowError(ex.Message);
            return false;
        }
    }

    private void SelectModelFile()
    {
        using var dialog = new OpenFileDialog { Title = "Model dosyası seç", Filter = "ML.NET modeli (*.zip)|*.zip" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            TryLoadModel(dialog.FileName, showError: true);
        UpdateButtons();
    }

    private void ShowReport()
    {
        if (_classifier.Info == null)
        {
            MessageBox.Show(this, "Bu model için eğitim raporu bulunamadı.", "Eğitim Raporu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var form = new Form
        {
            Text = "Eğitim Raporu", Size = LogicalToDeviceUnits(new Size(760, 420)), StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false
        };
        var text = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = new Font("Consolas", 10F), BackColor = SystemColors.Window,
            Text = _classifier.Info.ToReport().ReplaceLineEndings(Environment.NewLine)
        };
        form.Controls.Add(text);
        form.Shown += (_, _) => text.Select(0, 0); // Metin seçili gelmesin.
        form.ShowDialog(this);
    }

    private async Task GenerateDatasetAsync()
    {
        string? source = FindSourceFolder();
        if (source == null)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Kaynak görüntü klasörünü seçin (içinde Train ve Test alt klasörleri olmalı)",
                UseDescriptionForTitle = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            source = dialog.SelectedPath;
        }

        if (Directory.Exists(DatasetFolder) &&
            MessageBox.Show(this, "Mevcut veri seti silinip yeniden üretilecek. Devam edilsin mi?", "Veri Seti Oluştur",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        await RunBusyAsync("Veri seti üretiliyor...", token =>
        {
            var (train, test) = new DatasetBuilder().Build(source, DatasetFolder, DatasetBuilder.DefaultTrainPerCategory, StatusProgress(), token);
            return $"Veri seti hazır: {train} eğitim + {test} test görüntüsü ({DatasetFolder})";
        });
    }

    /// <summary>
    /// Depodaki SourceImages klasörünü uygulamanın bulunduğu klasörden yukarı doğru arar
    /// (Visual Studio'dan çalıştırıldığında exe, bin klasörünün altında olur).
    /// </summary>
    private static string? FindSourceFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "SourceImages");
            if (DatasetBuilder.IsValidSource(candidate)) return candidate;
        }
        return null;
    }

    private async Task TrainModelAsync()
    {
        ModelInfo? info = null;
        bool ok = await RunBusyAsync("Model eğitiliyor...", token =>
        {
            info = new ModelTrainer().Train(DatasetFolder, DefaultModelPath, StatusProgress(), token);
            return $"Eğitim tamamlandı. Test doğruluğu %{info.MicroAccuracy * 100:0.0}";
        });

        if (ok && info != null && TryLoadModel(DefaultModelPath, showError: true))
            ShowReport();
        UpdateButtons();
    }

    // ================= Tahmin =================

    private void SelectImage()
    {
        if (!btnSelectImage.Enabled) return;
        using var dialog = new OpenFileDialog { Title = "Sınıflandırılacak görüntüyü seç", Filter = ImageFilter };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            ClassifyAndShow(dialog.FileName);
    }

    private void ClassifyAndShow(string path)
    {
        try
        {
            ShowImage(path);
            if (!_classifier.IsLoaded)
                throw new ClassifierException("Görüntü gösterildi ancak tahmin için önce bir model yüklenmeli veya eğitilmeli.");

            var result = _classifier.Classify(path);
            ShowResult(result);
            AddToHistory(result, select: false);
            SetStatus($"Tahmin: {result.PredictedLabel} (%{result.Confidence * 100:0.0}) — {result.FileName}");
        }
        catch (ClassifierException ex)
        {
            ShowError(ex.Message);
            SetStatus(ex.Message.Split('\n')[0]);
        }
    }

    private async Task ClassifyFolderAsync()
    {
        if (!_classifier.IsLoaded) { ShowError("Önce bir model yüklenmeli veya eğitilmeli."); return; }

        using var dialog = new FolderBrowserDialog { Description = "Görüntülerin bulunduğu klasörü seçin", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string folder = dialog.SelectedPath;

        List<ClassificationResult> results = new();
        List<string> errors = new();
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            barStatus.Style = ProgressBarStyle.Continuous;
            barStatus.Maximum = p.Total;
            barStatus.Value = p.Done;
            lblStatus.Text = $"Toplu tahmin: {p.Done}/{p.Total}";
        });

        bool ok = await RunBusyAsync("Klasördeki görüntüler sınıflandırılıyor...", token =>
        {
            (results, errors) = _classifier.ClassifyFolder(folder, progress, token);
            return $"{results.Count} görüntü sınıflandırıldı" + (errors.Count > 0 ? $", {errors.Count} dosya okunamadı." : ".");
        });
        if (!ok && results.Count == 0) return;

        foreach (var r in results) AddToHistory(r, select: false);
        if (results.Count > 0) ShowResult(results[^1], showImage: true);

        var summary = string.Join(Environment.NewLine, results.GroupBy(r => r.PredictedLabel)
            .OrderByDescending(g => g.Count()).Select(g => $"  {g.Key}: {g.Count()} görüntü"));
        var message = $"{results.Count} görüntü sınıflandırıldı.{Environment.NewLine}{summary}";
        if (errors.Count > 0)
            message += $"{Environment.NewLine}{Environment.NewLine}Okunamayan dosyalar:{Environment.NewLine}" +
                       string.Join(Environment.NewLine, errors.Take(10)) + (errors.Count > 10 ? $"{Environment.NewLine}..." : "");
        MessageBox.Show(this, message, "Toplu Tahmin", MessageBoxButtons.OK,
            errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    private void SaveResults()
    {
        if (_history.Count == 0) { ShowError("Kaydedilecek tahmin sonucu yok. Önce görüntü sınıflandırın."); return; }

        using var dialog = new SaveFileDialog
        {
            Title = "Tahmin sonuçlarını kaydet", Filter = "CSV dosyası (*.csv)|*.csv",
            FileName = $"tahminler_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            ResultExporter.SaveCsv(dialog.FileName, _history, _classifier.ClassNames);
            SetStatus($"{_history.Count} sonuç kaydedildi: {dialog.FileName}");
        }
        catch (ClassifierException ex)
        {
            ShowError(ex.Message);
        }
    }

    // ================= Arayüz güncelleme =================

    private void ShowImage(string path)
    {
        var bitmap = ImageLoader.LoadImage(path);
        var old = picImage.Image;
        picImage.Image = bitmap;
        old?.Dispose();
        lblHint.Visible = false;
        lblFile.Text = path;
    }

    private void ShowResult(ClassificationResult result, bool showImage = false)
    {
        if (showImage)
        {
            try { ShowImage(result.FilePath); }
            catch (ClassifierException) { /* Dosya silinmiş olabilir; sonucu yine göster. */ }
        }

        float confidence = result.Confidence;
        lblPrediction.Text = result.PredictedLabel;
        lblPrediction.ForeColor = confidence >= 0.8f ? Color.DarkGreen : confidence >= 0.5f ? Color.DarkOrange : Color.Firebrick;
        lblConfidence.Text = $"Güven skoru: %{confidence * 100:0.0}" +
                             (confidence < 0.5f ? "  (model bu tahminden emin değil)" : "");
        barConfidence.Value = (int)Math.Round(confidence * 1000);

        lvScores.BeginUpdate();
        lvScores.Items.Clear();
        foreach (var score in result.Scores)
        {
            var item = new ListViewItem(score.Label) { Tag = score.Probability };
            item.SubItems.Add($"%{score.Probability * 100:0.0}");
            item.SubItems.Add("");
            lvScores.Items.Add(item);
        }
        lvScores.EndUpdate();
    }

    private void AddToHistory(ClassificationResult result, bool select)
    {
        _history.Add(result);
        var item = new ListViewItem(result.FileName) { Tag = result };
        item.SubItems.Add(result.PredictedLabel);
        item.SubItems.Add($"%{result.Confidence * 100:0.0}");
        item.SubItems.Add(result.Time.ToString("HH:mm:ss"));
        item.SubItems.Add(Path.GetDirectoryName(result.FilePath) ?? "");
        lvHistory.Items.Add(item);
        item.EnsureVisible();
        if (select) item.Selected = true;
        UpdateButtons();
    }

    private void ShowHistoryItem()
    {
        if (lvHistory.SelectedItems.Count == 1 && lvHistory.SelectedItems[0].Tag is ClassificationResult result)
            ShowResult(result, showImage: true);
    }

    private void ClearHistory()
    {
        _history.Clear();
        lvHistory.Items.Clear();
        lvScores.Items.Clear();
        var old = picImage.Image;
        picImage.Image = null;
        old?.Dispose();
        lblHint.Visible = true;
        lblPrediction.Text = "—";
        lblPrediction.ForeColor = SystemColors.ControlText;
        lblConfidence.Text = "Güven skoru: —";
        barConfidence.Value = 0;
        lblFile.Text = "";
        UpdateButtons();
        SetStatus("Geçmiş temizlendi.");
    }

    /// <summary>Skor listesinin üçüncü sütununa olasılık çubuğu çizer.</summary>
    private void DrawScoreBar(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.ColumnIndex != 2 || e.Item?.Tag is not float probability)
        {
            e.DrawDefault = true;
            return;
        }
        e.DrawBackground();
        var bounds = Rectangle.Inflate(e.Bounds, -4, -4);
        e.Graphics.FillRectangle(Brushes.Gainsboro, bounds);
        var fill = new Rectangle(bounds.X, bounds.Y, (int)(bounds.Width * probability), bounds.Height);
        using var brush = new SolidBrush(e.ItemIndex == 0 ? Color.SeaGreen : Color.SteelBlue);
        e.Graphics.FillRectangle(brush, fill);
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true && btnSelectImage.Enabled
            ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            ClassifyAndShow(files[0]);
    }

    // ================= Yardımcılar =================

    /// <summary>
    /// Uzun işlemi arka planda çalıştırır; bu sırada butonları kilitler, durum çubuğunda ilerleme gösterir
    /// ve hataları kullanıcıya anlaşılır biçimde bildirir.
    /// </summary>
    private async Task<bool> RunBusyAsync(string message, Func<CancellationToken, string> work)
    {
        _cts = new CancellationTokenSource();
        SetBusy(true, message);
        try
        {
            string done = await Task.Run(() => work(_cts.Token));
            SetStatus(done);
            return true;
        }
        catch (OperationCanceledException)
        {
            SetStatus("İşlem iptal edildi.");
            return false;
        }
        catch (ClassifierException ex)
        {
            ShowError(ex.Message);
            SetStatus(ex.Message.Split('\n')[0]);
            return false;
        }
        catch (Exception ex)
        {
            ShowError($"Beklenmeyen bir hata oluştu:\n{ex.Message}");
            SetStatus("Hata: " + ex.Message);
            return false;
        }
        finally
        {
            SetBusy(false, null);
            _cts.Dispose();
            _cts = null;
        }
    }

    private IProgress<string> StatusProgress() => new Progress<string>(SetStatus);

    private void SetBusy(bool busy, string? message)
    {
        UseWaitCursor = busy;
        barStatus.Visible = busy;
        barStatus.Style = ProgressBarStyle.Marquee;
        btnCancel.Enabled = busy;
        foreach (var b in new Control[] { btnSelectImage, btnBatch, btnSaveCsv, btnClear, btnGenerate, btnTrain, btnLoadModel, btnReport })
            b.Enabled = !busy;
        if (message != null) SetStatus(message);
        if (!busy) UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (btnCancel.Enabled) return; // İşlem sürerken SetBusy yönetir.
        btnBatch.Enabled = _classifier.IsLoaded;
        btnSaveCsv.Enabled = _history.Count > 0;
        btnClear.Enabled = _history.Count > 0 || picImage.Image != null;
        btnReport.Enabled = _classifier.Info != null;
    }

    private void SetStatus(string text) => lblStatus.Text = text;

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "Görüntü Sınıflandırıcı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
