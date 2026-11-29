# Sayfa PDF Okuyucu

Windows için Türkçe bir masaüstü PDF okuyucu. Belgelerini açabilir, sayfalara çizim ve not ekleyebilir, seçtiğin sayfaları yeni bir PDF olarak kaydedebilirsin.

**[Windows için Sayfa.exe indir](https://github.com/Omerdoganse/sayfa-pdf-okuyucu/releases/latest/download/Sayfa.exe)**

EXE dosyasına çift tıkla. Bir belge açmak için PDF’yi pencereye sürükle veya **Ctrl + O** tuşlarına bas.

![Sayfa PDF Okuyucu’da iki sayfalık bir örnek belge ve okuma araçları](docs/images/okuyucu.png)

## Kullanım

| İşlem | Nasıl yapılır? |
| --- | --- |
| Sayfa değiştir | Yön tuşlarını veya araç çubuğundaki Geri ve İleri düğmelerini kullan. |
| Kaydır ve yakınlaştır | Dokunmatik yüzeyde iki parmakla kaydır. Sayfa ekrana sığdığında kaydırma hareketi sayfayı değiştirir. Büyütmek için **+**, belgenin tamamını görmek için **Sayfaya sığdır** düğmesini kullan. |
| Not ekle | **Not ekle** düğmesine bas, metnini yaz ve kaydet. |
| Çiz | **Kalem** düğmesini açıp sayfa üzerinde sürükle. Son çizgiyi geri alabilirsin. |
| PDF böl | **PDF böl** düğmesine bas. Örneğin **1, 3-5** seçimiyle 1., 3., 4. ve 5. sayfaları tek bir yeni PDF’ye kaydet. |

Notlar ve çizimler Windows kullanıcı profilinde saklanır. İşaretlerini paylaşmak için ilgili sayfaları **PDF böl** ile dışa aktar. Dışa aktarılan dosya, seçilen sayfalardaki notları ve çizimleri içerir.

## Kaynak kod

Arayüz C# ve Windows Forms ile yazılmıştır. Sayfaları Windows.Data.Pdf görüntüler. PDF dışa aktarma işlemi EXE içine gömülü PDFsharp 1.50.5147 kütüphanesini kullanır.
