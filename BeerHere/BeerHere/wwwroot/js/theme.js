// Colour theme: the toggle button, and keeping the choice.
//
// The choice is saved in a cookie as well as local storage, so the server can write the right theme into the HTML it
// sends (no flash, and moving between pages keeps it). Blazor swaps parts of the page on navigation; if that ever
// touches <html>, the saved choice is put back. The sun/moon icon is switched by CSS from the theme-light class.
(() => {
    const key = "beerhere-theme";
    const COLORS = { dark: "#090a0a", light: "#f4f1e9" };

    const readCookie = () => { const m = document.cookie.match(/(?:^|;\s*)beerhere-theme=(light|dark)/); return m ? m[1] : null; };
    const readStored = () => { try { return localStorage.getItem(key); } catch { return null; } };
    const preferred = () => ((readCookie() || readStored()) === "light" ? "light" : "dark");

    const save = theme => {
        try { localStorage.setItem(key, theme); } catch { }
        document.cookie = key + "=" + theme + "; path=/; max-age=31536000; SameSite=Lax" + (location.protocol === "https:" ? "; Secure" : "");
    };

    const apply = theme => {
        const root = document.documentElement;
        if (root.dataset.theme !== theme) root.dataset.theme = theme;
        if (root.classList.contains("theme-light") !== (theme === "light")) root.classList.toggle("theme-light", theme === "light");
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
        if (!event.target.closest("#theme-toggle")) return;
        const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
        save(next);
        apply(next);
    });

    new MutationObserver(() => apply(preferred())).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme", "class"] });
    window.addEventListener("pageshow", () => apply(preferred()));
})();
