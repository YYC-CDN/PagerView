// Produced by MrBungle
// 2026-12-23

namespace PagerScope.App;

// The phone and tablet page. Everything is in this one file: no outside scripts, fonts or images.
// Page text always goes in with textContent, never as HTML, because pages are written by strangers.
internal static class WebViewPage
{
    public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent">
<meta name="apple-mobile-web-app-title" content="PagerView">
<meta name="theme-color" content="#0a0e12">
<title>PagerView</title>
<style>
*{box-sizing:border-box}
html,body{margin:0;height:100%;background:#0f1419;color:#e6edf3;font-family:-apple-system,"Segoe UI",system-ui,sans-serif;-webkit-text-size-adjust:100%}
body{display:flex;flex-direction:column;padding-top:env(safe-area-inset-top)}
header{background:#0a0e12;border-bottom:1px solid #29323c;padding:12px 16px;display:flex;flex-wrap:wrap;align-items:center;gap:8px 16px}
.logo{display:flex;align-items:center;gap:10px;font-size:21px;font-weight:700;flex-grow:1}
.state{display:flex;align-items:center;gap:6px;border-radius:14px;padding:4px 12px;font-size:14px;background:#132a1d;color:#4fd08a}
.state.off{background:#2a1a12;color:#f0883e}
.dot{width:9px;height:9px;border-radius:50%;background:currentColor}
.sub{font-size:14px;color:#93a1b0;width:100%;display:flex;gap:16px}
.sub b{color:#e6edf3}
#chans{display:flex;flex-wrap:wrap;gap:6px;padding:10px 16px;border-bottom:1px solid #29323c;max-height:30vh;overflow-y:auto}
header,#chans,.bar,.find,footer,#lost{flex-shrink:0}
html,body{overflow-x:hidden}
.page,.msg,.top{min-width:0;max-width:100%}
.chan{flex-shrink:0;display:flex;align-items:center;gap:8px;min-height:34px;padding:3px 10px;border-radius:10px;font-size:14px;background:#171d24;color:#e6edf3;border:1px solid transparent;font:inherit;font-size:14px}
.chan.on{border-color:#7cc4ff;background:#132233}
.chan .n{font-weight:600}
.chan .dot{color:#4fd08a}
.chan.quiet,.chan.quiet .dot{color:#f0883e}
.bar{display:flex;gap:8px;padding:10px 16px 0}
.tab{flex-grow:1;min-height:44px;border-radius:10px;font:inherit;font-size:16px;font-weight:600;border:1px solid #29323c;background:#171d24;color:#c3cdd8}
.tab.on{border-color:#1f9d55;background:#17804a;color:#fff}
.find{padding:8px 16px}
.find input{width:100%;background:#171d24;border:1px solid #29323c;color:#e6edf3;border-radius:10px;padding:11px 12px;font-size:16px}
main{flex-grow:1;display:flex;gap:16px;padding:0 16px 16px;min-height:0}
.col{flex:1;display:flex;flex-direction:column;gap:10px;overflow-y:auto;-webkit-overflow-scrolling:touch;min-width:0}
#listFav,#listAll{display:flex;flex-direction:column;gap:10px}
.col h2{display:none;margin:4px 0 0;font-size:13px;letter-spacing:.05em;color:#93a1b0;font-weight:600}
.page{background:#171d24;border:1px solid #29323c;border-radius:12px;padding:12px 14px;text-align:left;color:#e6edf3;font:inherit;width:100%}
.page{cursor:pointer}
.msg a{color:#7cc4ff;text-decoration:underline}
.page.open{border-color:#1f9d55}
.page.new{animation:glow 3s ease-out}
@keyframes glow{from{border-color:#4fd08a;background:#18301f}to{border-color:#29323c;background:#171d24}}
.top{display:flex;justify-content:space-between;gap:10px;font-size:13px;color:#93a1b0;margin-bottom:6px}
.carrier{color:#4fd08a;font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.fav .carrier{color:#f2c94c}
.msg{font-size:17px;line-height:1.4;white-space:pre-wrap;overflow-wrap:anywhere;display:-webkit-box;-webkit-line-clamp:3;-webkit-box-orient:vertical;overflow:hidden}
.open .msg{display:block}
.more{display:none;margin-top:8px;font-size:13px;color:#93a1b0}
.open .more{display:block}
.empty{color:#93a1b0;font-size:15px;padding:24px 0;text-align:center}
footer{padding:8px 16px calc(10px + env(safe-area-inset-bottom));font-size:12px;color:#93a1b0;text-align:center;border-top:1px solid #29323c}
#lost{display:none;background:#5a2a12;color:#fff;text-align:center;padding:8px;font-size:14px}
@media (min-width:900px){
  .bar{display:none}
  .col h2{display:block}
  #colAll{display:flex!important}
  #colFav{display:flex!important}
}
</style>
</head>
<body>
<div id="lost">Can't reach PagerView. Is the PC on and PagerView running?</div>
<header>
  <div class="logo"><svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke="#4fd08a" stroke-width="1.8" aria-hidden="true"><rect x="3" y="6" width="18" height="12" rx="2"/><path d="M6 12h2l1-2 2 4 1-2h6"/></svg>PagerView</div>
  <div id="state" class="state"><span class="dot"></span><span id="stateText">Connecting</span></div>
  <div class="sub"><span><b id="today">0</b> pages today</span><span>Last page <b id="last">-</b></span></div>
</header>
<div id="chans" aria-label="Channels"></div>
<div class="bar" role="tablist">
  <button class="tab on" id="tabFav" role="tab">Favorites</button>
  <button class="tab" id="tabAll" role="tab">All pages</button>
</div>
<div class="find"><input id="find" type="search" placeholder="Search pages" aria-label="Search pages" autocomplete="off"></div>
<main>
  <section class="col fav" id="colFav"><h2>FAVORITES</h2><div id="listFav"></div></section>
  <section class="col" id="colAll" style="display:none"><h2>ALL PAGES</h2><div id="listAll"></div></section>
</main>
<footer>Read-only. Works on your home Wi-Fi while PagerView is running.</footer>
<script>
"use strict";
const key = new URLSearchParams(location.search).get("k") || "";
let data = null, version = -1, tab = "fav", chan = null, openId = null, seen = new Set(), first = true;
const $ = id => document.getElementById(id);

function el(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text !== undefined) e.textContent = text;
  return e;
}

// Web links in a page become tappable. Only http(s) links, and they open in a new tab.
function linkify(box, text) {
  const re = /\b(https?:\/\/[^\s<>"']+|www\.[^\s<>"']+)/gi;
  let last = 0, m;
  while ((m = re.exec(text)) !== null) {
    let url = m[0].replace(/[).,;:!?]+$/, "");
    if (m.index > last) box.append(document.createTextNode(text.slice(last, m.index)));
    const a = el("a", "", url);
    a.href = /^https?:/i.test(url) ? url : "https://" + url;
    a.target = "_blank";
    a.rel = "noopener noreferrer";
    a.addEventListener("click", e => e.stopPropagation());
    box.append(a);
    last = m.index + url.length;
    re.lastIndex = last;
  }
  if (last < text.length) box.append(document.createTextNode(text.slice(last)));
  return box;
}

function setTab(t) {
  tab = t;
  $("tabFav").classList.toggle("on", t === "fav");
  $("tabAll").classList.toggle("on", t === "all");
  if (window.innerWidth < 900) {
    $("colFav").style.display = t === "fav" ? "flex" : "none";
    $("colAll").style.display = t === "all" ? "flex" : "none";
  }
}
$("tabFav").addEventListener("click", () => setTab("fav"));
$("tabAll").addEventListener("click", () => setTab("all"));
window.addEventListener("resize", () => setTab(tab));
$("find").addEventListener("input", render);

function renderList(box, pages) {
  const words = $("find").value.toLowerCase().split(/\s+/).filter(w => w);
  box.replaceChildren();
  let shown = 0;
  for (const p of pages) {
    if (chan && p.f !== chan) continue;
    if (words.length) {
      const hay = (p.text + " " + p.c + " " + p.cap).toLowerCase();
      if (!words.every(w => hay.includes(w))) continue;
    }
    const b = el("div", "page" + (openId === p.id ? " open" : ""));
    b.setAttribute("role", "button");
    b.tabIndex = 0;
    if (!first && !seen.has(p.id)) b.classList.add("new");
    const top = el("div", "top");
    top.append(el("span", "carrier", p.c), el("span", "", p.t));
    b.append(top, linkify(el("div", "msg"), p.text), el("div", "more", "Capcode " + p.cap + "  ·  " + p.mhz + " MHz  ·  " + p.d));
    b.addEventListener("click", () => { openId = openId === p.id ? null : p.id; render(); });
    box.append(b);
    if (++shown >= 300) break;
  }
  if (!shown) box.append(el("div", "empty", chan || words.length ? "Nothing matches." : "No pages yet."));
}

function render() {
  if (!data) return;
  $("state").classList.toggle("off", !data.running);
  $("stateText").textContent = data.running ? "Decoding" : "Stopped";
  $("today").textContent = data.today.toLocaleString();
  $("last").textContent = data.last || "-";
  const cb = $("chans");
  cb.replaceChildren();
  // Busiest first; channels with nothing in the last hour (and not flagged quiet) fold into one "+N idle" chip.
  const busy = data.channels.filter(c => c.count > 0 || c.quiet || c.f === chan).sort((a, b) => b.count - a.count);
  const idle = data.channels.length - busy.length;
  for (const c of busy) {
    const b = el("button", "chan" + (c.quiet ? " quiet" : "") + (chan === c.f ? " on" : ""));
    b.append(el("span", "dot"), el("span", "", c.name), el("span", "n", c.quiet ? c.count + " · quiet" : String(c.count)));
    b.title = "Pages in the last hour. Tap to show only this channel.";
    b.addEventListener("click", () => { chan = chan === c.f ? null : c.f; render(); });
    cb.append(b);
  }
  if (idle > 0) {
    const i = el("span", "chan", "+" + idle + " idle");
    i.style.color = "#93a1b0";
    i.title = "Channels with no pages in the last hour";
    cb.append(i);
  }
  renderList($("listFav"), data.fav);
  renderList($("listAll"), data.all);
  for (const p of data.fav) seen.add(p.id);
  for (const p of data.all) seen.add(p.id);
  first = false;
}

async function poll() {
  try {
    const r = await fetch("data?k=" + encodeURIComponent(key) + "&v=" + version, { cache: "no-store" });
    if (!r.ok) throw new Error(r.status);
    const j = await r.json();
    $("lost").style.display = "none";
    if (!j.same) { data = j; version = j.v; render(); }
  } catch (e) {
    $("lost").style.display = "block";
  }
  setTimeout(poll, document.hidden ? 10000 : 2000);
}
document.addEventListener("visibilitychange", () => { if (!document.hidden) poll(); });
setTab("fav");
poll();
</script>
</body>
</html>
""";
}
