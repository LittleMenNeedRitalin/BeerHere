// Colour theme: the toggle button, and keeping the choice.
//
// The choice is saved in a cookie as well as local storage, so the server can write the right theme into the HTML it
// sends (no dark flash, and moving between pages keeps it). Blazor swaps parts of the page on navigation; if that
// ever touches the theme on <html>, the saved choice is put back.
(() => {
    const key = 'beerhere-theme';
    const COLORS = { dark: '#101210', light: '#f4f2ec' };

    const readCookie = () => { const m = document.cookie.match(/(?:^|;\s*)beerhere-theme=(light|dark)/); return m ? m[1] : null; };
    const readStored = () => { try { return localStorage.getItem(key); } catch { return null; } };
    const preferred = () => ((readCookie() || readStored()) === 'light' ? 'light' : 'dark');

    const save = theme => {
        try { localStorage.setItem(key, theme); } catch { }
        document.cookie = key + '=' + theme + '; path=/; max-age=31536000; SameSite=Lax' + (location.protocol === 'https:' ? '; Secure' : '');
    };

    const apply = theme => {
        document.documentElement.dataset.theme = theme;
        const icon = document.getElementById('theme-toggle-icon');
        const button = document.getElementById('theme-toggle');
        if (icon) icon.textContent = theme === 'dark' ? '☼' : '☾';
        if (button) {
            const label = theme === 'dark' ? 'Byt till ljust tema' : 'Byt till mörkt tema';
            button.setAttribute('aria-label', label);
            button.setAttribute('title', label);
        }
        const meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.setAttribute('content', COLORS[theme]);
    };

    apply(preferred());

    document.addEventListener('click', event => {
        if (!event.target.closest('#theme-toggle')) return;
        const next = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
        save(next);
        apply(next);
    });

    new MutationObserver(() => {
        if (document.documentElement.dataset.theme !== preferred()) apply(preferred());
    }).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    window.addEventListener('pageshow', () => apply(preferred()));
})();
