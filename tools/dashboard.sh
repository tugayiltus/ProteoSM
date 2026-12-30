#!/usr/bin/env bash
# Project dashboard: plan progress, heavy scripts running now (in any project next to this one), services, git state.
# Renders .superpowers/dashboard/index.html (git-ignored) and opens it in the browser.
#   tools/dashboard.sh           render once and open
#   tools/dashboard.sh --start   render every few seconds in the background and open once
#   tools/dashboard.sh --stop    stop the background renderer unless a Claude session is still open in this project;
#                                the renderer ends by itself after the last session
#   tools/dashboard.sh --force-stop  stop the background renderer now
#   tools/dashboard.sh --loop    the background renderer itself (started by --start)
#   tools/dashboard.sh --render  render once, do not open
# Inputs: .superpowers/dashboard/status.json (headline, phases, waiting; written by hand), the process list, git, colima,
#         the health address of the API and ~/.claude/usage/limits.json.
set -euo pipefail

cd "$(dirname "$0")/.."
readonly ROOT="$PWD"
readonly OUT_DIR="$ROOT/.superpowers/dashboard"
readonly OUT_FILE="$OUT_DIR/index.html"
readonly PID_FILE="$OUT_DIR/renderer.pid"
readonly RENDER_INTERVAL_SECONDS=10
readonly API_HEALTH_URL="http://localhost:5311/api/v1/health"
readonly WEB_URL="http://proteosm.localhost:5310"
readonly HTTP_TIMEOUT_SECONDS=2

mkdir -p "$OUT_DIR"

http_state() {
  if curl -fsS -o /dev/null -m "$HTTP_TIMEOUT_SECONDS" "$1" 2>/dev/null; then echo "açık"; else echo "kapalı"; fi
}

render() {
  local colima_state="kapalı" containers=0
  if colima status >/dev/null 2>&1; then
    colima_state="açık"
    containers=$(docker ps -q 2>/dev/null | wc -l | tr -d ' ')
  fi
  local ahead uncommitted
  ahead=$(git rev-list --count master..HEAD 2>/dev/null || echo 0)
  uncommitted=$(git status --porcelain 2>/dev/null | wc -l | tr -d ' ')

  export ROOT OUT_FILE
  API_STATE="$(http_state "$API_HEALTH_URL")" WEB_STATE="$(http_state "$WEB_URL")" \
  COLIMA_STATE="$colima_state" CONTAINERS="$containers" AHEAD="$ahead" UNCOMMITTED="$uncommitted" \
  BRANCH="$(git branch --show-current)" COMMITS="$(git log -8 --format='%h%x09%cr%x09%s')" \
  REFRESH="$RENDER_INTERVAL_SECONDS" python3 - <<'PY'
import html, json, os, re, subprocess, time, datetime

root = os.environ["ROOT"]
dash = os.path.join(root, ".superpowers", "dashboard")
now = time.time()

def load(path, default):
    try:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return default

status = load(os.path.join(dash, "status.json"), {"phases": [], "waiting": []})

# Scripts of tools/ that load the computer. Two of them at once make the tests time out, so other projects are shown too.
HEAVY = {"build", "test", "lint", "e2e", "ui-qa", "docker-build", "deploy", "directory-contract-test", "rollback-drill",
         "restore-drill", "offsite-drill", "load-pilot", "perf-measure", "verify"}
SCRIPT = re.compile(r"^(?:\S*/)?(?:ba|z)?sh (?:\S*/)?tools/([\w-]+)\.sh\b")

def run(*args):
    return subprocess.run(args, capture_output=True, text=True, check=False).stdout

def seconds(etime):
    days, _, clock = etime.rpartition("-")
    total = 0
    for part in clock.split(":"):
        total = total * 60 + int(part)
    return total + int(days or 0) * 86400

procs = {}
for line in run("ps", "-Ao", "pid=,ppid=,etime=,command=").splitlines():
    pid, ppid, etime, command = line.split(None, 3)
    match = SCRIPT.match(command)
    procs[pid] = {"ppid": ppid, "seconds": seconds(etime), "script": match.group(1) if match and match.group(1) in HEAVY else None}

def outer(pid):
    """The heavy script that started this one, through any processes in between."""
    parent = procs[pid]["ppid"]
    while parent in procs and parent != "0":
        if procs[parent]["script"]:
            return parent
        parent = procs[parent]["ppid"]
    return None

jobs = {pid: {**p, "stage": None} for pid, p in procs.items() if p["script"] and outer(pid) is None}
for pid, p in procs.items():
    top = outer(pid) if p["script"] else None
    while top and outer(top):
        top = outer(top)
    if top and p["script"] != jobs[top]["script"]:
        jobs[top]["stage"] = p["script"]
for pid, job in jobs.items():
    cwd = next((l[1:] for l in run("lsof", "-a", "-p", pid, "-d", "cwd", "-Fn").splitlines() if l.startswith("n")), "")
    job["project"] = os.path.basename(cwd) or "?"
    job["own"] = cwd == root
job_list = sorted(jobs.values(), key=lambda j: (not j["own"], -j["seconds"]))

def step_pct(step):
    if step["status"] == "done":
        return 100
    if step["status"] == "running":
        return 50
    return 0

def phase_pct(phase):
    steps = phase.get("steps", [])
    return round(sum(step_pct(s) for s in steps) / len(steps)) if steps else 0

phases = status.get("phases", [])
overall = round(sum(phase_pct(p) for p in phases) / len(phases)) if phases else 0
e = html.escape

def ring(pct, size=64, stroke=7, color="var(--accent)"):
    r = (size - stroke) / 2
    c = 2 * 3.14159 * r
    off = c * (1 - pct / 100)
    return (f'<svg class="ring" width="{size}" height="{size}" viewBox="0 0 {size} {size}">'
            f'<circle cx="{size/2}" cy="{size/2}" r="{r}" stroke="var(--track)" stroke-width="{stroke}" fill="none"/>'
            f'<circle cx="{size/2}" cy="{size/2}" r="{r}" stroke="{color}" stroke-width="{stroke}" fill="none" '
            f'stroke-linecap="round" stroke-dasharray="{c:.1f}" stroke-dashoffset="{off:.1f}" '
            f'transform="rotate(-90 {size/2} {size/2})"/>'
            f'<text x="50%" y="50%" dominant-baseline="central" text-anchor="middle">{pct}%</text></svg>')

def split_row(name, pct, steps):
    """One row of the completion panel: remaining first, then completed."""
    done = sum(s["status"] == "done" for s in steps)
    return (f'<div class="split"><span>{e(name)}</span><div class="bar"><span style="width:{pct}%"></span></div>'
            f'<b>Kalan %{100 - pct} – Tamamlanan %{pct}</b><small>{len(steps) - done} – {done} adım</small></div>')

all_steps = [s for p in phases for s in p.get("steps", [])]
split_html = split_row("Proje geneli", overall, all_steps) + "".join(
    split_row(p["name"], phase_pct(p), p.get("steps", [])) for p in phases)

STEP_ICON = {"done": "✓", "running": "●", "pending": "○"}
phase_html = []
for ph in phases:
    pct = phase_pct(ph)
    state = "done" if pct == 100 else ("active" if pct > 0 else "idle")
    steps = "".join(
        f'<li class="step {s["status"]}"><span class="dot">{STEP_ICON.get(s["status"], "○")}</span>'
        f'<span>{e(s["name"])}</span>'
        + (f'<span class="mini">{step_pct(s)}%</span>' if s["status"] == "running" else "")
        + "</li>" for s in ph.get("steps", []))
    phase_html.append(
        f'<article class="phase {state}"><header>{ring(pct, 56, 6)}<div><h3>{e(ph["name"])}</h3>'
        f'<p>{e(ph.get("summary", ""))}</p></div></header><ul>{steps}</ul></article>')

job_html = "".join(
    f'<article class="agent live"><div class="agent-top"><h4>{e(j["project"])} · tools/{e(j["script"])}.sh</h4>'
    f'<span class="badge live">çalışıyor</span></div><div class="agent-pct">{j["seconds"] // 60} dk</div>'
    f'<div class="bar indeterminate"><span></span></div>'
    f'<div class="meta">{"şu an: " + e(j["stage"]) if j["stage"] else "&nbsp;"}</div></article>' for j in job_list)
if not job_list:
    job_html = '<p class="empty">Şu an çalışan ağır iş yok.</p>'
elif len(job_list) > 1:
    job_html = '<p class="alert">Aynı anda birden çok ağır iş çalışıyor; testler zaman aşımına düşebilir.</p>' + job_html

commit_html = "".join(
    f'<li><code>{e(c.split(chr(9))[0])}</code><span>{e(c.split(chr(9))[2])}</span><time>{e(c.split(chr(9))[1])}</time></li>'
    for c in os.environ["COMMITS"].splitlines() if c.count("\t") >= 2)
waiting_html = "".join(f"<li>{e(w)}</li>" for w in status.get("waiting", []))

limits = load(os.path.expanduser("~/.claude/usage/limits.json"), {})
def usage(key, label):
    d = limits.get(key) or {}
    if "used_percentage" not in d:
        return f'<div class="usage"><span>{label}</span><b>?</b></div>'
    pct = d["used_percentage"]
    reset = datetime.datetime.fromtimestamp(d.get("resets_at", now)).strftime("%d.%m %H:%M")
    tone = "warn" if pct >= 80 else ""
    return (f'<div class="usage {tone}"><span>{label}</span><div class="bar small"><span style="width:{pct}%"></span></div>'
            f'<b>%{pct}</b><small>sıfırlanma {reset}</small></div>')

page = f"""<!DOCTYPE html>
<html lang="tr"><head><meta charset="utf-8"><meta http-equiv="refresh" content="{os.environ['REFRESH']}">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>ProteoSM · Proje durumu</title>
<style>
:root {{ --bg:#f4f6fb; --card:#ffffff; --ink:#1d2433; --muted:#6b7488; --line:#e6e9f2; --track:#e9edf5;
  --accent:#4f6bed; --accent2:#8a5cf6; --ok:#1f9d6b; --warn:#e08a1e; --live:#4f6bed; }}
* {{ box-sizing:border-box; }}
body {{ margin:0; font:15px/1.5 -apple-system, BlinkMacSystemFont, "Segoe UI", Inter, Roboto, sans-serif;
  color:var(--ink); background:radial-gradient(1200px 500px at 10% -10%, #e4e9ff 0, transparent 60%),
  radial-gradient(900px 400px at 100% 0, #f1e8ff 0, transparent 55%), var(--bg); }}
.wrap {{ max-width:1280px; margin:0 auto; padding:32px 28px 48px; }}
.hero {{ display:flex; align-items:center; gap:28px; background:linear-gradient(120deg, #4f6bed, #8a5cf6);
  color:#fff; border-radius:24px; padding:28px 32px; box-shadow:0 18px 40px -18px rgba(79,107,237,.55); }}
.hero h1 {{ margin:0; font-size:28px; letter-spacing:-.02em; }}
.hero p {{ margin:4px 0 0; opacity:.9; }}
.hero .ring text {{ fill:#fff; font-size:22px; font-weight:700; }}
.hero .chips {{ margin-left:auto; display:flex; gap:10px; flex-wrap:wrap; justify-content:flex-end; }}
.chip {{ background:rgba(255,255,255,.16); border:1px solid rgba(255,255,255,.25); padding:8px 14px; border-radius:999px; font-size:13px; }}
.chip b {{ font-weight:700; }}
h2 {{ font-size:18px; margin:36px 0 14px; letter-spacing:-.01em; display:flex; align-items:center; gap:10px; }}
h2 .count {{ font-size:12px; font-weight:600; color:var(--accent); background:#eef1ff; padding:2px 10px; border-radius:999px; }}
.grid {{ display:grid; gap:16px; }}
.phases {{ grid-template-columns:repeat(auto-fill, minmax(290px, 1fr)); }}
.phase, .agent, .panel {{ background:var(--card); border:1px solid var(--line); border-radius:18px; padding:18px 20px;
  box-shadow:0 1px 2px rgba(20,30,60,.04), 0 8px 24px -16px rgba(20,30,60,.18); }}
.phase header {{ display:flex; gap:14px; align-items:center; }}
.phase h3 {{ margin:0; font-size:16px; }}
.phase p {{ margin:2px 0 0; color:var(--muted); font-size:13px; }}
.phase.done {{ border-color:#cdebdc; }}
.phase.done .ring circle:nth-child(2) {{ stroke:var(--ok); }}
.phase.idle {{ opacity:.72; }}
.ring text {{ font-size:14px; font-weight:700; fill:var(--ink); }}
.phase ul {{ list-style:none; margin:14px 0 0; padding:0; display:grid; gap:6px; }}
.step {{ display:flex; gap:10px; align-items:center; font-size:13.5px; color:var(--muted); }}
.step .dot {{ width:20px; height:20px; border-radius:50%; display:grid; place-items:center; font-size:11px; background:var(--track); color:var(--muted); flex:none; }}
.step.done {{ color:var(--ink); }} .step.done .dot {{ background:#dff3ea; color:var(--ok); }}
.step.running {{ color:var(--ink); font-weight:600; }} .step.running .dot {{ background:#e6eaff; color:var(--live); animation:pulse 1.6s infinite; }}
.step .mini {{ margin-left:auto; font-size:12px; color:var(--accent); }}
.agents {{ grid-template-columns:repeat(auto-fill, minmax(300px, 1fr)); }}
.agent-top {{ display:flex; justify-content:space-between; gap:10px; align-items:start; }}
.agent h4 {{ margin:0; font-size:15px; }}
.agent-pct {{ font-size:30px; font-weight:750; letter-spacing:-.03em; margin:8px 0 6px; }}
.agent.finished {{ opacity:.8; }} .agent.finished .agent-pct {{ color:var(--ok); }}
.agent.live {{ border-color:#d5dcff; box-shadow:0 10px 30px -18px rgba(79,107,237,.6); }}
.badge {{ font-size:11.5px; font-weight:650; padding:3px 10px; border-radius:999px; white-space:nowrap; }}
.badge.live {{ background:#e6eaff; color:var(--live); }} .badge.live::before {{ content:"● "; animation:pulse 1.6s infinite; }}
.badge.ok {{ background:#dff3ea; color:var(--ok); }}
.split {{ display:grid; grid-template-columns:minmax(0, 1.4fr) minmax(80px, 1fr) 230px 90px; gap:14px; align-items:center; padding:7px 0; font-size:14px; }}
.split:first-child {{ font-weight:700; border-bottom:1px solid var(--line); padding-bottom:12px; margin-bottom:6px; }}
.split small {{ color:var(--muted); font-weight:400; }}
@media (max-width:860px) {{ .split {{ grid-template-columns:1fr; gap:4px; }} }}
.bar {{ height:10px; border-radius:999px; background:var(--track); overflow:hidden; position:relative; }}
.bar > span {{ display:block; height:100%; border-radius:999px; background:linear-gradient(90deg, var(--accent), var(--accent2)); transition:width .6s; }}
.agent.finished .bar > span {{ background:var(--ok); }}
.bar.indeterminate > span {{ width:35%; position:absolute; animation:slide 1.8s ease-in-out infinite; }}
.bar.small {{ height:6px; flex:1; }}
.current {{ margin-top:10px; font-size:13px; background:#f5f7ff; border-radius:10px; padding:8px 10px; }}
.meta {{ margin-top:8px; color:var(--muted); font-size:12.5px; }}
.two {{ grid-template-columns:1.4fr 1fr; }}
.panel h3 {{ margin:0 0 12px; font-size:15px; }}
.commits {{ list-style:none; margin:0; padding:0; display:grid; gap:8px; }}
.commits li {{ display:grid; grid-template-columns:auto 1fr auto; gap:10px; font-size:13px; align-items:baseline; }}
.commits code {{ background:#eef1ff; color:var(--accent); padding:1px 7px; border-radius:6px; font-size:12px; }}
.commits time {{ color:var(--muted); font-size:12px; white-space:nowrap; }}
.waiting {{ margin:0; padding-left:18px; font-size:13.5px; display:grid; gap:6px; }}
.env {{ display:grid; grid-template-columns:1fr 1fr; gap:10px; margin-bottom:14px; }}
.env div {{ background:#f7f8fc; border-radius:12px; padding:10px 12px; font-size:12.5px; color:var(--muted); }}
.env b {{ display:block; font-size:16px; color:var(--ink); }}
.usage {{ display:flex; align-items:center; gap:10px; font-size:13px; margin-top:8px; }}
.usage span {{ width:80px; color:var(--muted); }} .usage small {{ color:var(--muted); }}
.usage.warn .bar > span {{ background:var(--warn); }}
.empty {{ color:var(--muted); }}
.alert {{ grid-column:1/-1; margin:0; padding:10px 14px; border-radius:12px; background:#fff3e0; color:#8a4b00; }}
footer {{ margin-top:32px; color:var(--muted); font-size:12px; text-align:center; }}
@keyframes pulse {{ 50% {{ opacity:.35; }} }}
@keyframes slide {{ 0% {{ left:-35%; }} 100% {{ left:100%; }} }}
@media (max-width:860px) {{ .two {{ grid-template-columns:1fr; }} .hero {{ flex-wrap:wrap; }} .hero .chips {{ margin-left:0; justify-content:flex-start; }} }}
</style></head><body><div class="wrap">
<section class="hero">{ring(overall, 92, 9, "#fff")}
<div><h1>ProteoSM</h1><p>{e(status.get("headline", ""))}</p></div>
<div class="chips"><span class="chip">Dal <b>{e(os.environ["BRANCH"])}</b></span>
<span class="chip"><b>{len(job_list)}</b> ağır iş çalışıyor</span>
<span class="chip"><b>{os.environ["AHEAD"]}</b> commit master'ın önünde</span></div></section>

<h2>Tamamlanma <span class="count">kalan – tamamlanan · genel oran fazların ortalamasıdır</span></h2>
<div class="panel">{split_html}</div>

<h2>Çalışan işler <span class="count">{len(job_list)}</span></h2>
<div class="grid agents">{job_html}</div>

<h2>Fazlar</h2>
<div class="grid phases">{''.join(phase_html)}</div>

<h2>Durum</h2>
<div class="grid two">
<div class="panel"><h3>Son commit'ler</h3><ul class="commits">{commit_html}</ul></div>
<div class="panel"><h3>Ortam</h3>
<div class="env"><div>API<b>{e(os.environ["API_STATE"])}</b></div><div>Web<b>{e(os.environ["WEB_STATE"])}</b></div>
<div>colima<b>{e(os.environ["COLIMA_STATE"])}</b></div><div>Çalışan kap<b>{os.environ["CONTAINERS"]}</b></div>
<div>Commit edilmemiş dosya<b>{os.environ["UNCOMMITTED"]}</b></div><div>Durum notu<b>{e(status.get("updated", "")[11:16])}</b></div></div>
{usage("five_hour", "5 saat")}{usage("seven_day", "Haftalık")}
<h3 style="margin-top:18px">Bekleyenler</h3><ul class="waiting">{waiting_html}</ul></div>
</div>
<footer>Son yenileme {datetime.datetime.now().strftime("%H:%M:%S")} · her {os.environ['REFRESH']} sn yenilenir · tools/dashboard.sh</footer>
</div></body></html>"""

tmp = os.environ["OUT_FILE"] + ".tmp"
with open(tmp, "w", encoding="utf-8") as f:
    f.write(page)
os.replace(tmp, os.environ["OUT_FILE"])
PY
}

renderer_running() {
  [[ -f "$PID_FILE" ]] && kill -0 "$(cat "$PID_FILE")" 2>/dev/null
}

# Several sessions share one renderer, and `/clear` ends a session without closing Claude: only the last one stops it.
session_open() {
  lsof -a -c claude -d cwd -Fn 2>/dev/null | grep -Eq "^n$ROOT(/|\$)"
}

stop_renderer() {
  if renderer_running; then
    kill "$(cat "$PID_FILE")"
  fi
  rm -f "$PID_FILE"
}

case "${1:-}" in
  --render)
    render
    ;;
  --start)
    render
    if ! renderer_running; then
      nohup "$ROOT/tools/dashboard.sh" --loop >/dev/null 2>&1 &
      echo $! > "$PID_FILE"
      open "$OUT_FILE"
    fi
    ;;
  --loop)
    while session_open; do
      "$ROOT/tools/dashboard.sh" --render || true
      sleep "$RENDER_INTERVAL_SECONDS"
    done
    rm -f "$PID_FILE"
    ;;
  --stop)
    if ! session_open; then
      stop_renderer
    fi
    ;;
  --force-stop)
    stop_renderer
    ;;
  "")
    render
    open "$OUT_FILE"
    ;;
  *)
    echo "usage: tools/dashboard.sh [--start|--stop|--force-stop|--render]" >&2
    exit 2
    ;;
esac
