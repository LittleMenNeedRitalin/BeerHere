(function () {
  "use strict";
  document.documentElement.classList.add("js");

  var BOOK = "https://app.bokabord.se/reservation/?hash=581640655a832836fce8d2ddcb61cb2a";

  /* ---------- translations (menu items stay in English, like the real menu) ---------- */
  var T = {
    sv: {
      skip: "Hoppa till innehållet", book: "Boka bord",
      "nav.menu": "Meny", "nav.live": "Lykke Live", "nav.about": "Om oss", "nav.party": "Fest", "nav.find": "Hitta hit",
      "hero.sub": "Kaffe, mat, cocktails och livemusik på Nytorget.",
      "hero.live": "Livemusik", "hero.menu": "Menyn",
      "day.eyebrow": "Öppet", "day.title": "En dag på Lykke",
      "day.t1": "Kaffe & frukost", "day.p1": "Från 09. Kaffe, fika och frukost.",
      "day.t2": "Mat", "day.p2": "Från 11 till sent.",
      "day.t3": "Cocktails", "day.p3": "Måndag till lördag från 17.",
      "day.t4": "Livemusik", "day.p4": "Torsdag och fredag. Konsert 20.00.",
      "menu.eyebrow": "Mat & dryck", "menu.title": "Menyn",
      "menu.lead": "Mat från 11.00 till sent. Kaffe och fika hela dagen.",
      "menu.fine": "Priser i SEK. Fråga oss om allergier.",
      "next.label": "Nästa livekväll", "next.doors": "Dörrar 19.00 · konsert 20.00", "next.today": "Ikväll", "live.eyebrow": "Lykke Live", "live.title": "Livemusik",
      "live.p1": "Intima konserter varje torsdag och fredag.",
      "live.f1": "dörrarna öppnar", "live.f2": "konserten startar", "live.f3": "sittande och stående", "live.f4": "leg krävs",
      "live.p2": "Platserna är inte numrerade. Du kan äta före eller under konserten.",
      "live.tickets": "Program", "live.play": "Vill du spela här?", "live.recent": "Senast på scenen", "live.upcoming": "Kommande",
      "about.eyebrow": "Om oss", "about.title": "Om Lykke",
      "about.p1": "Lykke Nytorget är en del av Lykke Kaffegårdar. Vi rostar eget kaffe från våra egna farmer och serverar det tillsammans med mat, bakverk och cocktails.",
      "about.p2": "Kaffe och te finns också att köpa i butiken.",
      "about.q": "Ingen och inget ska fara illa när vi njuter av en god kopp kaffe.",
      "about.rt": "Rosteriet",
      "about.rp": "Vårt rosteri ligger i Hökarängen i ett gammalt kolkraftverk.",
      "about.rp2": "Lykke Nytorget är en del av Lykke Kaffegårdar.",
      "party.eyebrow": "Fest", "party.title": "Fest hos oss",
      "party.p": "Från 40 personer. Sittande max 55, mingel max 85.",
      "party.r1": "Lokalhyra Studion (min. 40 pers.)", "party.r2": "DJ från", "party.r3": "Hyr DJ-bås", "party.r4": "Rökmaskin", "party.r5": "Tekniker, livemusik (per timme)",
      "party.fine": "Priser i SEK.", "party.cta": "Fråga om fest",
      "faq.eyebrow": "Bra att veta", "faq.title": "Frågor",
      "faq.q1": "Får man ta med hund?", "faq.a1": "Ja, men inte på bord och soffor.",
      "faq.q2": "Fixar ni catering?", "faq.a2": "Ja. Mejla nytorget@lykkegardar.se.",
      "faq.q3": "Kan jag boka lokalen för privata eller företagsevent?", "faq.a3": "Ja, oftast. Se Fest ovan eller mejla oss.",
      "faq.q4": "Får jag sitta med datorn?", "faq.a4": "Ja, i Studion på vardagar. Inte på helgerna och inte i lunchsalen.",
      "find.eyebrow": "Hitta hit", "find.dir": "Vägbeskrivning", "find.hours": "Öppettider",
      "find.fine": "Maten serveras 11.00 till sent. Cocktails måndag till lördag från 17.",
      "foot.part": "en del av Lykke Kaffegårdar",
      "foot.note": "Ett designförslag, inte den officiella sidan. Bilder och innehåll tillhör Lykke Nytorget.",
      open: "Öppet nu · stänger ", opens: "Stängt · öppnar ", late: "sent", today: "Idag", day: ["Söndag", "Måndag", "Tisdag", "Onsdag", "Torsdag", "Fredag", "Lördag"],
      tom: "i morgon "
    },
    en: {
      skip: "Skip to content", book: "Book a table",
      "nav.menu": "Menu", "nav.live": "Lykke Live", "nav.about": "About us", "nav.party": "Party", "nav.find": "Find us",
      "hero.sub": "Coffee, food, cocktails and live music at Nytorget.",
      "hero.live": "Live music", "hero.menu": "Menu",
      "day.eyebrow": "Open", "day.title": "A day at Lykke",
      "day.t1": "Coffee & breakfast", "day.p1": "From 9 am. Coffee, fika and breakfast.",
      "day.t2": "Food", "day.p2": "From 11 am until late.",
      "day.t3": "Cocktails", "day.p3": "Monday to Saturday from 5 pm.",
      "day.t4": "Live music", "day.p4": "Thursday and Friday. Concert at 8 pm.",
      "menu.eyebrow": "Food & drinks", "menu.title": "The menu",
      "menu.lead": "Food from 11 am until late. Coffee and fika all day.",
      "menu.fine": "Prices in SEK. Ask us about allergies.",
      "next.label": "Next live night", "next.doors": "Doors 7 pm · concert 8 pm", "next.today": "Tonight", "live.eyebrow": "Lykke Live", "live.title": "Live music",
      "live.p1": "Intimate concerts every Thursday and Friday.",
      "live.f1": "doors open", "live.f2": "concert starts", "live.f3": "seated and standing", "live.f4": "ID required",
      "live.p2": "Seats are not numbered. You can eat before or during the concert.",
      "live.tickets": "Programme", "live.play": "Want to play here?", "live.recent": "Recently on stage", "live.upcoming": "Upcoming",
      "about.eyebrow": "About us", "about.title": "About Lykke",
      "about.p1": "Lykke Nytorget is part of Lykke Coffee Farms. We roast our own coffee from our own farms and serve it with food, bakes and cocktails.",
      "about.p2": "Coffee and tea are also for sale in the shop.",
      "about.q": "No one and nothing should be harmed when we enjoy a good cup of coffee.",
      "about.rt": "The roastery",
      "about.rp": "Our roastery is in Hökarängen, in an old coal power station.",
      "about.rp2": "Lykke Nytorget is part of Lykke Coffee Farms.",
      "party.eyebrow": "Party", "party.title": "Party at Lykke",
      "party.p": "From 40 guests. Seated max 55, mingle max 85.",
      "party.r1": "Room rental, the Studio (min. 40 guests)", "party.r2": "DJ from", "party.r3": "DJ booth rental", "party.r4": "Smoke machine", "party.r5": "Technician, live music (per hour)",
      "party.fine": "Prices in SEK.", "party.cta": "Ask about a party",
      "faq.eyebrow": "Good to know", "faq.title": "FAQ",
      "faq.q1": "Are dogs welcome?", "faq.a1": "Yes, but not on the tables and couches.",
      "faq.q2": "Do you do catering?", "faq.a2": "Yes. Email nytorget@lykkegardar.se.",
      "faq.q3": "Can I book the venue for private or corporate events?", "faq.a3": "Usually, yes. See Party above or email us.",
      "faq.q4": "Can I work on my laptop?", "faq.a4": "Yes, in the Studio on weekdays. Not on weekends and not in the lunch room.",
      "find.eyebrow": "Find us", "find.dir": "Directions", "find.hours": "Opening hours",
      "find.fine": "Food is served 11 am until late. Cocktails Monday to Saturday from 5 pm.",
      "foot.part": "part of Lykke Coffee Farms",
      "foot.note": "A design proposal, not the official site. Images and content belong to Lykke Nytorget.",
      open: "Open now · closes ", opens: "Closed · opens ", late: "late", today: "Today", day: ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
      tom: "tomorrow "
    }
  };

  /* ---------- data ---------- */
  var MENU = [], GIGS = [], HOURS = { 0: [9, 18], 1: [9, 17], 2: [9, 17], 3: [9, 24], 4: [9, 24], 5: [9, 24], 6: [9, 24] };

  var lang = (localStorage.getItem("lykke-lang") || ((navigator.language || "sv").indexOf("sv") === 0 ? "sv" : "en"));
  var tab = "mat";

  function $(s, r) { return (r || document).querySelector(s); }
  function $$(s, r) { return Array.prototype.slice.call((r || document).querySelectorAll(s)); }
  function pad(n) { return (n < 10 ? "0" : "") + n; }

  /* ---------- Stockholm time ---------- */
  function sthlm() {
    var p = new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Stockholm", weekday: "short", hour: "numeric", minute: "numeric", hour12: false }).formatToParts(new Date());
    var o = {}; p.forEach(function (x) { o[x.type] = x.value; });
    var wd = { Sun: 0, Mon: 1, Tue: 2, Wed: 3, Thu: 4, Fri: 5, Sat: 6 }[o.weekday];
    return { wd: wd, h: (parseInt(o.hour, 10) % 24) + parseInt(o.minute, 10) / 60 };
  }
  function hoursText(h) { return h[1] >= 24 ? pad(h[0]) + "–" + T[lang].late : pad(h[0]) + "–" + pad(h[1]); }

  function renderOpen() {
    var n = sthlm(), t = T[lang], h = HOURS[n.wd], el = $("#openNow"), txt;
    var open = n.h >= h[0] && n.h < h[1];
    if (open) txt = t.open + (h[1] >= 24 ? t.late : pad(h[1]) + ":00");
    else if (n.h < h[0]) txt = t.opens + pad(h[0]) + ":00";
    else { var nx = HOURS[(n.wd + 1) % 7]; txt = t.opens + t.tom + pad(nx[0]) + ":00"; }
    el.classList.toggle("is-open", open);
    $("span", el).textContent = txt;
  }

  function renderNext() {
    var n = sthlm(), t = T[lang], fe = futureEvents()[0];
    if (fe) {
      $("#nextWhen").textContent = fmtDate(fe.date, { weekday: "long", day: "numeric", month: "long" });
      $("#nextDoors").textContent = fe.title + (fe.time ? " · " + fe.time.replace(":", ".") : "");
      return;
    }
    var best = null;
    for (var d = 0; d < 8 && best === null; d++) {
      var wd = (n.wd + d) % 7;
      if ((wd === 4 || wd === 5) && !(d === 0 && n.h >= 22)) best = d;
    }
    $("#nextWhen").textContent = best === 0 ? t.today : t.day[(n.wd + best) % 7];
    $("#nextDoors").textContent = t["next.doors"];
  }

  function renderHours() {
    var t = T[lang], n = sthlm(), rows = [[1, 2], [3, 6], [0]];
    var labels = lang === "sv" ? ["Måndag – Tisdag", "Onsdag – Lördag", "Söndag"] : ["Monday – Tuesday", "Wednesday – Saturday", "Sunday"];
    $("#hoursTable").innerHTML = rows.map(function (r, i) {
      var days = r.length === 2 ? [r[0], r[1]] : [r[0]];
      var inRange = r.length === 2 ? (n.wd >= r[0] && n.wd <= r[1]) : n.wd === r[0];
      return '<tr class="' + (inRange ? "today" : "") + '"><td>' + labels[i] + "</td><td>" + hoursText(HOURS[days[0]]) + "</td></tr>";
    }).join("");
  }

  function renderTabs() {
    var box = $("#menuTabs");
    box.innerHTML = MENU.map(function (m) {
      return '<button type="button" role="tab" data-tab="' + m.id + '" aria-selected="' + (m.id === tab) + '">' + m[lang] + "</button>";
    }).join("");
  }
  function renderMenu() {
    var m = MENU.filter(function (x) { return x.id === tab; })[0], i = 0;
    $("#menuList").innerHTML = m.groups.map(function (g) {
      return '<h3 class="menu__group">' + g.g + "</h3>" + g.items.map(function (it) {
        return '<div class="item" style="animation-delay:' + (i++ * 40) + 'ms"><div><span>' + it[0] + "</span>" + (it[1] ? "<b>" + it[1] + "</b>" : "") + "</div>" + (it[2] ? "<p>" + it[2] + "</p>" : "") + "</div>";
      }).join("");
    }).join("");
  }
  var LIVE = { banner: { on: false }, events: [] };
  function todayStr() { return new Intl.DateTimeFormat("sv-SE", { timeZone: "Europe/Stockholm" }).format(new Date()); }
  function fmtDate(d, opt) { return new Intl.DateTimeFormat(lang === "sv" ? "sv-SE" : "en-GB", Object.assign({ timeZone: "UTC" }, opt)).format(new Date(d + "T00:00:00Z")); }
  function safeUrl(u) { return /^https?:\/\//i.test(u || "") ? u : ""; }
  function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
  function futureEvents() { var t = todayStr(); return LIVE.events.filter(function (e) { return e.date >= t; }); }

  function renderBanner() {
    var b = $("#banner"), on = LIVE.banner && LIVE.banner.on && LIVE.banner.text;
    b.hidden = !on; if (!on) return;
    b.textContent = LIVE.banner.text;
    var u = safeUrl(LIVE.banner.link);
    if (u) { b.href = u; b.target = "_blank"; b.rel = "noopener"; } else { b.removeAttribute("href"); }
  }
  function renderGigs() {
    var t = todayStr(), box = $("#gigs"); box.textContent = "";
    var past = LIVE.events.filter(function (e) { return e.kind === "concert" && e.date < t; }).reverse()
      .map(function (e) { return [e.title, fmtDate(e.date, { day: "numeric", month: "short" })]; });
    var seen = {};
    past.concat(GIGS).filter(function (g) { var k = g[0].toLowerCase(); if (seen[k]) return false; seen[k] = 1; return true; }).slice(0, 14).forEach(function (g) {
      var li = el("li", null, g[0]); if (g[1]) li.appendChild(el("small", null, g[1])); box.appendChild(li);
    });
  }
  function renderEvents() {
    var list = futureEvents(), box = $("#eventList"); box.textContent = "";
    $("#events").hidden = !list.length;
    list.forEach(function (e) {
      var li = el("li", "ev ev--" + e.kind);
      var d = el("time", "ev__date"); d.appendChild(el("b", null, fmtDate(e.date, { day: "numeric" }))); d.appendChild(el("span", null, fmtDate(e.date, { month: "short" })));
      var body = el("div", "ev__body");
      var meta = fmtDate(e.date, { weekday: "long" }) + (e.time ? " · " + e.time.replace(":", ".") : "");
      body.appendChild(el("small", null, (e.kind === "concert" ? (lang === "sv" ? "Konsert" : "Concert") : "Event") + " · " + meta));
      body.appendChild(el("h4", null, e.title));
      if (e.text) body.appendChild(el("p", null, e.text));
      var u = safeUrl(e.link);
      if (u) { var a = el("a", "link", lang === "sv" ? "Läs mer" : "Read more"); a.href = u; a.target = "_blank"; a.rel = "noopener"; body.appendChild(a); }
      li.appendChild(d); li.appendChild(body); box.appendChild(li);
    });
  }
  function renderLive() { renderBanner(); renderGigs(); renderEvents(); renderNext(); }

  function applyLang() {
    var t = T[lang];
    document.documentElement.lang = lang;
    $$("[data-i18n]").forEach(function (el) { var v = t[el.getAttribute("data-i18n")]; if (v != null) el.innerHTML = v; });
    $$("[data-lang]").forEach(function (b) { b.classList.toggle("on", b.getAttribute("data-lang") === lang); });
    renderTabs(); renderMenu(); renderOpen(); renderHours(); renderLive();
  }

  /* ---------- events ---------- */
  $("#lang").addEventListener("click", function () {
    lang = lang === "sv" ? "en" : "sv";
    localStorage.setItem("lykke-lang", lang);
    applyLang();
  });
  $("#menuTabs").addEventListener("click", function (e) {
    var b = e.target.closest("button"); if (!b) return;
    tab = b.getAttribute("data-tab"); renderTabs(); renderMenu();
  });
  var burger = $("#burger");
  function closeMenu() { document.body.classList.remove("menu-open"); burger.setAttribute("aria-expanded", "false"); }
  burger.addEventListener("click", function () {
    var o = document.body.classList.toggle("menu-open"); burger.setAttribute("aria-expanded", o);
  });
  $$("#nav a").forEach(function (a) { a.addEventListener("click", closeMenu); });

  var top = $("#top");
  var bar = $("#progress"), heroBg = $(".hero__bg");
  function onScroll() {
    var max = document.documentElement.scrollHeight - innerHeight;
    bar.style.width = (max > 0 ? scrollY / max * 100 : 0) + "%";
    if (heroBg && scrollY < innerHeight) heroBg.style.translate = "0 " + (scrollY * .25) + "px"; top.classList.toggle("is-solid", window.scrollY > 40 || document.body.classList.contains("menu-open")); }
  window.addEventListener("scroll", onScroll, { passive: true }); onScroll();

  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (es) {
      es.forEach(function (e) { if (e.isIntersecting) { e.target.classList.add("in"); io.unobserve(e.target); } });
    }, { threshold: .12, rootMargin: "0px 0px -6% 0px" });
    $$(".reveal").forEach(function (el, i) { el.style.transitionDelay = (i % 4) * 70 + "ms"; io.observe(el); });
  } else { $$(".reveal").forEach(function (el) { el.classList.add("in"); }); }

  function start() { applyLang(); setInterval(renderOpen, 60000); }
  fetch("content.json").then(function (r) { return r.json(); }).then(function (c) {
    MENU = c.menu || []; GIGS = c.recent || []; HOURS = c.hours || HOURS;
  }).catch(function () {}).then(function () {
    return fetch("/lykke/api/live", { cache: "no-store" }).then(function (r) { return r.json(); }).then(function (l) {
      LIVE = { banner: l.banner || { on: false }, events: l.events || [] };
    }).catch(function () {});
  }).then(start);
})();
