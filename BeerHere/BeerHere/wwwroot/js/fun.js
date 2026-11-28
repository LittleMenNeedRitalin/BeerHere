// Small celebrations. Loaded as a normal script so Blazor can call the functions on `window`.
(function () {
    const themeKey = 'beerhere-theme';
    const readCookie = () => { const m = document.cookie.match(/(?:^|;s*)beerhere-theme=(light|dark)/); return m ? m[1] : null; };
    const readStored = () => { try { return localStorage.getItem(themeKey); } catch { return null; } };
    const preferred = () => ((readCookie() || readStored()) === 'light' ? 'light' : 'dark');

    const saveTheme = (theme) => {
        try { localStorage.setItem(themeKey, theme); } catch { }
        // Also a cookie, so the server can put the right theme in the HTML it sends. Then the first paint is right
        // (no dark flash) and moving between pages keeps the choice.
        document.cookie = themeKey + '=' + theme + '; path=/; max-age=31536000; SameSite=Lax' + (location.protocol === 'https:' ? '; Secure' : '');
    };

    const applyTheme = (theme) => {
        const selected = theme === 'light' ? 'light' : 'dark';
        document.documentElement.dataset.theme = selected;
        const meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.setAttribute('content', selected === 'light' ? '#f5f3ed' : '#111312');
        return selected;
    };

    applyTheme(preferred());
    window.beerTheme = {
        toggle() {
            const next = document.documentElement.dataset.theme === 'light' ? 'dark' : 'light';
            applyTheme(next);
            saveTheme(next);
        },
        set(theme) {
            saveTheme(applyTheme(theme));
        }
    };

    // Blazor swaps parts of the page when you move between pages. If that ever removes or changes the theme on
    // <html>, put the saved choice back. Also when the browser restores a page from its back/forward cache.
    new MutationObserver(() => {
        if (document.documentElement.dataset.theme !== preferred()) applyTheme(preferred());
    }).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    window.addEventListener('pageshow', () => applyTheme(preferred()));

    const reduceMotion = () => window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    const COLORS = ['#7c4dff', '#ff4d8d', '#ffb020', '#1fd6a0', '#2f9bff', '#ffffff'];
    const EMOJI = ['🍺', '🍻', '✨', '🎉'];

    // Confetti and beer glasses falling from a point (default: upper middle of the screen).
    window.beerConfetti = function (opts) {
        if (reduceMotion()) return;
        const { x = 0.5, y = 0.35, count = 90 } = opts || {};

        const canvas = document.createElement('canvas');
        canvas.setAttribute('aria-hidden', 'true');
        canvas.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;pointer-events:none;z-index:3000';
        const dpr = window.devicePixelRatio || 1;
        canvas.width = window.innerWidth * dpr;
        canvas.height = window.innerHeight * dpr;
        document.body.appendChild(canvas);
        const ctx = canvas.getContext('2d');
        ctx.scale(dpr, dpr);

        const originX = window.innerWidth * x;
        const originY = window.innerHeight * y;
        const parts = Array.from({ length: count }, (_, i) => {
            const angle = Math.random() * Math.PI * 2;
            const speed = 4 + Math.random() * 9;
            return {
                x: originX, y: originY,
                vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed - 5,
                size: 5 + Math.random() * 6,
                rot: Math.random() * Math.PI * 2, vr: (Math.random() - 0.5) * 0.4,
                color: COLORS[i % COLORS.length],
                emoji: i % 9 === 0 ? EMOJI[(i / 9) % EMOJI.length | 0] : null,
            };
        });

        const start = performance.now();
        const duration = 2200;
        (function frame(now) {
            const t = now - start;
            ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);
            for (const p of parts) {
                p.vy += 0.28;           // gravity
                p.vx *= 0.99;
                p.x += p.vx; p.y += p.vy; p.rot += p.vr;
                ctx.save();
                ctx.globalAlpha = Math.max(0, 1 - t / duration);
                ctx.translate(p.x, p.y);
                ctx.rotate(p.rot);
                if (p.emoji) {
                    ctx.font = `${p.size * 3}px sans-serif`;
                    ctx.fillText(p.emoji, 0, 0);
                } else {
                    ctx.fillStyle = p.color;
                    ctx.fillRect(-p.size / 2, -p.size / 4, p.size, p.size / 2);
                }
                ctx.restore();
            }
            if (t < duration) requestAnimationFrame(frame);
            else canvas.remove();
        })(start);
    };

    // Opens the phone's share sheet (Messages, WhatsApp, ...). Returns "shared", "cancelled" or "copied" (fallback).
    window.beerShare = async function (title, text, url) {
        if (navigator.share) {
            try { await navigator.share({ title, text, url }); return 'shared'; }
            catch (e) { if (e && e.name === 'AbortError') return 'cancelled'; }
        }
        return window.beerCopy(url);
    };

    window.beerCopy = async function (text) {
        try {
            await navigator.clipboard.writeText(text);
            return 'copied';
        } catch {
            return 'failed';
        }
    };

    window.beerSelect = function (id) {
        const el = document.getElementById(id);
        if (el && el.select) el.select();
    };

    // A short buzz on phones when something arrives (ignored where not supported).
    window.beerBuzz = function () {
        try { if (navigator.vibrate) navigator.vibrate([30, 40, 30]); } catch { /* ignore */ }
    };
})();
