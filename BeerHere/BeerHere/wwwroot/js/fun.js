// Small celebrations. Loaded as a normal script so Blazor can call the functions on `window`.
(function () {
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
        xenoPing();
    };

    // In Xenomorph mode a new notification sounds like the motion tracker: blips that come faster and faster.
    // Browsers only allow sound after the person has touched the page once, so this stays quiet until then.
    let audioCtx = null;
    function xenoPing() {
        try {
            if (document.documentElement.getAttribute("data-mode") !== "xeno") return;
            const AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return;
            audioCtx = audioCtx || new AC();
            if (audioCtx.state === "suspended") audioCtx.resume();
            let t = audioCtx.currentTime + 0.02, gap = 0.3;
            for (let i = 0; i < 5; i++) {
                const o = audioCtx.createOscillator(), g = audioCtx.createGain();
                o.type = "sine"; o.frequency.value = 1500 + i * 120;
                g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(0.1, t + 0.005); g.gain.exponentialRampToValueAtTime(0.0001, t + 0.09);
                o.connect(g).connect(audioCtx.destination); o.start(t); o.stop(t + 0.11);
                t += gap; gap *= 0.7;
            }
        } catch { /* sound is only a bonus */ }
    }
})();

// Scrolls a chat thread to its newest message.
window.beerScrollEnd = function (id) {
    const el = document.getElementById(id);
    if (el) el.scrollTop = el.scrollHeight;
};

// The gothic look is a choice kept in a cookie (the server reads it when the page is made). Without a choice the given default is used.
window.beerGothic = {
    get: function (defaultOn) {
        const m = document.cookie.match(/(?:^|;\s*)beerhere-gothic=(on|off)/);
        return m ? m[1] === 'on' : !!defaultOn;
    },
    set: function (on) {
        document.cookie = 'beerhere-gothic=' + (on ? 'on' : 'off') + '; path=/; max-age=31536000; SameSite=Lax';
        if (on) document.documentElement.dataset.gothic = 'on'; else delete document.documentElement.dataset.gothic;
    },
};

// The dachshund look: it is on for people the owner has given it to, until they switch it off (a cookie the server reads when the page is made).
window.beerDachshund = {
    get: function () {
        return !/(?:^|;\s*)beerhere-dachshund=off/.test(document.cookie);
    },
    set: function (on) {
        document.cookie = 'beerhere-dachshund=' + (on ? 'on' : 'off') + '; path=/; max-age=31536000; SameSite=Lax';
        if (on) document.documentElement.dataset.dachshund = 'on'; else delete document.documentElement.dataset.dachshund;
    },
};
