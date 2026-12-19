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
code{background:#f1f5f9;padding:2px 6px;border-radius:4px;word-break:break-all}
</style>
</head>
<body>
<div id="app"></div>
<script>
const $ = s => document.querySelector(s);
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const baht = n => Number(n || 0).toLocaleString("en-US", {minimumFractionDigits: 2, maximumFractionDigits: 2});
const today = () => { const d = new Date(); return d.getFullYear() + "-" + String(d.getMonth() + 1).padStart(2, "0") + "-" + String(d.getDate()).padStart(2, "0"); };
const when = s => s ? new Date(s).toLocaleString("th-TH") : "-";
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
    <nav>${tabs.map(t => `<button data-tab="${t[0]}" class="${tab === t[0] ? "on" : ""}">${t[1]}</button>`).join("")}</nav></header><main id="main"></main>`;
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
  $("#main").innerHTML = `
    ${r.problems.length ? `<div class="warn">⚠ บันทึกถูกแก้ไขหรือหายบางส่วน: ${r.problems.map(esc).join(" · ")}</div>` : ""}
    ${data.accounts.length === 0 ? `<div class="warn">ยังไม่มีบัญชีรับเงิน — ไปที่แท็บ "บัญชีรับเงิน"</div>` : ""}
    <div class="card"><h2>QR วันนี้ ${qrs.length} ใบ · รวม ${baht(qrs.reduce((s, q) => s + q.amount, 0))} บาท</h2>
      <table><tr><th>บัญชี</th><th class="r">จำนวน QR</th><th class="r">ยอดรวม</th></tr>
      ${Object.keys(by).map(k => `<tr><td>${esc(k)}</td><td class="r">${by[k].n}</td><td class="r">${baht(by[k].sum)}</td></tr>`).join("") || '<tr><td colspan="3" class="muted">ยังไม่มี</td></tr>'}
      </table><p class="muted">ยอดนี้คือยอดที่สร้าง QR ไม่ใช่ยอดที่เงินเข้าแล้ว — เทียบกับรายการเงินเข้าในแอปธนาคารทุกวัน</p></div>
    <div class="card"><h2>เครื่องแคชเชียร์</h2><table><tr><th>เครื่อง</th><th>ใช้ล่าสุด</th><th>แท็บเล็ตที่ต่ออยู่</th></tr>
      ${data.devices.map(d => `<tr><td>${esc(d.name)}${d.tabletOnly ? ' <span class="pill">สแกนจากแท็บเล็ตเท่านั้น</span>' : ""}</td><td>${when(d.lastSeen)}</td><td>${d.tabletsOnline}</td></tr>`).join("") || '<tr><td colspan="3" class="muted">ยังไม่มี</td></tr>'}</table></div>
    ${changes.length ? `<div class="card"><h2>การเปลี่ยนแปลงวันนี้</h2><table>${changes.map(c => `<tr><td style="white-space:nowrap">${esc(c.at)}</td><td>${esc(c.type)}</td><td>${esc(c.detail)}</td></tr>`).join("")}</table></div>` : ""}`;
}

// ---- accounts ----
async function accounts() {
  $("#main").innerHTML = `<div class="card"><h2>บัญชีรับเงิน</h2>
    <p class="muted">เลขพร้อมเพย์อยู่ที่เครื่องนี้เท่านั้น เครื่องแคชเชียร์เห็นแค่ชื่อและเลขที่ปิดบางหลัก ทุกการแก้ไขถูกบันทึกไว้</p>
    <table><tr><th>ชื่อ</th><th>รายละเอียด</th><th>พร้อมเพย์</th><th>ใช้งาน</th><th></th></tr>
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
  const m = modal(`<h2>${a.id ? "แก้ไขบัญชี" : "เพิ่มบัญชี"}</h2>
    <div class="row"><label style="width:150px">ชื่อที่แสดง</label><input id="an" style="flex:1" value="${esc(a.name)}" maxlength="80"></div>
    <div class="row"><label style="width:150px">รายละเอียด</label><input id="ad" style="flex:1" value="${esc(a.detail)}" maxlength="120" placeholder="เช่น ธนาคาร … เลขที่บัญชี … (แสดงบนจอเท่านั้น)"></div>
    <div class="row"><label style="width:150px">พร้อมเพย์</label><input id="ap" style="flex:1" value="${esc(a.promptPayId)}" maxlength="20" placeholder="เบอร์มือถือ / เลข 13 หลัก / e-Wallet 15 หลัก"></div>
    <div class="row"><label><input type="checkbox" id="ae" ${a.enabled ? "checked" : ""}>ใช้งาน</label></div>
    <p class="muted">เงินเข้าบัญชีที่ผูกกับพร้อมเพย์นี้ที่ธนาคาร หลังบันทึกให้กด "ทดสอบ QR 1 บาท" ตรวจชื่อบัญชีผู้รับ</p>
    <div class="row"><button class="primary" id="as">บันทึก</button><span id="am" class="bad"></span></div>`);
  m.querySelector("#as").onclick = async () => {
    try {
      await api("POST", "/admin/api/accounts", { id: a.id, name: m.querySelector("#an").value, detail: m.querySelector("#ad").value, promptPayId: m.querySelector("#ap").value, enabled: m.querySelector("#ae").checked });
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
    <div class="row">ตั้งแต่ <input type="date" id="f" value="${today()}"> ถึง <input type="date" id="t" value="${today()}">
    <label><input type="checkbox" id="qo" checked>เฉพาะ QR</label><button id="show">แสดง</button><a class="btn" id="csv">ดาวน์โหลด CSV</a></div>
    <div id="out"></div></div>`;
  const show = async () => {
    const f = $("#f").value, t = $("#t").value;
    $("#csv").href = "/admin/api/log.csv?from=" + f + "&to=" + t;
    const r = await api("GET", "/admin/api/log?from=" + f + "&to=" + t);
    const rows = $("#qo").checked ? r.rows.filter(x => x.type === "QR") : r.rows;
    const qrs = r.rows.filter(x => x.type === "QR");
    $("#out").innerHTML = (r.problems.length ? `<div class="warn">⚠ ${r.problems.map(esc).join(" · ")}</div>` : `<p class="ok">✓ บันทึกต่อกันครบ ไม่มีการแก้ไข (${r.total} รายการทั้งหมด)</p>`)
      + `<p><b>QR ${qrs.length} ใบ · รวม ${baht(qrs.reduce((s, q) => s + q.amount, 0))} บาท</b></p>`
      + `<table><tr><th>#</th><th>เวลา</th><th>ประเภท</th><th>เครื่อง</th><th>ผู้ใช้</th><th>เลขที่บิล</th><th class="r">ยอด</th><th>บัญชี</th><th></th></tr>`
      + rows.map(x => `<tr><td>${x.seq}</td><td>${esc(x.at)}</td><td>${esc(x.type)}</td><td>${esc(x.device)}</td><td>${esc(x.user)}</td><td>${esc(x.doc)}</td>
          <td class="r">${x.amount == null ? "" : baht(x.amount)}</td><td>${esc(x.account)} <span class="muted">${esc(x.mask)}</span></td><td class="muted">${esc(x.detail)}</td></tr>`).join("")
      + "</table>";
  };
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
    <div class="row"><label style="width:200px">พอร์ต</label><input id="sp" type="number" min="1024" max="65535" value="${s.port}"><span class="muted">เปลี่ยนแล้วต้องเปิดโปรแกรมใหม่ และแก้ที่อยู่ในเครื่องแคชเชียร์กับแท็บเล็ตทุกเครื่อง</span></div>
    <div class="row"><button class="primary" id="ss">บันทึก</button><span id="sr"></span></div></div>
    <div class="card"><h2>เปลี่ยน PIN ผู้ดูแล</h2>
    <div class="row"><input id="po" type="password" inputmode="numeric" maxlength="6" placeholder="PIN เดิม"><input id="pn" type="password" inputmode="numeric" maxlength="6" placeholder="PIN ใหม่ 6 หลัก"><input id="pn2" type="password" inputmode="numeric" maxlength="6" placeholder="PIN ใหม่อีกครั้ง"><button id="pc">เปลี่ยน PIN</button><span id="pr"></span></div></div>
    <div class="card"><h2>ออกจากระบบ</h2><button id="lo">ออกจากระบบ</button> <span class="muted">ปิดหน้านี้แล้วก็ออกเองใน 8 ชั่วโมง</span></div>`;
  $("#ss").onclick = async () => {
    try { await api("POST", "/admin/api/settings", { shopName: $("#sn").value, maxAmount: Number($("#sm").value), port: Number($("#sp").value) }); $("#sr").className = "ok"; $("#sr").textContent = "✓ บันทึกแล้ว"; data = await api("GET", "/admin/api/data"); }
    catch (e) { $("#sr").className = "bad"; $("#sr").textContent = e.message; }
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
