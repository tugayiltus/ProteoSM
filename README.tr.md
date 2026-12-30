<p align="center">
  <img src="docs/brand/cover-tr.png" alt="ProteoSM: her talep görünür, her iş sahibini bulur" width="100%">
</p>

<h1 align="center">ProteoSM</h1>

<p align="center">
  <strong>BT ekibinizin gerçekten kullanacağı destek masası.</strong><br>
  Talepler, cihazlar, değişiklikler ve SLA tek yerde, kendi sunucunuzda.
</p>

<p align="center"><a href="README.md">English</a> · <strong>Türkçe</strong></p>

<p align="center">
  <a href="https://github.com/tugayiltus/ProteoSM/actions/workflows/ci.yml"><img src="https://github.com/tugayiltus/ProteoSM/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <img src="https://img.shields.io/badge/.NET-11-0F766E" alt=".NET 11">
  <img src="https://img.shields.io/badge/React-19-0F766E" alt="React 19">
  <img src="https://img.shields.io/badge/PostgreSQL-17-0F766E" alt="PostgreSQL 17">
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisans-MIT-0F766E" alt="MIT lisansı"></a>
</p>

<p align="center">
  <a href="#proteosm-ile-bir-gün">Tur</a> ·
  <a href="#özellikler">Özellikler</a> ·
  <a href="#kurulum">Kurulum</a> ·
  <a href="docs/user-guides/README.md">Kullanım kılavuzu</a> ·
  <a href="#belgeler">Belgeler</a> ·
  <a href="#destek-ve-güvenlik">Destek</a>
</p>

## Neden ProteoSM

Talepler sohbette ve e-postada kaybolur. Büyük destek masası ürünleri bunu çözer, ama karşılığında eğitim ve iş akışı projesi ister. ProteoSM, küçük ve orta ekiplerin her gün kullandığı kısımları tutar, gerisini dışarıda bırakır.

| Çalışanlar için | BT ekibi için | Yöneticiler için |
|---|---|---|
| Arızayı kendi cümlesiyle bildirir, takip eder, e-postayla yanıtlar, sonucu puanlar. | Tek iş listesi: kendi işleri, atanmamış işler, SLA riski ve ekip kuyrukları. | Kullanıcılar, ekipler, kataloglar, SLA, e-posta ve giriş ayrı `/admin` alanında. |

- **Veriniz sizde kalır.** Tek Linux sunucu, Docker Compose, HTTPS ve gecelik yedek.
- **Ayarlanacak iş akışı motoru yok.** Alışılmış adımlar hazır gelir.
- **Tek ürün, ek modül satışı yok.** Talepler, cihazlar, lisanslar, değişiklikler, problemler ve raporlar birlikte çalışır.

Arayüz Türkçe; kod, API ve adresler İngilizce.

## ProteoSM ile bir gün

### 1. Güne önemli olanla başlayın

<img src="docs/brand/screens/workspace-desktop.png" alt="Süren kesintiler, SLA riski ve ekip kuyruklarıyla iş listesi" width="880">

Süren kesintiler, SLA sınırına yaklaşan kayıtlar ve ekip kuyrukları ilk ekranda.

### 2. Bütün hikâyeyi görerek çözün

<img src="docs/brand/screens/ticket-detail-desktop.png" alt="SLA durumu ve puanıyla kayıt ayrıntısı" width="880">

Kişiler, SLA durumu, mesajlar ve puan tek sayfada.

### 3. Planlayın, takip edin, gösterin

| | |
|---|---|
| <img src="docs/brand/screens/change-calendar-desktop.png" alt="Değişiklik takvimi" width="430"><br>**Değişiklik takvimi:** onaylı değişikliklerin planlı zamanları | <img src="docs/brand/screens/asset-detail-desktop.png" alt="Cihaz ayrıntısı" width="430"><br>**Envanter:** her cihazın geçmişi, zimmeti ve QR etiketi |
| <img src="docs/brand/screens/reports-incidents-desktop.png" alt="Süzgeçli arıza raporu" width="430"><br>**Raporlar:** süzgeçler, SLA süreleri ve Excel çıktısı | <img src="docs/brand/screens/tickets-new-incident-desktop.png" alt="Yeni arıza formu" width="430"><br>**Yeni arıza:** çalışanlar için kısa form |

Diğer ekranlar: [kullanım kılavuzu](docs/user-guides/README.md) (PDF olarak da var).

## Özellikler

| Alan | Kapsam |
|---|---|
| **Destek** | Arıza ve talepler, onaylar, iş takvimli SLA ve eskalasyon, e-posta bildirimleri ve e-postayla yanıt, ekler, memnuniyet puanı, bilgi bankası, merkezi arama |
| **Değişiklik ve problem** | Görevler, onaylı ve şablonlu değişiklikler, kapanış değerlendirmesi, bakım takvimi; yeni arızada bilinen hata önerisi, bağlı arızaları toplu tamamlama, kritik kesintiler, sürümler |
| **Varlık ve hizmet** | Zimmetli ve QR etiketli BT envanteri, cihaz kataloğu, etki görünümlü hizmet kataloğu, yazılım ve lisanslar |
| **Raporlar** | Alan bazında raporlar, ayrıntıya inme, grafikler ve Excel çıktısı |
| **Giriş ve entegrasyon** | Yerel hesaplar ile istenen sayıda LDAP/Active Directory, Microsoft Entra ID ve OpenID Connect sağlayıcısı yan yana; arıza açan imzalı izleme webhook'u |
| **İşletim** | Tek komutla kurulum ve sağlık kontrolü, gecelik yedek ve şifreli sunucu dışı kopya (S3 veya SFTP), denenmiş geri yükleme ve geri alma, denetim kaydı |

## Kurulum

**Sunucuya kurmak için** Docker kurulu bir Linux sunucu, bir DNS adı ve TLS sertifikası hazırlayın. `deploy/.env.example` dosyasından `deploy/.env` oluşturup doldurun, `tools/deploy.sh` çalıştırın, ilk yöneticiyi `tools/setup-admin.sh` ile açın. Adım adım anlatım: [`docs/installation-guide.md`](docs/installation-guide.md).

**Kendi bilgisayarınızda denemek için (macOS):**

```bash
brew services start postgresql@17
tools/db-up.sh          # yerel rol, veritabanı ve bağlantı bilgisi
tools/migrate.sh        # veritabanı şeması
tools/setup-admin.sh --email admin@example.com --first-name Ada --last-name Admin
tools/run.sh            # API :5311, Worker, web http://proteosm.localhost:5310
```

`tools/setup-admin.sh` geçici parolayı bir kez yazar. `http://proteosm.localhost:5310` adresini açın, bu parolayla girin ve kendi parolanızı belirleyin.

Gerekenler: .NET 11 SDK (`global.json`), Node 26 ve Homebrew'dan PostgreSQL 17. Gerçekçi deneme verisi: `tools/seed-pilot.sh --fresh`.

## Kullanılan teknolojiler

| Katman | Teknoloji | Ne için |
|---|---|---|
| API | .NET 11, ASP.NET Core Minimal APIs, FluentValidation | İş kuralları, giriş, `/api/v1` |
| Worker | .NET 11 Generic Host, MailKit, ClosedXML | Giden ve gelen e-posta, SLA kontrolü, Excel çıktısı, temizlik |
| Veritabanı | PostgreSQL 17, EF Core 11 | Veri, arama indeksleri, iş kuyrukları |
| Web | React 19, TypeScript, Vite, TanStack Query | Kullanıcı uygulaması ve `/admin` |
| Tasarım sistemi | Astryx, Figtree, Lucide, Chart.js | Ekranlar, açık ve koyu tema, grafikler |
| Dağıtım | Docker Compose, nginx | HTTPS arkasında tek sunucu, gecelik yedek |
| Kalite (yalnızca geliştirme) | xUnit, Vitest, Playwright, GitHub Actions | Her gönderimde birim, entegrasyon ve uçtan uca testler |

## Durum

İlk pilot kullanım için özellikleri tamam; pilot ölçeğinde veriyle denendi. Güncel durum: [`docs/status.md`](docs/status.md).

## Destek ve güvenlik

- **Soru ve hatalar:** [issue](https://github.com/tugayiltus/ProteoSM/issues) açın.
- **Güvenlik açıkları:** herkese açık issue yerine gizli bildirin; bkz. [`SECURITY.md`](SECURITY.md).

## Belgeler

- [Kullanım kılavuzu](docs/user-guides/README.md) (Türkçe)
- [Kurulum kılavuzu](docs/installation-guide.md) (Türkçe)
- [İşletim kılavuzu](docs/operations.md) (İngilizce)
- [Mimari](docs/architecture.md) ve [mimari kararlar](docs/adr/README.md) (İngilizce)
- [Geliştirici bilgileri](README.md#developer-reference) (İngilizce)

## Lisans

[MIT](LICENSE) © 2026 Tugay İLTUŞ. Kullanılan kütüphanelerin kendi lisansları geçerlidir.
