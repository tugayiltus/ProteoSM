# Plan: Inbound mail (backlog item 8)

Spec: `docs/superpowers/specs/2026-11-28-backlog-inbound-mail.md` (owner decisions 2026-12-04: IMAP only, replies go to the matching ticket, unmatched mail never creates a ticket and goes to review, the default intake team staffs the review queue). ADR-0056.

## Rulings (small open points decided during design)

- One settings row `inbound_mail_settings` (server, port, SSL/TLS or STARTTLS, user name, protected password, folder, enabled). No plain IMAP: a login always needs encryption. The password is protected like the SMTP password (ADR-0045) and a new server or login needs it again.
- "Kullanıma al" needs a passing connection test of the current values (same fingerprint rule as outgoing mail). A failed test never turns off a running reader.
- The server host passes the same target check as SMTP (`SmtpTargetPolicy`, cloud metadata addresses refused).
- The reader reads unseen messages of the folder, at most one batch per run, and marks each one seen only after its row is saved (at-least-once). The duplicate key is the `Message-ID`; without one, `uid:<uidvalidity>:<uid>`. A duplicate is only marked seen.
- One Worker instance runs the reader (ADR-0014 deploy). Two readers at once stay harmless: the unique key keeps one row.
- Dropped without a row in review: auto replies and bounces (`Auto-Submitted` not `no`, `X-Autoreply`, `X-Autorespond`, `Precedence: bulk/junk/list`, `List-Id`, empty `Return-Path`, sender `mailer-daemon`/`postmaster`). They get a row with status `dropped` so they are counted, never shown in the queue.
- Suspicious: an `Authentication-Results` header that reports `spf=fail`, `dkim=fail` or `dmarc=fail`. No header, or a pass/none/softfail, is not suspicious (most relays add nothing).
- Matching: the ticket number in the subject first, else `In-Reply-To`/`References` against the `Message-ID` of the app's outgoing mail. Outgoing mail now gets the `Message-ID` `<delivery id>@proteosm.mail` (`OutgoingMessageId`), so the delivery id is read back from the header and no new column is needed (ruling 2026-12-04, replaces `email_deliveries.message_id`).
- Security review (2026-12-04): a From address is easy to forge, so only a reply whose `In-Reply-To`/`References` names an outgoing mail sent to that same user becomes a public comment. The ticket number in the subject alone sends the mail to review with reason `not_verified` (the ticket is linked, staff attach it as an internal note). Residual risk: someone who reads the requester's mail can reply as them; DMARC checking is not done.
- Review queue scope: only active admins, and active IT staff in the default intake team. IT staff see a message only when it has no ticket or its ticket is in their ticket scope; admins see all.
- A match adds a public comment only when the sender is the ticket's requester and the ticket is open. A completed, closed or cancelled ticket goes to review with reason `ticket_closed`.
- The comment body is the text part (HTML stripped when there is no text part), quoted history cut at the first quote marker (`>` lines, `On … wrote:`, `… tarihinde … yazdı:`, `-----Original Message-----`, `From:` header block). The original text stays on the row for review; employees never see it.
- Attachments are not taken in v1: the row keeps their count and the comment gets no file. The review page shows the count.
- Review queue actions: "Kayda ekle" (by ticket number, adds an internal note by the acting staff member with sender and text) and "Reddet" (with a reason). No "create ticket" action: staff use the normal form (owner rule: mail never creates a ticket).
- Who works the queue: admins and members of the default intake team. Others get 404.
- Size cap: a message over 1 MB is not parsed; it goes to review with reason `too_large` and no body.
- The review queue lives in the user app at `/inbound-mail`; the settings in `/admin/inbound-mail`.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | Domain `InboundMailSettings`, `InboundMessage`, `InboundMailRules` (auto reply, suspicious, ticket number, quote cut) | domain tests green; red-proof on the auto-reply and quote rules | done |
| 2 | Outgoing `Message-ID` on `EmailDelivery` + MIME | delivery tests green | done |
| 3 | EF config + migration `InboundMail` | `tools/add-migration.sh InboundMail`; integration tests run on it | done |
| 4 | Application: settings handlers, `ProcessInboundMailHandler`, `ReadInboundMailHandler`, review queue handlers | integration tests cover acceptance 1–5, 7; red-proof on requester and duplicate checks | done |
| 5 | Infrastructure IMAP mailbox + tester; Worker `InboundMailReaderJob` | build; reader test with a fake mailbox: off does nothing, on files messages, unreadable password throws so the heartbeat shows it (acceptance 6) | done |
| 6 | Endpoints, error codes, audit actions, Turkish texts, `tools/gen-api-types.sh` | `TranslationCoverageTests` green; exit 0 | done |
| 7 | Frontend: admin settings page, review queue page, nav | vitest; red-proof | done (`44cc39c5`; 4 guards broken, 4 tests red) |
| 8 | Gates | `tools/lint.sh` exit 0; focused tests | done |
| 9 | Phase end | full `tools/test.sh`, `tools/e2e.sh`, `tools/ui-qa.sh` | pending (phase end) |
