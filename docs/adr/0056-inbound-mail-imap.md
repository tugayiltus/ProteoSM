# ADR-0056: Inbound Mail Replies over IMAP with a Review Queue

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

Requesters reply to ticket notification mails. Before this change the replies went to a mailbox nobody watched,
and IT staff copied them into tickets by hand. The product needs to read these replies, add them to the right
ticket, and keep unknown or doubtful mail away from tickets. A sender address in a mail header is easy to forge,
so the matching must not trust it alone. Commits `7a1ae996` (reader, queue, settings) and `01efcfae`
(Message-ID verification, queue scope), frontend in `44cc39c5`.

## Decision

- The Worker job `InboundMailReader` reads one shared mailbox over IMAP (SSL/TLS or STARTTLS only). An admin
  sets host, port, user, password and folder on `/admin/inbound-mail`; the reader runs only after a passing
  connection test, like the outgoing mail settings. The password is encrypted at rest and never returned.
- Every outgoing notification mail carries a `Message-ID` that encodes its email delivery id. A reply is matched
  to a ticket only when `In-Reply-To` or `References` names a delivery sent to the same user who now sends the
  reply. A ticket number in the subject alone finds the ticket but does not verify the sender: such mail goes to
  review with reason `not_verified`.
- A verified reply from the requester of an open ticket becomes a public comment, with the quoted history cut.
  Everything else (unknown sender, no ticket, not the requester, closed ticket, auto-reply, too large, empty,
  suspicious, not verified) goes to the review queue at `/inbound-mail`. No mail ever creates a ticket.
- The review queue belongs to admins and active IT staff in the default intake team. Staff see only messages
  without a ticket or about tickets inside their `TicketScope`; others get "not found". A reviewer attaches a
  message to a ticket (as an internal note) or discards it with a note.
- Each message is stored once per `Message-ID`, so a re-read of the mailbox adds nothing twice.

## Alternatives Considered

### Alternative 1: Microsoft Graph or Gmail API
- **Pros**: Push notifications, modern OAuth, no IMAP password.
- **Cons**: One adapter per provider, app registration in each tenant, more setup for a small team.
- **Why not**: IMAP works with every provider the target customers use; Graph can be added later behind the
  same port.

### Alternative 2: Create a new ticket from unmatched mail
- **Pros**: Mail becomes a full intake channel; nothing waits for a person.
- **Cons**: Spam and auto-replies become tickets; forged senders can open tickets in another user's name.
- **Why not**: The owner chose "replies only, unmatched to review" for the first version.

### Alternative 3: Match by subject number and sender address only
- **Pros**: Simple; works for replies from mail clients that drop `In-Reply-To`.
- **Cons**: Anybody who knows a ticket number and the requester's address can write into the ticket.
- **Why not**: Found in the security review; the subject match now only suggests the ticket in the review queue.

## Consequences

### Positive
- Replies reach tickets without copy and paste, and the requester sees them as normal comments.
- Doubtful mail never changes a ticket without a person looking at it.

### Negative
- Replies from clients that drop `In-Reply-To` and `References` always need a reviewer.
- The mailbox address and its credentials must be set before go-live (open item for the owner).

### Risks
- Someone who can read the requester's mailbox can reply as them; the product does no DMARC/DKIM check.
- A mailbox provider that turns off IMAP or password login stops the reader; the system page shows the job as
  failing and links to the settings page.
