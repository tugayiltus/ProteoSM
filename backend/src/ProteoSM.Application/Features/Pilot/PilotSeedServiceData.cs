using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Pilot;

/// <summary>One seeded service: its name, a short description and whether the field team owns it (else the intake team).</summary>
internal sealed record PilotService(string Name, string Description, bool FieldTeamOwns);

/// <summary>An employee-facing choice on the request form, mapped to a request type and optionally a service (ADR-0048).</summary>
internal sealed record PilotServiceOption(string Title, string Summary, string RequestType, string? Service);

/// <summary>One task of a seeded change template.</summary>
internal sealed record PilotTemplateTask(ChangePhase Phase, string Title);

/// <summary>A recurring change the IT team starts from a template (ADR-0055).</summary>
internal sealed record PilotChangeTemplate(
    string Name, Level Risk, Level Impact, string? Service, string ImplementationPlan, string VerificationPlan, string BackoutPlan,
    PilotTemplateTask[] Tasks);

/// <summary>The pilot service catalogue (Turkish, as the IT team names its services); the same eight at any scale.</summary>
internal static class PilotSeedServiceData
{
    public static readonly PilotService[] Services =
    [
        new("SAP", "Muhasebe, satın alma ve stok işlemleri için kurumsal kaynak planlama sistemi.", FieldTeamOwns: false),
        new("E-posta", "Kurumsal e-posta, takvim ve dağıtım listeleri.", FieldTeamOwns: false),
        new("VPN", "Ofis dışından şirket ağına güvenli bağlantı.", FieldTeamOwns: false),
        new("Dosya sunucusu", "Departman klasörleri ve ortak paylaşım alanları.", FieldTeamOwns: false),
        new("Yazıcılar", "Kat yazıcıları, tarayıcılar ve yazdırma kuyrukları.", FieldTeamOwns: true),
        new("İnternet", "Ofis internet çıkışı ve kablosuz ağ.", FieldTeamOwns: true),
        new("ERP mobil", "Saha personelinin sipariş ve stok için kullandığı mobil uygulama.", FieldTeamOwns: false),
        new("Telefon", "Masa telefonları ve santral.", FieldTeamOwns: true),
    ];

    public static readonly PilotServiceOption[] ServiceOptions =
    [
        new("Yeni bilgisayar istiyorum", "İşe yeni başlayan ya da eskiyen bilgisayarı değişecek çalışanlar için.", "Yeni bilgisayar", Service: null),
        new("Programa erişim lazım", "SAP ya da başka bir lisanslı yazılım için yetki ve lisans.", "Yazılım lisansı", "SAP"),
        new("Ortak klasöre erişim", "Departman klasörlerine okuma ya da yazma yetkisi.", "Klasör erişimi", "Dosya sunucusu"),
        new("Toner ve kağıt", "Kat yazıcıları için sarf malzeme.", "Sarf malzeme", "Yazıcılar"),
    ];

    public static readonly PilotChangeTemplate[] ChangeTemplates =
    [
        new(
            "Aylık işletim sistemi güncellemesi", Level.Low, Level.Medium, Service: null,
            "Güncellemeler önce test grubuna, iki gün sonra tüm bilgisayarlara dağıtılır.",
            "Örnek bilgisayarlarda oturum açma, e-posta ve VPN denenir.",
            "Sorunlu güncelleme yönetim konsolundan geri alınır.",
            [
                new(ChangePhase.Preparation, "Güncelleme listesini gözden geçir"),
                new(ChangePhase.Implementation, "Test grubuna dağıt"),
                new(ChangePhase.Implementation, "Tüm bilgisayarlara dağıt"),
                new(ChangePhase.Verification, "Örnek bilgisayarlarda kontrol et"),
            ]),
        new(
            "VPN sertifika yenileme", Level.Medium, Level.High, "VPN",
            "Yeni sertifika ağ geçidine yüklenir ve bakım penceresinde etkinleştirilir.",
            "Ofis dışından iki farklı hesapla bağlantı denenir.",
            "Eski sertifika yeniden etkinleştirilir.",
            [
                new(ChangePhase.Preparation, "Sertifikayı sağlayıcıdan al"),
                new(ChangePhase.Implementation, "Sertifikayı ağ geçidine yükle"),
                new(ChangePhase.Verification, "Dışarıdan bağlantıyı dene"),
                new(ChangePhase.Backout, "Eski sertifikaya dön"),
            ]),
    ];
}
