# ProteoSM Kurulum Rehberi

ProteoSM · bir ProteONE ürünü

Bu rehber ProteoSM'i bir sunucuya ilk kez kuracak kişi içindir. Neyin hazır olması gerektiğini, hangi dosyaların
doldurulacağını ve kurulumdan sonra uygulamada nelerin ayarlanacağını sırayla anlatır. Ayrıntılı başvuru (güncelleme,
geri alma, geri yükleme, günlükler) [Operatör el kitabında](operations.md) (İngilizce) bulunur.

Bütün komutlar sunucuda, deponun kök klasöründe çalıştırılır.

## 1. Önceden hazırlanacaklar

| Gerekli | Açıklama |
|---|---|
| Linux sunucu | Şirket içi sunucu veya bulut sanal makinesi. Docker Engine ve Docker Compose v2 (`docker compose`) kurulu olmalı. |
| Araçlar | `git`, `bash`, `curl`. Deneme sertifikası üretilecekse `openssl`. |
| Sunucu adı (DNS) | Kullanıcıların açacağı adres, örneğin `proteosm.sirket.com`. Sertifika bu adla eşleşmeli. |
| TLS sertifikası | Sertifika (zinciriyle birlikte) ve özel anahtar dosyası. Deneme sunucusunda kendinden imzalı sertifika üretilebilir. |
| Portlar | Sunucuya gelen 80 ve 443 (TCP) açık olmalı. |
| E-posta sunucusu (SMTP) | Sunucu adı, port, kullanıcı adı, şifre ve gönderen adres. Sunucudan SMTP sunucusuna çıkış açık olmalı. Microsoft 365 hesabı dakikada 30 e-posta ve günde 10.000 alıcıya kadar gönderir; daha fazlası için bu sınırı olmayan bir posta aktarıcısı (relay) kullanın. |
| İç ağ aralığı | Docker iç ağı varsayılan olarak `172.28.0.0/24` kullanır. Bu aralık şirkette kullanılıyorsa başka bir aralık seçin. |
| İlk yönetici | İlk yönetici hesabı için e-posta adresi, ad ve soyad. |
| Sunucu dışı yedek yeri (önerilir) | S3 uyumlu depolama veya SFTP sunucusu. Sunucu kaybolursa yedekler orada kalır. |

Sunucu boyutu (işlemci, bellek, disk) henüz pilot sonrasına bırakıldı. Ölçüm için
[`docs/release/performance.md`](release/performance.md) ve [`docs/release/capacity.md`](release/capacity.md) dosyalarına bakın.

## 2. Kodu indirme

```bash
git clone <depo adresi> proteosm
cd proteosm
git checkout <sürüm commit'i>
```

## 3. Ayar dosyasını doldurma: `deploy/.env`

```bash
cp deploy/.env.example deploy/.env
chmod 600 deploy/.env
```

Dosyayı açın ve aşağıdaki değerleri girin. **Değiştirilmesi zorunlu** olanlar kalın yazılmıştır.

| Anahtar | Ne yazılır |
|---|---|
| **`POSTGRES_PASSWORD`** | Veritabanı şifresi. Uzun ve rastgele bir değer (örneğin `openssl rand -base64 32`). `change-me` olarak bırakmayın. |
| **`PUBLIC_BASE_URL`** | Kullanıcıların açacağı tam adres, `https://` ile: `https://proteosm.sirket.com`. E-postalardaki bağlantılar bu adresi kullanır. |
| `HTTP_PORT`, `HTTPS_PORT` | Genelde `80` ve `443` kalır. |
| `TZ`, `APP_TIME_ZONE` | Saat dilimi. Varsayılan `Europe/Istanbul`. |
| `PROTEOSM_SUBNET` | Docker iç ağı. Şirket ağıyla çakışmıyorsa `172.28.0.0/24` kalır. |
| **`EMAIL_MODE`** | Canlı sunucuda `Smtp`. `Pickup` e-postaları göndermez, dosyaya yazar (yalnızca deneme sunucusu). |
| **`EMAIL_FROM`** | Gönderen, örneğin `ProteoSM <no-reply@sirket.com>`. |
| **`SMTP_HOST`**, `SMTP_PORT`, `SMTP_USE_STARTTLS` | SMTP sunucusu. Çoğu sunucuda port `587` ve `SMTP_USE_STARTTLS=true`. |
| **`SMTP_USERNAME`**, **`SMTP_PASSWORD`** | SMTP hesabı. Kimlik doğrulama istemeyen iç sunucuda boş kalabilir. |
| **`FILE_SCAN_MODE`** | Yüklenen dosyaların virüs taraması. `ClamAv` (örnek dosyadaki değer): her dosya taranır; tarayıcı kapalıyken dosya yüklenemez. `None`: tarama yapılmaz; bu durumda `COMPOSE_PROFILES` satırını silin. Boş bırakılamaz. |
| `CLAMAV_HOST` | Genelde boş kalır (`clamav` hizmeti kullanılır). |
| `BACKUP_TIME` | Gece yedeğinin saati (`HH:MM`), varsayılan `02:30`. |
| `BACKUP_RETENTION_DAYS` | Sunucuda kaç günlük yedek tutulacağı, varsayılan `14`. |
| `BACKUP_HOST_DIR` | Yedekler sunucuda belirli bir klasöre yazılsın isteniyorsa o klasörün tam yolu. Boşsa Docker birimi kullanılır. |
| `PROTEOSM_DEPLOYMENT` | Canlı sunucuda **boş bırakın**. Yalnızca deneme verisi yüklenecek pilot sunucuda `pilot`. |

Notlar:

- `deploy/.env` şifre içerir. Git'e girmez; yalnızca operatör hesabı okuyabilmeli (`chmod 600`).
- `PROTEOSM_VERSION` yazmayın; kurulum betiği sürümü kendisi tutar.
- `FILE_SCAN_MODE=ClamAv` ile örnek dosyadaki `COMPOSE_PROFILES=clamav` satırı birlikte kalmalı; tarayıcı böylece kurulum ve güncellemede kendiliğinden başlar. Yaklaşık 1,5 GB bellek ister ve imza dosyalarını internetten indirir; ilk açılış birkaç dakika sürer.
- E-posta ayarları sonradan uygulamadaki **Giden posta ayarları** sayfasından da değiştirilebilir (bkz. 7. adım).

## 4. Sertifikayı yerleştirme

nginx yalnızca şu iki dosyayı okur:

| Dosya | İçerik |
|---|---|
| `deploy/certs/proteosm.crt` | Sertifika ve ara sertifika zinciri |
| `deploy/certs/proteosm.key` | Özel anahtar |

```bash
chmod 600 deploy/certs/proteosm.key
```

Şirket sertifikası olmayan bir deneme sunucusunda: `tools/gen-self-signed-cert.sh <sunucu adı>`. Tarayıcı bu
sertifika için uyarı gösterir.

### Şirketin kendi sertifika kuruluşu (iç CA)

Posta sunucusu (SMTP, IMAP) veya etki alanı denetleyicisi (LDAPS) şirketin kendi sertifika kuruluşundan
sertifika kullanıyorsa, bu kuruluşun kök sertifikasını (varsa ara sertifikalarla birlikte) tek bir PEM
dosyası olarak `deploy/trusted-ca/` klasörüne `trusted-ca.pem` adıyla koyun. Uygulama açılışta bu dosyayı
okur ve günlüğe `trust-ca: trusting N certificate(s)` yazar. Tüm sunucular herkese açık bir kuruluştan
sertifika kullanıyorsa bu adımı atlayın.

## 5. Kurulumu başlatma

```bash
tools/deploy.sh --skip-gates
```

Betik imajları hazırlar, servisleri başlatır ve sitenin açılmasını bekler (en fazla 180 saniye). Başarılı olunca
`ProteoSM is up on …` yazar.

Betik şu durumlarda durur: `deploy/.env` veya sertifika dosyaları yoksa, ya da depoda kaydedilmemiş değişiklik varsa.
`--skip-gates` testleri atlar; testleri yeşil geçmiş (CI) bir sürüm kurulduğu için canlı sunucuda bu kullanılır.

Kontrol:

```bash
curl -fsS https://<sunucu adı>/api/v1/health
```

Yanıt `{"status":"ok"}` olmalı.

## 6. İlk yöneticiyi açma

```bash
tools/compose.sh run --rm api setup-admin --email <e-posta> --first-name <ad> --last-name <soyad>
```

Geçici şifre ekrana **bir kez** yazılır. Bu komut yalnızca hiç kullanıcı yokken çalışır. `PUBLIC_BASE_URL`
adresini açın, bu şifreyle girin ve istenen yeni şifreyi belirleyin.

Yönetici şifresini unutursa veya hesabı kilitlenirse:

```bash
tools/compose.sh run --rm api reset-password --email <e-posta>
```

## 7. Uygulamada doldurulacaklar

Giriş yaptıktan sonra sağ üstteki **Yönetim** bağlantısını açın.

1. **Organizasyon ve kataloglar:** [İlk kurulum](user-guides/first-setup.md) sayfasındaki adımları sırayla yapın:
   lokasyonlar, departmanlar, yöneticiler ve IT personeli, departman onaylayıcıları, ekipler ve **kayıt alan ekip**
   (bu yapılmadan çalışanlar kayıt açamaz), kategoriler, talep tipleri, SLA takvimi ve politikası, cihaz kataloğu,
   cihaz içe aktarma, kullanıcılar.
2. **Giden posta:** **Giden posta ayarları** sayfasında **Test maili gönder**'e basın. Test maili gelmiyorsa
   `deploy/.env` içindeki SMTP değerlerini veya panel ayarlarını düzeltin
   (bkz. [Yönetim: e-posta ve sistem](user-guides/admin-email-and-system.md)).
3. **Genel ayarlar:** SLA eskalasyonu için iletişim kişisini ve diğer genel ayarları girin.
4. **Kimlik sağlayıcıları (isteğe bağlı):** Kullanıcılar şirket hesabıyla girecekse **Kimlik sağlayıcıları** sayfasında
   **Sağlayıcı ekle** ile **Microsoft (Entra ID)**, **Active Directory (LDAP)** veya **OpenID Connect** ekleyin. Bilgileri
   ve şirketin e-posta alan adını kaydedin, **Bağlantıyı test et**, sonra **Aç**. Birden çok sağlayıcı aynı anda açık
   olabilir. Yöneticiler her zaman yerel şifreyle de girebilir
   (bkz. [Yönetim: kullanıcılar ve organizasyon](user-guides/admin-users-and-organization.md)).
5. **Gelen posta (isteğe bağlı):** Çalışanların bildirim e-postalarına verdiği yanıtlar kayda eklensin isteniyorsa
   **Gelen posta ayarları** sayfasında ortak posta kutusunun IMAP bilgilerini girin.
6. **Sistem:** **Sistem** sayfasında bütün arka plan işlerinin hatasız çalıştığını kontrol edin.

## 8. Yedekleme

Gece yedeği kendiliğinden çalışır. Kurulumun sonunda bir yedek alın:

```bash
tools/backup.sh
```

### Sunucu dışı kopya (önerilir)

Aynı diskteki yedek, sunucu kaybolunca onunla birlikte gider. Sunucu dışı kopya her gece yedeği şifreler ve S3 veya
SFTP hedefine gönderir.

1. **Anahtar çifti — sunucuda değil, bir yönetici bilgisayarında:**

   ```bash
   tools/backup-key.sh <anahtar dosyası>
   ```

   Ekrana `BACKUP_AGE_RECIPIENT=age1…` yazar. Özel anahtar dosyasını iki ayrı yerde saklayın (şifre yöneticisi ve
   kasada basılı kopya). Bu anahtar olmadan hiçbir kopya geri yüklenemez; sunucuya konmaz.
2. **Ayar dosyası — sunucuda:**

   ```bash
   cp deploy/offsite.env.example deploy/.env.offsite
   chmod 600 deploy/.env.offsite
   ```

   | Anahtar | Ne yazılır |
   |---|---|
   | `BACKUP_AGE_RECIPIENT` | 1. adımda yazılan `age1…` değeri (açık anahtar). |
   | `BACKUP_OFFSITE_PATH` | Hedefteki klasör: S3 için `kova/klasör`, SFTP için bir yol. |
   | `BACKUP_OFFSITE_RETENTION_DAYS` | Hedefte kaç günlük kopya tutulacağı, varsayılan `30`. `0`: hiç silme. |
   | S3 için | Dosyadaki "Target A" satırlarının başındaki `#` işaretini kaldırın; uç nokta, bölge, erişim anahtarı ve gizli anahtarı girin. |
   | SFTP için | "Target B" satırlarını açın; sunucu, port, kullanıcı, özel anahtar (`\n` ile tek satır) ve `BACKUP_OFFSITE_KNOWN_HOSTS` (sunucunun bütün anahtarları, `ssh-keyscan -p <port> <sunucu>` çıktısı, `\n` ile birleştirilmiş). Bu satır yoksa kopya gönderilmez. |

3. **Uygulama ve kontrol:**

   ```bash
   tools/compose.sh up -d backup
   tools/backup.sh --nightly
   ```

   **Sistem** sayfasında `Backup` ve `BackupOffsite` satırları hatasız görünmeli. Yedek başarısız olursa veya 30
   saat çalışmazsa bütün yöneticilere e-posta gider.

Geri yükleme adımları: [Operatör el kitabı, Restore](operations.md#restore).

## 9. Son kontrol listesi

- [ ] `https://<sunucu adı>` açılıyor, tarayıcı sertifika uyarısı vermiyor.
- [ ] `curl -fsS https://<sunucu adı>/api/v1/health` → `{"status":"ok"}`.
- [ ] İlk yönetici girdi ve şifresini değiştirdi.
- [ ] Kayıt alan ekip seçili; bir çalışan hesabıyla deneme kaydı açılabiliyor.
- [ ] Test maili geldi.
- [ ] **Sistem** sayfasında hatalı veya duran iş yok.
- [ ] İlk yedek alındı; sunucu dışı kopya ayarlandıysa `BackupOffsite` hatasız.
- [ ] `deploy/.env`, `deploy/.env.offsite` ve `deploy/certs/proteosm.key` yalnızca operatör tarafından okunabiliyor.
- [ ] Yedek özel anahtarı sunucu dışında iki yerde saklanıyor.

## Sorun olursa

| Belirti | Bakılacak yer |
|---|---|
| `tools/deploy.sh` hata verdi | Betik ekrana nedeni ve geri alma komutunu yazar. Günlükler: `tools/compose.sh logs migrate api`. |
| Site açılmıyor | `tools/compose.sh ps` ile servislerin durumu; `tools/compose.sh logs nginx api`. Sertifika dosya adlarını kontrol edin. |
| E-posta gitmiyor | **E-posta teslimatları** sayfası ve `tools/compose.sh logs worker`. SMTP değerlerini düzeltip `tools/compose.sh up -d` çalıştırın. |
| Test maili "Güvenli bağlantı kurulamadı" diyor, güvenlik seçeneği ve port doğru | Posta sunucusunun sertifikası şirketin kendi sertifika kuruluşundan (iç CA) geliyorsa iki şey gerekir: kök sertifika `deploy/trusted-ca/` klasöründe olmalı (bölüm 4) ve sertifikada yazan iptal listesi (CRL) adresine sunucudan ulaşılabilmeli. Uygulama sertifikanın iptal edilip edilmediğini her bağlantıda kontrol eder; adrese ulaşamazsa bağlantıyı reddeder. |
| Yedek hatası | **Sistem** sayfasındaki hata metni ve `tools/compose.sh logs backup`. |

`deploy/.env` değiştirildikten sonra her zaman `tools/compose.sh up -d` çalıştırın.
