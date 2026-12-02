# Sayfa PDF Okuyucu

<img src="docs/images/icon.png" alt="Sayfa PDF Okuyucu simgesi" width="96" align="right">

Windows için Türkçe bir masaüstü PDF okuyucu ve düzenleyici. Belgelerini açabilir, sayfalara yazı, vurgu ve çizim ekleyebilir, PDF'deki bir yazıyı değiştirebilir, sayfaları döndürüp taşıyabilir, silebilir, PDF'leri birleştirebilir ve sonucu yeni bir PDF olarak kaydedebilirsin.

**[Windows için Sayfa.exe indir](https://github.com/Omerdoganse/sayfa-pdf-okuyucu/releases/latest/download/Sayfa.exe)**

EXE dosyasına çift tıkla. İlk açılışta masaüstüne **Sayfa PDF Okuyucu** kısayolu eklenir ve Sayfa'yı varsayılan PDF uygulaman yapmak isteyip istemediğin sorulur. Bir belge açmak için PDF'yi pencereye sürükle veya **Ctrl + O** tuşlarına bas.

![Sayfa PDF Okuyucu’da iki sayfalık bir örnek belge ve okuma araçları](docs/images/okuyucu.png)

## Okuma

| İşlem | Nasıl yapılır? |
| --- | --- |
| Sayfa değiştir | Yön tuşlarını veya araç çubuğundaki Geri ve İleri düğmelerini kullan. |
| Kaydır ve yakınlaştır | Dokunmatik yüzeyde iki parmakla kaydır. Sayfa ekrana sığdığında kaydırma hareketi sayfayı değiştirir. Büyütmek için **+** düğmesini veya **Ctrl + tekerlek** kullan, belgenin tamamını görmek için **Sayfaya sığdır** düğmesine bas. |
| Not ekle | **Not ekle** düğmesine bas, metnini yaz ve kaydet. |
| Çiz | **Kalem** düğmesini açıp sayfa üzerinde sürükle. |
| Geri al | **Geri al** düğmesine veya **Ctrl + Z** tuşlarına bas. |

## Düzenleme

**✎ Düzenle** düğmesi düzenleme araçlarını açar.

| Araç | Ne yapar? |
| --- | --- |
| Metin ekle | Sayfaya tıkla, yazını yaz. Yazı tipini, boyutunu, kalın, italik ve altı çizili ayarını, rengini seç. Eklediğin bir yazıya tıklayınca bu ayarların hepsini yeniden değiştirebilirsin. Yazıyı sürükleyerek taşıyabilirsin. |
| Yazıyı değiştir | PDF'deki eski yazının üstünü sürükleyerek seç. Eski yazı beyaz bir kutuyla kapanır, yazdığın yeni metin aynı yere gelir. |
| Vurgula | Vurgulamak istediğin alanı sürükleyerek seç. |
| Beyaz kutu | Bir alanın üstünü beyaz kutuyla kapat. |
| Sil | Eklediğin bir yazıya, vurguya, kutuya veya çizgiye tıklayarak sil. |

**Sayfalar ▾** menüsünden geçerli sayfayı sağa veya sola döndürebilir, öne veya arkaya taşıyabilir, silebilir ya da belgenin sonuna başka PDF'ler ekleyebilirsin.

Düzenlemeleri kalıcı yapmak için **Kaydet** düğmesine veya **Ctrl + S** tuşlarına bas. Sayfa, asıl dosyanı değiştirmez. Bütün düzenlemeler yeni bir PDF dosyasına işlenir. Bu dosya Edge, Chrome ve Acrobat gibi diğer okuyucularda da aynı görünür.

**PDF böl** düğmesi seçtiğin sayfaları (ör. **1, 3-5**) düzenlemeleriyle birlikte yeni bir PDF olarak kaydeder.

> **Not:** PDF'deki orijinal yazının harfleri doğrudan düzenlenmez. **Yazıyı değiştir** ve **Beyaz kutu** araçları eski yazıyı görünmez yapar ama metin dosyanın içinde kalır. Gizli bilgileri karartmak için bu araçları kullanma.

Notlar, çizimler ve eklenen yazılar, sen kaydetmesen de Windows kullanıcı profilinde saklanır. PDF'yi yeniden açtığında yerlerinde olurlar. Sayfa silme, taşıma, döndürme ve PDF ekleme işlemleri ise kaydedene kadar yalnızca açık pencerede kalır. Kaydedilmemiş bir sayfa düzeni varsa pencereyi kapatırken sorulur.

## Varsayılan PDF uygulaması

Pencerenin üstündeki **Varsayılan yap** düğmesi Sayfa'yı Windows'a PDF uygulaması olarak kaydeder ve Windows Ayarları'nı açar. Windows, varsayılan uygulamanın kullanıcı tarafından seçilmesini istediği için son adımı orada sen onaylarsın:

- **Windows 11:** Açılan sayfanın üstündeki **Varsayılan olarak ayarla** düğmesine bas.
- **Windows 10:** **Dosya türüne göre varsayılan uygulamaları seç** bölümünde .pdf için **Sayfa PDF Okuyucu**'yu seç.

Sayfa varsayılan uygulama olduğunda bu düğme kaybolur.

## Kaynak kod

Arayüz C# ve Windows Forms ile yazılmıştır. Sayfaları Windows.Data.Pdf görüntüler. PDF yazma işlemleri EXE içine gömülü PDFsharp 1.50.5147 kütüphanesini kullanır.

| Dosya | İçerik |
| --- | --- |
| `Sayfa.cs` | Ana pencere, belge açma ve sayfa görüntüleme |
| `DesktopTools.cs` | Araç çubukları, çizim ve düzenleme araçları, sayfa işlemleri |
| `Editing.cs` | Düzenleme verileri, metin penceresi ve PDF yazıcı |
| `Integration.cs` | Varsayılan uygulama kaydı ve masaüstü kısayolu |
| `WinRt.cs` | Windows Runtime işlemlerini bekleme yardımcıları |

EXE'yi Windows'ta yeniden derlemek için `build.cmd` dosyasını çalıştır. Çıktı `Sayfa\Sayfa.exe` olur.
