using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Email.Inbound;
using ProteoSM.Domain.Email;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Organization;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Api.IntegrationTests.Notifications;

/// <summary>Replies by email (ADR-0056): matched replies become comments, everything else waits in the review queue.</summary>
[Collection(ApiCollection2.Name)]
public sealed class InboundMailTests(ApiFactory factory) : IAsyncLifetime
{
    private const string QueuePath = "/api/v1/inbound-mail";
    private const string RequesterAddress = "ayse@example.com";
    private const string OtherAddress = "ali@example.com";
    private const string UnknownAddress = "yabanci@disari.com";
    private const string Reply = "Yazıcı yine kağıt sıkıştırıyor.";
    private const int Batch = 50;
    private const uint UidValidity = 7;

    private static uint _nextUid = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.InboundMailbox.Reset();
    }

    public ValueTask DisposeAsync()
    {
        factory.InboundMailbox.Reset();
        return ValueTask.CompletedTask;
    }

    private static InboundMail Mail(
        string from,
        string subject,
        string? body = Reply,
        string? messageId = null,
        string? inReplyTo = null,
        IReadOnlyDictionary<string, string>? headers = null,
        bool tooLarge = false) =>
        new(messageId ?? $"{Guid.NewGuid():N}@client.example", UidValidity, Interlocked.Increment(ref _nextUid), from, null, subject, null,
            headers ?? new Dictionary<string, string>(), body, null, 0, tooLarge, inReplyTo, null);

    private async Task<InboundMessageStatus?> ProcessAsync(InboundMail mail)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ProcessInboundMailHandler>().HandleAsync(mail, Ct);
    }

    private async Task<List<TicketComment>> CommentsAsync(string number)
    {
        await using var db = factory.Database.CreateDbContext();
        var ticketId = await db.Tickets.Where(t => t.Number == number).Select(t => t.Id).SingleAsync(Ct);
        return await db.TicketComments.Where(c => c.TicketId == ticketId).ToListAsync(Ct);
    }

    /// <summary>Stores an outgoing mail to one user, so a reply can answer its Message-ID.</summary>
    private async Task<string> SentToAsync(JsonElement ticket, Guid userId, string address)
    {
        await using var db = factory.Database.CreateDbContext();
        var outbox = OutboxEvent.Create(NotificationEventTypes.PublicReply, ticket.GetProperty("id").GetGuid(), null, "{}", null, DateTimeOffset.UtcNow);
        var delivery = EmailDelivery.Create(outbox.Id, new Recipient(userId, address, "Ayşe"), NotificationEventTypes.PublicReply, "s", "b", DateTimeOffset.UtcNow);
        db.OutboxEvents.Add(outbox);
        db.EmailDeliveries.Add(delivery);
        await db.SaveChangesAsync(Ct);
        return OutgoingMessageId.For(delivery.Id);
    }

    private async Task<InboundMessage> StoredAsync()
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.InboundMessages.SingleAsync(Ct);
    }

    [Fact]
    public async Task Requester_reply_to_an_outgoing_mail_becomes_a_public_comment_without_the_quoted_history()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var number = TicketWorld.NumberOf(incident);
        var sent = await SentToAsync(incident, world.EmployeeUser.Id, RequesterAddress);

        var status = await ProcessAsync(Mail(RequesterAddress, "Ynt: Talebiniz yanıtlandı", $"{Reply}\n\n> Eski mesaj", inReplyTo: sent));

        Assert.Equal(InboundMessageStatus.Applied, status);
        var comment = Assert.Single(await CommentsAsync(number));
        Assert.Equal((Reply, Visibility.Public, world.EmployeeUser.Id), (comment.Body, comment.Visibility, comment.AuthorId));
        await using var db = factory.Database.CreateDbContext();
        // One event is the stored outgoing mail; the reply adds the second.
        Assert.Equal(2, await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.PublicReply && e.TicketId == comment.TicketId, Ct));
    }

    [Fact]
    public async Task The_number_in_the_subject_alone_does_not_prove_the_sender_so_the_mail_goes_to_review()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var number = TicketWorld.NumberOf(incident);
        var sentToSomeoneElse = await SentToAsync(incident, world.DeskUser.Id, "desk@example.com");

        var subjectOnly = await ProcessAsync(Mail(RequesterAddress, $"Ynt: [{number}] Yazıcı çalışmıyor"));
        var otherReply = await ProcessAsync(Mail(RequesterAddress, $"Ynt: [{number}]", inReplyTo: sentToSomeoneElse));

        Assert.Equal((InboundMessageStatus.Review, InboundMessageStatus.Review), (subjectOnly, otherReply));
        await using var db = factory.Database.CreateDbContext();
        var stored = await db.InboundMessages.Select(m => new { m.Reason, m.TicketId }).ToListAsync(Ct);
        Assert.All(stored, m => Assert.Equal((InboundReviewReason.NotVerified, incident.GetProperty("id").GetGuid()), (m.Reason!.Value, m.TicketId!.Value)));
        Assert.Empty(await CommentsAsync(number));
    }

    [Fact]
    public async Task The_same_message_twice_is_stored_and_applied_once()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var number = TicketWorld.NumberOf(incident);
        var mail = Mail(RequesterAddress, $"Ynt: {number}", inReplyTo: await SentToAsync(incident, world.EmployeeUser.Id, RequesterAddress));

        var first = await ProcessAsync(mail);
        var second = await ProcessAsync(mail with { Uid = mail.Uid + 1000 });

        Assert.Equal((InboundMessageStatus.Applied, (InboundMessageStatus?)null), (first, second));
        Assert.Single(await CommentsAsync(number));
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(1, await db.InboundMessages.CountAsync(Ct));
    }

    [Fact]
    public async Task A_known_user_who_is_not_the_requester_goes_to_review_and_adds_nothing()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var number = TicketWorld.NumberOf(await TicketWorld.CreateIncidentAsync(world.Employee));

        var status = await ProcessAsync(Mail(OtherAddress, $"Ynt: {number}"));

        Assert.Equal(InboundMessageStatus.Review, status);
        Assert.Equal(InboundReviewReason.NotRequester, (await StoredAsync()).Reason);
        Assert.Empty(await CommentsAsync(number));
    }

    [Fact]
    public async Task Unknown_sender_no_ticket_and_closed_ticket_all_go_to_review_and_never_open_a_ticket()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        using var cancel = await world.Desk.PostAsync(TicketWorld.PathOf(incident, "cancel"), new { version = TicketWorld.VersionOf(incident), reason = "Mükerrer" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var number = TicketWorld.NumberOf(incident);

        var unknown = await ProcessAsync(Mail(UnknownAddress, $"Ynt: {number}"));
        var noTicket = await ProcessAsync(Mail(RequesterAddress, "Yeni bir sorun"));
        var closed = await ProcessAsync(Mail(RequesterAddress, $"Ynt: {number}"));

        Assert.Equal([InboundMessageStatus.Review, InboundMessageStatus.Review, InboundMessageStatus.Review], new[] { unknown, noTicket, closed });
        await using var db = factory.Database.CreateDbContext();
        var reasons = await db.InboundMessages.OrderBy(m => m.ReceivedAt).Select(m => m.Reason).ToListAsync(Ct);
        Assert.Equal(
            [InboundReviewReason.UnknownSender, InboundReviewReason.NoTicket, InboundReviewReason.TicketClosed],
            reasons.Order());
        Assert.Equal(1, await db.Tickets.CountAsync(Ct));
        Assert.Empty(await CommentsAsync(number));
    }

    [Fact]
    public async Task Auto_reply_is_dropped_and_never_listed()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var number = TicketWorld.NumberOf(await TicketWorld.CreateIncidentAsync(world.Employee));

        var status = await ProcessAsync(Mail(RequesterAddress, $"Otomatik yanıt: {number}",
            headers: new Dictionary<string, string> { [InboundMailRules.AutoSubmittedHeader] = "auto-replied" }));

        Assert.Equal(InboundMessageStatus.Dropped, status);
        Assert.Empty(await CommentsAsync(number));
        var list = await TicketWorld.ReadAsync(world.Admin, QueuePath);
        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Review_queue_is_for_admins_and_the_intake_team_only()
    {
        var world = await TicketWorld.CreateAsync(factory);
        await ProcessAsync(Mail(UnknownAddress, "Merhaba"));

        using var employee = await world.Employee.GetAsync(QueuePath);
        using var field = await world.Field.GetAsync(QueuePath);
        var desk = await TicketWorld.ReadAsync(world.Desk, QueuePath);
        var admin = await TicketWorld.ReadAsync(world.Admin, QueuePath);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (employee.StatusCode, field.StatusCode));
        Assert.Equal((1, 1), (desk.GetProperty("totalCount").GetInt32(), admin.GetProperty("totalCount").GetInt32()));
    }

    [Fact]
    public async Task Intake_staff_never_see_a_message_about_a_ticket_outside_their_scope_and_employees_in_the_team_get_nothing()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var ticketId = incident.GetProperty("id").GetGuid();
        await using (var db = factory.Database.CreateDbContext())
        {
            await db.Tickets.Where(t => t.Id == ticketId).ExecuteUpdateAsync(u => u.SetProperty(t => t.TeamId, world.FieldTeam.Id), Ct);
            db.TeamMemberships.Add(TeamMembership.Create(world.ServiceDesk.Id, world.EmployeeUser.Id, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        await ProcessAsync(Mail(OtherAddress, $"Ynt: {TicketWorld.NumberOf(incident)}"));
        var messageId = (await StoredAsync()).Id;

        var desk = await TicketWorld.ReadAsync(world.Desk, QueuePath);
        using var deskDetail = await world.Desk.GetAsync($"{QueuePath}/{messageId}");
        using var employee = await world.Employee.GetAsync(QueuePath);
        var admin = await TicketWorld.ReadAsync(world.Admin, QueuePath);

        Assert.Equal((0, HttpStatusCode.NotFound, HttpStatusCode.NotFound, 1),
            (desk.GetProperty("totalCount").GetInt32(), deskDetail.StatusCode, employee.StatusCode, admin.GetProperty("totalCount").GetInt32()));
    }

    [Fact]
    public async Task Attach_adds_an_internal_note_by_the_staff_member_and_closes_the_item()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var number = TicketWorld.NumberOf(await TicketWorld.CreateIncidentAsync(world.Employee));
        await ProcessAsync(Mail(UnknownAddress, "Ekran kırık", "Ekranım kırıldı."));
        var item = (await TicketWorld.ReadAsync(world.Desk, QueuePath)).GetProperty("items")[0];
        var id = item.GetProperty("id").GetGuid();
        var detail = await TicketWorld.ReadAsync(world.Desk, $"{QueuePath}/{id}");

        using var attach = await world.Desk.PostAsync($"{QueuePath}/{id}/attach", new { ticketNumber = number, version = detail.GetProperty("version").GetUInt32() });
        using var again = await world.Desk.PostAsync($"{QueuePath}/{id}/attach", new { ticketNumber = number, version = detail.GetProperty("version").GetUInt32() + 1 });

        Assert.Equal(HttpStatusCode.OK, attach.StatusCode);
        var attached = await world.Desk.ReadJsonAsync<JsonElement>(attach);
        Assert.Equal(("attached", number), (attached.GetProperty("status").GetString(), attached.GetProperty("ticketNumber").GetString()));
        var comment = Assert.Single(await CommentsAsync(number));
        Assert.Equal((Visibility.Internal, world.DeskUser.Id), (comment.Visibility, comment.AuthorId));
        Assert.Contains("Ekranım kırıldı.", comment.Body, StringComparison.Ordinal);
        Assert.Contains(UnknownAddress, comment.Body, StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.OK, again.StatusCode);
        var waiting = await TicketWorld.ReadAsync(world.Desk, QueuePath);
        Assert.Equal(0, waiting.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Attach_to_a_ticket_the_staff_member_cannot_work_is_not_found()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var number = TicketWorld.NumberOf(await TicketWorld.CreateIncidentAsync(world.Employee));
        await ProcessAsync(Mail(UnknownAddress, "Ekran kırık"));
        var id = (await TicketWorld.ReadAsync(world.Admin, QueuePath)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var version = (await TicketWorld.ReadAsync(world.Admin, $"{QueuePath}/{id}")).GetProperty("version").GetUInt32();

        using var missing = await world.Admin.PostAsync($"{QueuePath}/{id}/attach", new { ticketNumber = "INC-2026-999999", version });

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Empty(await CommentsAsync(number));
    }

    [Fact]
    public async Task Discard_needs_a_note_and_keeps_it()
    {
        var world = await TicketWorld.CreateAsync(factory);
        await ProcessAsync(Mail(UnknownAddress, "Reklam"));
        var id = (await TicketWorld.ReadAsync(world.Desk, QueuePath)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var version = (await TicketWorld.ReadAsync(world.Desk, $"{QueuePath}/{id}")).GetProperty("version").GetUInt32();

        using var empty = await world.Desk.PostAsync($"{QueuePath}/{id}/discard", new { note = "", version });
        using var discard = await world.Desk.PostAsync($"{QueuePath}/{id}/discard", new { note = "Reklam", version });

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.OK), (empty.StatusCode, discard.StatusCode));
        var stored = await StoredAsync();
        Assert.Equal((InboundMessageStatus.Discarded, "Reklam", world.DeskUser.Id), (stored.Status, stored.DiscardNote, stored.HandledById));
    }

    [Fact]
    public async Task Reader_does_nothing_while_off_and_files_unseen_messages_when_on()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var number = TicketWorld.NumberOf(incident);
        factory.InboundMailbox.Unseen.Add(Mail(RequesterAddress, $"Ynt: {number}", inReplyTo: await SentToAsync(incident, world.EmployeeUser.Id, RequesterAddress)));

        Assert.Equal(0, await ReadAsync());
        Assert.Single(factory.InboundMailbox.Unseen);

        await EnableAsync(world.Admin);
        Assert.Equal(1, await ReadAsync());
        Assert.Empty(factory.InboundMailbox.Unseen);
        Assert.Single(await CommentsAsync(number));
    }

    [Fact]
    public async Task Reader_throws_when_the_stored_password_cannot_be_read_so_the_job_heartbeat_shows_it()
    {
        var world = await TicketWorld.CreateAsync(factory);
        await EnableAsync(world.Admin);
        await using (var db = factory.Database.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE inbound_mail_settings SET password_protected = 'not-a-protected-value'", Ct);
        }

        factory.InboundMailbox.Unseen.Add(Mail(RequesterAddress, "Merhaba"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(ReadAsync);
        Assert.Equal(ReadInboundMailHandler.UnreadablePasswordMessage, error.Message);
        Assert.Single(factory.InboundMailbox.Unseen);
    }

    private async Task<int> ReadAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReadInboundMailHandler>().HandleAsync(Batch, Ct);
    }

    private static async Task EnableAsync(ApiClient admin)
    {
        const string SettingsPath = "/api/v1/admin/inbound-mail-settings";
        var version = (await TicketWorld.ReadAsync(admin, SettingsPath)).GetProperty("version").GetUInt32();
        using var save = await admin.PutAsync(SettingsPath, new { host = "imap.sirket.local", port = 993, security = "ssl_tls", userName = "destek@sirket.com", password = "gizli", folder = (string?)null, version });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        using var test = await admin.PostAsync($"{SettingsPath}/test");
        Assert.Equal(HttpStatusCode.OK, test.StatusCode);
        version = (await TicketWorld.ReadAsync(admin, SettingsPath)).GetProperty("version").GetUInt32();
        using var enable = await admin.PostAsync($"{SettingsPath}/enable", new { version });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
    }
}
