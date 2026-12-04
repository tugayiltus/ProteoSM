# Yönetim: cihaz ve hizmet kataloğu

Bu sayfa yöneticiler içindir. Pasifleştirmeden önce her katalogda onay penceresi **Şu an bu kayda bağlı olanlar** başlığıyla bağlı kayıtların sayısını gösterir (örneğin "3 aktif model", "12 varlık", "4 açık kayıt"). Pasifleştirmek bu kayıtları değiştirmez; yalnızca yeni seçimlerde listeden çıkarır. Sayılar alınamazsa pencere bunu söyler ve pasifleştirme yine de yapılabilir.

İki katalog vardır:

- **Cihaz kataloğu**: **Markalar** ve **Modeller**. Envantere cihaz eklerken bu listelerden seçilir.
- **Hizmet kataloğu**: **Kategoriler** ve **Talep tipleri**: çalışanlar arıza ve talep açarken bunlardan seçer. **Hizmetler**: yalnızca IT kullanır; tanımlama ve varlık bağlama için bkz. [Hizmetler](services.md).

## Markalar

1. **Markalar** sayfasında **Yeni marka** düğmesine basın.
2. **Ad** girin, örneğin "Lenovo", ve **Oluştur** düğmesine basın.

![Markalar](images/admin-brands-desktop.png)

- **Düzenle** ile adı değiştirin. Ad değişince bu markadaki tüm cihazlarda yeni ad görünür.
- **Pasifleştir** ile marka yeni cihazlarda seçilemez olur (pencere markadaki model ve varlık sayısını gösterir). Mevcut cihazlar etkilenmez. **Aktifleştir** ile geri açılır.
- Aynı ad iki kez eklenemez; büyük-küçük harf ve boşluk farkı aynı ad sayılır.

## Modeller

1. **Modeller** sayfasında **Yeni model** düğmesine basın.
2. **Marka** ve **Tür** (Masaüstü, Dizüstü, Telefon, Tablet) seçin.
3. **Ad** girin, örneğin "ThinkPad T14 Gen 4", ve **Oluştur** düğmesine basın.

![Modeller](images/admin-models-desktop.png)

Listeyi **Marka filtresi** ile daraltabilirsiniz. Model pasifleştirilince yeni cihazlarda seçilemez; mevcut cihazlar etkilenmez.

IT personeli cihaz eklerken bir marka veya model bulamazsa **Listede yoksa tanım eksik: yöneticiye bildirin.** uyarısını görür. CSV içe aktarmada da tanımsız marka veya model "Tanım eksik" hatası verir. İçe aktarmadan önce kataloğu tamamlayın.

## Kategoriler

Kategoriler en fazla iki seviyelidir: bir ana kategori ve altında alt kategoriler (örneğin "Donanım / Bilgisayar").

![Kategoriler](images/admin-categories-desktop.png)

1. **Kategoriler** sayfasında **Yeni kategori** düğmesine basın.
2. **Kategori adı** girin.
3. Alt kategori ise **Üst kategori** seçin; ana kategori ise **Üst kategori yok** bırakın.
4. **Kullanım** seçin:
   - **Arıza**: Yalnızca arıza bildirirken çıkar.
   - **Talep**: Yalnızca talep oluştururken çıkar.
   - **Arıza ve talep**: İkisinde de çıkar.
5. **Oluştur** düğmesine basın.

Kullanılmayan kategoriyi **Pasifleştir** ile kaldırın; eski kayıtlar kategorisini korur. Pencere aktif alt kategori ve açık kayıt sayısını gösterir.

## Talep tipleri

![Talep tipleri](images/admin-request-types-desktop.png)

1. **Talep tipleri** sayfasında **Yeni talep tipi** düğmesine basın.
2. **Talep tipi adı** girin, örneğin "Yazılım lisansı".
3. Bu talepler onaydan geçmeliyse **Yönetici onayı gerekir** kutusunu işaretleyin. Listede **Onay gerekir** veya **Onaysız** yazar.
4. **Oluştur** düğmesine basın.

Pasifleştirirken pencere o tipteki açık kayıt sayısını gösterir. Onay gerektiren talepler, talep sahibinin departmanının onaylayıcısına gider (bkz. [Onaylar](approvals.md)).

## Hizmet seçenekleri

Hizmet seçenekleri, çalışanların yeni talep formunda **Ne lazım?** başlığı altında gördüğü, sade dille yazılmış seçeneklerdir. Her seçenek bir talep tipine bağlıdır; isterseniz bir hizmete de bağlanır.

1. **Hizmet seçenekleri** sayfasında **Yeni hizmet seçeneği** düğmesine basın.
2. **Başlık** girin, örneğin "VPN erişimi istiyorum". Aynı başlık iki kez kullanılamaz.
3. İsterseniz **Kısa açıklama** yazın. Çalışan seçeneği seçince bu metni görür.
4. **Talep tipi** seçin. Çalışan bu seçeneği seçince form bu talep tipiyle dolar.
5. İsterseniz **Hizmet** seçin. Talep bu hizmetle açılır ve hizmetin sahip ekibine gider. Sahip ekip pasifse ya da aktif üyesi yoksa talep yeni kayıtları alan ekibe düşer.
6. **Sıra** ile listedeki yerini belirleyin ve kaydedin.

Çalışan hizmet adını, ekibi ve SLA bilgisini görmez; yalnızca başlığı ve kısa açıklamayı görür. Talep tipi pasif olan seçenek çalışanlara gösterilmez; listede **Talep tipi pasif** yazar. Kullanılmayan seçeneği pasifleştirin; açılmış talepler değişmez.

![Hizmet seçenekleri](images/admin-service-options-desktop.png)

## Değişiklik şablonları

**Değişiklik şablonları** sayfası (menüde **Hizmet kataloğu** altında) sık yapılan değişiklikler için hazır plan tutar. IT personeli yeni değişiklik formunda **Şablondan** ile bunları seçer (bkz. [Görevler ve değişiklikler](tasks-and-changes.md)).

1. **Yeni şablon** düğmesine basın.
2. **Ad** girin (aynı ad iki kez kullanılamaz). İsterseniz **Sorumlu ekip** ve **Hizmet** seçin; **Risk** ve **Etki** seçin.
3. **Uygulama planı**, **Doğrulama planı** ve **Geri dönüş planı** alanlarını yazın.
4. **Görevler** bölümünde **Görev ekle** ile her görevin **Aşama**'sını ve adını girin (en fazla 20).
5. Kaydedin.

Her düzenleme şablonun **Sürüm** numarasını artırır; değişiklik hangi sürümle açıldığını saklar. Kullanılmayan şablonun **Aktif** işaretini kaldırın; formda artık görünmez, açılmış değişiklikler değişmez.

![Değişiklik şablonları](images/admin-change-templates-desktop.png)

## İpuçları

- Kategori ve talep tipi adlarını çalışanların anlayacağı dille yazın; teknik kısaltmalardan kaçının.
- Az ve net kategori, doğru raporlar demektir. Benzer kategorileri birleştirin.
