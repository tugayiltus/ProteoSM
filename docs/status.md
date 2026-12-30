# ProteoSM — durum özeti

Güncel: 2026-12-23. Ana dal: `master`. Depo: `tugayiltus/ProteoSM`.

**Hedef:** küçük ve orta ekipler için kolay, kullanışlı, sonuç odaklı bir ITSM aracı. Eğitim ya da iş akışı motoru isteyen özellik alınmaz; yeni modül yalnızca sahip isterse eklenir.

## Ürün

| Alan | Kapsam | ADR |
|---|---|---|
| Destek | Arıza, talep, onay, SLA ve eskalasyon, e-posta (giden ve gelen yanıtlar), ekler, bilgi bankası, memnuniyet puanı | 0009, 0011–0019, 0044, 0050, 0051, 0056 |
| Hizmet | Hizmet kataloğu, çalışan hizmet seçenekleri, hizmete göre yönlendirme, kritik kesinti | 0036, 0048, 0049, 0054 |
| Varlık ve lisans | Envanter, zimmet, içe aktarma, cihaz kataloğu, QR etiket, yazılım ve lisans | 0010, 0023, 0028, 0029, 0039 |
| Operasyon | Görev, değişiklik (şablon, kapanış değerlendirmesi), bakım takvimi, problem (SLA, bilinen hata önerisi, toplu tamamlama), sürüm | 0031–0034, 0040, 0046, 0052, 0053, 0055 |
| İzleme | İmzalı webhook ile arıza açma | 0041 |
| Rapor | Raporlar, drill-down, Excel | 0020, 0022 |
| Yönetim | `/admin`, kimlik sağlayıcıları (aynı anda birden çok), denetim, genel ayarlar, duyurular, giden posta ayarları | 0038, 0042, 0045, 0063 |
| Dağıtım | Docker Compose, gecelik yedek, geri yükleme, geri alma tatbikatı, şifreli sunucu dışı kopya ve uyarı, şirket içi sertifika otoritesine güven | 0024, 0025, 0057, 0059 |
| İsim | ProteoSM adı, ProteONE çatı markası | 0047 |

## Kanıt

`docs/release/`: kabul, performans, kapasite, geri yükleme, geri alma ve sunucu dışı yedek tatbikatları.

## Açık işler

Tek iş listesi: `docs/superpowers/plans/2026-11-25-proteosm-next.md`. Gereksinimler: `proteosm.md`.
