(function () {
  "use strict";
  var KEY_NAME = "lykke-admin-key";
  var key = sessionStorage.getItem(KEY_NAME) || "";
  var events = [];

  function $(s) { return document.querySelector(s); }
  function mk(tag, props, kids) {
    var e = document.createElement(tag);
    Object.keys(props || {}).forEach(function (k) { if (k === "text") e.textContent = props[k]; else e[k] = props[k]; });
    (kids || []).forEach(function (c) { e.appendChild(c); });
    return e;
  }
  function labelled(text, input) { var l = mk("label", { text: text + " " }); l.appendChild(input); return l; }
  function api(method, body) {
    return fetch("/lykke/api/live", {
      method: method,
      headers: Object.assign({ "X-Lykke-Key": key }, body ? { "Content-Type": "application/json" } : {}),
      body: body ? JSON.stringify(body) : undefined
    });
  }

  function show(data) {
    $("#login").hidden = true; $("#editor").hidden = false;
    $("#bOn").checked = !!(data.banner && data.banner.on);
    $("#bText").value = (data.banner && data.banner.text) || "";
    $("#bLink").value = (data.banner && data.banner.link) || "";
    events = (data.events || []).slice();
    draw();
  }

  function draw() {
    var box = $("#list"); box.textContent = "";
    if (!events.length) box.appendChild(mk("p", { className: "hint", text: "Inget upplagt än. Tryck på Lägg till." }));
    events.forEach(function (e, i) {
      var date = mk("input", { type: "date", value: e.date || "", required: true });
      var time = mk("input", { type: "time", value: e.time || "" });
      var kind = mk("select"); [["concert", "Konsert"], ["event", "Event"]].forEach(function (o) { var op = mk("option", { value: o[0], text: o[1] }); if (e.kind === o[0]) op.selected = true; kind.appendChild(op); });
      var title = mk("input", { value: e.title || "", maxLength: 80, placeholder: "Artist eller namn på eventet" });
      var text = mk("textarea", { value: e.text || "", maxLength: 600, placeholder: "Kort beskrivning (valfritt)" });
      var link = mk("input", { type: "url", value: e.link || "", placeholder: "https:// (biljetter eller mer information)" });
      date.oninput = function () { e.date = date.value; }; time.oninput = function () { e.time = time.value; };
      kind.onchange = function () { e.kind = kind.value; }; title.oninput = function () { e.title = title.value; };
      text.oninput = function () { e.text = text.value; }; link.oninput = function () { e.link = link.value; };
      var del = mk("button", { type: "button", className: "del", text: "Ta bort" });
      del.onclick = function () { if (confirm("Ta bort \"" + (e.title || "posten") + "\"?")) { events.splice(i, 1); draw(); } };
      var grid = mk("div", { className: "grid" }, [labelled("Datum", date), labelled("Tid", time), labelled("Typ", kind)]);
      box.appendChild(mk("div", { className: "ev-edit" }, [grid, labelled("Titel", title), labelled("Text", text), labelled("Länk", link), del]));
    });
  }

  function message(el, text, err) { el.textContent = text; el.className = "msg" + (err ? " err" : ""); }

  function login(k) {
    key = k;
    return fetch("/lykke/api/can-edit", { headers: { "X-Lykke-Key": key } }).then(function (r) {
      if (!r.ok) throw new Error("no");
      sessionStorage.setItem(KEY_NAME, key);
      return fetch("/lykke/api/live", { cache: "no-store" }).then(function (x) { return x.json(); }).then(show);
    });
  }

  $("#loginForm").addEventListener("submit", function (ev) {
    ev.preventDefault();
    message($("#loginMsg"), "");
    login($("#key").value).catch(function () { message($("#loginMsg"), "Fel lösenord, eller så är redigering inte påslagen.", true); });
  });

  $("#add").addEventListener("click", function () {
    var d = new Date(); var iso = d.getFullYear() + "-" + ("0" + (d.getMonth() + 1)).slice(-2) + "-" + ("0" + d.getDate()).slice(-2);
    events.push({ id: "", date: iso, time: "20:00", kind: "concert", title: "", text: "", link: "" });
    draw();
  });

  $("#save").addEventListener("click", function () {
    var out = $("#saveMsg"); message(out, "Sparar...");
    var body = {
      banner: { on: $("#bOn").checked, text: $("#bText").value, link: $("#bLink").value },
      events: events
    };
    api("POST", body).then(function (r) {
      if (r.status === 401) throw new Error("Inloggningen gäller inte längre. Ladda om sidan.");
      if (!r.ok) throw new Error("Det gick inte att spara.");
      return r.json();
    }).then(function (saved) {
      var dropped = events.length - saved.events.length;
      show(saved);
      message(out, "Sparat." + (dropped > 0 ? " " + dropped + " rad(er) hoppades över: titel och datum måste fyllas i." : ""));
    }).catch(function (e) { message(out, e.message, true); });
  });

  if (key) login(key).catch(function () { sessionStorage.removeItem(KEY_NAME); });
})();
