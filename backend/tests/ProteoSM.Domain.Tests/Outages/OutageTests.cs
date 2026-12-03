using ProteoSM.Domain.Common;
using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Tests.Outages;

public sealed class OutageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 13, 40, 0, TimeSpan.Zero);
    private static readonly Guid Service = Guid.CreateVersion7();
    private static readonly Guid Coordinator = Guid.CreateVersion7();

    private static Outage Declare() => Outage.Declare(Service, Coordinator, null, "  Sertifika sunucusu yanıt vermiyor. ", "   ", Coordinator, Now);

    [Fact]
    public void Declare_starts_active_and_trims_texts()
    {
        var outage = Declare();

        Assert.True(outage.IsActive);
        Assert.Equal(Now, outage.StartedAt);
        Assert.Null(outage.EndedAt);
        Assert.Equal("Sertifika sunucusu yanıt vermiyor.", outage.InternalNote);
        Assert.Null(outage.PublicText);
    }

    [Fact]
    public void End_closes_the_outage_and_blocks_every_later_change()
    {
        var outage = Declare();
        var later = Now.AddHours(1);

        outage.End(later);

        Assert.Equal(OutageStatus.Resolved, outage.Status);
        Assert.Equal(later, outage.EndedAt);
        Assert.Equal(ErrorCodes.OutageEnded, Assert.Throws<DomainException>(() => outage.End(later)).Code);
        Assert.Equal(ErrorCodes.OutageEnded, Assert.Throws<DomainException>(() => outage.Edit(Coordinator, null, null, null, later)).Code);
        Assert.Equal(ErrorCodes.OutageEnded, Assert.Throws<DomainException>(() => OutageUpdate.Create(outage, "Not", Coordinator, later)).Code);
        Assert.Equal(
            ErrorCodes.OutageEnded,
            Assert.Throws<DomainException>(() => OutageTicketLink.Create(outage, Guid.CreateVersion7(), TicketKind.Incident, Coordinator, later)).Code);
    }

    [Fact]
    public void Only_an_incident_is_linked()
    {
        var outage = Declare();

        var error = Assert.Throws<DomainException>(() => OutageTicketLink.Create(outage, Guid.CreateVersion7(), TicketKind.Request, Coordinator, Now));

        Assert.Equal(ErrorCodes.OutageTicketNotIncident, error.Code);
    }

    [Fact]
    public void An_update_entry_moves_the_last_change_time()
    {
        var outage = Declare();
        var later = Now.AddMinutes(40);

        var entry = OutageUpdate.Create(outage, " Yedek sunucuya geçiliyor ", Coordinator, later);

        Assert.Equal("Yedek sunucuya geçiliyor", entry.Text);
        Assert.Equal(later, outage.UpdatedAt);
    }
}
