namespace ImageClassifier;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components?.Dispose();
            picImage.Image?.Dispose();
            _cts?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        var uiFont = new Font("Segoe UI", 9.75F);
        SuspendLayout();

        // ---------- Sol: görüntü ve tahmin ----------
        grpImage = new GroupBox { Text = "Görüntü", Location = new Point(12, 12), Size = new Size(470, 600), Font = uiFont,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
        picImage = new PictureBox
        {
            Location = new Point(15, 28), Size = new Size(440, 400), BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.WhiteSmoke, AllowDrop = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        lblHint = new Label
        {
            Text = "Görüntü seçin ya da buraya sürükleyip bırakın",
            ForeColor = Color.Gray, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill
        };
        picImage.Controls.Add(lblHint);

        lblPredictionTitle = new Label { Text = "Tahmin edilen meyve", Location = new Point(15, 440), AutoSize = true, ForeColor = Color.DimGray,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        lblPrediction = new Label { Text = "—", Location = new Point(12, 462), Size = new Size(440, 46),
            Font = new Font("Segoe UI", 22F, FontStyle.Bold), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        lblConfidence = new Label { Text = "Güven skoru: —", Location = new Point(15, 512), Size = new Size(440, 22),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        barConfidence = new ProgressBar { Location = new Point(15, 538), Size = new Size(440, 18), Maximum = 1000,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        lblFile = new Label { Text = "", Location = new Point(15, 564), Size = new Size(440, 22), ForeColor = Color.DimGray,
            AutoEllipsis = true, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        grpImage.Controls.AddRange(new Control[] { picImage, lblPredictionTitle, lblPrediction, lblConfidence, barConfidence, lblFile });

        // ---------- Sağ üst: işlem butonları ----------
        var actions = new FlowLayoutPanel { Location = new Point(494, 12), Size = new Size(690, 40), Font = uiFont,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = false };
        btnSelectImage = MakeButton("Görüntü Seç...", 130);
        btnBatch = MakeButton("Klasörü Toplu Tahmin Et...", 195);
        btnSaveCsv = MakeButton("Sonuçları Kaydet (CSV)...", 200);
        btnClear = MakeButton("Geçmişi Temizle", 130);
        actions.Controls.AddRange(new Control[] { btnSelectImage, btnBatch, btnSaveCsv, btnClear });

        // ---------- Sağ: tüm sınıfların skorları ----------
        grpScores = new GroupBox { Text = "Tüm sınıfların güven skorları", Location = new Point(494, 58), Size = new Size(330, 250), Font = uiFont,
            Anchor = AnchorStyles.Top | AnchorStyles.Left };
        lvScores = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, OwnerDraw = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, MultiSelect = false
        };
        lvScores.Columns.Add("Sınıf", 90);
        lvScores.Columns.Add("Olasılık", 70, HorizontalAlignment.Right);
        lvScores.Columns.Add("", 150);
        grpScores.Controls.Add(lvScores);

        // ---------- Sağ: model bilgisi ve eğitim ----------
        grpModel = new GroupBox { Text = "Model", Location = new Point(834, 58), Size = new Size(350, 250), Font = uiFont,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        lblModelStatus = new Label { Text = "Model yüklenmedi", Location = new Point(12, 24), Size = new Size(326, 62), ForeColor = Color.Firebrick };
        btnGenerate = MakeButton("1) Veri Seti Oluştur", 160); btnGenerate.Location = new Point(12, 96);
        btnTrain = MakeButton("2) Modeli Eğit", 160); btnTrain.Location = new Point(178, 96);
        btnLoadModel = MakeButton("Model Yükle...", 160); btnLoadModel.Location = new Point(12, 134);
        btnReport = MakeButton("Eğitim Raporu", 160); btnReport.Location = new Point(178, 134);
        btnCancel = MakeButton("İptal", 160); btnCancel.Location = new Point(12, 172); btnCancel.Enabled = false;
        grpModel.Controls.AddRange(new Control[] { lblModelStatus, btnGenerate, btnTrain, btnLoadModel, btnReport, btnCancel });

        // ---------- Sağ alt: tahmin geçmişi ----------
        grpHistory = new GroupBox { Text = "Tahmin geçmişi (bir satıra tıklayarak görüntüyü tekrar açın)", Location = new Point(494, 316), Size = new Size(690, 296), Font = uiFont,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        lvHistory = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, GridLines = true };
        lvHistory.Columns.Add("Dosya", 190);
        lvHistory.Columns.Add("Tahmin", 95);
        lvHistory.Columns.Add("Güven", 70, HorizontalAlignment.Right);
        lvHistory.Columns.Add("Saat", 75);
        lvHistory.Columns.Add("Klasör", 220);
        grpHistory.Controls.Add(lvHistory);

        // ---------- Durum çubuğu ----------
        statusStrip = new StatusStrip();
        lblStatus = new ToolStripStatusLabel { Text = "Hazır", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        barStatus = new ToolStripProgressBar { Size = new Size(200, 16), Visible = false };
        statusStrip.Items.AddRange(new ToolStripItem[] { lblStatus, barStatus });

        // ---------- Form ----------
        // Yüksek DPI ekranlarda yazı büyüdüğünde tüm yerleşim orantılı ölçeklensin.
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1196, 650);
        MinimumSize = new Size(1100, 640);
        Font = uiFont;
        Text = "ML.NET Meyve Sınıflandırıcı — YMH219";
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;
        Controls.AddRange(new Control[] { grpImage, actions, grpScores, grpModel, grpHistory, statusStrip });

        toolTip = new ToolTip(components);
        toolTip.SetToolTip(btnSelectImage, "Bir görüntü seçip kategorisini tahmin et (Ctrl+O)");
        toolTip.SetToolTip(btnBatch, "Bir klasördeki tüm görüntüleri tek seferde sınıflandır");
        toolTip.SetToolTip(btnGenerate, "SourceImages klasöründeki meyveleri farklı arka planlara yerleştirerek eğitim ve test görüntüleri üret");
        toolTip.SetToolTip(btnTrain, "Dataset klasöründeki görüntülerle ML.NET modelini eğit (transfer learning) ve kaydet");

        ResumeLayout(false);
        PerformLayout();
    }

    private static Button MakeButton(string text, int width) =>
        new() { Text = text, Size = new Size(width, 32), UseVisualStyleBackColor = true };

    private GroupBox grpImage = null!;
    private PictureBox picImage = null!;
    private Label lblHint = null!;
    private Label lblPredictionTitle = null!;
    private Label lblPrediction = null!;
    private Label lblConfidence = null!;
    private ProgressBar barConfidence = null!;
    private Label lblFile = null!;
    private Button btnSelectImage = null!;
    private Button btnBatch = null!;
    private Button btnSaveCsv = null!;
    private Button btnClear = null!;
    private GroupBox grpScores = null!;
    private ListView lvScores = null!;
    private GroupBox grpModel = null!;
    private Label lblModelStatus = null!;
    private Button btnGenerate = null!;
    private Button btnTrain = null!;
    private Button btnLoadModel = null!;
    private Button btnReport = null!;
    private Button btnCancel = null!;
    private GroupBox grpHistory = null!;
    private ListView lvHistory = null!;
    private StatusStrip statusStrip = null!;
    private ToolStripStatusLabel lblStatus = null!;
    private ToolStripProgressBar barStatus = null!;
    private ToolTip toolTip = null!;
}
