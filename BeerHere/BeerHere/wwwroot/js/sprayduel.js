// Draws a spray duel: two walls side by side, each with the hits of one player around the middle, shown at once or shot by shot with the sounds of the game.
// The hits come from the server (SprayDuelService), in wall units around (0, 0); a smaller average distance from the middle wins.
let ctx = null;
const buffers = new Map();
let index = null;

async function soundIndex() {
    if (index) return index;
    try { const r = await fetch("/models/sound/index.json", { credentials: "same-origin" }); index = r.ok ? await r.json() : {}; } catch { index = {}; }
    return index;
}

async function buffer(file) {
    if (buffers.has(file)) return buffers.get(file);
    const job = (async () => {
        try { const r = await fetch("/models/sound/" + file, { credentials: "same-origin" }); return r.ok ? await ctx.decodeAudioData(await r.arrayBuffer()) : null; } catch { return null; }
    })();
    buffers.set(file, job);
    return job;
}

async function shots(slug) {
    const files = (await soundIndex())[slug]?.fire ?? [];
    return (await Promise.all(files.map(buffer))).filter(Boolean);
}

function play(b) {
    if (!b || !ctx) return;
    try {
        const src = ctx.createBufferSource(), g = ctx.createGain();
        src.buffer = b; g.gain.setValueAtTime(0.5, ctx.currentTime + 0.25); g.gain.linearRampToValueAtTime(0.0001, ctx.currentTime + 0.45);
        src.playbackRate.value = 0.97 + Math.random() * 0.06; src.connect(g).connect(ctx.destination); src.start(); src.stop(ctx.currentTime + 0.5);
    } catch { }
}

function wall(parent, title, score, winner) {
    const box = document.createElement("div");
    box.style.cssText = "flex:1 1 0;min-width:0;text-align:center";
    const cv = document.createElement("canvas");
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    cv.width = 200 * dpr; cv.height = 200 * dpr;
    cv.style.cssText = "width:100%;height:auto;aspect-ratio:1;border-radius:10px;background:#0b0e10;display:block;border:2px solid " + (winner ? "#ffd24a" : "transparent");
    const label = document.createElement("div");
    label.style.cssText = "font:600 12px system-ui,sans-serif;margin-top:4px";
    label.textContent = title;
    const sc = document.createElement("div");
    sc.style.cssText = "font:12px system-ui,sans-serif;opacity:.8";
    box.append(cv, label, sc);
    parent.appendChild(box);
    return { cv, sc, dpr, score };
}

function draw(w, hits, upTo) {
    const { cv, dpr } = w, g = cv.getContext("2d"), s = cv.width, c = s / 2, k = s / 2 / 22;   // 22 wall units from the middle to the edge
    g.clearRect(0, 0, s, s);
    g.strokeStyle = "rgba(255,255,255,.12)"; g.lineWidth = dpr;
    for (const r of [5, 10, 15, 20]) { g.beginPath(); g.arc(c, c, r * k, 0, 7); g.stroke(); }
    g.beginPath(); g.moveTo(c, 0); g.lineTo(c, s); g.moveTo(0, c); g.lineTo(s, c); g.stroke();
    hits.slice(0, upTo).forEach(([x, y], i) => {
        g.fillStyle = i === upTo - 1 ? "#ffe27a" : "#ff6a3d"; g.beginPath(); g.arc(c + x * k, c - y * k, 3.2 * dpr, 0, 7); g.fill();
        g.strokeStyle = "rgba(0,0,0,.6)"; g.lineWidth = dpr; g.stroke();
    });
    w.sc.textContent = upTo >= hits.length ? "snitt " + w.score.toFixed(2) + " från mitten" : upTo + "/" + hits.length;
}

const timers = new Map();   // one running replay per element, so showing one duel does not stop another

/** Shows both walls in the element. With animate, the shots land one by one (and sound); without, the finished walls are drawn at once. */
export async function show(elementId, a, b, animate) {
    const el = document.getElementById(elementId);
    if (!el) return;
    clearInterval(timers.get(elementId));
    el.replaceChildren();
    el.style.cssText = "display:flex;gap:.6rem;align-items:flex-start";
    const wa = wall(el, a.name, a.score, a.winner), wb = wall(el, b.name, b.score, b.winner);
    if (!animate) { draw(wa, a.hits, a.hits.length); draw(wb, b.hits, b.hits.length); return; }

    ctx ??= new (window.AudioContext || window.webkitAudioContext)();
    if (ctx.state === "suspended") ctx.resume();
    const [fa, fb] = await Promise.all([shots(a.slug), shots(b.slug)]);
    const most = Math.max(a.hits.length, b.hits.length);
    let i = 0;
    draw(wa, a.hits, 0); draw(wb, b.hits, 0);
    const timer = setInterval(() => {
        i++;
        if (i <= a.hits.length) { draw(wa, a.hits, i); if (fa.length) play(fa[Math.floor(Math.random() * fa.length)]); }
        if (i <= b.hits.length) { draw(wb, b.hits, i); if (fb.length) play(fb[Math.floor(Math.random() * fb.length)]); }
        if (i >= most) clearInterval(timer);
    }, 110);
    timers.set(elementId, timer);
}

export function dispose() { for (const t of timers.values()) clearInterval(t); timers.clear(); }
