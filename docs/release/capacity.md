# Pilot capacity measurement

Run by `tools/load-pilot.sh` on 2026-12-05 23:08 +0300 at commit `a4eea6ec`. Backlog spec D (`docs/superpowers/specs/2026-11-28-backlog-operations.md`).

- Target: local Release API and Worker, database `proteosm_pilot`, all on one machine (no network, no browser rendering).
- Machine: Apple M1, 8 logical cores, 16 GiB RAM, macOS 26.7.
- Data before the run: 2002 tickets, 500 assets, 0 mail items (outbox events and mails) waiting to be sent.
- Assumed pilot: 100 users (owner decision 2026-12-04; the real headcount replaces it on the target server). 15% act as IT staff, 85% as employees.
- Each virtual user repeats one operation, then waits 1–4 s. Each level runs 60 s. Seeded accounts are shared, so several virtual users can sign in as the same person.
- Times are wall-clock milliseconds from request to the last byte of the body. Errors count every answer of 400 or more.
- Pass criteria: p95 at or under 500 ms for every operation and no 5xx at any level. Result: **failed** (0 operations over the limit, 4 5xx).

## Load levels

| Level | Virtual users | Requests | Requests/s | 5xx | 4xx | Excel export during the level (ms) | API memory peak (MiB) | Worker memory peak (MiB) | DB connections peak |
|---|---|---|---|---|---|---|---|---|---|
| 1x | 100 | 2258 | 37.6 | 0 | 0 | 416 (HTTP 200) | 329 | 186 | 21 |
| 2x | 200 | 4444 | 74.1 | 0 | 0 | 166 (HTTP 200) | 238 | 134 | 28 |
| 5x | 500 | 11216 | 186.9 | 4 | 0 | 97 (HTTP 200) | 294 | 134 | 81 |

## Operations per level

| Level | Operation | Requests | p50 (ms) | p95 (ms) | Errors |
|---|---|---|---|---|---|
| 1x | Employee: create incident | 204 | 17 | 52 | 0 |
| 1x | Employee: knowledge search | 323 | 5 | 11 | 0 |
| 1x | Employee: my tickets | 724 | 8 | 19 | 0 |
| 1x | Employee: public comment | 337 | 9 | 30 | 0 |
| 1x | Employee: ticket detail | 334 | 9 | 27 | 0 |
| 1x | IT: central search | 72 | 12 | 84 | 0 |
| 1x | IT: internal comment | 27 | 9 | 20 | 0 |
| 1x | IT: ticket detail | 31 | 11 | 24 | 0 |
| 1x | IT: ticket list | 85 | 10 | 18 | 0 |
| 1x | IT: workspace queue | 121 | 10 | 20 | 0 |
| 2x | Employee: create incident | 423 | 18 | 34 | 0 |
| 2x | Employee: knowledge search | 582 | 6 | 12 | 0 |
| 2x | Employee: my tickets | 1381 | 10 | 20 | 0 |
| 2x | Employee: public comment | 690 | 11 | 23 | 0 |
| 2x | Employee: ticket detail | 749 | 10 | 25 | 0 |
| 2x | IT: central search | 139 | 13 | 26 | 0 |
| 2x | IT: internal comment | 38 | 10 | 21 | 0 |
| 2x | IT: ticket detail | 62 | 12 | 22 | 0 |
| 2x | IT: ticket list | 177 | 12 | 28 | 0 |
| 2x | IT: workspace queue | 203 | 11 | 25 | 0 |
| 5x | Employee: create incident | 1053 | 12 | 404 | 0 |
| 5x | Employee: knowledge search | 1442 | 3 | 68 | 0 |
| 5x | Employee: my tickets | 3482 | 6 | 118 | 2 (500) |
| 5x | Employee: public comment | 1847 | 6 | 23 | 1 (500) |
| 5x | Employee: ticket detail | 1776 | 6 | 41 | 1 (500) |
| 5x | IT: central search | 352 | 9 | 75 | 0 |
| 5x | IT: internal comment | 132 | 6 | 15 | 0 |
| 5x | IT: ticket detail | 164 | 8 | 67 | 0 |
| 5x | IT: ticket list | 439 | 8 | 100 | 0 |
| 5x | IT: workspace queue | 529 | 7 | 109 | 0 |

## Checks

- Burst: 50 employees created an incident at the same moment; 0 failed; 50 distinct numbers; 0 tickets without exactly two SLA instances.
- Mail backlog: 5633 items waiting after the load (2149 outbox events, each one mail per recipient, and 3484 mails); drained: no after 603 s, 1848 still waiting (timeout 600 s, production job intervals); 11830 mail files written; 0 deliveries failed; 0 duplicate deliveries per event and recipient.
- Mail send rate while draining: about 945 mails per minute, 9500 mail files in 603 s (EmailSender batch and interval from `backend/src/ProteoSM.Worker/appsettings.json`; ceiling: batch x 10 batches per run).
- Tickets: 2002 before, 3732 after the run.

## Not covered yet

- The real target server and the real headcount (re-run there; spec D).
- ExportRunner with 100,000 rows and a CSV commit of 5,000 rows during load (`tools/perf-measure.sh` times them alone).
- The SLA monitor cycle time with a large open set.
