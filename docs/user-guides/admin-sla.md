# Yönetim: SLA

Bu sayfa yöneticiler içindir. SLA, IT ekibinin bir kayda ne kadar sürede ilk yanıt vereceğini ve kaydı ne kadar sürede çözeceğini belirleyen hedeflerdir. Süreler yalnızca çalışma saatlerinde işler.

## SLA takvimi

![SLA takvimi](images/admin-sla-calendar-desktop.png)

1. **SLA takvimi** sayfasını açın.
2. **Saat dilimi** alanına saat dilimini yazın, örneğin `Europe/Istanbul`.
3. **Çalışma saatleri** bölümünde her gün için:
   - Çalışılan günlerde anahtarı açık bırakın (**Çalışılıyor**), **Başlangıç** ve **Bitiş** saatlerini girin.
   - Çalışılmayan günlerde anahtarı kapatın (**Kapalı**).
4. **Takvimi kaydet** düğmesine basın.

Çalışma saatleri tatil günlerinden ayrı kaydedilir. Kaydedince çalışan sayaçlar yeniden planlanır: o ana kadar geçen iş süresi korunur, kalanı yeni saatlerle sürer.

En az bir çalışma günü olmalıdır. Her gün için tek bir saat aralığı girilir ve başlangıç bitişten önce olmalıdır.

### Tatil günleri

1. **Tatil günleri** bölümünde **Tarih** ve **Ad** girin, örneğin "Cumhuriyet Bayramı".
2. **Tatil ekle** düğmesine basın.

Tatil ekleme ve kaldırma çalışma saatlerinden ayrı kaydedilir; çalışan sayaçlar aynı şekilde yeniden planlanır. Tatil günlerinde SLA süresi işlemez. Yanlış eklenen tatili **Kaldır** ile silin. Yılbaşında yeni yılın tatillerini eklemeyi unutmayın.

## SLA politikası

![SLA politikası](images/admin-sla-policy-desktop.png)

**Hedefler (iş dakikası)** tablosunda her kayıt türü (arıza, talep) ve öncelik (P1–P4) için iki hedef vardır: ilk yanıt ve çözüm. Her hedefte:

- Dakika kutusu: hedef süre, çalışma dakikası olarak. Örneğin 240 dakika = 4 çalışma saati. Yanında süre okunur biçimde de yazar (örneğin "4 sa iş süresi").
- Yüzde kutusu: uyarı eşiği. Örneğin 75 yazarsanız sürenin %75'i dolunca kayıt "Risk" olur, **SLA riski** görünümüne düşer ve ilgili kişilere "SLA uyarısı" e-postası gider.

**Duraklatma kuralları** bölümünde her bekleme nedeni için seçin:

- **İlk yanıt durur**: Kayıt bu nedenle bekletilince ilk yanıt süresi durur.
- **Çözüm durur**: Kayıt bu nedenle bekletilince çözüm süresi durur.

Örneğin **Kullanıcıdan yanıt bekleniyor** için **Çözüm durur** seçilirse, kullanıcıdan cevap beklenen süre çözüm süresine sayılmaz.

Değişiklikleri **Yeni sürüm olarak kaydet** ile kaydedin. Sayfanın üstünde geçerli sürüm numarası yazar. Kaydetmeden önce **Yeni sürümde değişecekler** bölümü hangi hedefin ("Hedef: eski → yeni"), uyarı eşiğinin ("Uyarı: %eski → %yeni") ve duraklatma kuralının değiştiğini listeler; hiçbir şey değişmediyse "Hedeflerde ve duraklatma kurallarında değişiklik yok." yazar. Aynı yerde yeni sürümün yalnızca bundan sonra açılan kayıtlara uygulandığı, açık kayıtların başladıkları sürümün hedefleriyle sürdüğü ve geçmiş sürümlerin değişmediği belirtilir.

Hedefler 1 veya daha büyük, uyarı yüzdesi 1 ile 99 arasında olmalıdır.

Kaydetmeden sayfadan çıkmak isterseniz **Kaydedilmemiş değişiklikler** penceresi sorar: **Sayfadan çık** değişiklikleri bırakır, **Vazgeç** sayfada kalır.

### Hizmete özel hedefler

Bir hizmetin talepleri için farklı süre gerekiyorsa **Hizmete özel hedefler** bölümünde **Hedef ekle** düğmesine basın. **Hizmet**, **Tür**, **Öncelik** ve hedef süreyi seçin. Uyarı yüzdesi aynı satırın varsayılan hedefinden alınır.

![Hizmete özel hedefler](images/admin-sla-services-desktop.png)

- **Takvim** sütununda **7/24** seçilirse süre gece, hafta sonu ve tatil günlerinde de işler. Seçilmezse şirketin çalışma saatleri geçerlidir.
- Sıra şöyledir: talep tipine özel hedef varsa o geçerlidir; yoksa hizmet hedefi, o da yoksa varsayılan hedef.
- Hedef, kaydın açıldığı andaki hizmete göre seçilir. Kayda sonradan hizmet verilmesi süreyi değiştirmez.
- Kayıttaki SLA satırında hangi kuralın kullanıldığı (**Talep türü SLA** veya **Hizmet SLA**) ve gerekiyorsa **7/24** yazar.

Hizmete özel hedefler de **Yeni sürüm olarak kaydet** ile kaydedilir; çalışan sayaçlar eski sürümde kalır.

### SLA eskalasyonu

Bir kaydın SLA süresi dolunca, olağan "SLA ihlali" e-postasına ek olarak bir kişiye daha e-posta gönderilebilir. Bu kişi **SLA eskalasyon alıcısı**dır.

![Genel ayarlarda SLA eskalasyon alıcısı](images/admin-settings-desktop.png)

- Genel alıcıyı [Genel ayarlar](admin-email-and-system.md) sayfasında seçin.
- Bir ekip kendi alıcısını isterse [Ekipler](admin-users-and-organization.md) sayfasında ekibi düzenleyip seçin. Ekibin alıcısı varsa o kullanılır; boşsa genel alıcı.
- Her ihlal edilen süre (ilk yanıt, çözüm) için bir kez e-posta gider. Kaydın ekibi, atananı ve önceliği değişmez.
- Kaydın zaman çizelgesinde IT personeli "Eskalasyon bildirimi: <ad>" satırını ve durumunu görür: **Kuyrukta**, **Gönderildi**, **Hata** veya **Atlandı**. Alıcı pasifse ya da kayda erişimi yoksa e-posta gönderilmez ve neden yazar ("alıcı pasif", "alıcının bu kayda erişimi yok"). Çalışanlar bu satırı görmez.

### Problem hedefleri

Aynı sayfanın altındaki **Problem hedefleri (iş dakikası)** bölümü, bir problemin **Bilinen hata** durumuna ulaşması için tanınan süreyi etkiye göre (Yüksek, Orta, Düşük) belirler. Her etki için hedef süreyi ve uyarı yüzdesini girip **Kaydet** düğmesine basın.

- Süre problem açılınca başlar. Problem **Bilinen hata** veya **Çözüldü** olunca durur. İptal edilen problem sayılmaz.
- Uyarı eşiği dolunca problemin sahibine (sahip yoksa ekibine) "Problem SLA uyarısı", süre dolunca "Problem SLA ihlali" e-postası gider.
- Yeni hedefler bundan sonra açılan problemlere ve etkisi değişen problemlere uygulanır. Çalışan sayaçlar başladıkları hedefle devam eder.

## Değişiklikler mevcut kayıtları nasıl etkiler

- Yeni sürüm yalnızca bundan sonra açılan kayıtlara uygulanır. Açık kayıtlar başladıkları sürümün hedefleriyle devam eder.
- Kaydın önceliği değişirse hedef yeni önceliğe göre yeniden hesaplanır.
- Aktarma süreyi sıfırlamaz. Onay bekleyen bir talepte çözüm süresi onay gelene kadar durur.

## İpuçları

- Hedefleri ekibinizin gerçek kapasitesine göre koyun. [Raporlar](reports.md) sayfasındaki **Olaylar** sekmesinde SLA uyumunu izleyin.
