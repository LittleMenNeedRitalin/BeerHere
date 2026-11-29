// Colour theme: dark/light (the toggle button) and the colour palette (chosen on the settings page), and keeping both.
//
// Both choices are saved in a cookie as well as local storage, so the server can write them into the HTML it sends
// (no flash, and moving between pages keeps them). Blazor swaps parts of the page on navigation; if that ever
// touches <html>, the saved choice is put back. The sun/moon icon is switched by CSS from the theme-light class.
(() => {
    const key = "beerhere-theme";
    const paletteKey = "beerhere-palette";
    const COLORS = { dark: "#0b100e", light: "#f3f5ef" };
    const PALETTES = ["lime", "amber", "violet", "sky", "rose", "mint"];

    const readCookie = name => { const m = document.cookie.match(new RegExp("(?:^|;\\s*)" + name + "=([a-z]+)")); return m ? m[1] : null; };
    const readStored = name => { try { return localStorage.getItem(name); } catch { return null; } };
    const preferred = () => ((readCookie(key) || readStored(key)) === "light" ? "light" : "dark");
    const preferredPalette = () => {
        const p = readCookie(paletteKey) || readStored(paletteKey);
        return PALETTES.includes(p) ? p : "lime";
    };

    const write = (name, value) => {
        try { localStorage.setItem(name, value); } catch { }
        document.cookie = name + "=" + value + "; path=/; max-age=31536000; SameSite=Lax" + (location.protocol === "https:" ? "; Secure" : "");
    };

    const apply = theme => {
        const root = document.documentElement;
        if (root.dataset.theme !== theme) root.dataset.theme = theme;
        if (root.classList.contains("theme-light") !== (theme === "light")) root.classList.toggle("theme-light", theme === "light");
        const palette = preferredPalette();
        if (root.dataset.palette !== palette) root.dataset.palette = palette;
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
        const swatch = event.target.closest(".palette[data-palette]");
        if (swatch && PALETTES.includes(swatch.dataset.palette)) {
            write(paletteKey, swatch.dataset.palette);
            apply(preferred());
        }
    });

    new MutationObserver(() => apply(preferred())).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme", "data-palette", "class"] });
    window.addEventListener("pageshow", () => apply(preferred()));
})();
