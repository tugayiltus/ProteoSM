# Pilot capacity measurement

Run by `tools/load-pilot.sh` on 2026-12-04 11:56 +0300 at commit `1d284789`. Backlog spec D (`docs/superpowers/specs/2026-11-28-backlog-operations.md`).

- Target: local Release API and Worker, database `proteosm_pilot`, all on one machine (no network, no browser rendering).
- Machine: Apple M1, 8 logical cores, 16 GiB RAM, macOS 26.7.
- Data before the run: 2000 tickets, 500 assets, 0 mails waiting to be sent.
- Assumed pilot: 100 users (owner decision 2026-12-04; the real headcount replaces it on the target server). 15% act as IT staff, 85% as employees.
- Each virtual user repeats one operation, then waits 1–4 s. Each level runs 60 s. Seeded accounts are shared, so several virtual users can sign in as the same person.
- Times are wall-clock milliseconds from request to the last byte of the body. Errors count every answer of 400 or more.
- Pass criteria: p95 at or under 500 ms for every operation and no 5xx at any level. Result: **passed** (0 operations over the limit, 0 5xx).

## Load levels

| Level | Virtual users | Requests | Requests/s | 5xx | 4xx | Excel export during the level (ms) | API memory peak (MiB) | Worker memory peak (MiB) | DB connections peak |
|---|---|---|---|---|---|---|---|---|---|
| 1x | 100 | 2252 | 37.5 | 0 | 0 | 408 (HTTP 200) | 350 | 222 | 18 |
| 2x | 200 | 4442 | 74.0 | 0 | 0 | 137 (HTTP 200) | 351 | 223 | 23 |
| 5x | 500 | 11179 | 186.3 | 0 | 0 | 90 (HTTP 200) | 428 | 221 | 54 |

## Operations per level

| Level | Operation | Requests | p50 (ms) | p95 (ms) | Errors |
|---|---|---|---|---|---|
| 1x | Employee: create incident | 202 | 19 | 35 | 0 |
| 1x | Employee: knowledge search | 308 | 5 | 11 | 0 |
| 1x | Employee: my tickets | 713 | 9 | 17 | 0 |
| 1x | Employee: public comment | 364 | 9 | 17 | 0 |
| 1x | Employee: ticket detail | 331 | 9 | 16 | 0 |
| 1x | IT: central search | 74 | 13 | 39 | 0 |
| 1x | IT: internal comment | 30 | 10 | 22 | 0 |
| 1x | IT: ticket detail | 39 | 11 | 26 | 0 |
| 1x | IT: ticket list | 80 | 11 | 17 | 0 |
| 1x | IT: workspace queue | 111 | 11 | 17 | 0 |
| 2x | Employee: create incident | 411 | 16 | 28 | 0 |
| 2x | Employee: knowledge search | 571 | 4 | 12 | 0 |
| 2x | Employee: my tickets | 1398 | 8 | 16 | 0 |
| 2x | Employee: public comment | 662 | 9 | 17 | 0 |
| 2x | Employee: ticket detail | 746 | 8 | 15 | 0 |
| 2x | IT: central search | 152 | 11 | 19 | 0 |
| 2x | IT: internal comment | 44 | 9 | 12 | 0 |
| 2x | IT: ticket detail | 77 | 10 | 34 | 0 |
| 2x | IT: ticket list | 150 | 10 | 18 | 0 |
| 2x | IT: workspace queue | 231 | 9 | 19 | 0 |
| 5x | Employee: create incident | 1012 | 12 | 69 | 0 |
| 5x | Employee: knowledge search | 1567 | 3 | 27 | 0 |
| 5x | Employee: my tickets | 3496 | 6 | 43 | 0 |
| 5x | Employee: public comment | 1751 | 6 | 52 | 0 |
| 5x | Employee: ticket detail | 1738 | 6 | 70 | 0 |
| 5x | IT: central search | 323 | 8 | 53 | 0 |
| 5x | IT: internal comment | 121 | 6 | 98 | 0 |
| 5x | IT: ticket detail | 174 | 8 | 72 | 0 |
| 5x | IT: ticket list | 488 | 7 | 68 | 0 |
| 5x | IT: workspace queue | 509 | 7 | 33 | 0 |

## Checks

- Burst: 50 employees created an incident at the same moment; 0 failed; 50 distinct numbers; 0 tickets without exactly two SLA instances.
- Mail backlog: 6343 mails waiting after the load; drained: no after 604 s, 5970 still waiting (timeout 600 s, production job intervals); 12000 mail files written; 0 deliveries failed; 0 duplicate deliveries per event and recipient.
- Mail send rate while draining: about 1192 mails per minute (EmailSender batch and interval from `backend/src/ProteoSM.Worker/appsettings.json`).
- Tickets: 2000 before, 3675 after the run.

## Not covered yet

- The real target server and the real headcount (re-run there; spec D).
- ExportRunner with 100,000 rows and a CSV commit of 5,000 rows during load (`tools/perf-measure.sh` times them alone).
- The SLA monitor cycle time with a large open set.
