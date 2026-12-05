# Pilot capacity measurement

Run by `tools/load-pilot.sh` on 2026-12-05 23:54 +0300 at commit `d9a71c86`. Backlog spec D (`docs/superpowers/specs/2026-11-28-backlog-operations.md`).

- Target: local Release API and Worker, database `proteosm_pilot`, all on one machine (no network, no browser rendering).
- Machine: Apple M1, 8 logical cores, 16 GiB RAM, macOS 26.7.
- Data before the run: 3732 tickets, 500 assets, 1848 mail items (outbox events and mails) waiting to be sent.
- Assumed pilot: 100 users (owner decision 2026-12-04; the real headcount replaces it on the target server). 15% act as IT staff, 85% as employees.
- Each virtual user repeats one operation, then waits 1–4 s. Each level runs 60 s. Seeded accounts are shared, so several virtual users can sign in as the same person.
- Times are wall-clock milliseconds from request to the last byte of the body. Errors count every answer of 400 or more.
- Pass criteria: p95 at or under 500 ms for every operation and no 5xx at any level. Result: **passed** (0 operations over the limit, 0 5xx).

## Load levels

| Level | Virtual users | Requests | Requests/s | 5xx | 4xx | Excel export during the level (ms) | API memory peak (MiB) | Worker memory peak (MiB) | DB connections peak |
|---|---|---|---|---|---|---|---|---|---|
| 1x | 100 | 2195 | 36.6 | 0 | 0 | 425 (HTTP 200) | 312 | 200 | 20 |
| 2x | 200 | 4439 | 74.0 | 0 | 0 | 150 (HTTP 200) | 318 | 181 | 20 |
| 5x | 500 | 11213 | 186.9 | 0 | 0 | 79 (HTTP 200) | 364 | 179 | 20 |

## Operations per level

| Level | Operation | Requests | p50 (ms) | p95 (ms) | Errors |
|---|---|---|---|---|---|
| 1x | Employee: create incident | 175 | 18 | 27 | 0 |
| 1x | Employee: knowledge search | 296 | 5 | 9 | 0 |
| 1x | Employee: my tickets | 730 | 9 | 15 | 0 |
| 1x | Employee: public comment | 334 | 10 | 17 | 0 |
| 1x | Employee: ticket detail | 337 | 10 | 16 | 0 |
| 1x | IT: central search | 67 | 13 | 23 | 0 |
| 1x | IT: internal comment | 26 | 9 | 18 | 0 |
| 1x | IT: ticket detail | 25 | 12 | 20 | 0 |
| 1x | IT: ticket list | 74 | 12 | 21 | 0 |
| 1x | IT: workspace queue | 131 | 10 | 19 | 0 |
| 2x | Employee: create incident | 378 | 16 | 24 | 0 |
| 2x | Employee: knowledge search | 615 | 4 | 9 | 0 |
| 2x | Employee: my tickets | 1383 | 8 | 13 | 0 |
| 2x | Employee: public comment | 699 | 9 | 14 | 0 |
| 2x | Employee: ticket detail | 715 | 8 | 14 | 0 |
| 2x | IT: central search | 145 | 11 | 17 | 0 |
| 2x | IT: internal comment | 39 | 9 | 14 | 0 |
| 2x | IT: ticket detail | 73 | 9 | 16 | 0 |
| 2x | IT: ticket list | 166 | 10 | 17 | 0 |
| 2x | IT: workspace queue | 226 | 10 | 17 | 0 |
| 5x | Employee: create incident | 952 | 11 | 16 | 0 |
| 5x | Employee: knowledge search | 1582 | 3 | 5 | 0 |
| 5x | Employee: my tickets | 3533 | 5 | 8 | 0 |
| 5x | Employee: public comment | 1773 | 6 | 9 | 0 |
| 5x | Employee: ticket detail | 1789 | 5 | 8 | 0 |
| 5x | IT: central search | 377 | 8 | 12 | 0 |
| 5x | IT: internal comment | 97 | 5 | 8 | 0 |
| 5x | IT: ticket detail | 155 | 6 | 9 | 0 |
| 5x | IT: ticket list | 470 | 7 | 12 | 0 |
| 5x | IT: workspace queue | 485 | 7 | 11 | 0 |

## Checks

- Burst: 50 employees created an incident at the same moment; 0 failed; 50 distinct numbers; 0 tickets without exactly two SLA instances.
- Mail backlog: 9854 items waiting after the load (1961 outbox events, each one mail per recipient, and 7893 mails); drained: no after 604 s, 6659 still waiting (timeout 600 s, production job intervals); 13000 mail files written; 0 deliveries failed; 0 duplicate deliveries per event and recipient.
- Mail send rate while draining: about 943 mails per minute, 9500 mail files in 604 s (EmailSender batch and interval from `backend/src/ProteoSM.Worker/appsettings.json`; ceiling: batch x 10 batches per run).
- Tickets: 3732 before, 5287 after the run.

## Not covered yet

- The real target server and the real headcount (re-run there; spec D).
- ExportRunner with 100,000 rows and a CSV commit of 5,000 rows during load (`tools/perf-measure.sh` times them alone).
- The SLA monitor cycle time with a large open set.
