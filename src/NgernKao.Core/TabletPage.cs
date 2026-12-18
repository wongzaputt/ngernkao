namespace NgernKao;

// The page the tablet opens. Plain ES5 JavaScript (no arrow functions, no
// let/const, no template strings) so old iPads and Android tablets run it.
// Text from the bill goes in with textContent, never as HTML; only the QR
// (an SVG drawn by the cashier PC) is inserted as markup.
public static class TabletPage
{
    public const string Forbidden = """
<!doctype html><html lang="th"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>เงินเข้า</title>
<style>body{font-family:sans-serif;padding:2em;font-size:20px;color:#333}</style></head>
<body><h2>เปิดหน้านี้ไม่ได้</h2><p>ใช้ลิงก์ (หรือสแกน QR) จากหน้าตั้งค่าของโปรแกรมเงินเข้า แท็บ "แท็บเล็ต" ที่เครื่องแคชเชียร์</p></body></html>
""";

    public const string Html = """
<!doctype html>
<html lang="th">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no">
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="black">
<meta name="apple-mobile-web-app-title" content="จอลูกค้า">
<title>จอลูกค้า</title>
<style>
html,body{margin:0;padding:0;height:100%;overflow:hidden;background:#fff;color:#111;
  font-family:"Sukhumvit Set","Thonburi","Noto Sans Thai","Leelawadee UI",Tahoma,sans-serif;-webkit-user-select:none;user-select:none}
.screen{position:absolute;left:0;top:0;right:0;bottom:0}
.hidden{display:none !important}
.center{display:-webkit-box;display:-webkit-flex;display:flex;-webkit-box-orient:vertical;-webkit-flex-direction:column;flex-direction:column;
  -webkit-box-pack:center;-webkit-justify-content:center;justify-content:center;-webkit-box-align:center;-webkit-align-items:center;align-items:center;text-align:center}
#idle .shop{font-size:6vh;font-weight:bold;color:#155e75;padding:0 4vw}
#idle .welcome{font-size:9vh;font-weight:bold;margin:2vh 0}
#idle .clock{font-size:12vh;color:#444}
#idle .date{font-size:4vh;color:#666}
#thanks .big{font-size:11vh;font-weight:bold;color:#155e75}
#thanks .shop{font-size:4.5vh;color:#666;margin-top:2vh}
#qr .left{position:absolute;left:0;top:0;bottom:0;width:58%;border-right:1px solid #ddd;box-sizing:border-box;padding:5vh 3vw 3vh 3vw}
#qr .right{position:absolute;top:0;bottom:0;right:0;left:58%}
#qr.qronly .left{display:none}
#qr.qronly .right{left:0}
.head{font-size:3.6vh;font-weight:bold;margin-bottom:1.5vh}
.cols,.row{display:table;width:100%;table-layout:fixed}
.cols div,.row div{display:table-cell;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;padding:0 .4vw}
.cols{color:#666;font-size:2.3vh;border-bottom:1px solid #ddd;padding-bottom:.6vh}
.c1{width:43%}.c2{width:17%;text-align:right}.c3{width:18%;text-align:right}.c4{width:22%;text-align:right}
.box{position:absolute;left:3vw;right:3vw;overflow:hidden}
.row{font-size:2.8vh;line-height:4.8vh}
.row.odd{background:#f4f7f9}
.sums{position:absolute;left:3vw;right:3vw;bottom:3vh}
.sum{display:table;width:100%;font-size:2.8vh;color:#555}
.sum div{display:table-cell;text-align:right}.sum div.v{width:25%;color:#111}
.total{display:table;width:100%;margin-top:1vh}
.total div{display:table-cell;vertical-align:middle}
.total .l{font-size:4vh;font-weight:bold}.total .v{text-align:right;font-size:6vh;font-weight:bold;color:#155e75}
.title{font-size:4.5vh;font-weight:bold;padding:0 2vw}
.detail{font-size:2.8vh;color:#666;padding:0 2vw}
#code{margin:2vh 0;line-height:0}
#code svg{display:block}
.amount{font-size:7.5vh;font-weight:bold;color:#155e75}
.note{font-size:2.8vh}
.hint{font-size:2.6vh;color:#666}
#dot{position:absolute;right:1.2vh;bottom:1.2vh;width:1.4vh;height:1.4vh;border-radius:50%;background:#16a34a}
#dot.off{background:#bbb}
#msg{position:absolute;left:0;right:0;bottom:3vh;text-align:center;color:#999;font-size:2.4vh}
</style>
</head>
<body>
<div id="idle" class="screen center">
  <div class="shop" id="idleShop"></div>
  <div class="welcome">ยินดีต้อนรับ</div>
  <div class="clock" id="clock"></div>
  <div class="date" id="date"></div>
</div>
<div id="qr" class="screen hidden">
  <div class="left">
    <div class="head" id="head"></div>
    <div class="cols"><div class="c1">รายการ</div><div class="c2">จำนวน</div><div class="c3">ราคา</div><div class="c4">ยอดเงิน</div></div>
    <div class="box" id="box"><div id="rows"></div></div>
    <div class="sums" id="sums"></div>
  </div>
  <div class="right center">
    <div class="title" id="title"></div>
    <div class="detail" id="detail"></div>
    <div id="code"></div>
    <div class="amount" id="amount"></div>
    <div class="note" id="note"></div>
    <div class="hint">สแกนด้วยแอปธนาคาร ยอดเงินขึ้นให้อัตโนมัติ</div>
  </div>
</div>
<div id="thanks" class="screen center hidden">
  <div class="big">ขอบคุณที่ใช้บริการ</div>
  <div class="shop" id="thanksShop"></div>
</div>
<div id="msg"></div>
<div id="dot" class="off"></div>
<script>
(function () {
  var $ = function (id) { return document.getElementById(id); };
  var key = (location.search.match(/[?&]k=([^&]+)/) || [])[1] || "";
  var current = null, ttlTimer = null, scrollTimer = null, lastShop = "";
  var thai = ["มกราคม","กุมภาพันธ์","มีนาคม","เมษายน","พฤษภาคม","มิถุนายน","กรกฎาคม","สิงหาคม","กันยายน","ตุลาคม","พฤศจิกายน","ธันวาคม"];

  function pad(n) { return (n < 10 ? "0" : "") + n; }
  function tick() {
    var d = new Date();
    $("clock").textContent = pad(d.getHours()) + ":" + pad(d.getMinutes());
    $("date").textContent = d.getDate() + " " + thai[d.getMonth()] + " " + (d.getFullYear() + 543);
  }
  setInterval(tick, 1000); tick();

  function only(id) {
    var ids = ["idle", "qr", "thanks"];
    for (var i = 0; i < ids.length; i++) $(ids[i]).className = $(ids[i]).className.replace(/ ?hidden/g, "") + (ids[i] === id ? "" : " hidden");
  }
  function cell(cls, text) { var d = document.createElement("div"); d.className = cls; d.textContent = text; return d; }

  function sizeQr() {
    var svg = $("code").getElementsByTagName("svg")[0];
    if (!svg) return;
    var right = $("code").parentNode;
    var used = 0, kids = right.children;
    for (var i = 0; i < kids.length; i++) if (kids[i].id !== "code") used += kids[i].offsetHeight;
    var s = Math.floor(Math.min(right.offsetWidth * 0.86, window.innerHeight - used - window.innerHeight * 0.1));
    if (s < 80) s = 80;
    svg.setAttribute("width", s); svg.setAttribute("height", s);
  }

  // Rows that do not fit scroll by themselves: hold at the top, down slowly, hold, back to the top.
  function startScroll() {
    if (scrollTimer) { clearInterval(scrollTimer); scrollTimer = null; }
    var box = $("box"), rows = $("rows"), head = $("head"), sums = $("sums");
    var top = head.offsetTop + head.offsetHeight + $("qr").getElementsByClassName("cols")[0].offsetHeight + window.innerHeight * 0.01;
    var bottom = sums.offsetHeight + window.innerHeight * 0.05;
    box.style.top = top + "px"; box.style.bottom = bottom + "px";
    rows.style.marginTop = "0px";
    var max = rows.offsetHeight - box.offsetHeight;
    if (max <= 0) return;
    var y = 0, hold = 100, dir = 1;
    scrollTimer = setInterval(function () {
      if (hold > 0) { hold--; return; }
      if (dir > 0) { y += 1; if (y >= max) { y = max; dir = -1; hold = 100; } }
      else { y -= 4; if (y <= 0) { y = 0; dir = 1; hold = 100; } }
      rows.style.marginTop = -y + "px";
    }, 40);
  }

  function showQr(s) {
    var withItems = s.items && s.items.length > 0 && window.innerWidth > window.innerHeight;
    $("qr").className = "screen" + (withItems ? "" : " qronly");
    $("title").textContent = s.title || "";
    $("detail").textContent = s.detail || "";
    $("amount").textContent = s.amount + " บาท";
    $("note").textContent = s.note || "";
    $("code").innerHTML = s.svg || "";
    var rows = $("rows"); rows.innerHTML = "";
    var sums = $("sums"); sums.innerHTML = "";
    if (s.items) {
      $("head").textContent = "รายการสินค้า " + s.items.length + " รายการ" + (s.docNo ? " · " + s.docNo : "");
      for (var i = 0; i < s.items.length; i++) {
        var it = s.items[i], r = document.createElement("div");
        r.className = "row" + (i % 2 ? " odd" : "");
        r.appendChild(cell("c1", (i + 1) + ". " + it.name));
        r.appendChild(cell("c2", it.qty));
        r.appendChild(cell("c3", it.price));
        r.appendChild(cell("c4", it.amount));
        rows.appendChild(r);
      }
      var list = s.sums || [];
      for (var j = 0; j < list.length; j++) {
        var line = document.createElement("div"); line.className = "sum";
        line.appendChild(cell("", list[j][0])); line.appendChild(cell("v", list[j][1]));
        sums.appendChild(line);
      }
      var t = document.createElement("div"); t.className = "total";
      t.appendChild(cell("l", "ยอดรวมทั้งสิ้น")); t.appendChild(cell("v", s.net + " บาท"));
      sums.appendChild(t);
    }
    only("qr");
    sizeQr();
    if (withItems) startScroll();
    if (ttlTimer) clearTimeout(ttlTimer);
    ttlTimer = setTimeout(function () { render({ kind: "idle", shop: lastShop }); }, (s.ttl || 900) * 1000);
  }

  function render(s) {
    current = s;
    if (s.shop) lastShop = s.shop;
    if (s.kind !== "qr") {
      if (ttlTimer) { clearTimeout(ttlTimer); ttlTimer = null; }
      if (scrollTimer) { clearInterval(scrollTimer); scrollTimer = null; }
    }
    if (s.kind === "qr") showQr(s);
    else if (s.kind === "thanks") { $("thanksShop").textContent = s.shop || ""; only("thanks"); }
    else { $("idleShop").textContent = s.shop || ""; only("idle"); }
  }

  window.addEventListener("resize", function () { if (current && current.kind === "qr") showQr(current); });

  if (!window.EventSource) { $("msg").textContent = "เบราว์เซอร์นี้รับข้อมูลจากเครื่องแคชเชียร์ไม่ได้ ลองเปิดด้วย Safari หรือ Chrome รุ่นใหม่กว่านี้"; return; }
  var es = null, lastSeen = 0;
  function connect() {
    if (es) try { es.close(); } catch (e) {}
    es = new EventSource("events?k=" + key);
    es.onopen = function () { $("dot").className = ""; $("msg").textContent = ""; lastSeen = new Date().getTime(); };
    es.onmessage = function (e) { lastSeen = new Date().getTime(); try { render(JSON.parse(e.data)); } catch (x) {} };
    es.addEventListener("ping", function () { lastSeen = new Date().getTime(); $("dot").className = ""; });
    es.onerror = function () { $("dot").className = "off"; };
  }
  connect();
  // Every 15 s the PC sends a ping: nothing for 45 s means the connection is gone (Wi-Fi, sleep): connect again.
  setInterval(function () {
    if (es && es.readyState === 1 && new Date().getTime() - lastSeen < 45000) return;
    if (es && es.readyState === 0) return;
    $("dot").className = "off";
    $("msg").textContent = "กำลังเชื่อมต่อเครื่องแคชเชียร์…";
    connect();
  }, 10000);
})();
</script>
</body>
</html>
""";
}
