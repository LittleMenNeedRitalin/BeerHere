// Appearance: dark/light (the toggle button), the colour palette, the Christmas season and the map skin, and keeping them.
//
// The choices are saved in a cookie as well as local storage, so the server can write the right ones into the HTML it
// sends (no flash, and moving between pages keeps them). Blazor swaps parts of the page on navigation; if that ever
// touches <html>, the saved choices are put back. The sun/moon icon is switched by CSS from the theme-light class.
(() => {
    const key = "beerhere-theme";
    const paletteKey = "beerhere-palette";
    const modeKey = "beerhere-mode";         // normal | xeno | ito | millennium
    const seasonKey = "beerhere-season";     // auto (1-24 December) | on | off
    const skinKey = "beerhere-mapskin";      // auto | jul | liberty | bright | positron | dark | fiord
    const COLORS = { dark: "#101713", light: "#f3f5ef" };
    const PALETTES = ["lime", "amber", "violet", "sky", "rose", "mint"];
    const MODES = ["normal", "xeno", "ito", "millennium"];
    const SEASONS = ["auto", "on", "off"];
    const SKINS = ["auto", "jul", "liberty", "bright", "positron", "dark", "fiord"];

    const readCookie = name => { const m = document.cookie.match(new RegExp("(?:^|;\\s*)" + name + "=([a-z]+)")); return m ? m[1] : null; };
    const readStored = name => { try { return localStorage.getItem(name); } catch { return null; } };
    const pick = (name, allowed, fallback) => { const v = readCookie(name) || readStored(name); return allowed.includes(v) ? v : fallback; };
    const preferred = () => ((readCookie(key) || readStored(key)) === "light" ? "light" : "dark");

    const write = (name, value) => {
        try { localStorage.setItem(name, value); } catch { }
        document.cookie = name + "=" + value + "; path=/; max-age=31536000; SameSite=Lax" + (location.protocol === "https:" ? "; Secure" : "");
    };

    // 1-24 December, by Swedish time (the same rule as on the server).
    const inChristmasWindow = () => {
        try {
            const parts = new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Stockholm", month: "numeric", day: "numeric" }).formatToParts(new Date());
            const month = +parts.find(p => p.type === "month").value, day = +parts.find(p => p.type === "day").value;
            return month === 12 && day >= 1 && day <= 24;
        } catch {
            const now = new Date();
            return now.getMonth() === 11 && now.getDate() <= 24;
        }
    };
    const seasonOn = () => { const p = pick(seasonKey, SEASONS, "auto"); return p === "on" || (p === "auto" && inChristmasWindow()); };

    // ---- Snow: a light, non-interactive layer over the whole app ----
    let snow = null;
    const startSnow = () => {
        if (snow || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
        const canvas = document.createElement("canvas");
        canvas.id = "snow";
        canvas.setAttribute("aria-hidden", "true");
        document.body.appendChild(canvas);
        const ctx = canvas.getContext("2d");
        let w = 0, h = 0, flakes = [], frame = 0, last = 0;

        const resize = () => {
            const dpr = Math.min(devicePixelRatio || 1, 2);
            w = innerWidth; h = innerHeight;
            canvas.width = w * dpr; canvas.height = h * dpr;
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
            const count = Math.round(Math.min(110, Math.max(35, w / 12)));
            flakes = Array.from({ length: count }, () => ({
                x: Math.random() * w, y: Math.random() * h, r: 1 + Math.random() * 2.4,
                v: 18 + Math.random() * 34, sway: Math.random() * Math.PI * 2, amp: 8 + Math.random() * 18,
            }));
        };
        const tick = now => {
            frame = requestAnimationFrame(tick);
            if (document.hidden) { last = now; return; }
            const dt = Math.min(0.05, (now - last) / 1000 || 0.016);
            last = now;
            ctx.clearRect(0, 0, w, h);
            ctx.fillStyle = document.documentElement.dataset.theme === "light" ? "rgba(120,160,205,.55)" : "rgba(255,255,255,.7)";
            for (const f of flakes) {
                f.y += f.v * dt;
                f.sway += dt;
                const x = f.x + Math.sin(f.sway) * f.amp;
                if (f.y > h + 5) { f.y = -5; f.x = Math.random() * w; }
                ctx.beginPath();
                ctx.arc(x, f.y, f.r, 0, Math.PI * 2);
                ctx.fill();
            }
        };
        resize();
        addEventListener("resize", resize);
        frame = requestAnimationFrame(tick);
        snow = { canvas, stop() { cancelAnimationFrame(frame); removeEventListener("resize", resize); canvas.remove(); } };
    };
    const stopSnow = () => { if (snow) { snow.stop(); snow = null; } };

    const apply = theme => {
        const root = document.documentElement;
        if (root.dataset.theme !== theme) root.dataset.theme = theme;
        if (root.classList.contains("theme-light") !== (theme === "light")) root.classList.toggle("theme-light", theme === "light");
        const mode = pick(modeKey, MODES, "normal");
        if (mode !== "normal") { if (root.dataset.mode !== mode) root.dataset.mode = mode; } else if ("mode" in root.dataset) delete root.dataset.mode;
        const palette = pick(paletteKey, PALETTES, "lime");
        if (root.dataset.palette !== palette) root.dataset.palette = palette;

        // Christmas look, and which map skin follows from it
        const christmas = seasonOn();
        if (christmas) { if (root.dataset.season !== "christmas") root.dataset.season = "christmas"; }
        else if ("season" in root.dataset) delete root.dataset.season;
        const skinPref = pick(skinKey, SKINS, "auto");
        const skin = skinPref === "auto" ? (mode === "ito" ? "positron" : mode === "millennium" ? "fiord" : christmas ? "jul" : theme === "light" ? "liberty" : "dark") : skinPref;   // Ito is paper: a pale map
        if (root.dataset.mapskin !== skin) root.dataset.mapskin = skin;
        // what is chosen (not what is shown), so the settings page can mark the active button
        const seasonPref = pick(seasonKey, SEASONS, "auto");
        if (root.dataset.seasonPref !== seasonPref) root.dataset.seasonPref = seasonPref;
        if (root.dataset.skinPref !== skinPref) root.dataset.skinPref = skinPref;

        if (christmas && document.body) startSnow(); else stopSnow();

        const button = document.getElementById("theme-toggle");
        if (button) {
            const label = theme === "dark" ? "Byt till ljust tema" : "Byt till mörkt tema";
            button.setAttribute("aria-label", label);
            button.setAttribute("title", label);
        }
        const meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.setAttribute("content", COLORS[theme]);
    };

    apply(preferred());

    document.addEventListener("click", event => {
        if (event.target.closest("#theme-toggle")) {
            const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
            write(key, next);
            apply(next);
            return;
        }
        const modeBtn = event.target.closest("[data-mode-opt]");
        if (modeBtn && MODES.includes(modeBtn.dataset.modeOpt)) { write(modeKey, modeBtn.dataset.modeOpt); apply(preferred()); return; }
        const swatch = event.target.closest(".palette[data-palette]");
        if (swatch && PALETTES.includes(swatch.dataset.palette)) { write(paletteKey, swatch.dataset.palette); apply(preferred()); return; }
        const season = event.target.closest("[data-season-opt]");
        if (season && SEASONS.includes(season.dataset.seasonOpt)) { write(seasonKey, season.dataset.seasonOpt); apply(preferred()); return; }
        const skin = event.target.closest("[data-skin-opt]");
        if (skin && SKINS.includes(skin.dataset.skinOpt)) { write(skinKey, skin.dataset.skinOpt); apply(preferred()); }
    });

    new MutationObserver(() => apply(preferred())).observe(document.documentElement,
        { attributes: true, attributeFilter: ["data-theme", "data-palette", "data-season", "data-mapskin", "data-mode", "class"] });
    // the snow layer lives in <body>; if a page swap removes it, put it back
    new MutationObserver(() => { if (snow && !snow.canvas.isConnected) { const s = snow; snow = null; s.stop(); apply(preferred()); } })
        .observe(document.body || document.documentElement, { childList: true });
    window.addEventListener("pageshow", () => apply(preferred()));
})();
