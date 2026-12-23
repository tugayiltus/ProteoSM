# Yönetim: kullanıcılar ve organizasyon

Bu sayfa yöneticiler içindir: kullanıcıları, departmanları, lokasyonları ve ekipleri yönetmek, kurulum eksiklerini ve denetim kayıtlarını görmek.

Yönetim ekranlarını açmak için üst çubuktaki **Yönetim** bağlantısına basın. Uygulamaya **Uygulamaya dön** ile dönersiniz.

## Genel bakış

**Genel bakış** sayfasındaki **Kurulum kontrolleri** kartı eksik tanımları listeler:

- **Onaylayıcısı olmayan departmanlar**: Bu departmanların onay gerektiren talepleri onaylayıcısız kalır.
- "Varsayılan karşılama ekibi seçilmemiş.": Çalışanlar kayıt açamaz. **Ekiplere git** ile düzeltin.
- "Arka plan işlerinden en az biri sorunlu.": E-posta veya SLA izleme çalışmıyor olabilir. **Sistem durumuna git** ile bakın.

Her şey tamamsa **Eksik kurulum tanımı bulunmadı.** yazar.

![Genel bakış](images/admin-overview-desktop.png)

## Kullanıcılar

![Kullanıcılar listesi](images/admin-users-desktop.png)

Listede **Kullanıcı ara** alanıyla ada, soyada veya e-postaya göre arayın; **Durum** ve **Rol** ile süzün.

### Yeni kullanıcı ekleme

1. **Kullanıcılar** sayfasında **Yeni kullanıcı** düğmesine basın.
2. **Ad**, **Soyad** ve **E-posta** girin.
3. **Rol** seçin: **Çalışan**, **IT personeli** veya **Yönetici**.
4. **Departman** ve **Lokasyon** seçin. Departman, talep onaylarında kimin onaylayacağını belirler.
5. **Şifre iletimi** seçin:
   - **E-posta ile bağlantı gönder** (önerilen): Kullanıcıya "Hesap etkinleştirme" e-postası gider; kullanıcı şifresini kendisi belirler.
   - **Geçici şifre göster**: Ekranda bir geçici şifre çıkar. Bu şifre yalnızca bir kez gösterilir; **Kopyala** ile alıp kullanıcıya güvenli bir yoldan iletin. Kullanıcı ilk girişte şifresini değiştirir.
6. **Oluştur** düğmesine basın.

![Yeni kullanıcı penceresi](images/admin-user-new-desktop.png)

### Düzenleme, pasifleştirme, şifre sıfırlama

- **Düzenle**: Ad, e-posta, rol, departman ve lokasyonu değiştirir. Rol değişince kullanıcının oturumu kapanır. Rolü değiştirmeden önce form neyin olacağını yazar: değişiklik denetim kaydına yazılır, ekip üyelikleri otomatik değişmez; **Çalışan** rolündeki kişi yeni bir ekibe eklenemez.
- **Pasifleştir**: Kullanıcı artık giremez; açık oturumu hemen kapanır ve e-posta almaz. **Aktifleştir** ile geri açılır. Onay penceresi kişiyi bekleyen işleri sayar: üzerindeki açık kayıtlar, bekleyen onaylar, SLA eskalasyon alıcısı olduğu ekipler ve onaylayıcısı olduğu departmanlar. Pasifleştirmek bu işleri başka birine devretmez; gerekirse önce yeniden atayın.
- **Şifre sıfırla**: Aynı iki iletim yolundan birini seçerek yeni şifre verir. Kullanıcının açık oturumu kapanır.

Sistemdeki son aktif yönetici pasifleştirilemez ve rolü değiştirilemez.

## Departmanlar

1. **Departmanlar** sayfasında **Yeni departman** düğmesine basın.
2. **Departman adı** girin.
3. **Onaylayıcı yönetici** seçin. Bu departmandaki kişilerin onay gerektiren taleplerini bu kişi onaylar. Onaylayıcı aktif bir yönetici olmalıdır.
4. **Oluştur** düğmesine basın.

![Departmanlar](images/admin-departments-desktop.png)

Onaylayıcı kendi açtığı talebi onaylayamaz; bu durumda talep onaylayıcısız kalır ve bir yönetici **Onaylar** sayfasında onaylayıcı atar (bkz. [Onaylar](approvals.md)).

## Lokasyonlar

Lokasyonlar ağaç şeklindedir: örneğin "Merkez Ofis" altında "Zemin Kat", "1. Kat".

![Lokasyon ağacı](images/admin-locations-desktop.png)

- En üst seviyede lokasyon için **Yeni lokasyon** düğmesine basın, **Lokasyon adı** girin, **Üst lokasyon** olarak **Yok (en üst seviye)** bırakın.
- Bir lokasyonun altına eklemek için o satırdaki **Alt lokasyon ekle** düğmesine basın.
- **Düzenle** ile adı veya **Üst lokasyon** değiştirilebilir. Bir lokasyon kendi altına taşınamaz.
- **Pasifleştir** ile kullanımdan kaldırın. Önce alt lokasyonları pasifleştirmeniz gerekir.

## Ekipler

![Ekipler listesi](images/admin-teams-desktop.png)

1. **Ekipler** sayfasında **Yeni ekip** düğmesine basın.
2. **Ekip adı** girin.
3. Çalışanların açtığı yeni kayıtlar bu ekibe düşsün istiyorsanız **Yeni kayıtları bu ekip alsın** kutusunu işaretleyin. Yalnızca bir ekip seçilebilir; bu ekip listede **Kayıt alan ekip** etiketiyle görünür.
4. **Oluştur** düğmesine basın.
5. **Üyeleri yönet** ile ekibin üyelerini açın. **Eklenecek kişi** seçip **Üye ekle** ile ekleyin, **Çıkar** ile çıkarın.

Var olan bir ekibi düzenlerken **SLA eskalasyon alıcısı** seçebilirsiniz. Boşsa genel alıcı kullanılır (bkz. [SLA eskalasyonu](admin-sla.md)).

**Üye ekle** ve **Çıkar** işlemleri anında kaydedilir ve denetim kaydına yazılır; sayfa "… ekibe eklendi." veya "… ekipten çıkarıldı." der. Ekibe yalnızca **IT personeli** ve **Yönetici** rolündeki aktif kullanıcılar eklenebilir. Bir kişi birden fazla ekipte olabilir.

Bir ekibi **Pasifleştir** ile kapatırken onay penceresi ekibin açık kayıt ve üye sayısını gösterir. Kayıt alan ekip pasifleştirilemez ve **Yeni kayıtları bu ekip alsın** kutusu onun için kapalıdır: bu ekip olmadan çalışanlar kayıt açamaz. Önce başka bir ekipte bu kutuyu işaretleyin; işaret o ekibe geçer.

## Kimlik sağlayıcıları

**Kimlik sağlayıcıları** sayfasında kullanıcıların hangi hesaplarla giriş yapacağını yönetirsiniz. Dört tür vardır: **Yerel (ProteoSM şifresi)**, **Microsoft (Entra ID)**, **Active Directory (LDAP)** ve **OpenID Connect**. Birden çok sağlayıcı aynı anda açık olabilir. Kullanıcının hangisiyle gireceğini e-posta adresinin alan adı belirler.

Liste her sağlayıcının türünü, alan adlarını, durumunu (**Açık**, **Kapalı**, **Test edilmedi**) ve son testini gösterir. **Yukarı taşı** sırayı değiştirir.

![Kimlik sağlayıcıları](images/admin-identity-providers-desktop.png)

### Yeni sağlayıcı ekleme

1. **Sağlayıcı ekle** düğmesine basın ve **Tür** seçin.
2. **Görünen ad** yazın. Kullanıcılar giriş sayfasında bu adı görür.
3. Bağlantı bilgilerini girip kaydedin. Microsoft ve OpenID Connect için sayfadaki **Yönlendirme adresi (sağlayıcıya kaydedin)** değerini sağlayıcının kendi yönetim ekranına da girin.
4. **E-posta alan adları** bölümüne şirketinizin alan adını (örneğin `sirket.com`) ekleyin ve **Alan adlarını kaydet** düğmesine basın.
5. **Bağlantıyı test et** düğmesine basın. Test başarılı olmadan sağlayıcı açılamaz.
6. **Aç** düğmesine basın. Kullanıcılar bir sonraki girişten itibaren bu sağlayıcıyla girebilir.

Kayıtlı şifre ve istemci sırrı ekranda gösterilmez; değiştirmek için yeni değeri yazın. Sunucu adresini değiştirirseniz şifreyi yeniden girmeniz gerekir.

### Alan adları

- Bir alan adında birden çok sağlayıcı olabilir. Biri varsayılandır; diğerleri giriş sayfasında alternatif olarak görünür.
- Alternatif eklerken onay istenir: İki sağlayıcıdan biri çok adımlı doğrulama (MFA) uygulamıyorsa kullanıcılar onu seçerek doğrulamayı atlayabilir.
- Microsoft ve OpenID Connect yalnızca kendi listesindeki alan adlarını kabul eder. Active Directory, hiçbir sağlayıcıda olmayan alan adlarını da kabul eder.
- Bir alan adının açık sağlayıcısı varsa o alan adındaki kullanıcılar yerel ProteoSM şifresiyle giremez; yöneticiler girebilir.

### OpenID Connect: doğrulanmış e-posta

**Yalnızca doğrulanmış e-postayı kabul et** açıkken **E-posta bilgisi (claim)** alanı `email` olmalıdır; sağlayıcılar yalnızca bu bilgiyi doğrular. Başka bir alan kullanmak için bu seçeneği kapatmanız gerekir. Bunu yalnızca o alanı kullanıcıların kendisi değiştiremiyorsa yapın; yoksa biri başkasının hesabına bağlanabilir.

### Kapatma ve kaldırma

- **Kapat**: Bu sağlayıcıyla yeni giriş yapılamaz; açık oturumlar devam eder. Bir kişinin erişimini hemen kesmek için kullanıcıyı pasifleştirin.
- **Sağlayıcıyı kaldır**: Önce kapatmanız gerekir. Ayarları, alan adları ve kullanıcı bağlantıları silinir; kullanıcı hesapları kalır.

### Yerel yönetici girişi

Hangi sağlayıcı açık olursa olsun yöneticiler yerel ProteoSM şifreleriyle girebilir; giriş sayfasında **Yerel yönetici girişi** düğmesi vardır. Diğer sağlayıcılar çalışmazsa bu yol açık kalır. Hesabınızın yerel şifresi yoksa sayfa bunu uyarır.

## Denetim kayıtları

**Denetim kayıtları** sayfası sistemde kimin neyi ne zaman yaptığını gösterir: girişler, kullanıcı değişiklikleri, kayıt işlemleri, cihaz hareketleri ve daha fazlası.

1. **Kayıt türü** listesiyle süzün (örneğin "Kullanıcı" veya "Cihaz"). **Kullanıcı** (işlemi yapan kişi; pasif kullanıcılar da listede çıkar), **Eylem**, **Başlangıç günü** ve **Bitiş günü** ile de daraltabilirsiniz.
2. Bir satırın **Ayrıntılar** bölümünü açarak değişiklikten **Önce** ve **Sonra** değerlerini görün.

![Denetim kayıtları](images/admin-audit-desktop.png)

## İpuçları

- Bir çalışan işten ayrıldığında hesabını silmek yerine **Pasifleştir** kullanın; geçmiş kayıtları korunur.
- Kullanıcı kilitlendiyse (art arda 5 hatalı giriş) 15 dakika sonra kendiliğinden açılır. Şifresini unuttuysa **Şifre sıfırla** kullanın.
