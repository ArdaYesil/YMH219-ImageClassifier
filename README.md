# YMH219-ImageClassifier

Nesne Tabanlı Programlama (YMH 219) dersi ek uygulama ödevi: **ML.NET** ile bir fotoğraftaki **meyvenin türünü** tahmin eden Windows Forms uygulaması. Model **kodla eğitilir** (Model Builder'ın da kullandığı `ImageClassificationTrainer` ile, transfer learning). Eğitilen model `.zip` dosyasına kaydedilir; uygulama bu modeli yükleyip `Predict` ile tahmin alır.

Tanınan meyveler: **Elma, Muz, Portakal, Limon, Kivi** (5 kategori).

## Kullanılan Teknolojiler / NuGet Paketleri

| Paket | Kullanım amacı |
|---|---|
| **Microsoft.ML** `4.0.2` | `MLContext`, veri yükleme, etiket dönüşümü, değerlendirme (`Evaluate`), model kaydetme/yükleme, `PredictionEngine` |
| **Microsoft.ML.Vision** `4.0.2` | `ImageClassificationTrainer`: önceden eğitilmiş ağ ile görüntü sınıflandırma (transfer learning) |
| **Microsoft.ML.ImageAnalytics** `4.0.2` | Görüntü dosyalarını bayt dizisi olarak yükleme (`LoadRawImageBytes`) |
| **SciSharp.TensorFlow.Redist** `2.3.1` | ML.NET'in arka planda kullandığı TensorFlow'un Windows (CPU) kütüphanesi |
| `System.Drawing` (GDI+) | Görüntüleri okuma, EXIF yönünü düzeltme, veri seti için arka plan üretme ve meyveyi sahneye yerleştirme |
| `System.Text.Json` | Eğitim raporunu (`FruitModel.json`) kaydetme ve okuma |

C# / .NET 8 (`net8.0-windows`), Windows Forms. Bilgisayarda yalnızca daha yeni bir .NET (ör. .NET 10) varsa da çalışır (`RollForward = LatestMajor`).

## Veri Seti

**Kaynak:** [Fruits-360](https://github.com/Horea94/Fruit-Images-Dataset) (Horea Muresan, Mihai Oltean, MIT lisansı). Bu veri setinden 5 meyve seçildi ve depodaki `SourceImages/` klasörüne alındı:

| Meyve | Fruits-360 klasörleri | Eğitim kaynağı | Test kaynağı |
|---|---|---|---|
| Elma | Apple Red 1, Apple Golden 1, Apple Granny Smith, Apple Braeburn (4 çeşit karışık) | 300 | 100 |
| Muz | Banana | 300 | 100 |
| Portakal | Orange | 300 | 100 |
| Limon | Lemon | 300 | 100 |
| Kivi | Kiwi | 300 | 100 |

Fruits-360'taki bütün fotoğraflar **beyaz zeminde** çekilmiş, 100x100 boyutundadır. Model yalnızca bunlarla eğitilirse "meyve = beyaz zeminin ortasındaki renkli şey" diye öğrenir ve gerçek hayattaki (masada, tabakta, örtü üzerinde) fotoğraflarda başarısız olur. Bu yüzden uygulama, eğitimden önce veri setini **çeşitlendirir** (`DatasetBuilder`):

1. Meyve beyaz zeminden **kesilir**: kenarlardan başlayarak birbirine bağlı beyaz pikseller saydam yapılır (meyvenin üzerindeki parlak yansımalar silinmez).
2. Rastgele bir **arka plan** üretilir (`BackgroundGenerator`): ahşap masa, kareli masa örtüsü, mermer tezgah, düz/degrade duvar, üzerinde başka nesneler olan karışık sahne ya da (seyrek olarak) beyaz zemin.
3. Meyve rastgele **boyut, konum, açı, ayna görüntüsü ve parlaklıkla**, altına **gölge** eklenerek bu sahneye yerleştirilir (224x224 JPEG).

Sonuç: meyve başına **400 eğitim + 100 test** görüntüsü, toplam **2000 eğitim, 500 test**. Test görüntüleri yalnızca Fruits-360'ın ayrı **Test** fotoğraflarından üretilir; model bunları eğitimde hiç görmez.

## Eğitim Ortamı ve Sonuçlar

- **Yöntem:** Transfer learning. Milyonlarca görüntüyle önceden eğitilmiş **MobileNetV2** ağının çıkardığı özelliklerin üzerine, 5 meyveyi ayıran son katman eğitilir. Eğitim turu en fazla 60'tır; eğitim verisinin %10'u erken durdurma için ayrılır.
- **Donanım:** Yalnızca **CPU** (16 mantıksal çekirdekli bilgisayar, **GPU kullanılmadı**), Windows 11.
- **Süre:** Eğitim yaklaşık **2 dakika** (106 sn) sürdü.
- **Sonuç:** Test kümesinde (500 görüntü) doğruluk **%99,6**. Yalnızca 2 hata var, ikisi de **elma ↔ limon** karışıklığı (sarı Golden elma ile limon gerçekten birbirine benziyor):

```
              Elma   Kivi  Limon    Muz  Portakal
Elma            99      0      1      0         0
Kivi             0    100      0      0         0
Limon            1      0     99      0         0
Muz              0      0      0    100         0
Portakal         0      0      0      0       100
```

### Gerçek fotoğrafla deneme

Modelin eğitimde gördüğü sahnelerden çok farklı bir fotoğrafla da denendi: gerçek hayatta çekilmiş, ağaçta duran, birden fazla elmanın yapraklar ve dallar arasında göründüğü bir fotoğraf (`RealPhotos/elma_agacta.jpg`). Eğitimde ne ağaç, ne yaprak, ne de bir arada birden fazla meyve vardı.

| Fotoğraf | Tahmin | Güven | 2. sıradaki |
|---|---|---|---|
| `elma_agacta.jpg` (ağaçta kırmızı elmalar) | **Elma** ✔ | %85,1 | Portakal %14,0 |

Tahmin doğru. Güven skoru, sentetik test görüntülerindeki %99'lara göre daha düşük; model bu tür bir sahneyi ilk kez görüyor ve yuvarlak, parlak meyve şeklinden dolayı bir miktar portakal ihtimali de veriyor.

Depoda hazır eğitilmiş model (`ImageClassifier/Model/FruitModel.zip`, ~23 MB) bulunur; uygulama açılır açılmaz tahmin yapabilir. Model, uygulamadaki **1) Veri Seti Oluştur** ve **2) Modeli Eğit** butonlarıyla yeniden üretilebilir.

> İlk eğitimde önceden eğitilmiş MobileNetV2 dosyası (`mobilenet_v2.meta`, yaklaşık 24 MB) Microsoft'un sunucusundan bir kez indirilir ve `%TEMP%\MLNET\` klasörüne kaydedilir. Yalnızca tahmin yapmak için internet gerekmez.

## Kurulum ve Çalıştırma

1. Depoyu klonlayın: `git clone https://github.com/ArdaYesil/YMH219-ImageClassifier.git`
2. `YMH219-ImageClassifier.sln` dosyasını Visual Studio ile açın (NuGet paketleri otomatik yüklenir; TensorFlow paketi büyük olduğu için ilk yükleme birkaç dakika sürebilir).
3. `F5` ile çalıştırın. Komut satırından: `dotnet run --project ImageClassifier`

**Gereksinimler:** 64 bit Windows 10/11 (TensorFlow yalnızca x64), .NET 8 SDK veya daha yenisi.

## Kullanım

1. **Görüntü Seç...** (ya da `Ctrl+O`) ile bir meyve fotoğrafı seçin veya fotoğrafı pencereye sürükleyip bırakın. Deneme için `SampleImages/` klasörü kullanılabilir; telefonla çekilmiş fotoğraflar da olur (EXIF yönü otomatik düzeltilir).
2. Fotoğraf solda gösterilir; altında **tahmin edilen meyve** ve **güven skoru** yer alır. Sağda tüm meyvelerin olasılıkları çubuklarla listelenir.
3. **Klasörü Toplu Tahmin Et...** ile bir klasördeki bütün fotoğraflar tek seferde sınıflandırılır; sonunda meyve bazında özet gösterilir.
4. Her tahmin **Tahmin geçmişi** listesine eklenir; bir satıra tıklayınca o fotoğraf ve skorları tekrar açılır.
5. **Sonuçları Kaydet (CSV)...** (ya da `Ctrl+S`) ile geçmiş, Excel'de açılabilen bir dosyaya kaydedilir.
6. Modeli yeniden eğitmek için: **1) Veri Seti Oluştur** → **2) Modeli Eğit**. Eğitim bitince sonuçlar **Eğitim Raporu** penceresinde gösterilir. Uzun işlemler arka planda çalışır, pencere donmaz.

Güven skoru renkleri: **yeşil** ≥ %80, **turuncu** %50-80, **kırmızı** < %50 (model emin değil).

## Temel Özellikler

- Etiketli bir görüntü veri setiyle **kodla model eğitimi** (5 kategori).
- Kullanıcının seçtiği fotoğrafın **PictureBox**'ta gösterilmesi ve meyve türünün tahmin edilmesi.
- Tahmin edilen etiket ve **güven skoru (olasılık)** gösterimi.
- **Hata yönetimi:** bulunamayan, bozuk veya desteklenmeyen türde görüntü; bulunamayan veya bozuk model dosyası; model yüklenmeden tahmin; eksik veya tek kategorili veri seti; indirilemeyen ağ dosyası; yazılamayan dosya. Uygulama kapanmaz, anlaşılır bir mesaj gösterir.
- *İsteğe bağlı:* üç veya daha fazla kategori (5 meyve).
- *İsteğe bağlı:* tüm sınıfların güven skorlarını listeleme.
- *İsteğe bağlı:* bir klasördeki tüm görüntüleri toplu tahmin etme (okunamayan dosyalar atlanır ve raporlanır).
- *İsteğe bağlı:* tahmin sonuçlarını CSV dosyasına kaydetme.
- *Ek:* sürükle-bırak, telefon fotoğraflarında EXIF yön düzeltme, tahmin geçmişi, eğitim raporu ve karışıklık matrisi, başka bir model dosyası yükleme.

## Nasıl Çalışır?

1. **Veri seti (`DatasetBuilder`, `BackgroundGenerator`):** Kaynak fotoğraflardaki meyveler kesilip rastgele sahnelere yerleştirilir (yukarıda anlatıldı). Klasör adı = etiket: `Dataset/Train/Elma/...`, `Dataset/Test/Elma/...`.
2. **Eğitim (`ModelTrainer`):** Görüntü yolları ve etiketleri `ImageData` nesnelerine aktarılır. ML.NET hattı:
   - `MapValueToKey("LabelKey", "Label")`: meyve adını sayısal anahtara çevirir.
   - `LoadRawImageBytes("Image", "ImagePath")`: görüntü dosyasını bayt dizisi olarak okur.
   - `ImageClassification(...)`: MobileNetV2 + yeni sınıflandırma katmanı.
   - `MapKeyToValue("PredictedLabel")`: tahmini tekrar meyve adına çevirir.

   Test kümesinde `Evaluate` ile doğruluk, log-loss ve karışıklık matrisi hesaplanır. Model `FruitModel.zip`, rapor `FruitModel.json` olarak kaydedilir.
3. **Tahmin (`ImageClassifierService`):** Model `MLContext.Model.Load` ile yüklenir ve `PredictionEngine<ModelInput, ImagePrediction>` oluşturulur. Seçilen dosya önce `ImageLoader` ile açılıp doğrulanır (bozuk dosya modele hiç ulaşmaz), EXIF yönü düzeltilir, gerekirse küçültülür ve JPEG baytları olarak modele verilir. `Score` sütunundaki olasılıkların hangi meyveye ait olduğu modelin şemasından okunur. Sonuç `ClassificationResult` nesnesi olarak arayüze döner.
4. **Arayüz:** Veri seti oluşturma, eğitim ve toplu tahmin `Task.Run` ile arka planda çalışır; ilerleme `IProgress<T>` ile durum çubuğuna aktarılır.

## Proje Yapısı

```
ImageClassifier/
├── Program.cs
├── MainForm.cs / MainForm.Designer.cs   Arayüz, tahmin, toplu tahmin, eğitim ve hata gösterimi
├── Models/
│   ├── ImageData.cs                     Eğitim örneği (ImagePath, Label)
│   ├── ModelInput.cs                    Tahmin girişi (Image: JPEG baytları)
│   ├── ImagePrediction.cs               Modelin ham çıktısı (PredictedLabel, Score)
│   ├── ClassificationResult.cs          Kullanıcıya gösterilen sonuç + ClassScore
│   └── ModelInfo.cs                     Eğitim raporu (doğruluk, karışıklık matrisi, ortam)
├── Services/
│   ├── ImageLoader.cs                   Görüntü okuma, doğrulama, EXIF yönü, JPEG'e çevirme
│   ├── BackgroundGenerator.cs           Rastgele gerçekçi arka planlar
│   ├── DatasetBuilder.cs                Meyveyi kesip sahneye yerleştirerek veri seti üretme
│   ├── ModelTrainer.cs                  ML.NET ile eğitim, değerlendirme, kaydetme
│   ├── ImageClassifierService.cs        Model yükleme ve tahmin (Predict)
│   ├── ResultExporter.cs                Sonuçları CSV'ye kaydetme
│   └── ClassifierException.cs           Kullanıcıya gösterilecek anlaşılır hata
└── Model/FruitModel.zip, FruitModel.json   Hazır eğitilmiş model ve raporu
SourceImages/Train, SourceImages/Test    Fruits-360'tan seçilen kaynak fotoğraflar (+ lisans)
SampleImages/                            Deneme görüntüleri (eğitimde kullanılmadı)
RealPhotos/                              Gerçek hayattan çekilmiş deneme fotoğrafları
docs/                                    Ekran görüntüleri
```

## Ekran Görüntüleri

**Tek görüntü tahmini:** seçilen fotoğraf, tahmin, güven skoru ve tüm meyvelerin olasılıkları

![Tek görüntü tahmini](docs/01-tek-goruntu-tahmin.png)

**Klasör toplu tahmini:** `SampleImages` klasöründeki 10 fotoğrafın sonuçları geçmiş listesinde

![Toplu tahmin](docs/02-toplu-tahmin.png)

**Eğitim raporu:** test doğruluğu, eğitim ortamı ve karışıklık matrisi

![Eğitim raporu](docs/03-egitim-raporu.png)

**Gerçek fotoğrafla deneme:** ağaçta, yaprakların arasında çekilmiş elma fotoğrafı (`RealPhotos/elma_agacta.jpg`)

![Gerçek fotoğraf](docs/04-gercek-fotograf.png)

## Bilinen Sınırlamalar / Geliştirme Notları

- Eğitim ve test görüntüleri, gerçek meyve fotoğraflarının **üretilmiş arka planlara** yerleştirilmesiyle elde edildi. Gerçek hayatta çekilen fotoğraflar ışık, bulanıklık ve çevre bakımından daha zordur; denenen gerçek fotoğraf doğru tanındı ancak güven skoru daha düşüktü (%85,1). Daha fazla gerçek fotoğrafla eğitim, doğruluğu artıracaktır.
- Fruits-360'ın her sınıfı birkaç meyvenin döndürülerek çekilmesiyle oluşturulmuştur. Bu yüzden çeşitlilik sınırlıdır; örneğin yeşil muz veya kesilmiş meyve iyi tanınmayabilir.
- Model yalnızca eğitildiği 5 meyveyi bilir; başka bir nesne verilirse yine bu beşinden birini söyler. Bu durumda güven skoru genellikle düşer ve uygulama "model emin değil" uyarısı gösterir.
- Bir fotoğrafta birden fazla meyve varsa model tek bir sonuç verir (nesne algılama yapılmaz).
- TensorFlow eğitimi başladıktan sonra yarıda kesilemez; **İptal** butonu veri seti oluşturma ve toplu tahmin sırasında çalışır.
- Üretilen veri seti (`Dataset/`) ve CSV çıktıları depoya eklenmez; her an yeniden üretilebilir.

## Öğrenci

- **Ad Soyad:** Arda Yeşil
- **Öğrenci No:** 250542013
