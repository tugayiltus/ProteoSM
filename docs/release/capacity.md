# Pilot capacity measurement

Run by `tools/load-pilot.sh` on 2026-12-04 07:46 +0300 at commit `780ecd0a`. Backlog spec D (`docs/superpowers/specs/2026-11-28-backlog-operations.md`).

- Target: local Release API and Worker, database `proteosm_pilot`, all on one machine (no network, no browser rendering).
- Machine: Apple M1, 8 logical cores, 16 GiB RAM, macOS 26.7.
- Data before the run: 3710 tickets, 500 assets, 7676 mails waiting to be sent.
- Assumed pilot: 100 users (owner decision 2026-12-04; the real headcount replaces it on the target server). 15% act as IT staff, 85% as employees.
- Each virtual user repeats one operation, then waits 1–4 s. Each level runs 60 s. Seeded accounts are shared, so several virtual users can sign in as the same person.
- Times are wall-clock milliseconds from request to the last byte of the body. Errors count every answer of 400 or more.
- Pass criteria are not set yet: Tugay decides them with these first results.

## Load levels

| Level | Virtual users | Requests | Requests/s | 5xx | 4xx | Excel export during the level (ms) | API memory peak (MiB) | Worker memory peak (MiB) | DB connections peak |
|---|---|---|---|---|---|---|---|---|---|
| 1x | 100 | 2229 | 37.1 | 0 | 0 | 389 (HTTP 200) | 346 | 212 | 18 |
| 2x | 200 | 4457 | 74.3 | 0 | 0 | 141 (HTTP 200) | 355 | 212 | 18 |
| 5x | 500 | 11299 | 188.3 | 0 | 0 | 96 (HTTP 200) | 419 | 212 | 64 |

## Operations per level

| Level | Operation | Requests | p50 (ms) | p95 (ms) | Errors |
|---|---|---|---|---|---|
| 1x | Employee: create incident | 201 | 18 | 29 | 0 |
| 1x | Employee: knowledge search | 269 | 5 | 10 | 0 |
| 1x | Employee: my tickets | 722 | 9 | 15 | 0 |
| 1x | Employee: public comment | 353 | 10 | 16 | 0 |
| 1x | Employee: ticket detail | 359 | 10 | 15 | 0 |
| 1x | IT: central search | 71 | 12 | 22 | 0 |
| 1x | IT: internal comment | 21 | 10 | 16 | 0 |
| 1x | IT: ticket detail | 35 | 11 | 23 | 0 |
| 1x | IT: ticket list | 81 | 12 | 18 | 0 |
| 1x | IT: workspace queue | 117 | 12 | 18 | 0 |
| 2x | Employee: create incident | 391 | 17 | 24 | 0 |
| 2x | Employee: knowledge search | 621 | 5 | 9 | 0 |
| 2x | Employee: my tickets | 1404 | 8 | 14 | 0 |
| 2x | Employee: public comment | 701 | 9 | 15 | 0 |
| 2x | Employee: ticket detail | 698 | 9 | 14 | 0 |
| 2x | IT: central search | 138 | 12 | 18 | 0 |
| 2x | IT: internal comment | 40 | 9 | 12 | 0 |
| 2x | IT: ticket detail | 67 | 11 | 15 | 0 |
| 2x | IT: ticket list | 187 | 12 | 18 | 0 |
| 2x | IT: workspace queue | 210 | 11 | 17 | 0 |
| 5x | Employee: create incident | 1026 | 11 | 17 | 0 |
| 5x | Employee: knowledge search | 1493 | 3 | 5 | 0 |
| 5x | Employee: my tickets | 3560 | 5 | 9 | 0 |
| 5x | Employee: public comment | 1810 | 6 | 9 | 0 |
| 5x | Employee: ticket detail | 1786 | 6 | 9 | 0 |
| 5x | IT: central search | 354 | 8 | 13 | 0 |
| 5x | IT: internal comment | 111 | 6 | 9 | 0 |
| 5x | IT: ticket detail | 171 | 7 | 11 | 0 |
| 5x | IT: ticket list | 457 | 8 | 11 | 0 |
| 5x | IT: workspace queue | 531 | 7 | 12 | 0 |

## Checks

- Burst: 50 employees created an incident at the same moment; 0 failed; 50 distinct numbers; 0 tickets without exactly two SLA instances.
- Mail backlog: 11951 mails waiting after the load; drained: no after 604 s, 12053 still waiting (timeout 600 s, production job intervals); 1350 mail files written; 0 deliveries failed; 0 duplicate deliveries per event and recipient.
- Mail send rate while draining: about 134 mails per minute (EmailSender batch and interval from `backend/src/ProteoSM.Worker/appsettings.json`).
- Tickets: 3710 before, 5378 after the run.

## Not covered yet

- The real target server and the real headcount (re-run there; spec D).
- ExportRunner with 100,000 rows and a CSV commit of 5,000 rows during load (`tools/perf-measure.sh` times them alone).
- The SLA monitor cycle time with a large open set.
