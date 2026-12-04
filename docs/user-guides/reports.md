# Raporlar

Bu sayfa IT personeli ve yöneticiler içindir: arıza, talep, operasyon ve envanter sayılarını görmek, kayıt listelerini açmak ve Excel'e aktarmak.

## Rapor açma

1. Menüden **Raporlar** sayfasını açın.
2. Üstteki sekmelerden bir rapor seçin:
   - **Olaylar**: Arızaların sayısı, ilk yanıt ve çözüm süreleri, SLA uyumu.
   - **Talepler**: Taleplerin karşılanma süresi, onay bekleme süresi, ret oranı.
   - Olaylar ve Talepler sekmelerinde ayrıca **Ortalama memnuniyet puanı** (örneğin "3,7 / 5"), **Puanlanma oranı** ve **Puan dağılımı** vardır. Puanlanan bir kayıt, puanlandığı andaki ekibinin altında sayılır.
   - **Operasyon**: Ekip ve kişi yükü, kategori, lokasyon ve departmana göre dağılım, bekletme nedenleri.
   - **Transferler**: Aktarma sayısı ve oranı, yeniden atamalar, arızadan açılan talepler.
   - **Envanter**: Türe ve duruma göre cihazlar, aktif zimmetler, stok.
   - **Garanti**: Garantisi bitmiş, bitecek ve garanti tarihi girilmemiş cihazlar.
   - **Değişiklikler**: Döneme göre kapanan değişikliklerin sonuç dağılımı, başarı oranı, riske göre değişiklikler ve iptal edilenler. **Sorun çıkaran değişiklikler** kartı, dönemde kapanan ve en az bir arızaya yol açtığı bağlanan değişiklikleri sayar; sayıya basınca bu değişikliklerin listesi açılır. **Değerlendirmeye göre kapanan değişiklikler** kartı, dönemde kapanan değişiklikleri değerlendirme sonucuna göre (Plana uygun, Sapmalarla, Hedefe ulaşılmadı) sayar.
   - **Görevler**: Gecikmiş görevler, duruma ve ekibe göre görevler, görevlerin tamamlanma süresi.
   - **Problemler**: Açık bilinen hatalar, dönemde çözülen problemler, çözüm süresi, etkiye göre problemler ve problem başına arıza sayısı, **Bilinen hata SLA uyumu** (süresi içinde bilinen hataya ulaşan problemlerin oranı).

![Olaylar raporu](images/reports-incidents-desktop.png)

Her sekmenin kendi filtreleri vardır. Sekmeler arasında geçerken yalnızca yeni sekmenin tanıdığı filtreler kalır; filtrelerin altındaki not hangilerinin kaldığını ("Başka sekmeye geçince kalanlar: …") ve hangilerinin yalnız bu sekmede geçerli olup geçişte düştüğünü yazar.

Filtrelerin altında **Kapsam: tüm kayıtlar** veya **Kapsam: yalnızca ekiplerinizin kayıtları** yazar. IT personeli yalnızca ekiplerinin kayıtlarını, yöneticiler tüm kayıtları görür.

## Dönem ve filtreler

- Hızlı dönem için **Son 7 gün**, **Son 30 gün**, **Bu ay**, **Geçen ay** veya **Bu yıl** düğmelerinden birine basın.
- Belirli bir aralık için **Başlangıç tarihi** ve **Bitiş tarihi** girin.
- **Öncelik**, **Kategori**, **Ekip**, **Atanan kişi**, **Departman**, **Lokasyon**, **Durum**, **SLA durumu** gibi filtrelerle daraltın. Hangi filtrelerin çıktığı rapora göre değişir.
- Tüm filtreleri kaldırmak için **Temizle** düğmesine basın.

Telefonda filtreler gizlidir: **Filtreler (0)** düğmesine basın, seçimleri yapın ve **Uygula** ile kapatın. Parantez içindeki sayı seçili filtre sayısıdır.

![Olaylar raporu (telefon)](images/reports-incidents-mobile.png)

**Değişiklikler**, **Görevler** ve **Problemler** sekmelerinde yalnızca dönem ve **Ekip** filtresi vardır. IT personeli yalnızca ekiplerinin değişiklik ve görevlerini görür; yöneticiler hepsini görür. **Problemler** sekmesinde herkes bütün problemleri görür; **Ekip** filtresi problemin sahip ekibine göre daraltır.

- **Başarı oranı**: Dönemde kapanan değişiklikler içinde **Başarılı** olanların oranı. **Geri alındı** ve **Başarısız** sonuçlar yalnızca paydaya girer. İptal edilen değişiklikler ayrı sayılır, orana girmez.
- **Gecikmiş görevler**: Bitiş tarihi bugünden önce olan açık görevler. Bu rakam dönemden bağımsız, o anki durumu gösterir.
- **Tamamlanma süresi**: Dönemde tamamlanan görevlerin açılıştan kapanışa ortalama ve medyan süresi. İptal edilen görevler sayılmaz.
- **Duruma göre** ve **Ekibe göre** dağılımları ile **Riske göre** dağılımı dönemde açılan kayıtları sayar.
- **Açık bilinen hatalar**: Şu anda **Bilinen hata** durumundaki problemler. Dönemden bağımsızdır.
- **Çözülen problemler** ve problemlerin **Çözüm süresi**: Dönemde çözülen problemler ve açılıştan çözüme ortalama ve medyan süre. İptal edilen problemler sayılmaz.
- **Etkiye göre problemler** ve **Problem başına arıza**: Dönemde açılan problemleri etkiye ve bağlı arıza sayısına (1, 2–5, 6 ve üzeri) göre sayar. Hiç arızası olmayan problem bu dağılıma girmez.

![Değişiklikler raporu](images/reports-changes-desktop.png)

![Değişiklikler raporu: Sorun çıkaran değişiklikler](images/reports-changes-caused-desktop.png)

![Görevler raporu](images/reports-tasks-desktop.png)

![Problemler raporu](images/reports-problems-desktop.png)

Süreler iki türlü gösterilir: **Takvim süresi** gerçek geçen zamandır; **SLA süresi (mesai)** yalnızca SLA takvimindeki çalışma saatlerini sayar.

**Olaylar**, **Talepler**, **Değişiklikler** ve **Problemler** sekmelerindeki **Hizmete göre** kartı için bkz. [Hizmetler](services.md).

## Rakamın arkasındaki kayıtları görme

1. Bir kartın başlığına (örneğin "Açılan kayıt") basın. O rakamı oluşturan kayıtların listesi açılır.
2. Oran gösteren kartlarda alttaki "Tümünü listele" bağlantısı paydadaki tüm kayıtları açar.
3. Listede kayıt numarasına basarak kaydı açabilirsiniz.
4. Rapora **Rapora dön** düğmesiyle dönün; dönem ve filtreler korunur.

## Excel'e aktarma

1. Kayıt listesinde **Excel'e aktar** düğmesine basın. Dosya hemen iner.
2. Liste çok büyükse "Bu liste anında indirilemeyecek kadar büyük" uyarısı çıkar. **Arka planda hazırla** düğmesine basın.
3. Hazırlanan dosyalar **Dışa aktarımlarım** sayfasında görünür. Rapor sayfasının sağ üstündeki **Dışa aktarımlarım** düğmesinden açın.

![Dışa aktarımlarım](images/reports-exports-desktop.png)

Dışa aktarım durumları: **Sırada**, **Hazırlanıyor**, **Hazır**, **Başarısız**, **Süresi doldu**. **Hazır** olan dosyayı **İndir** ile indirin. Dosyalar "Son indirme" tarihine kadar saklanır; sonra silinir ve yeniden hazırlamanız gerekir.

## İpuçları

- Rapor adresi seçtiğiniz dönem ve filtreleri içerir. Adresi bir iş arkadaşınıza gönderirseniz aynı görünümü açar (kendi yetkisi kadarını görür).
- Çalışanlar raporları göremez; adresi açarlarsa "Bu sayfayı görme yetkiniz yok" uyarısı çıkar.
