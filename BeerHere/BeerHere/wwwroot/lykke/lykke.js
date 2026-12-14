(function () {
  "use strict";
  document.documentElement.classList.add("js");

  var BOOK = "https://app.bokabord.se/reservation/?hash=581640655a832836fce8d2ddcb61cb2a";

  /* ---------- translations (menu items stay in English, like the real menu) ---------- */
  var T = {
    sv: {
      skip: "Hoppa till innehållet", book: "Boka bord",
      "nav.menu": "Meny", "nav.live": "Lykke Live", "nav.about": "Om oss", "nav.party": "Fest", "nav.find": "Hitta hit",
      "hero.sub": "Egenrostat kaffe, hemmabakat, mat hela dagen, cocktails och livemusik. På Nytorgsgatan 38.",
      "hero.live": "Kommande musik", "hero.menu": "Se menyn",
      "day.eyebrow": "En dag på Lykke", "day.title": "Från första koppen till sista låten",
      "day.t1": "Kaffe & frukost", "day.p1": "Bryggkaffe, flat white och något nybakat. Yoghurtskål, overnight oats eller en frukosttallrik.",
      "day.t2": "Mat hela dagen", "day.p2": "Från 11 till sent: smörgåsar, sallader, pita, soppa och Lykkes zesty fries.",
      "day.t3": "Cocktails", "day.p3": "Måndag till lördag från 17. Raspberry GT, Dirty Negroni och Lychee Live.",
      "day.t4": "Lykke Live", "day.p4": "Torsdag och fredag öppnar dörrarna 19.00. Konserten börjar 20.00.",
      "menu.eyebrow": "Meny", "menu.title": "Det här är vi sugna på",
      "menu.lead": "Maten serveras 11.00 till sent. Kaffe och fika hela tiden. Menyn är på engelska, precis som hos oss.",
      "menu.fine": "Priser i SEK. Fråga oss om allergier.",
      "next.label": "Nästa livekväll", "next.doors": "Dörrar 19.00 · konsert 20.00", "next.today": "Ikväll", "live.eyebrow": "Lykke Live", "live.title": "Små scener. Stora ögonblick.",
      "live.p1": "Varje torsdag och fredag bjuder vi på intima konserter som sätter spår. Du kanske går hem med en ny favoritartist, en ny genre eller en förälskelse i basisten.",
      "live.f1": "dörrarna öppnar", "live.f2": "konserten startar", "live.f3": "sittande och stående", "live.f4": "leg krävs",
      "live.p2": "Platserna är inte numrerade, så kom i tid om du vill sitta. Du kan äta middag före eller under konserten.",
      "live.tickets": "Program & biljetter", "live.play": "Vill du spela här?", "live.recent": "Senast på scenen",
      "about.eyebrow": "Om oss", "about.title": "Ett riktigt bra kaffeprojekt",
      "about.p1": "Lykke Nytorget är platsen där våra kaffedrömmar blir verklighet, från våra egna kaffefarmer till din kopp i en obruten kedja. Vi öppnade den av helt egoistiska skäl: för att själva få njuta av välgjord mat, nybakat, riktigt bra cocktails och hantverksöl.",
      "about.p2": "Allt vi gillar, med andra ord. Kaffe och te kan du förstås köpa i butiken och ta med hem.",
      "about.q": "”Ingen och inget ska fara illa när vi njuter av en god kopp kaffe.”",
      "about.rt": "Hökarängen, a.k.a. Hökis",
      "about.rp": "Vårt rosteri i Stockholm ligger i ett gammalt kolkraftverk som förr värmde grannhusen. Nu värmer vi grannarna med hållbart producerat kaffe direkt från våra egna farmer.",
      "about.rp2": "Lykke Nytorget är en del av Lykke Kaffegårdar.",
      "party.eyebrow": "Fest på Lykke", "party.title": "Bjud in till din egen fest",
      "party.p": "Vänner, kollegor och andra härliga människor. Minst 40 personer. Sittande max 55, mingel max 85.",
      "party.r1": "Lokalhyra Studion (min. 40 pers.)", "party.r2": "DJ från", "party.r3": "Hyr DJ-bås", "party.r4": "Rökmaskin", "party.r5": "Tekniker, livemusik (per timme)",
      "party.fine": "Priser i SEK.", "party.cta": "Fråga om fest",
      "faq.eyebrow": "Bra att veta", "faq.title": "Vanliga frågor",
      "faq.q1": "Får man ta med hund?", "faq.a1": "Ja, vi älskar alla hundar i alla former och storlekar. Men de ska hålla sig borta från bord och soffor, tack! 🐕",
      "faq.q2": "Fixar ni catering?", "faq.a2": "Absolut! Mejla nytorget@lykkegardar.se med din förfrågan så hör vi av oss så fort vi kan.",
      "faq.q3": "Kan jag boka lokalen för privata eller företagsevent?", "faq.a3": "Ja, med största sannolikhet, och vi fixar en lösning som passar era behov. Se Fest ovan.",
      "faq.q4": "Får jag sitta med datorn?", "faq.a4": "Vi älskar att du stannar, även framför skärmen. Vi ber dig dock ta hänsyn till lunchgästerna och jobba nere i Studion vardagar. På helgerna är laptops och skärmar inte tillåtna.",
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
      "hero.sub": "Our own roasted coffee, fresh bakes, food all day, cocktails and live music. At Nytorgsgatan 38.",
      "hero.live": "Upcoming music", "hero.menu": "See the menu",
      "day.eyebrow": "A day at Lykke", "day.title": "From the first cup to the last song",
      "day.t1": "Coffee & breakfast", "day.p1": "Filter coffee, flat white and something freshly baked. Yoghurt bowl, overnight oats or a breakfast plate.",
      "day.t2": "Food all day", "day.p2": "From 11 until late: sandwiches, salads, pita, soup and Lykke's zesty fries.",
      "day.t3": "Cocktails", "day.p3": "Monday to Saturday from 5 pm. Raspberry GT, Dirty Negroni and Lychee Live.",
      "day.t4": "Lykke Live", "day.p4": "Thursday and Friday doors open at 7 pm. The concert starts at 8 pm.",
      "menu.eyebrow": "Menu", "menu.title": "What we're craving",
      "menu.lead": "Food is served 11 am until late. Coffee and fika all the time.",
      "menu.fine": "Prices in SEK. Ask us about allergies.",
      "next.label": "Next live night", "next.doors": "Doors 7 pm · concert 8 pm", "next.today": "Tonight", "live.eyebrow": "Lykke Live", "live.title": "Small stages. Big moments.",
      "live.p1": "Every Thursday and Friday we host intimate concerts that leave a mark. You might go home with a new favourite artist, a new genre or a crush on the bass player.",
      "live.f1": "doors open", "live.f2": "concert starts", "live.f3": "seated and standing", "live.f4": "ID required",
      "live.p2": "Seats are not numbered, so come early if you want to sit. You can have dinner before or during the concert.",
      "live.tickets": "Programme & tickets", "live.play": "Want to play here?", "live.recent": "Recently on stage",
      "about.eyebrow": "About us", "about.title": "A seriously good coffee project",
      "about.p1": "Lykke Nytorget is where our coffee dreams come true, from our own coffee farms to your cup in an unbroken chain. We opened it for entirely selfish reasons: to enjoy well-made food, fresh bakes, really good cocktails and craft beer ourselves.",
      "about.p2": "All the things we like, in other words. Coffee and tea can of course be bought in the shop to take home.",
      "about.q": "“No one and nothing should be harmed when we enjoy a good cup of coffee.”",
      "about.rt": "Hökarängen, a.k.a. Hökis",
      "about.rp": "Our roastery in Stockholm sits in an old coal power station that used to heat the neighbouring houses. Now we warm the neighbours with sustainably produced coffee straight from our own farms.",
      "about.rp2": "Lykke Nytorget is part of Lykke Coffee Farms.",
      "party.eyebrow": "Party at Lykke", "party.title": "Throw your own party",
      "party.p": "Friends, colleagues and other lovely people. Minimum 40 guests. Seated max 55, mingle max 85.",
      "party.r1": "Room rental, the Studio (min. 40 guests)", "party.r2": "DJ from", "party.r3": "DJ booth rental", "party.r4": "Smoke machine", "party.r5": "Technician, live music (per hour)",
      "party.fine": "Prices in SEK.", "party.cta": "Ask about a party",
      "faq.eyebrow": "Good to know", "faq.title": "FAQ",
      "faq.q1": "Are dogs welcome?", "faq.a1": "Yes, we love all dogs of all shapes and sizes. They just need to stay off the tables and couches, thanks! 🐕",
      "faq.q2": "Do you do catering?", "faq.a2": "Absolutely! Email nytorget@lykkegardar.se with your request and we'll get back to you as soon as we can.",
      "faq.q3": "Can I book the venue for private or corporate events?", "faq.a3": "Most likely yes, and we'll find a solution that fits your needs. See Party above.",
      "faq.q4": "Can I work on my laptop?", "faq.a4": "We love that you stay, even in front of a screen. Please be considerate of lunch guests and work downstairs in the Studio on weekdays. Laptops and screens are not allowed on weekends.",
      "find.eyebrow": "Find us", "find.dir": "Directions", "find.hours": "Opening hours",
      "find.fine": "Food is served 11 am until late. Cocktails Monday to Saturday from 5 pm.",
      "foot.part": "part of Lykke Coffee Farms",
      "foot.note": "A design proposal, not the official site. Images and content belong to Lykke Nytorget.",
      open: "Open now · closes ", opens: "Closed · opens ", late: "late", today: "Today", day: ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
      tom: "tomorrow "
    }
  };

  /* ---------- data ---------- */
  var MENU = [
    { id: "fika", sv: "Fika", en: "Fika", groups: [
      { g: "Bakat", items: [["Churro croissant", 125, "Cinnamon sugar, dulce de leche"], ["Loaded banana bread", 75], ["Cookie monster", 75], ["Blueberry bacon pancakes", 125]] },
      { g: "Snacks", items: [["Zesty fries", 115], ["Tangy crisps", 85], ["Sweet n Salty", 139]] }
    ]},
    { id: "mat", sv: "Mat", en: "Food", groups: [
      { g: "Från 11.00", items: [["Rueben", 179], ["Creamy Mushroom", 169], ["Spicy Tuna", 179], ["Chèvre sallad", 169], ["Scram", 149], ["Lykkes Pita", 199], ["Burrito Bowl", 199], ["Tomato soup", 149]] }
    ]},
    { id: "dryck", sv: "Kaffe & mer", en: "Coffee & more", groups: [
      { g: "Kaffe", items: [["Filter coffee", null, "Roasted in Hökarängen"], ["Flat white", null], ["Cappuccino", null], ["Latte", null]] }
    ]},
    { id: "cocktails", sv: "Cocktails", en: "Cocktails", groups: [
      { g: "Mån–lör från 17.00", items: [["Bam Bam Martini", 145], ["Raspberry GT", null], ["Dirty Negroni", null], ["Lychee Live", null]] }
    ]},
    { id: "vin", sv: "Vin", en: "Wine", groups: [
      { g: "Vitt", items: [["Valmont Blanc", "575 / 120", "Flaska / glas"]] }
    ]}
  ];
  var GIGS = [["Joel Amrén", "11 dec"], ["Joel Burman", "10 dec"], ["One Legged Gardener", "4 dec"], ["Noel Zero"], ["MÄRTA"], ["No Clüe"], ["LOVIS"], ["Casper Lewin"], ["Mi Von Ahn"]];
  // 0 = Sunday. [open, close]; close 24+ means "late"
  var HOURS = { 0: [9, 18], 1: [9, 17], 2: [9, 17], 3: [9, 24], 4: [9, 24], 5: [9, 24], 6: [9, 24] };

  var lang = (localStorage.getItem("lykke-lang") || ((navigator.language || "sv").indexOf("sv") === 0 ? "sv" : "en"));
  var tab = "fika";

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
    var n = sthlm(), t = T[lang], best = null;
    for (var d = 0; d < 8 && best === null; d++) {
      var wd = (n.wd + d) % 7;
      if ((wd === 4 || wd === 5) && !(d === 0 && n.h >= 22)) best = d;
    }
    var wd2 = (n.wd + best) % 7;
    $("#nextWhen").textContent = best === 0 ? t.today : t.day[wd2];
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
  function renderGigs() {
    $("#gigs").innerHTML = GIGS.map(function (g) { return "<li>" + g[0] + (g[1] ? "<small>" + g[1] + "</small>" : "") + "</li>"; }).join("");
  }

  function applyLang() {
    var t = T[lang];
    document.documentElement.lang = lang;
    $$("[data-i18n]").forEach(function (el) { var v = t[el.getAttribute("data-i18n")]; if (v != null) el.innerHTML = v; });
    $$("[data-lang]").forEach(function (b) { b.classList.toggle("on", b.getAttribute("data-lang") === lang); });
    renderTabs(); renderMenu(); renderOpen(); renderHours(); renderNext();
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

  renderGigs();
  applyLang();
  setInterval(renderOpen, 60000);
})();
