namespace NgernKao.Server;

// The owner's pages, opened only on the owner's PC (http://localhost:8766).
// One page, plain JavaScript; every text from the data goes through esc().
static class AdminPage
{
    public const string Html = """
<!doctype html>
<html lang="th">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>เงินเข้า — เครื่องเจ้าของ</title>
<style>
*{box-sizing:border-box}
body{margin:0;font-family:"Leelawadee UI","Segoe UI",Tahoma,sans-serif;background:#f4f6f8;color:#1f2937;font-size:15px}
header{background:#155e75;color:#fff;padding:12px 20px;display:flex;align-items:center;gap:16px;flex-wrap:wrap}
header h1{font-size:20px;margin:0}
header .v{opacity:.7;font-size:13px}
nav{display:flex;gap:4px;flex-wrap:wrap;margin-left:auto}
nav button{background:transparent;color:#fff;border:1px solid transparent;border-radius:6px;padding:6px 12px;cursor:pointer;font:inherit}
nav button.on{background:#fff;color:#155e75}
main{max-width:1100px;margin:0 auto;padding:20px}
.card{background:#fff;border-radius:10px;box-shadow:0 1px 3px rgba(0,0,0,.08);padding:16px 18px;margin-bottom:16px}
.card h2{font-size:17px;margin:0 0 12px}
table{width:100%;border-collapse:collapse}
th,td{text-align:left;padding:7px 8px;border-bottom:1px solid #e5e7eb;vertical-align:top}
th{font-weight:600;color:#6b7280;font-size:13px}
td.r,th.r{text-align:right}
button,.btn{font:inherit;border:1px solid #cbd5e1;background:#fff;border-radius:6px;padding:6px 12px;cursor:pointer;color:#111;text-decoration:none;display:inline-block}
button.primary{background:#15803d;border-color:#15803d;color:#fff}
button.danger{color:#b91c1c;border-color:#fca5a5}
button:disabled{opacity:.5;cursor:default}
input,select{font:inherit;padding:6px 8px;border:1px solid #cbd5e1;border-radius:6px}
input[type=checkbox]{transform:scale(1.2);margin-right:6px}
label{display:inline-flex;align-items:center;margin:2px 14px 2px 0}
.row{display:flex;gap:10px;flex-wrap:wrap;align-items:center;margin:6px 0}
.muted{color:#6b7280;font-size:13px}
.warn{background:#fff7ed;border:1px solid #fdba74;color:#9a3412;border-radius:8px;padding:10px 12px;margin-bottom:12px}
.ok{color:#15803d}.bad{color:#b91c1c}
.big{font-size:44px;font-weight:700;letter-spacing:6px;color:#155e75}
.qr svg{width:220px;height:220px}
.dev{border:1px solid #e5e7eb;border-radius:8px;padding:12px;margin-bottom:12px}
.dev h3{margin:0 0 6px;font-size:16px}
.pill{display:inline-block;border-radius:999px;padding:1px 9px;font-size:12px;background:#e5e7eb}
.pill.on{background:#dcfce7;color:#166534}
#login{max-width:380px;margin:80px auto}
#login input{font-size:28px;letter-spacing:8px;width:100%;text-align:center}
.modal{position:fixed;inset:0;background:rgba(0,0,0,.35);display:flex;align-items:center;justify-content:center}
.modal .card{max-width:560px;width:92%}
tr.rep td{background:#fef2f2}
.upd{max-width:1100px;margin:12px auto 0;padding:0 20px}
code{background:#f1f5f9;padding:2px 6px;border-radius:4px;word-break:break-all}
.dbox{position:relative;display:inline-flex;align-items:center;gap:4px}
.dbox input{width:120px}
.dbox input.badin{border-color:#dc2626;background:#fef2f2}
.cal{position:absolute;top:100%;left:0;z-index:20;background:#fff;border:1px solid #cbd5e1;border-radius:8px;box-shadow:0 6px 20px rgba(0,0,0,.15);padding:8px;width:252px}
.cal .hd{display:flex;align-items:center;justify-content:space-between;margin-bottom:6px;font-weight:600}
.cal .hd button{padding:2px 10px}
.cal table{width:100%;border-collapse:collapse}
.cal th{font-weight:400;color:#64748b;font-size:12px;padding:2px;text-align:center}
.cal td{padding:1px;text-align:center;border:0}
.cal td button{width:32px;height:28px;padding:0;border:0;background:none;border-radius:6px}
.cal td button:hover{background:#e0f2fe}
.cal td button.on{background:#155e75;color:#fff}
.cal td button.now{outline:1px solid #155e75}
</style>
</head>
<body>
<div id="app"></div>
<script>
const $ = s => document.querySelector(s);
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const baht = n => Number(n || 0).toLocaleString("en-US", {minimumFractionDigits: 2, maximumFractionDigits: 2});
// Dates: kept in ค.ศ. (yyyy-mm-dd, as the server reads them), shown in พ.ศ.
const pad = n => String(n).padStart(2, "0");
const isoDate = d => d.getFullYear() + "-" + pad(d.getMonth() + 1) + "-" + pad(d.getDate());
const today = () => isoDate(new Date());
// "2026-12-19 22:26:54" → "2569-12-19 22:26:54"
const be = s => { const m = /^(\d{4})(.*)$/.exec(String(s ?? "")); return m && Number(m[1]) < 2400 ? (Number(m[1]) + 543) + m[2] : String(s ?? ""); };
const when = s => { if (!s) return "-"; const d = new Date(s); return isNaN(d) ? "-" : be(isoDate(d)) + " " + pad(d.getHours()) + ":" + pad(d.getMinutes()) + ":" + pad(d.getSeconds()); };
const showDate = iso => { const p = iso.split("-"); return p[2] + "/" + p[1] + "/" + (Number(p[0]) + 543); };
const MONTHS = ["มกราคม","กุมภาพันธ์","มีนาคม","เมษายน","พฤษภาคม","มิถุนายน","กรกฎาคม","สิงหาคม","กันยายน","ตุลาคม","พฤศจิกายน","ธันวาคม"];
// 20122569, 20122026, 20/12/2569, 20-12-2026, 20.12.2569 or 20/12 (this year) → "2026-12-20"; otherwise null
function parseDate(s) {
  s = String(s || "").trim();
  const k = /^(\d{1,2})[\/\-. ](\d{1,2})(?:[\/\-. ](\d{4}))?$/.exec(s) || /^(\d{2})(\d{2})(\d{4})$/.exec(s);
  if (!k) return null;
  const d = Number(k[1]), m = Number(k[2]);
  let y = k[3] ? Number(k[3]) : new Date().getFullYear();
  if (y > 2400) y -= 543;
  const t = new Date(y, m - 1, d);
  if (y < 2000 || y > 2200 || t.getFullYear() !== y || t.getMonth() !== m - 1 || t.getDate() !== d) return null;
  return isoDate(t);
}
// A date box: dd/mm/yyyy in พ.ศ., typed or picked on a calendar.
const dateBox = (id, iso) => `<span class="dbox"><input id="${id}" data-iso="${iso}" value="${showDate(iso)}" placeholder="วว/ดด/ปปปป" maxlength="10" inputmode="numeric"><button type="button" id="${id}-c" title="ปฏิทิน">📅</button></span>`;
const dateOf = id => $("#" + id).dataset.iso;
function wireDate(id, changed) {
  const inp = $("#" + id), box = inp.parentNode;
  const set = iso => { inp.dataset.iso = iso; inp.value = showDate(iso); inp.classList.remove("badin"); changed(); };
  const take = () => { const iso = parseDate(inp.value); if (iso) { if (iso !== inp.dataset.iso || inp.value !== showDate(iso)) set(iso); } else inp.classList.add("badin"); };
  inp.onblur = take;
  inp.onkeydown = e => { if (e.key === "Enter") take(); };
  $("#" + id + "-c").onclick = e => {
    e.stopPropagation();
    const old = box.querySelector(".cal"); if (old) { old.remove(); return; }
    document.querySelectorAll(".cal").forEach(c => c.remove());
    const cur = inp.dataset.iso.split("-").map(Number);
    let y = cur[0], m = cur[1] - 1;
    const cal = document.createElement("div"); cal.className = "cal";
    cal.onclick = ev => ev.stopPropagation();
    const draw = () => {
      const first = new Date(y, m, 1).getDay(), days = new Date(y, m + 1, 0).getDate(), now = today();
      let cells = "", h = "<tr>";
      for (let i = 0; i < first; i++) h += "<td></td>";
      for (let d = 1; d <= days; d++) {
        const iso = y + "-" + pad(m + 1) + "-" + pad(d);
        h += `<td><button type="button" data-d="${iso}" class="${iso === inp.dataset.iso ? "on" : ""} ${iso === now ? "now" : ""}">${d}</button></td>`;
        if ((first + d) % 7 === 0) { cells += h + "</tr>"; h = "<tr>"; }
      }
      cells += h + "</tr>";
      cal.innerHTML = `<div class="hd"><button type="button" data-n="-1">‹</button><span>${MONTHS[m]} ${y + 543}</span><button type="button" data-n="1">›</button></div>
        <table><tr>${["อา","จ","อ","พ","พฤ","ศ","ส"].map(x => `<th>${x}</th>`).join("")}</tr>${cells}</table>
        <div style="text-align:right;margin-top:4px"><button type="button" data-d="${now}">วันนี้</button></div>`;
      cal.querySelectorAll("[data-n]").forEach(b => b.onclick = () => { m += Number(b.dataset.n); if (m < 0) { m = 11; y--; } if (m > 11) { m = 0; y++; } draw(); });
      cal.querySelectorAll("[data-d]").forEach(b => b.onclick = () => { cal.remove(); set(b.dataset.d); });
    };
    draw();
    box.appendChild(cal);
  };
}
document.addEventListener("click", () => document.querySelectorAll(".cal").forEach(c => c.remove()));
let data = null, tab = "home", state = null;

async function api(method, url, body) {
  const r = await fetch(url, { method, headers: { "Content-Type": "application/json", "X-NgernKao": "1" }, body: body === undefined ? undefined : JSON.stringify(body), credentials: "same-origin" });
  if (r.status === 401) { await boot(); throw new Error("เข้าสู่ระบบก่อน"); }
  const t = await r.text();
  let j = null; try { j = t ? JSON.parse(t) : null; } catch (e) {}
  if (!r.ok) throw new Error((j && j.error) || ("ผิดพลาด " + r.status));
  return j;
}
function modal(html) {
  const m = document.createElement("div");
  m.className = "modal";
  m.innerHTML = '<div class="card">' + html + '<div class="row" style="justify-content:flex-end;margin-top:14px"><button data-close>ปิด</button></div></div>';
  m.addEventListener("click", e => { if (e.target === m || e.target.hasAttribute("data-close")) m.remove(); });
  document.body.appendChild(m);
  return m;
}
function fail(e) { alert(e.message || e); }

async function boot() {
  state = await (await fetch("/admin/api/state")).json();
  if (state.setup) return pinScreen(true);
  if (!state.loggedIn) return pinScreen(false);
  await load();
}

function pinScreen(setup) {
  $("#app").innerHTML = `<div id="login" class="card">
    <h2>${setup ? "ตั้ง PIN ผู้ดูแล (ตัวเลข 6 หลัก)" : "เงินเข้า — เครื่องเจ้าของ"}</h2>
    <p class="muted">${setup ? "PIN นี้ใช้เปิดหน้านี้ เพื่อแก้บัญชีรับเงิน จับคู่เครื่อง และดูบันทึก — จดเก็บไว้ให้ดี" : "ใส่ PIN ผู้ดูแล"}</p>
    <input id="pin" type="password" inputmode="numeric" maxlength="6" autocomplete="off" autofocus>
    ${setup ? '<input id="pin2" type="password" inputmode="numeric" maxlength="6" autocomplete="off" placeholder="ใส่อีกครั้ง" style="margin-top:10px">' : ""}
    <div class="row" style="margin-top:14px"><button class="primary" id="go">${setup ? "ตั้ง PIN" : "เข้าสู่ระบบ"}</button><span id="msg" class="bad"></span></div></div>`;
  const go = async () => {
    const pin = $("#pin").value.trim();
    if (setup && pin !== $("#pin2").value.trim()) { $("#msg").textContent = "PIN สองช่องไม่ตรงกัน"; return; }
    try { await api("POST", setup ? "/admin/api/setup" : "/admin/api/login", { pin }); await load(); }
    catch (e) { $("#msg").textContent = e.message; }
  };
  $("#go").onclick = go;
  document.querySelectorAll("#login input").forEach(i => i.onkeydown = e => { if (e.key === "Enter") go(); });
}

async function load() {
  data = await api("GET", "/admin/api/data");
  render();
}

function render() {
  const tabs = [["home", "ภาพรวมวันนี้"], ["accounts", "บัญชีรับเงิน"], ["devices", "เครื่องแคชเชียร์"], ["log", "บันทึก"], ["settings", "ตั้งค่า"]];
  $("#app").innerHTML = `<header><h1>เงินเข้า — เครื่องเจ้าของ</h1><span class="v">${esc(data.version)}</span>
    <nav>${tabs.map(t => `<button data-tab="${t[0]}" class="${tab === t[0] ? "on" : ""}">${t[1]}</button>`).join("")}</nav></header>
    ${data.update ? `<div class="upd"><div class="warn" style="margin:0">มีเงินเข้ารุ่นใหม่ <b>${esc(data.update.version)}</b> (ตอนนี้ ${esc(data.version)}) — <a href="${esc(data.update.url)}" target="_blank" rel="noopener">ดาวน์โหลด NgernKao-Setup</a> แล้วติดตั้งทับที่เครื่องนี้และเครื่องแคชเชียร์ ข้อมูลอยู่ครบ</div></div>` : ""}
    <main id="main"></main>`;
  document.querySelectorAll("nav button").forEach(b => b.onclick = () => { tab = b.dataset.tab; load().catch(fail); });
  ({ home: home, accounts: accounts, devices: devices, log: logTab, settings: settings })[tab]().catch(fail);
}

// ---- today ----
async function home() {
  const t = today();
  const r = await api("GET", "/admin/api/log?from=" + t + "&to=" + t);
  const qrs = r.rows.filter(x => x.type === "QR");
  const by = {};
  qrs.forEach(q => { const k = q.account + " · " + q.mask; by[k] = by[k] || { n: 0, sum: 0 }; by[k].n++; by[k].sum += q.amount; });
  const changes = r.rows.filter(x => x.type !== "QR");
  const reps = qrs.filter(x => x.detail.indexOf("⚠") >= 0);
  const b = data.backup;
  $("#main").innerHTML = `
    ${data.settings.backupFolder === "" ? `<div class="warn">ข้อมูลทั้งหมดอยู่ในเครื่องนี้เครื่องเดียว — ตั้งโฟลเดอร์สำรองบนไดรฟ์อื่น (แฟลชไดรฟ์ ดิสก์ลูกที่สอง หรือเครื่องอื่น) ที่แท็บ "ตั้งค่า"</div>`
      : b.copy && !b.copy.ok && !b.copy.pending ? `<div class="warn">⚠ สำรองข้อมูลไปที่ ${esc(data.settings.backupFolder)} ไม่ได้: ${esc(b.copy.message)}</div>` : ""}
    ${b.error ? `<div class="warn">⚠ สำรองข้อมูลไม่ได้: ${esc(b.error)}</div>` : ""}
    ${reps.length ? `<div class="warn">⚠ วันนี้มี QR ซ้ำบิลเดิม ${reps.length} ใบ — ตรวจในแอปธนาคารว่าไม่มีลูกค้าโอนซ้ำ
      <table style="margin-top:8px">${reps.slice().reverse().map(x => `<tr><td style="white-space:nowrap">${esc(be(x.at))}</td><td>${esc(x.doc)}</td><td class="r">${baht(x.amount)}</td><td>${esc(x.device)}</td><td>${esc(x.detail)}</td></tr>`).join("")}</table></div>` : ""}
    ${r.problems.length ? `<div class="warn">⚠ บันทึกถูกแก้ไขหรือหายบางส่วน: ${r.problems.map(esc).join(" · ")}</div>` : ""}
    ${data.accounts.length === 0 ? `<div class="warn">ยังไม่มีบัญชีรับเงิน — ไปที่แท็บ "บัญชีรับเงิน"</div>` : ""}
    <div class="card"><h2>QR วันนี้ ${qrs.length} ใบ · รวม ${baht(qrs.reduce((s, q) => s + q.amount, 0))} บาท</h2>
      <table><tr><th>บัญชี</th><th class="r">จำนวน QR</th><th class="r">ยอดรวม</th></tr>
      ${Object.keys(by).map(k => `<tr><td>${esc(k)}</td><td class="r">${by[k].n}</td><td class="r">${baht(by[k].sum)}</td></tr>`).join("") || '<tr><td colspan="4" class="muted">ยังไม่มี</td></tr>'}
      </table><p class="muted">ยอดนี้คือยอดที่สร้าง QR ไม่ใช่ยอดที่เงินเข้าแล้ว — เทียบกับรายการเงินเข้าในแอปธนาคารทุกวัน</p></div>
    <div class="card"><h2>เครื่องแคชเชียร์</h2><table><tr><th>เครื่อง</th><th>ใช้ล่าสุด</th><th>แท็บเล็ตที่ต่ออยู่</th></tr>
      ${data.devices.map(d => `<tr><td>${esc(d.name)}${d.tabletOnly ? ' <span class="pill">สแกนจากแท็บเล็ตเท่านั้น</span>' : ""}</td><td>${when(d.lastSeen)}</td><td>${d.tabletsOnline}</td></tr>`).join("") || '<tr><td colspan="4" class="muted">ยังไม่มี</td></tr>'}</table></div>
    ${changes.length ? `<div class="card"><h2>การเปลี่ยนแปลงวันนี้</h2><table>${changes.slice().reverse().map(c => `<tr><td style="white-space:nowrap">${esc(be(c.at))}</td><td>${esc(c.type)}</td><td>${esc(c.detail)}</td></tr>`).join("")}</table></div>` : ""}`;
}

// ---- accounts ----
async function accounts() {
  $("#main").innerHTML = `<div class="card"><h2>บัญชีรับเงิน</h2>
    <p class="muted">เลขพร้อมเพย์และ QR ร้านค้าอยู่ที่เครื่องนี้เท่านั้น เครื่องแคชเชียร์เห็นแค่ชื่อและเลขที่ปิดบางหลัก ทุกการแก้ไขถูกบันทึกไว้</p>
    <table><tr><th>ชื่อ</th><th>รายละเอียด</th><th>รับเงินด้วย</th><th>ใช้งาน</th><th></th></tr>
    ${data.accounts.map(a => `<tr><td>${esc(a.name)}</td><td>${esc(a.detail)}</td><td>${esc(a.mask)}</td><td>${a.enabled ? '<span class="pill on">ใช้</span>' : '<span class="pill">ปิด</span>'}</td>
      <td class="r"><button data-test="${a.id}">ทดสอบ QR 1 บาท</button> <button data-edit="${a.id}">แก้ไข</button> <button class="danger" data-del="${a.id}">ลบ</button></td></tr>`).join("") || '<tr><td colspan="5" class="muted">ยังไม่มี</td></tr>'}
    </table><div class="row" style="margin-top:12px"><button class="primary" id="add">+ เพิ่มบัญชี</button></div></div>`;
  $("#add").onclick = () => editAccount({ id: "", name: "", detail: "", promptPayId: "", enabled: true });
  document.querySelectorAll("[data-edit]").forEach(b => b.onclick = () => editAccount(data.accounts.find(a => a.id === b.dataset.edit)));
  document.querySelectorAll("[data-del]").forEach(b => b.onclick = async () => {
    const a = data.accounts.find(x => x.id === b.dataset.del);
    if (!confirm("ลบบัญชี " + a.name + " ?")) return;
    try { await api("DELETE", "/admin/api/accounts/" + a.id); await load(); } catch (e) { fail(e); }
  });
  document.querySelectorAll("[data-test]").forEach(b => b.onclick = async () => {
    try {
      const r = await api("GET", "/admin/api/accounts/" + b.dataset.test + "/test");
      modal(`<h2>ทดสอบ QR 1 บาท</h2><div class="qr">${r.svg}</div><p>สแกนด้วยแอปธนาคาร แล้ว<b>ตรวจชื่อบัญชีผู้รับ</b>ก่อนกดยืนยัน — เป็นการทดสอบ ไม่ต้องโอนจริง</p>`);
    } catch (e) { fail(e); }
  });
}
function editAccount(a) {
  const shop = a.promptPayId.indexOf("000201") === 0;
  const m = modal(`<h2>${a.id ? "แก้ไขบัญชี" : "เพิ่มบัญชี"}</h2>
    <div class="row"><label style="width:150px">ชื่อที่แสดง</label><input id="an" style="flex:1" value="${esc(a.name)}" maxlength="80"></div>
    <div class="row"><label style="width:150px">รายละเอียด</label><input id="ad" style="flex:1" value="${esc(a.detail)}" maxlength="120" placeholder="เช่น ธนาคาร … เลขที่บัญชี … (แสดงบนจอเท่านั้น)"></div>
    <div class="row"><label style="width:150px">รับเงินด้วย</label><label><input type="radio" name="ak" value="pp" ${shop ? "" : "checked"}>พร้อมเพย์</label><label><input type="radio" name="ak" value="shop" ${shop ? "checked" : ""}>QR ร้านค้า (K Shop ฯลฯ)</label></div>
    <div id="kpp"><div class="row"><label style="width:150px">พร้อมเพย์</label><input id="ap" style="flex:1" value="${shop ? "" : esc(a.promptPayId)}" maxlength="20" placeholder="เบอร์มือถือ / เลข 13 หลัก / e-Wallet 15 หลัก"></div>
      <p class="muted">เงินเข้าบัญชีที่ผูกกับพร้อมเพย์นี้ที่ธนาคาร หลังบันทึกให้กด "ทดสอบ QR 1 บาท" ตรวจชื่อบัญชีผู้รับ</p></div>
    <div id="kqr"><div class="row"><label style="width:150px">รูป QR ร้านค้า</label><input type="file" id="aq" accept="image/*"><span class="muted">รูปที่บันทึกจากแอปธนาคาร</span></div>
      <div class="row"><label style="width:150px">หรือข้อความ QR</label><textarea id="at" style="flex:1;height:64px;font-family:Consolas,monospace;font-size:12px" maxlength="512" placeholder="000201…">${shop ? esc(a.promptPayId) : ""}</textarea></div>
      <div id="asum" class="muted"></div>
      <p class="muted">ลูกค้าสแกน QR ร้านค้าเดิมที่ใส่ยอดให้ เงินเข้าตามที่ธนาคารผูกไว้และขึ้นในแอปร้านค้า ใส่เลขที่บิลลงไปไม่ได้ หลังบันทึกให้กด "ทดสอบ QR 1 บาท" ตรวจชื่อผู้รับ</p></div>
    <div class="row"><label><input type="checkbox" id="ae" ${a.enabled ? "checked" : ""}>ใช้งาน</label></div>
    <div class="row"><button class="primary" id="as">บันทึก</button><span id="am" class="bad"></span></div>`);
  const isShop = () => m.querySelector('input[name="ak"]:checked').value === "shop";
  const show = () => { m.querySelector("#kpp").style.display = isShop() ? "none" : ""; m.querySelector("#kqr").style.display = isShop() ? "" : "none"; };
  m.querySelectorAll('input[name="ak"]').forEach(r => r.onchange = show);
  show();
  const check = async () => {
    const t = m.querySelector("#at").value.trim(), out = m.querySelector("#asum");
    if (!t) { out.className = "muted"; out.textContent = ""; return; }
    try { const r = await api("POST", "/admin/api/payee", { value: t }); out.className = "ok"; out.textContent = "✓ " + r.summary; }
    catch (e) { out.className = "bad"; out.textContent = "✗ " + e.message; }
  };
  m.querySelector("#at").oninput = check;
  check();
  m.querySelector("#aq").onchange = async () => {
    const f = m.querySelector("#aq").files[0], out = m.querySelector("#asum");
    if (!f) return;
    out.className = "muted"; out.textContent = "กำลังอ่าน QR...";
    const r = await fetch("/admin/api/read-qr", { method: "POST", headers: { "Content-Type": "application/octet-stream", "X-NgernKao": "1" }, body: f, credentials: "same-origin" });
    let j = null; try { j = await r.json(); } catch (e) {}
    if (!r.ok) { out.className = "bad"; out.textContent = "✗ " + ((j && j.error) || ("ผิดพลาด " + r.status)); return; }
    m.querySelector("#at").value = j.text;
    check();
  };
  m.querySelector("#as").onclick = async () => {
    try {
      await api("POST", "/admin/api/accounts", { id: a.id, name: m.querySelector("#an").value, detail: m.querySelector("#ad").value,
        promptPayId: isShop() ? m.querySelector("#at").value.trim() : m.querySelector("#ap").value, enabled: m.querySelector("#ae").checked });
      m.remove(); await load();
    } catch (e) { m.querySelector("#am").textContent = e.message; }
  };
}

// ---- devices ----
async function devices() {
  const links = data.links.length ? data.links.map(l => "<code>" + esc(l.url.replace("/t/", "")) + "</code> <span class=\"muted\">" + esc(l.label) + "</span>").join(" · ") : '<span class="bad">ไม่พบเครือข่าย</span>';
  $("#main").innerHTML = `<div class="card"><h2>เพิ่มเครื่องแคชเชียร์</h2>
      <p>ที่เครื่องแคชเชียร์ เปิด <b>NgernKaoClient</b> → ตั้งค่า → แท็บ "เครื่องเจ้าของ" ใส่ที่อยู่ ${links} แล้วใส่รหัสจับคู่</p>
      <div class="row"><button class="primary" id="code">สร้างรหัสจับคู่</button>
      ${data.pairCodes.map(p => `<span class="big">${esc(p.code)}</span><span class="muted">ใช้ได้ถึง ${when(p.expires)} · ครั้งเดียว</span>`).join(" ")}</div></div>
    <div id="devs"></div>`;
  $("#code").onclick = async () => { try { await api("POST", "/admin/api/pair-code"); await load(); } catch (e) { fail(e); } };
  $("#devs").innerHTML = data.devices.map(d => `<div class="card dev" data-dev="${d.id}">
      <div class="row" style="justify-content:space-between"><h3><input data-f="name" value="${esc(d.name)}" maxlength="60"></h3>
      <span class="muted">${esc(d.machine)} · ${esc(d.user)} · รุ่น ${esc(d.version)} · ใช้ล่าสุด ${when(d.lastSeen)}</span></div>
      <div class="row"><b style="width:140px">บัญชีที่ใช้ได้</b>${data.accounts.map(a => `<label><input type="checkbox" data-acc="${a.id}" ${d.accountIds.includes(a.id) ? "checked" : ""}>${esc(a.name)} <span class="muted">&nbsp;${esc(a.mask)}</span></label>`).join("") || '<span class="muted">ยังไม่มีบัญชี</span>'}</div>
      <div class="row"><b style="width:140px">เลือกไว้ก่อน</b><select data-f="def"><option value="">(บัญชีแรก)</option>${data.accounts.map(a => `<option value="${a.id}" ${d.defaultAccountId === a.id ? "selected" : ""}>${esc(a.name)}</option>`).join("")}</select></div>
      <div class="row"><label><input type="checkbox" data-f="tabletOnly" ${d.tabletOnly ? "checked" : ""}><b>สแกนจากแท็บเล็ตเท่านั้น</b></label><span class="muted">ไม่มี QR บนจอแคชเชียร์ จอเสริม หรือสลิป — ลูกค้าสแกนจากแท็บเล็ตที่เครื่องนี้ส่ง QR ไปให้โดยตรง</span></div>
      <div class="row"><b style="width:140px">แท็บเล็ต</b><span>${d.tabletsOnline} เครื่องต่ออยู่</span>
        ${d.tablets.map(t => `<span class="pill">${esc(t.name)} <a href="#" data-deltab="${t.id}" title="เอาออก">✕</a></span>`).join(" ")}
        <button data-addtab>+ เพิ่มแท็บเล็ต</button></div>
      <div class="row" style="justify-content:space-between;margin-top:10px"><button class="primary" data-save>บันทึก</button><button class="danger" data-revoke>ยกเลิกเครื่องนี้</button></div></div>`).join("")
    || '<div class="card muted">ยังไม่มีเครื่องแคชเชียร์</div>';
  document.querySelectorAll("[data-dev]").forEach(box => {
    const id = box.dataset.dev;
    box.querySelector("[data-save]").onclick = async () => {
      try {
        await api("POST", "/admin/api/devices/" + id, {
          name: box.querySelector('[data-f="name"]').value,
          accountIds: [...box.querySelectorAll("[data-acc]")].filter(c => c.checked).map(c => c.dataset.acc),
          defaultAccountId: box.querySelector('[data-f="def"]').value,
          tabletOnly: box.querySelector('[data-f="tabletOnly"]').checked,
        });
        await load();
      } catch (e) { fail(e); }
    };
    box.querySelector("[data-revoke]").onclick = async () => {
      if (!confirm("ยกเลิกเครื่องนี้? เครื่องนี้จะสร้าง QR ไม่ได้ทันที และแท็บเล็ตของเครื่องนี้จะหยุด ต้องจับคู่ใหม่ถ้าจะใช้อีก")) return;
      try { await api("POST", "/admin/api/devices/" + id + "/revoke"); await load(); } catch (e) { fail(e); }
    };
    box.querySelector("[data-addtab]").onclick = async () => {
      const name = prompt("ชื่อแท็บเล็ต (เช่น iPad หน้าร้าน)", "แท็บเล็ต");
      if (name === null) return;
      try {
        const r = await api("POST", "/admin/api/devices/" + id + "/tablets", { name });
        await load();
        modal(`<h2>ลิงก์ของแท็บเล็ต</h2>
          <p>สแกน QR ของ<b>แลนร้าน</b>ด้วยกล้องของแท็บเล็ต (ต่อ Wi-Fi วงเดียวกับเครื่องนี้) หรือพิมพ์ลิงก์ใน Safari / Chrome</p>
          ${r.links.length ? r.links.map((l, i) => `<div class="row" style="align-items:flex-start;${i ? "border-top:1px solid #e5e7eb;padding-top:10px" : ""}">
              <div class="qr" style="${i ? "zoom:.6" : ""}">${l.svg}</div>
              <div><b class="${l.lan ? "ok" : ""}">${esc(l.label)}</b><p><code>${esc(l.url)}</code></p></div></div>`).join("") : '<p class="bad">ไม่พบเครือข่าย</p>'}
          <p class="muted">ลิงก์นี้แสดงครั้งเดียว (มีรหัสอยู่ในตัว) — iPad: ปุ่มแชร์ → เพิ่มไปยังหน้าจอโฮม · Android: ⋮ → เพิ่มไปยังหน้าจอหลัก
          · ครั้งแรก Windows ที่เครื่องนี้อาจถามเรื่อง Firewall ให้อนุญาต Private networks</p>`);
      } catch (e) { fail(e); }
    };
    box.querySelectorAll("[data-deltab]").forEach(a => a.onclick = async e => {
      e.preventDefault();
      if (!confirm("เอาแท็บเล็ตนี้ออก? หน้าจอที่เปิดอยู่จะหยุดทันที")) return;
      try { await api("DELETE", "/admin/api/tablets/" + a.dataset.deltab); await load(); } catch (e2) { fail(e2); }
    });
  });
}

// ---- log ----
async function logTab() {
  $("#main").innerHTML = `<div class="card"><h2>บันทึก</h2>
    <div class="row">ตั้งแต่ ${dateBox("f", today())} ถึง ${dateBox("t", today())}
    <label><input type="checkbox" id="qo" checked>เฉพาะ QR</label><button id="show">แสดง</button><a class="btn" id="csv">ดาวน์โหลด CSV</a></div>
    <div id="out"></div></div>`;
  const show = async () => {
    let f = dateOf("f"), t = dateOf("t");
    if (f > t) { const x = f; f = t; t = x; }
    $("#csv").href = "/admin/api/log.csv?from=" + f + "&to=" + t;
    const r = await api("GET", "/admin/api/log?from=" + f + "&to=" + t);
    const rows = $("#qo").checked ? r.rows.filter(x => x.type === "QR") : r.rows;
    const qrs = r.rows.filter(x => x.type === "QR");
    $("#out").innerHTML = (r.problems.length ? `<div class="warn">⚠ ${r.problems.map(esc).join(" · ")}</div>` : `<p class="ok">✓ บันทึกต่อกันครบ ไม่มีการแก้ไข (${r.total} รายการในเดือนที่เลือก)</p>`)
      + `<p><b>QR ${qrs.length} ใบ · รวม ${baht(qrs.reduce((s, q) => s + q.amount, 0))} บาท</b></p>`
      + (qrs.some(x => x.detail.indexOf("⚠") >= 0) ? `<p class="bad">⚠ QR ซ้ำบิลเดิม ${qrs.filter(x => x.detail.indexOf("⚠") >= 0).length} ใบ (แถวสีแดง)</p>` : "")
      + `<p class="muted">รายการล่าสุดอยู่บนสุด · เวลาเป็นปี พ.ศ. · ไฟล์ CSV ใช้ปี ค.ศ. เพื่อให้ Excel อ่านเป็นวันที่ได้</p>`
      + `<table><tr><th>#</th><th>เวลา</th><th>ประเภท</th><th>เครื่อง</th><th>ผู้ใช้</th><th>เลขที่บิล</th><th class="r">ยอด</th><th>บัญชี</th><th></th></tr>`
      + rows.slice().reverse().map(x => `<tr class="${x.detail.indexOf("⚠") >= 0 ? "rep" : ""}"><td>${x.seq}</td><td style="white-space:nowrap">${esc(be(x.at))}</td><td>${esc(x.type)}</td><td>${esc(x.device)}</td><td>${esc(x.user)}</td><td>${esc(x.doc)}</td>
          <td class="r">${x.amount == null ? "" : baht(x.amount)}</td><td>${esc(x.account)} <span class="muted">${esc(x.mask)}</span></td><td class="muted">${esc(x.detail)}</td></tr>`).join("")
      + "</table>";
  };
  wireDate("f", () => show().catch(fail));
  wireDate("t", () => show().catch(fail));
  $("#show").onclick = () => show().catch(fail);
  $("#qo").onchange = () => show().catch(fail);
  await show();
}

// ---- settings ----
async function settings() {
  const s = data.settings;
  $("#main").innerHTML = `<div class="card"><h2>ตั้งค่า</h2>
    <div class="row"><label style="width:200px">ชื่อร้าน (หน้าต้อนรับแท็บเล็ต)</label><input id="sn" value="${esc(s.shopName)}" maxlength="60" placeholder="ว่าง = ชื่อบัญชีแรก"></div>
    <div class="row"><label style="width:200px">เพดานยอดต่อ QR (บาท)</label><input id="sm" type="number" min="1" step="0.01" value="${s.maxAmount}"></div>
    <div class="row"><label style="width:200px">พอร์ต</label><input id="sp" type="number" min="1024" max="65535" value="${s.port}"><span class="muted">เปลี่ยนแล้วมีผลเมื่อเริ่มบริการใหม่ (คลิกขวาไอคอนในถาด → เริ่มบริการใหม่ หรือรีสตาร์ตเครื่อง) และต้องแก้ที่อยู่ในเครื่องแคชเชียร์กับแท็บเล็ตทุกเครื่อง</span></div>
    <div class="row"><label style="width:200px">โฟลเดอร์ข้อมูล Express</label><input id="sx" style="flex:1" value="${esc(s.expressFolder)}" placeholder="เช่น \\\\SERVER\\EXPRESS\\DATA\\COMPANY69"></div>
    <p class="muted" style="margin:0 0 8px 200px">ที่อยู่ที่<b>เครื่องแคชเชียร์</b>เปิดได้ (ไม่บังคับ) ใช้แสดงรายการสินค้าข้าง QR และพิมพ์รายการ+QR เท่านั้น เปิดอ่านอย่างเดียว
      เครื่องแคชเชียร์รับค่านี้จากเครื่องนี้ ไม่แสดงในหน้าตั้งค่าของเครื่องแคชเชียร์ · ยอดเงินใน QR อ่านจากหน้าจอ Express เสมอ</p>
    <div class="row"><label style="width:200px"><input type="checkbox" id="si" ${s.showItems ? "checked" : ""}>แสดงรายการสินค้า</label><span class="muted">ข้าง QR บนจอลูกค้าและแท็บเล็ต (บิลขาย)</span></div>
    <div class="row"><label style="width:200px"><input type="checkbox" id="su" ${s.checkUpdates ? "checked" : ""}>แจ้งเมื่อมีรุ่นใหม่</label><span class="muted">ดูที่ GitHub วันละครั้ง ไม่ดาวน์โหลดหรือติดตั้งเอง</span></div>
    <div class="row"><button class="primary" id="ss">บันทึก</button><span id="sr"></span></div></div>
    <div class="card"><h2>สำรองข้อมูล</h2>
    <p class="muted">ทุกวันโปรแกรมทำไฟล์สำรอง (บัญชี เครื่องที่จับคู่ และบันทึกทั้งหมด) ไว้ที่ <code>${esc(data.backup.folder)}</code> 30 ไฟล์ล่าสุด
      แต่ถ้าฮาร์ดดิสก์เครื่องนี้เสียก็หายไปด้วย จึงควรตั้งโฟลเดอร์สำรองบนไดรฟ์อื่น โปรแกรมจะคัดลอกไปให้ทุกวัน (เก็บ 90 ไฟล์)
      <br>โฟลเดอร์บนเครื่องอื่นหรือ NAS (\\\\NAS\\…) ไอคอนเงินเข้าในถาดเป็นผู้คัดลอกด้วยสิทธิ์ของผู้ใช้ที่ล็อกอินอยู่ จึงคัดลอกได้เมื่อมีคนล็อกอินเครื่องนี้ ไฟล์ที่ยังไม่ได้คัดลอกจะตามไปเองเมื่อล็อกอิน
      ${data.settings.backupFolder.indexOf("\\\\") === 0 ? (data.backup.tray ? " · ✓ ไอคอนในถาดเปิดอยู่" : " · <span class=\"bad\">⚠ ตอนนี้ไอคอนในถาดไม่ได้เปิดอยู่</span>") : ""}</p>
    <div class="row"><label style="width:200px">โฟลเดอร์สำรอง</label><input id="sb" style="flex:1" value="${esc(s.backupFolder)}" placeholder="เช่น E:\\สำรองเงินเข้า หรือ \\\\NAS\\backup\\ngernkao"><button id="sbs">บันทึกและทดสอบ</button></div>
    <div id="sbr" class="muted"></div>
    ${data.backup.folderWarning ? `<div id="sbw" class="warn">⚠ ${esc(data.backup.folderWarning)}</div>` : `<div id="sbw"></div>`}
    <div class="row"><button id="bn">สำรองตอนนี้</button><span id="bnr"></span></div>
    <table><tr><th>ไฟล์สำรองในเครื่องนี้</th><th>เวลา</th><th class="r">ขนาด</th><th></th></tr>
      ${data.backup.files.map(f => `<tr><td>${esc(f.name)}</td><td style="white-space:nowrap">${when(f.time)}</td><td class="r" style="white-space:nowrap">${f.size < 1024 ? f.size + " ไบต์" : (f.size / 1024).toFixed(1) + " KB"}</td><td><a class="btn" href="/admin/api/backup/${encodeURIComponent(f.name)}">ดาวน์โหลด</a></td></tr>`).join("") || '<tr><td colspan="4" class="muted">ยังไม่มี (ทำเองวันละครั้ง ภายในครึ่งชั่วโมงหลังเปิดเครื่อง)</td></tr>'}</table>
    <h2 style="margin-top:18px">กู้คืนจากไฟล์สำรอง</h2>
    <p class="muted">แทนที่บัญชี เครื่องที่จับคู่ และบันทึกทั้งหมดด้วยข้อมูลในไฟล์ ข้อมูลตอนนี้จะถูกสำรองไว้ก่อน (ไฟล์ที่ลงท้าย -beforerestore)
      ใช้เมื่อย้ายเครื่องเจ้าของหรือฮาร์ดดิสก์เสีย หลังกู้คืน PIN ผู้ดูแลจะเป็น PIN ในไฟล์สำรอง</p>
    <div class="row"><input type="file" id="rf" accept=".zip"><input id="rp" type="password" inputmode="numeric" maxlength="6" placeholder="PIN ผู้ดูแลตอนนี้"><button class="danger" id="rb">กู้คืน</button><span id="rr"></span></div></div>
    <div class="card"><h2>เปลี่ยน PIN ผู้ดูแล</h2>
    <div class="row"><input id="po" type="password" inputmode="numeric" maxlength="6" placeholder="PIN เดิม"><input id="pn" type="password" inputmode="numeric" maxlength="6" placeholder="PIN ใหม่ 6 หลัก"><input id="pn2" type="password" inputmode="numeric" maxlength="6" placeholder="PIN ใหม่อีกครั้ง"><button id="pc">เปลี่ยน PIN</button><span id="pr"></span></div></div>
    <div class="card"><h2>ออกจากระบบ</h2><button id="lo">ออกจากระบบ</button> <span class="muted">ปิดหน้านี้แล้วก็ออกเองใน 8 ชั่วโมง</span></div>`;
  const save = async (out) => {
    const r = await api("POST", "/admin/api/settings", { shopName: $("#sn").value, maxAmount: Number($("#sm").value), port: Number($("#sp").value), backupFolder: $("#sb").value, checkUpdates: $("#su").checked, expressFolder: $("#sx").value, showItems: $("#si").checked });
    data = await api("GET", "/admin/api/data");
    return r;
  };
  const copyText = c => c ? (c.pending ? "⏳ " : c.ok ? "✓ " : "✗ ") + c.message : "";
  // A share: the tray icon copies; its answer comes in a few seconds.
  const follow = async (out, prefix) => {
    for (let i = 0; i < 15; i++) {
      await new Promise(res => setTimeout(res, 3000));
      const d = await api("GET", "/admin/api/data");
      const c = d.backup.copy;
      if (c && !c.pending) { out.className = c.ok ? "ok" : "bad"; out.textContent = prefix + copyText(c); data = d; return; }
    }
    out.className = "bad";
    out.textContent = prefix + "✗ ไอคอนเงินเข้าในถาดไม่ตอบ — ต้องมีคนล็อกอิน Windows เครื่องนี้ และเปิดไอคอนเงินเข้า (NgernKaoServer) อยู่";
  };
  $("#ss").onclick = async () => {
    try { const r = await save(); $("#sr").className = "ok"; $("#sr").textContent = "✓ บันทึกแล้ว" + (r && r.moved ? " — พอร์ตใหม่มีผลเมื่อเริ่มบริการใหม่" : ""); }
    catch (e) { $("#sr").className = "bad"; $("#sr").textContent = e.message; }
  };
  $("#sbs").onclick = async () => {
    try {
      const r = await save(); $("#sbr").className = r.copy && !r.copy.ok ? (r.copy.pending ? "muted" : "bad") : "ok"; $("#sbr").textContent = r.copy ? copyText(r.copy) : "✓ บันทึกแล้ว (ไม่สำรองไปที่อื่น)";
      $("#sbw").className = r.warning ? "warn" : ""; $("#sbw").textContent = r.warning ? "⚠ " + r.warning : "";
      if (r.copy && r.copy.pending) await follow($("#sbr"), "");
    }
    catch (e) { $("#sbr").className = "bad"; $("#sbr").textContent = e.message; }
  };
  if (data.backup.copy) { $("#sbr").className = data.backup.copy.ok || data.backup.copy.pending ? "muted" : "bad"; $("#sbr").textContent = "ล่าสุด " + when(data.backup.copy.at) + ": " + copyText(data.backup.copy); }
  $("#bn").onclick = async () => {
    try { const r = await api("POST", "/admin/api/backup"); data = await api("GET", "/admin/api/data"); settings(); $("#bnr").className = r.copy && !r.copy.ok ? (r.copy.pending ? "muted" : "bad") : "ok"; $("#bnr").textContent = "✓ " + r.name + (r.copy ? " · " + copyText(r.copy) : "");
      if (r.copy && r.copy.pending) await follow($("#bnr"), "✓ " + r.name + " · "); }
    catch (e) { $("#bnr").className = "bad"; $("#bnr").textContent = e.message; }
  };
  $("#rb").onclick = async () => {
    const f = $("#rf").files[0];
    $("#rr").className = ""; $("#rr").textContent = "";
    if (!f) { $("#rr").className = "bad"; $("#rr").textContent = "เลือกไฟล์ .zip ก่อน"; return; }
    if (!confirm("กู้คืนจาก " + f.name + "?\nบัญชี เครื่องที่จับคู่ และบันทึกทั้งหมดจะเป็นตามไฟล์นี้")) return;
    const r = await fetch("/admin/api/restore", { method: "POST", headers: { "Content-Type": "application/zip", "X-NgernKao": "1", "X-NgernKao-Pin": $("#rp").value, "X-NgernKao-File": encodeURIComponent(f.name) }, body: f, credentials: "same-origin" });
    let j = null; try { j = await r.json(); } catch (e) {}
    if (!r.ok) { $("#rr").className = "bad"; $("#rr").textContent = (j && j.error) || ("ผิดพลาด " + r.status); return; }
    alert("กู้คืนจาก " + f.name + " แล้ว\nข้อมูลก่อนกู้คืนเก็บไว้ในไฟล์ " + (j && j.kept ? j.kept : "-beforerestore.zip") + "\n(ในรายการไฟล์สำรองของเครื่องนี้ และคัดลอกไปที่โฟลเดอร์สำรองด้วย)");
    await load();
  };
  $("#pc").onclick = async () => {
    if ($("#pn").value !== $("#pn2").value) { $("#pr").className = "bad"; $("#pr").textContent = "PIN ใหม่สองช่องไม่ตรงกัน"; return; }
    try { await api("POST", "/admin/api/pin", { old: $("#po").value, pin: $("#pn").value }); $("#pr").className = "ok"; $("#pr").textContent = "✓ เปลี่ยนแล้ว"; }
    catch (e) { $("#pr").className = "bad"; $("#pr").textContent = e.message; }
  };
  $("#lo").onclick = async () => { await api("POST", "/admin/api/logout"); await boot(); };
}

boot().catch(fail);
</script>
</body>
</html>
""";
}
