using ProteoSM.Domain.Email;

namespace ProteoSM.Domain.Tests.Email;

public sealed class InboundMailRulesTests
{
    private const string Sender = "ayse@sirket.com";

    private static Dictionary<string, string> Headers(params (string Name, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Name, p => p.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Ordinary_mail_is_not_an_auto_reply()
    {
        Assert.False(InboundMailRules.IsAutoReply(Headers(("Auto-Submitted", "no")), Sender));
        Assert.False(InboundMailRules.IsAutoReply(Headers(), Sender));
    }

    [Theory]
    [InlineData("Auto-Submitted", "auto-replied")]
    [InlineData("X-Autoreply", "yes")]
    [InlineData("X-Autorespond", "yes")]
    [InlineData("Precedence", "bulk")]
    [InlineData("Precedence", "Junk")]
    [InlineData("Precedence", "list")]
    [InlineData("List-Id", "<duyuru.sirket.com>")]
    [InlineData("Return-Path", "<>")]
    public void Auto_reply_headers_are_detected(string name, string value) =>
        Assert.True(InboundMailRules.IsAutoReply(Headers((name, value)), Sender));

    [Theory]
    [InlineData("MAILER-DAEMON@mx.sirket.com")]
    [InlineData("postmaster@sirket.com")]
    public void Bounce_senders_are_auto_replies(string from) =>
        Assert.True(InboundMailRules.IsAutoReply(Headers(), from));

    [Theory]
    [InlineData("mx.sirket.com; spf=fail smtp.mailfrom=x.com")]
    [InlineData("mx.sirket.com; spf=pass; dkim=FAIL header.d=x.com")]
    [InlineData("mx.sirket.com; dmarc = fail")]
    public void Failed_authentication_is_suspicious(string results) =>
        Assert.True(InboundMailRules.IsSuspicious(Headers(("Authentication-Results", results))));

    [Theory]
    [InlineData("mx.sirket.com; spf=pass; dkim=pass; dmarc=pass")]
    [InlineData("mx.sirket.com; spf=softfail; dkim=none")]
    public void Passing_or_missing_authentication_is_not_suspicious(string results)
    {
        Assert.False(InboundMailRules.IsSuspicious(Headers(("Authentication-Results", results))));
        Assert.False(InboundMailRules.IsSuspicious(Headers()));
    }

    [Theory]
    [InlineData("Re: [INC-2026-000211] VPN çalışmıyor", "INC-2026-000211")]
    [InlineData("YNT: req-2026-001234 talebiniz", "REQ-2026-001234")]
    [InlineData("Re: Kayıt INC-2026-0000042 güncellendi", "INC-2026-0000042")]
    public void Ticket_number_is_found_in_the_subject(string subject, string expected) =>
        Assert.Equal(expected, InboundMailRules.FindTicketNumber(subject));

    [Theory]
    [InlineData("VPN çalışmıyor")]
    [InlineData("Re: INC-26-000211")]
    [InlineData("XINC-2026-000211")]
    public void Subject_without_a_ticket_number_has_none(string subject) =>
        Assert.Null(InboundMailRules.FindTicketNumber(subject));

    [Theory]
    [InlineData("Sorun devam ediyor.\r\n\r\nOn Mon, 1 Dec 2026 at 10:00, ProteoSM <destek@sirket.com> wrote:\r\n> Kaydınız güncellendi.")]
    [InlineData("Sorun devam ediyor.\n\n1 Ara 2026 Pzt 10:00 tarihinde ProteoSM <destek@sirket.com> şunu yazdı:\n> Kaydınız güncellendi.")]
    [InlineData("Sorun devam ediyor.\n\n-----Original Message-----\nFrom: ProteoSM\nKaydınız güncellendi.")]
    [InlineData("Sorun devam ediyor.\n________________________________\nKimden: ProteoSM\nKaydınız güncellendi.")]
    [InlineData("Sorun devam ediyor.\n> Kaydınız güncellendi.")]
    [InlineData("Sorun devam ediyor.\n-- \nAyşe Kaya\nMuhasebe")]
    public void Quoted_history_and_signature_are_cut(string text) =>
        Assert.Equal("Sorun devam ediyor.", InboundMailRules.CutQuoted(text));

    [Fact]
    public void Text_without_quotes_keeps_every_line()
    {
        const string text = "Birinci satır.\n\nİkinci satır.";

        Assert.Equal(text, InboundMailRules.CutQuoted(text + "\n\n"));
    }

    [Fact]
    public void Html_becomes_plain_text()
    {
        const string html = "<html><head><style>p{color:red}</style></head><body><p>Merhaba&nbsp;ekip,</p><div>Yazıcı <b>yine</b> bozuk.<br>Teşekkürler</div><script>alert(1)</script></body></html>";

        Assert.Equal("Merhaba ekip,\nYazıcı yine bozuk.\nTeşekkürler", InboundMailRules.HtmlToText(html));
    }

    [Fact]
    public void Message_key_uses_the_message_id_without_brackets()
    {
        Assert.Equal("abc@mx.sirket.com", InboundMailRules.MessageKey(" <abc@mx.sirket.com> ", 7, 42));
    }

    [Fact]
    public void Message_key_falls_back_to_the_mailbox_uid()
    {
        Assert.Equal("uid:7:42", InboundMailRules.MessageKey(null, 7, 42));
        Assert.Equal("uid:7:42", InboundMailRules.MessageKey("  ", 7, 42));
    }

    [Fact]
    public void A_long_message_id_is_hashed_to_fit()
    {
        var key = InboundMailRules.MessageKey(new string('a', 600) + "@x", 7, 42);

        Assert.StartsWith("sha256:", key, StringComparison.Ordinal);
        Assert.True(key.Length <= InboundMessage.KeyMaxLength);
    }
}
