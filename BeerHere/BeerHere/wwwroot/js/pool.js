// The pool table: draws the balls, lets you aim and place the cue ball, and plays back a shot that the server has worked out.
// The server decides everything that happens; this only shows it.
(function () {
    const W = 200, H = 100, R = 4.5, RAIL = 9, KITCHEN = W / 4;
    const POCKETS = [[0, 0, 7], [W / 2, 0, 5.6], [W, 0, 7], [0, H, 7], [W / 2, H, 5.6], [W, H, 7]];
    const COLOURS = ["#f4f1e6", "#f2c200", "#1f5fd1", "#d62b2b", "#6b2fa0", "#f07a14", "#1c8a3c", "#8b1d1d", "#151515"];
    const DEFAULT_FPS = 30;   // shots saved before the server sent 60 frames a second
    const SOUND_KEY = "beerhere-chess-sound";   // one switch for all game sounds

    let cv, ctx, scale = 1, dpr = 1, raf = 0, audioCtx;
    let balls = { x: [], y: [], potted: [] };
    let interactive = false, inHand = "None", variant = "EightBall";
    let aimAngle = 0, power = 0, placement = null, placing = false, dragging = false;
    let aimTarget = 0, aimLoop = 0, drawQueued = 0, aimDrag = false, dragOffset = 0, dragMoved = 0, downAt = null, wasInteractive = false, onKey = null;

    const normAngle = a => { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; };

    // pointer events come far more often than the screen can show, so drawing waits for the next frame
    function queueDraw() {
        if (drawQueued) return;
        drawQueued = requestAnimationFrame(() => { drawQueued = 0; draw(); });
    }

    /** Aims the cue. Instantly while a finger is dragging it, otherwise it glides there. */
    function setAim(angle, instant) {
        aimTarget = normAngle(angle);
        if (instant) { aimAngle = aimTarget; queueDraw(); return; }
        if (aimLoop) return;
        const step = () => {
            aimLoop = 0;
            const d = normAngle(aimTarget - aimAngle);
            if (Math.abs(d) < 0.0004) { aimAngle = aimTarget; draw(); return; }
            aimAngle += d * 0.3;
            draw();
            aimLoop = requestAnimationFrame(step);
        };
        aimLoop = requestAnimationFrame(step);
    }

    /** A light pull towards the middle of a ball when the aim is within about a centimetre of it, so a straight hit is easy to get. */
    function snapAim(angle, c) {
        if (!c) return angle;
        let best = angle, bestOff = 0.8;
        for (let i = 1; i < 16; i++) {
            if (balls.potted[i]) continue;
            const dx = balls.x[i] - c[0], dy = balls.y[i] - c[1], dist = Math.hypot(dx, dy);
            if (dist < 2 * R) continue;
            const a = Math.atan2(dy, dx), off = Math.abs(normAngle(angle - a)) * dist;
            if (off < bestOff) { bestOff = off; best = a; }
        }
        return best;
    }

    /** At the start of a turn the cue already points at the nearest ball, so there is less to do. */
    function aimAtNearestBall() {
        const c = cuePos();
        if (!c) return;
        let best = -1, bestD = 1e9;
        for (let i = 1; i < 16; i++) {
            if (balls.potted[i]) continue;
            const d = Math.hypot(balls.x[i] - c[0], balls.y[i] - c[1]);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best > 0) setAim(Math.atan2(balls.y[best] - c[1], balls.x[best] - c[0]), true);
    }
    // the cloth and the cue the player has chosen (the server sends them with the state)
    let feltLook = { centre: "#3d8ccf", edge: "#1f5a96", tier: 2, f: 0.5 };
    let cueLook = { body: "#c9955a", accent: "#2b1a10", tier: 2, f: 0.5 };
    const STRIKE_MS = 320;
    let mustCall = false, calledPocket = null;
    const roll = Array.from({ length: 16 }, (_, n) => [(n * 2.3) % 6.28, (n * 1.7) % 6.28]);   // how far each ball has rolled, so the numbers turn
    let powerBar = null;
    let pulling = false, pullCancel = false, savedPower = 0, host = null, lastSent = -1;
    let anim = null, pending = null, falling = {}, hover = null;

    // ---- sound (the browser's own audio, no files) ----
    function audio() {
        const A = window.AudioContext || window.webkitAudioContext;
        if (!A) return null;
        audioCtx = audioCtx || new A();
        if (audioCtx.state === "suspended") audioCtx.resume();
        return audioCtx;
    }
    document.addEventListener("pointerdown", () => audio(), { once: true, passive: true });
    const soundOn = () => localStorage.getItem(SOUND_KEY) !== "off";

    function burst(c, freq, at, dur, gain, q) {
        const n = Math.max(1, Math.floor(c.sampleRate * dur)), buf = c.createBuffer(1, n, c.sampleRate), d = buf.getChannelData(0);
        for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / n, 2);
        const s = c.createBufferSource(), f = c.createBiquadFilter(), g = c.createGain();
        s.buffer = buf; f.type = "bandpass"; f.frequency.value = freq; f.Q.value = q || 2; g.gain.value = gain;
        s.connect(f).connect(g).connect(c.destination); s.start(at);
    }
    function tone(c, freq, end, at, dur, gain) {
        const o = c.createOscillator(), g = c.createGain();
        o.type = "sine"; o.frequency.setValueAtTime(freq, at); o.frequency.exponentialRampToValueAtTime(end, at + dur);
        g.gain.setValueAtTime(0.0001, at); g.gain.exponentialRampToValueAtTime(gain, at + 0.005); g.gain.exponentialRampToValueAtTime(0.0001, at + dur);
        o.connect(g).connect(c.destination); o.start(at); o.stop(at + dur + 0.02);
    }
    function sound(kind, strength) {
        if (!soundOn()) return;
        const c = audio(); if (!c) return;
        const t = c.currentTime, s = Math.max(0.08, Math.min(1, strength / 60));
        if (kind === 0) { burst(c, 2800, t, 0.03, 0.9 * s, 3); tone(c, 1500, 900, t, 0.05, 0.25 * s); }       // balls click
        else if (kind === 1) { burst(c, 260, t, 0.09, 0.8 * s, 1.2); tone(c, 120, 70, t, 0.12, 0.5 * s); }  // cushion thud
        else if (kind === 2) { burst(c, 500, t, 0.18, 0.7, 1); tone(c, 220, 90, t, 0.25, 0.5); }             // pocket drop
        else if (kind === 3) { burst(c, 1800, t, 0.04, 1.0, 2.5); tone(c, 800, 400, t, 0.06, 0.3); }         // cue hits the ball
    }

    // ---- geometry ----
    const toScreen = (x, y) => [(x + RAIL) * scale, (y + RAIL) * scale];
    function toWorld(ev) {
        let fx, fy;
        if (ev.target === cv && cv.clientWidth > 0) { fx = ev.offsetX / cv.clientWidth; fy = ev.offsetY / cv.clientHeight; }   // right even when the table is rotated
        else { const r = cv.getBoundingClientRect(); fx = (ev.clientX - r.left) / r.width; fy = (ev.clientY - r.top) / r.height; }
        return [fx * (W + 2 * RAIL) - RAIL, fy * (H + 2 * RAIL) - RAIL];
    }
    function resize() {
        if (!cv) return;
        dpr = window.devicePixelRatio || 1;
        const aspect = (H + 2 * RAIL) / (W + 2 * RAIL);
        const full = document.documentElement.classList.contains("pool-fs");
        let w = cv.parentElement.clientWidth;
        if (full && cv.parentElement.clientHeight > 50) w = Math.min(w, cv.parentElement.clientHeight / aspect);   // as large as fits, in either direction
        const h = w * aspect;
        cv.style.width = w + "px"; cv.style.height = h + "px";
        cv.width = Math.round(w * dpr); cv.height = Math.round(h * dpr);
        scale = cv.width / (W + 2 * RAIL);
        draw();
    }

    function cuePos() {
        if (placement) return placement;
        return balls.potted[0] ? null : [balls.x[0], balls.y[0]];
    }
    function spotFree(x, y) {
        if (x < R || x > W - R || y < R || y > H - R) return false;
        if (inHand === "Behind" && x > KITCHEN) return false;
        for (let i = 1; i < 16; i++) {
            if (balls.potted[i]) continue;
            if (Math.hypot(balls.x[i] - x, balls.y[i] - y) < 2 * R) return false;
        }
        return true;
    }

    // ---- drawing ----
    function ballColour(n) { return COLOURS[n <= 8 ? n : n - 8]; }

    // colours: the sphere is lit from the top left
    function rgb(hex) { const v = parseInt(hex.slice(1), 16); return [(v >> 16) & 255, (v >> 8) & 255, v & 255]; }
    function mixHex(hex, to, amt) { const c = rgb(hex), t = to === "w" ? [255, 255, 255] : [0, 0, 0]; return "rgb(" + c.map((u, i) => Math.round(u + (t[i] - u) * amt)).join(",") + ")"; }
    function sphere(sx, sy, pr, base) {
        const g = ctx.createRadialGradient(sx - pr * 0.4, sy - pr * 0.45, pr * 0.05, sx + pr * 0.1, sy + pr * 0.1, pr * 1.15);
        g.addColorStop(0, mixHex(base, "w", 0.5)); g.addColorStop(0.35, base); g.addColorStop(0.8, mixHex(base, "k", 0.45)); g.addColorStop(1, mixHex(base, "k", 0.7));
        return g;
    }

    function drawBall(x, y, n, r, alpha, turned) {
        const [sx, sy] = toScreen(x, y), pr = r * scale;
        if (!isFinite(sx) || !isFinite(sy) || !isFinite(pr)) return;
        ctx.save();
        ctx.globalAlpha = alpha === undefined ? 1 : alpha;
        // a soft shadow on the cloth
        const sh = ctx.createRadialGradient(sx + pr * 0.28, sy + pr * 0.4, pr * 0.2, sx + pr * 0.28, sy + pr * 0.4, pr * 1.35);
        sh.addColorStop(0, "rgba(0,0,0,.5)"); sh.addColorStop(1, "rgba(0,0,0,0)");
        ctx.fillStyle = sh; ctx.fillRect(sx - pr * 1.5, sy - pr * 1.2, pr * 3.4, pr * 3.4);

        ctx.beginPath(); ctx.arc(sx, sy, pr, 0, 7); ctx.clip();
        const plain = n === 0 || n > 8 ? "#f4f1e6" : ballColour(n);
        ctx.fillStyle = sphere(sx, sy, pr, plain); ctx.fillRect(sx - pr, sy - pr, pr * 2, pr * 2);
        if (n > 8) {   // a stripe round the middle
            ctx.save();
            ctx.beginPath(); ctx.rect(sx - pr, sy - pr * 0.56, pr * 2, pr * 1.12); ctx.clip();
            ctx.fillStyle = sphere(sx, sy, pr, ballColour(n)); ctx.fillRect(sx - pr, sy - pr, pr * 2, pr * 2);
            ctx.restore();
        }
        if (n > 0) {
            const [rx, ry] = turned || [0, 0], depth = Math.cos(rx) * Math.cos(ry);
            if (depth > 0.12) {
                const bx = sx + Math.sin(rx) * pr * 0.62, by = sy + Math.sin(ry) * pr * 0.62, k = 0.55 + 0.45 * depth;
                const badge = ctx.createRadialGradient(bx - pr * 0.1, by - pr * 0.12, 0, bx, by, pr * 0.5 * k);
                badge.addColorStop(0, "#ffffff"); badge.addColorStop(1, "#d9d5c6");
                ctx.beginPath(); ctx.ellipse(bx, by, pr * 0.46 * k, pr * 0.46 * k * (0.7 + 0.3 * depth), 0, 0, 7); ctx.fillStyle = badge; ctx.fill();
                ctx.fillStyle = "#151515"; ctx.font = "800 " + Math.round(pr * 0.62 * k) + "px system-ui, sans-serif";
                ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillText(String(n), bx, by + pr * 0.04);
            }
        }
        // the shine, and a thin edge so the ball is lifted off the cloth
        const gl = ctx.createRadialGradient(sx - pr * 0.4, sy - pr * 0.45, 0, sx - pr * 0.4, sy - pr * 0.45, pr * 0.38);
        gl.addColorStop(0, "rgba(255,255,255,.9)"); gl.addColorStop(1, "rgba(255,255,255,0)");
        ctx.fillStyle = gl; ctx.fillRect(sx - pr, sy - pr, pr * 2, pr * 2);
        ctx.restore();
        ctx.save();
        ctx.globalAlpha = (alpha === undefined ? 1 : alpha) * 0.35;
        ctx.beginPath(); ctx.arc(sx, sy, pr - 0.3, 0, 7); ctx.strokeStyle = "rgba(0,0,0,.6)"; ctx.lineWidth = Math.max(1, dpr * 0.8); ctx.stroke();
        ctx.restore();
    }

    // The table never changes while a shot plays, so it is painted once into its own canvas and then just copied: that is what keeps the balls moving smoothly.
    let tableCache = null, tableKey = "";
    function drawTable() {
        const key = [cv.width, cv.height, scale, dpr, JSON.stringify(feltLook), interactive && inHand === "Behind"].join("|");
        if (!tableCache || key !== tableKey) {
            tableCache = tableCache || document.createElement("canvas");
            tableCache.width = cv.width; tableCache.height = cv.height;
            const real = ctx;
            ctx = tableCache.getContext("2d");
            try { drawTableUncached(); } finally { ctx = real; }
            tableKey = key;
        }
        ctx.clearRect(0, 0, cv.width, cv.height);
        ctx.drawImage(tableCache, 0, 0);
    }

    function drawTableUncached() {
        const w = cv.width, h = cv.height;
        ctx.clearRect(0, 0, w, h);
        // the wooden frame
        const wood = ctx.createLinearGradient(0, 0, 0, h);
        wood.addColorStop(0, "#9a3040"); wood.addColorStop(0.5, "#70202e"); wood.addColorStop(1, "#4d1520");
        ctx.fillStyle = wood; roundRect(0, 0, w, h, RAIL * 0.9 * scale); ctx.fill();
        // a lighter edge on top of the rail and a darker one below, so it looks rounded
        ctx.save();
        roundRect(1.5 * dpr, 1.5 * dpr, w - 3 * dpr, h - 3 * dpr, RAIL * 0.9 * scale); ctx.strokeStyle = "rgba(255,200,190,.28)"; ctx.lineWidth = 2 * dpr; ctx.stroke();
        roundRect(RAIL * 0.35 * scale, RAIL * 0.35 * scale, w - RAIL * 0.7 * scale, h - RAIL * 0.7 * scale, RAIL * 0.5 * scale); ctx.strokeStyle = "rgba(0,0,0,.28)"; ctx.lineWidth = 1.5 * dpr; ctx.stroke();
        ctx.restore();
        // the cloth
        const [fx, fy] = toScreen(0, 0), [fx2, fy2] = toScreen(W, H);
        const felt = ctx.createRadialGradient(w / 2, h / 2, h * 0.1, w / 2, h / 2, w * 0.6);
        felt.addColorStop(0, feltLook.centre); felt.addColorStop(1, feltLook.edge);
        ctx.fillStyle = felt; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
        drawFeltWear(fx, fy, fx2, fy2);
        drawFeltGrain(fx, fy, fx2, fy2);
        // light from above, and darker towards the edges
        const lamp = ctx.createRadialGradient(w * 0.45, h * 0.4, h * 0.1, w / 2, h / 2, w * 0.62);
        lamp.addColorStop(0, "rgba(255,255,255,.10)"); lamp.addColorStop(1, "rgba(0,0,0,.30)");
        ctx.fillStyle = lamp; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
        // the cushions: a dark shadow just inside each rail and a thin bright edge
        const band = 2.8 * scale;
        for (const [x0, y0, x1, y1, vx, vy] of [[fx, fy, fx2, fy + band, 0, 1], [fx, fy2 - band, fx2, fy2, 0, -1], [fx, fy, fx + band, fy2, 1, 0], [fx2 - band, fy, fx2, fy2, -1, 0]]) {
            const cx0 = vx > 0 ? x0 : vx < 0 ? x1 : x0, cy0 = vy > 0 ? y0 : vy < 0 ? y1 : y0;
            const g = ctx.createLinearGradient(cx0, cy0, cx0 + vx * band, cy0 + vy * band);
            g.addColorStop(0, "rgba(0,0,0,.42)"); g.addColorStop(1, "rgba(0,0,0,0)");
            ctx.fillStyle = g; ctx.fillRect(x0, y0, x1 - x0, y1 - y0);
        }
        ctx.strokeStyle = "rgba(255,255,255,.2)"; ctx.lineWidth = 1.2 * dpr; ctx.strokeRect(fx + 1.2 * dpr, fy + 1.2 * dpr, fx2 - fx - 2.4 * dpr, fy2 - fy - 2.4 * dpr);
        ctx.strokeStyle = "rgba(0,0,0,.5)"; ctx.lineWidth = 2 * dpr; ctx.strokeRect(fx, fy, fx2 - fx, fy2 - fy);
        // diamonds
        ctx.fillStyle = "rgba(240,230,200,.7)";
        for (let i = 1; i < 8; i++) {
            if (i === 4) continue;
            for (const [x, y] of [[i * W / 8, -RAIL / 2], [i * W / 8, H + RAIL / 2]]) { const [dx, dy] = toScreen(x, y); ctx.beginPath(); ctx.arc(dx, dy, scale * 0.9, 0, 7); ctx.fill(); }
        }
        for (let i = 1; i < 4; i++)
            for (const [x, y] of [[-RAIL / 2, i * H / 4], [W + RAIL / 2, i * H / 4]]) { const [dx, dy] = toScreen(x, y); ctx.beginPath(); ctx.arc(dx, dy, scale * 0.9, 0, 7); ctx.fill(); }
        // pockets
        for (const [px, py, cap] of POCKETS) {
            const [sx, sy] = toScreen(px, py);
            // a leather rim, then a deep hole
            ctx.beginPath(); ctx.arc(sx, sy, (cap + 1.6) * scale, 0, 7);
            const rim = ctx.createRadialGradient(sx, sy, cap * scale * 0.8, sx, sy, (cap + 1.6) * scale);
            rim.addColorStop(0, "#1a0f0a"); rim.addColorStop(0.7, "#3a2418"); rim.addColorStop(1, "#24160e"); ctx.fillStyle = rim; ctx.fill();
            ctx.beginPath(); ctx.arc(sx, sy, (cap + 0.3) * scale, 0, 7);
            const hole = ctx.createRadialGradient(sx - cap * scale * 0.25, sy - cap * scale * 0.3, 0, sx, sy, (cap + 0.3) * scale);
            hole.addColorStop(0, "#000"); hole.addColorStop(0.7, "#050505"); hole.addColorStop(1, "#16110d"); ctx.fillStyle = hole; ctx.fill();
            ctx.beginPath(); ctx.arc(sx, sy, (cap + 0.3) * scale, Math.PI * 1.05, Math.PI * 1.6); ctx.strokeStyle = "rgba(255,255,255,.18)"; ctx.lineWidth = 1.2 * dpr; ctx.stroke();
        }
        // the line behind which the opening shot is placed
        if (interactive && inHand === "Behind") {
            const [lx, ly] = toScreen(KITCHEN, 0), [, ly2] = toScreen(KITCHEN, H);
            ctx.setLineDash([6 * dpr, 6 * dpr]); ctx.strokeStyle = "rgba(255,255,255,.35)"; ctx.lineWidth = 1.5 * dpr;
            ctx.beginPath(); ctx.moveTo(lx, ly); ctx.lineTo(lx, ly2); ctx.stroke(); ctx.setLineDash([]);
        }
    }

    // a very fine grain on the cloth, made once and repeated
    let grain = null;
    function drawFeltGrain(fx, fy, fx2, fy2) {
        if (!grain) {
            const t = document.createElement("canvas"); t.width = t.height = 96;
            const c = t.getContext("2d"), img = c.createImageData(96, 96);
            let seed = 12345;
            for (let i = 0; i < img.data.length; i += 4) {
                seed = (seed * 1103515245 + 12345) & 0x7fffffff;
                const v = (seed >> 8) & 255, light = v > 128;
                img.data[i] = img.data[i + 1] = img.data[i + 2] = light ? 255 : 0; img.data[i + 3] = Math.abs(v - 128) < 40 ? 0 : 18;
            }
            c.putImageData(img, 0, 0);
            grain = ctx.createPattern(t, "repeat");
        }
        ctx.fillStyle = grain; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
    }

    // a clean cloth shines a little, a worn one has darker patches. The patches are always in the same places for the same cloth.
    function drawFeltWear(fx, fy, fx2, fy2) {
        const t = feltLook.tier;
        if (t <= 1) {
            const g = ctx.createLinearGradient(fx, fy, fx2, fy2);
            g.addColorStop(0, "rgba(255,255,255,0)"); g.addColorStop(0.5, "rgba(255,255,255," + (t === 0 ? 0.13 : 0.07) + ")"); g.addColorStop(1, "rgba(255,255,255,0)");
            ctx.fillStyle = g; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
            return;
        }
        if (t < 3) return;
        let seed = Math.floor((feltLook.f || 0.5) * 10000) + 17;
        const rnd = () => (seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff;
        const n = t === 3 ? 7 : 16;
        for (let i = 0; i < n; i++) {
            const x = fx + rnd() * (fx2 - fx), y = fy + rnd() * (fy2 - fy), r = (6 + rnd() * 16) * scale * 0.5;
            const g = ctx.createRadialGradient(x, y, 0, x, y, r);
            g.addColorStop(0, "rgba(0,0,0," + (t === 3 ? 0.10 : 0.17) + ")"); g.addColorStop(1, "rgba(0,0,0,0)");
            ctx.fillStyle = g; ctx.fillRect(x - r, y - r, r * 2, r * 2);
        }
    }

    function roundRect(x, y, w, h, r) {
        ctx.beginPath();
        ctx.moveTo(x + r, y); ctx.arcTo(x + w, y, x + w, y + h, r); ctx.arcTo(x + w, y + h, x, y + h, r);
        ctx.arcTo(x, y + h, x, y, r); ctx.arcTo(x, y, x + w, y, r); ctx.closePath();
    }

    // where the aim line first meets a ball or a cushion
    function rayCast(cx, cy, ang) {
        const dx = Math.cos(ang), dy = Math.sin(ang);
        let best = { t: 1e9, ball: -1 };
        for (let i = 1; i < 16; i++) {
            if (balls.potted[i]) continue;
            const mx = balls.x[i] - cx, my = balls.y[i] - cy, proj = mx * dx + my * dy;
            if (proj <= 0) continue;
            const d2 = mx * mx + my * my - proj * proj;
            if (d2 > 4 * R * R) continue;
            const t = proj - Math.sqrt(4 * R * R - d2);
            if (t < best.t) best = { t, ball: i };
        }
        const wall = [dx > 0 ? (W - R - cx) / dx : dx < 0 ? (R - cx) / dx : 1e9, dy > 0 ? (H - R - cy) / dy : dy < 0 ? (R - cy) / dy : 1e9];
        const tw = Math.min(wall[0], wall[1]);
        if (tw < best.t) best = { t: tw, ball: -1 };
        return best;
    }

    // the cue: tip next to the cue ball (pulled back with the power) and the butt behind it
    function cueGeometry(cx, cy) {
        const back = R + 3 + power * 30, len = 70, ux = Math.cos(aimAngle), uy = Math.sin(aimAngle);
        const bx0 = cx - ux * back, by0 = cy - uy * back;
        return { bx0, by0, bx1: bx0 - ux * len, by1: by0 - uy * len };
    }
    function nearCue(x, y) {
        const c = cuePos(); if (!c) return false;
        const g = cueGeometry(c[0], c[1]);
        const vx = g.bx1 - g.bx0, vy = g.by1 - g.by0, t = Math.max(0, Math.min(1, ((x - g.bx0) * vx + (y - g.by0) * vy) / (vx * vx + vy * vy)));
        return Math.hypot(x - (g.bx0 + vx * t), y - (g.by0 + vy * t)) < 13;   // generous, it is a finger
    }
    function tellPower() {
        const pct = Math.round(power * 100);
        if (host && pct !== lastSent) { lastSent = pct; host.invokeMethodAsync("OnPower", pct).catch(() => { }); }
    }

    // a cue: the colours come from the bar it was found at, the finish from how worn it is
    function drawCueStick(a, b, c, d, look) {
        const w = scale * 0.55, tier = look.tier;
        ctx.save();
        ctx.lineCap = "round";
        if (tier === 0) { ctx.shadowColor = "rgba(255,210,90,.95)"; ctx.shadowBlur = 14 * dpr; }
        else if (tier === 1) { ctx.shadowColor = "rgba(120,230,200,.7)"; ctx.shadowBlur = 8 * dpr; }
        ctx.strokeStyle = look.accent; ctx.lineWidth = 4.4 * w; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(c, d); ctx.stroke();
        ctx.shadowBlur = 0;
        ctx.strokeStyle = look.body; ctx.lineWidth = 3.1 * w; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(a + (c - a) * 0.78, b + (d - b) * 0.78); ctx.stroke();
        ctx.strokeStyle = look.accent; ctx.lineWidth = 3.6 * w; ctx.beginPath(); ctx.moveTo(a + (c - a) * 0.78, b + (d - b) * 0.78); ctx.lineTo(c, d); ctx.stroke();   // the butt
        if (tier <= 1) { ctx.strokeStyle = "rgba(255,255,255,.55)"; ctx.lineWidth = 0.9 * w; ctx.beginPath(); ctx.moveTo(a + (c - a) * 0.05, b + (d - b) * 0.05 - w * 0.6); ctx.lineTo(a + (c - a) * 0.7, b + (d - b) * 0.7 - w * 0.6); ctx.stroke(); }
        if (tier === 0) { ctx.strokeStyle = "#ffd25a"; ctx.lineWidth = 3.4 * w; ctx.beginPath(); ctx.moveTo(a + (c - a) * 0.3, b + (d - b) * 0.3); ctx.lineTo(a + (c - a) * 0.34, b + (d - b) * 0.34); ctx.stroke(); }
        if (tier >= 3) {   // scratches
            let seed = Math.floor((look.f || 0.5) * 10000) + 5;
            const rnd = () => (seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff;
            ctx.strokeStyle = "rgba(0,0,0,.55)"; ctx.lineWidth = 0.7 * w;
            for (let i = 0, n = tier === 3 ? 3 : 7; i < n; i++) {
                const t = 0.1 + rnd() * 0.65, x = a + (c - a) * t, y = b + (d - b) * t;
                ctx.beginPath(); ctx.moveTo(x - w, y - w * 1.4); ctx.lineTo(x + w, y + w * 1.4); ctx.stroke();
            }
        }
        ctx.strokeStyle = "#8fc6ff"; ctx.lineWidth = 3.4 * w; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(a + (c - a) * 0.035, b + (d - b) * 0.035); ctx.stroke();   // the tip
        ctx.restore();
    }

    // the cue of whoever shot slides forward and hits the ball, then the shot rolls
    function drawStrike() {
        if (!anim || !anim.strike) return;
        const t = (performance.now() - (anim.start - STRIKE_MS)) / STRIKE_MS;
        if (t < 0 || t >= 1) return;
        const f0 = anim.frames[0], cx = f0[0] / 10, cy = f0[1] / 10, ang = anim.strike.angle, ux = Math.cos(ang), uy = Math.sin(ang);
        const pull = t < 0.55 ? R + 3 + 14 * (t / 0.55) : (R + 0.6) + (R + 3 + 14 - R - 0.6) * Math.pow(1 - (t - 0.55) / 0.45, 2);
        const tip = [cx - ux * pull, cy - uy * pull], butt = [tip[0] - ux * 70, tip[1] - uy * 70];
        const [a, b] = toScreen(tip[0], tip[1]), [c, d] = toScreen(butt[0], butt[1]);
        drawCueStick(a, b, c, d, anim.strike.look);
    }

    let spin = [0, 0];   // where on the cue ball the cue hits: [right, up], -1..1
    // follows a ball from (x,y) along a direction until it meets something, with one bounce off a cushion, and draws it fading out
    function drawPath(x, y, ang, len, skip, alpha, dash) {
        ctx.save();
        ctx.setLineDash(dash ? [6 * dpr, 6 * dpr] : []);
        let left = len, cx = x, cy = y, a = ang;
        for (let bounce = 0; bounce < 2 && left > 1; bounce++) {
            const dx = Math.cos(a), dy = Math.sin(a);
            let t = left, hitBall = false;
            for (let i = 1; i < 16; i++) {
                if (i === skip || balls.potted[i]) continue;
                const mx = balls.x[i] - cx, my = balls.y[i] - cy, proj = mx * dx + my * dy;
                if (proj <= 0) continue;
                const d2 = mx * mx + my * my - proj * proj;
                if (d2 > 4 * R * R) continue;
                const tt = proj - Math.sqrt(4 * R * R - d2);
                if (tt < t) { t = tt; hitBall = true; }
            }
            const wx = dx > 0 ? (W - R - cx) / dx : dx < 0 ? (R - cx) / dx : 1e9, wy = dy > 0 ? (H - R - cy) / dy : dy < 0 ? (R - cy) / dy : 1e9;
            const tw = Math.min(wx, wy);
            if (tw < t) { t = tw; hitBall = false; }
            t = Math.max(0, t);
            const [s0x, s0y] = toScreen(cx, cy), [s1x, s1y] = toScreen(cx + dx * t, cy + dy * t);
            const g = ctx.createLinearGradient(s0x, s0y, s1x, s1y);
            g.addColorStop(0, "rgba(255,230,120," + alpha * (left / len) + ")"); g.addColorStop(1, "rgba(255,230,120," + alpha * ((left - t) / len) + ")");
            ctx.strokeStyle = g; ctx.lineWidth = 2 * dpr;
            ctx.beginPath(); ctx.moveTo(s0x, s0y); ctx.lineTo(s1x, s1y); ctx.stroke();
            left -= t;
            if (hitBall || t >= left + t) break;
            cx += dx * t; cy += dy * t;
            if (Math.abs(cx - R) < 0.6 || Math.abs(cx - (W - R)) < 0.6) a = Math.PI - a; else a = -a;
        }
        ctx.restore();
    }

    function drawAim() {
        const pos = cuePos();
        if (!interactive || anim || !pos) return;
        const [cx, cy] = pos, hit = rayCast(cx, cy, aimAngle);
        const ex = cx + Math.cos(aimAngle) * hit.t, ey = cy + Math.sin(aimAngle) * hit.t;
        const [sx, sy] = toScreen(cx, cy), [tx, ty] = toScreen(ex, ey);
        ctx.save();
        ctx.setLineDash([8 * dpr, 7 * dpr]); ctx.strokeStyle = "rgba(255,255,255,.85)"; ctx.lineWidth = 2 * dpr;
        ctx.beginPath(); ctx.moveTo(sx, sy); ctx.lineTo(tx, ty); ctx.stroke(); ctx.setLineDash([]);
        ctx.beginPath(); ctx.arc(tx, ty, R * scale, 0, 7); ctx.strokeStyle = "rgba(255,255,255,.9)"; ctx.stroke();
        const dx = Math.cos(aimAngle), dy = Math.sin(aimAngle);
        if (hit.ball > 0) {   // where the object ball will go, and where the cue ball goes on to
            const nx = balls.x[hit.ball] - ex, ny = balls.y[hit.ball] - ey, len = Math.hypot(nx, ny) || 1;
            const [bx, by] = toScreen(balls.x[hit.ball], balls.y[hit.ball]);
            ctx.strokeStyle = "rgba(255,230,120,.95)";
            ctx.beginPath(); ctx.moveTo(bx, by); ctx.lineTo(bx + nx / len * 14 * scale, by + ny / len * 14 * scale); ctx.stroke();
            drawPath(balls.x[hit.ball] + nx / len * 7, balls.y[hit.ball] + ny / len * 7, Math.atan2(ny, nx), 170, hit.ball, 0.7, false);
            const ux = nx / len, uy = ny / len, along = dx * ux + dy * uy, tx2 = dx - along * ux, ty2 = dy - along * uy, tl = Math.hypot(tx2, ty2);
            if (tl > 0.08) {
                ctx.strokeStyle = "rgba(255,255,255,.7)";
                // topspin makes the cue ball carry on forwards after the hit, backspin pulls it back, side spin leans it
                let vx2 = tx2 / tl * tl + dx * spin[1] * 0.55, vy2 = ty2 / tl * tl + dy * spin[1] * 0.55;
                const vl = Math.hypot(vx2, vy2) || 1;
                ctx.beginPath(); ctx.moveTo(tx, ty); ctx.lineTo(tx + vx2 / vl * 14 * scale, ty + vy2 / vl * 14 * scale); ctx.stroke();
                drawPath(ex + vx2 / vl * 5, ey + vy2 / vl * 5, Math.atan2(vy2, vx2), 70, hit.ball, 0.5, true);
            } else if (Math.abs(spin[1]) > 0.1) {   // a dead-straight hit: follow rolls on, draw comes back
                const back = spin[1] > 0 ? 1 : -1;
                drawPath(ex, ey, Math.atan2(dy * back, dx * back), 25 * Math.abs(spin[1]) + 8, hit.ball, 0.5, true);
            }
        } else if (hit.t < 1e8) {   // off a cushion
            let rdx = dx, rdy = dy;
            if (Math.abs(ex - R) < 0.6 || Math.abs(ex - (W - R)) < 0.6) rdx = -rdx;
            if (Math.abs(ey - R) < 0.6 || Math.abs(ey - (H - R)) < 0.6) rdy = -rdy;
            const next = rayCast(ex, ey, Math.atan2(rdy, rdx)), seg = Math.min(next.t, 60);
            const [ex2, ey2] = toScreen(ex + rdx * seg, ey + rdy * seg);
            ctx.strokeStyle = "rgba(255,255,255,.5)"; ctx.setLineDash([6 * dpr, 6 * dpr]);
            ctx.beginPath(); ctx.moveTo(tx, ty); ctx.lineTo(ex2, ey2); ctx.stroke(); ctx.setLineDash([]);
        }
        // the cue, pulled back more the harder the shot
        const { bx0, by0, bx1, by1 } = cueGeometry(cx, cy);
        const [a, b] = toScreen(bx0, by0), [c, d] = toScreen(bx1, by1);
        drawCueStick(a, b, c, d, cueLook);
        // the grip: pull it back with a finger and let go to shoot
        if (Math.abs(spin[0]) > 0.02 || Math.abs(spin[1]) > 0.02) {   // the red dot where the cue hits the ball
            const [bsx, bsy] = toScreen(cx, cy), pr = R * scale, nx2 = -Math.sin(aimAngle), ny2 = Math.cos(aimAngle);
            const ox = (nx2 * spin[0] * 0.6) * pr, oy = (ny2 * spin[0] * 0.6) * pr, ox2 = -Math.cos(aimAngle) * 0, oy2 = 0;
            ctx.beginPath(); ctx.arc(bsx + ox + ox2, bsy + oy + oy2, Math.max(2.2 * dpr, pr * 0.22), 0, 7);
            ctx.fillStyle = "#d63c3c"; ctx.fill(); ctx.strokeStyle = "#fff"; ctx.lineWidth = 1.2 * dpr; ctx.stroke();
        }
        ctx.beginPath(); ctx.arc(c, d, 4.5 * scale, 0, 7);
        ctx.fillStyle = pulling ? (pullCancel ? "rgba(255,90,90,.9)" : "rgba(255,255,255,.95)") : "rgba(255,255,255,.35)"; ctx.fill();
        if (pulling) {
            const label = pullCancel ? "Släpp för att avbryta" : Math.round(power * 100) + "%";
            const hue = 120 - power * 120;
            ctx.font = "800 " + Math.round(3.6 * scale) + "px system-ui, sans-serif"; ctx.textAlign = "center"; ctx.textBaseline = "bottom";
            ctx.fillStyle = pullCancel ? "#ff7a7a" : "hsl(" + hue + ",90%,62%)"; ctx.fillText(label, (a + c) / 2, Math.min(b, d) - 3 * scale);
        }
        ctx.restore();
    }

    // when the eight is next, the player taps the pocket it will go in
    function drawCall() {
        if (!interactive || anim || !mustCall) return;
        const pulse = 0.5 + 0.5 * Math.sin(performance.now() / 260);
        POCKETS.forEach(([px, py, cap], i) => {
            const [sx, sy] = toScreen(px, py), chosen = calledPocket === i;
            ctx.beginPath(); ctx.arc(sx, sy, (cap + (chosen ? 2.5 : 1.5 + pulse)) * scale, 0, 7);
            ctx.lineWidth = (chosen ? 3.2 : 2) * dpr; ctx.strokeStyle = chosen ? "#ffd25a" : "rgba(255,255,255," + (0.35 + pulse * 0.35) + ")"; ctx.stroke();
            if (chosen) { ctx.fillStyle = "rgba(255,210,90,.28)"; ctx.fill(); ctx.fillStyle = "#ffd25a"; ctx.font = "800 " + Math.round(5 * scale) + "px system-ui, sans-serif"; ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillText("8", sx, sy); }
        });
        if (calledPocket === null) {
            ctx.font = "800 " + Math.round(4.2 * scale) + "px system-ui, sans-serif"; ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillStyle = "#ffd25a";
            const [mx, my] = toScreen(W / 2, H * 0.18); ctx.fillText("Tryck på hålet där åttan ska ner", mx, my);
        }
    }
    function pocketAt(x, y) {
        for (let i = 0; i < POCKETS.length; i++) if (Math.hypot(x - POCKETS[i][0], y - POCKETS[i][1]) < POCKETS[i][2] + 5) return i;
        return -1;
    }

    function drawPlacement() {
        if (!interactive || anim || inHand === "None" || !placing) return;
        const spot = hover || cuePos();
        if (!spot) return;
        const ok = spotFree(spot[0], spot[1]);
        const [sx, sy] = toScreen(spot[0], spot[1]);
        ctx.beginPath(); ctx.arc(sx, sy, (R + 1.5) * scale, 0, 7);
        ctx.strokeStyle = ok ? "rgba(120,255,160,.95)" : "rgba(255,90,90,.95)"; ctx.lineWidth = 2.5 * dpr; ctx.stroke();
        if (hover) { ctx.globalAlpha = 0.55; drawBall(spot[0], spot[1], 0, R); ctx.globalAlpha = 1; }
    }

    function draw() {
        if (!ctx) return;
        drawTable();
        if (balls.x.length < 16) return;   // nothing to show until the server has told us where the balls are
        // balls that are falling into a pocket shrink towards it
        for (const k of Object.keys(falling)) {
            const f = falling[k], p = (performance.now() - f.t0) / 260;
            if (p >= 1) { delete falling[k]; continue; }
            const [px, py] = POCKETS[f.pocket];
            drawBall(f.x + (px - f.x) * p, f.y + (py - f.y) * p, +k, R * (1 - 0.7 * p), 1 - p * 0.6);
        }
        const cue = cuePos();
        for (let i = 15; i >= 0; i--) {
            if (balls.potted[i] && !(i === 0 && placement)) continue;
            if (i === 0) { if (cue && !(anim === null && placing && hover)) drawBall(cue[0], cue[1], 0, R); continue; }
            drawBall(balls.x[i], balls.y[i], i, R, 1, roll[i]);
        }
        drawAim();
        drawPlacement();
        drawStrike();
        drawCall();
    }

    // ---- playing back a shot ----
    /** Ends the shot that is playing: the final state is shown and the page is told. Safe to call more than once. */
    function finishAnim() {
        if (!anim) return;
        const done = anim.done;
        anim = null;
        applyState(anim_final);
        done();
    }

    function frame(now) {
        raf = 0;
        try { frameCore(now); }
        catch (e) { console.error(e); finishAnim(); draw(); }   // a shot that cannot be drawn must not leave the table stuck
    }

    function frameCore(now) {
        if (anim) {
            if (now >= anim.start && !anim.hit) { anim.hit = true; sound(3, 60); }
            const f = Math.max(0, (now - anim.start) / 1000 * anim.fps), i = Math.min(Math.floor(f), anim.frames.length - 1), j = Math.min(i + 1, anim.frames.length - 1), k = f - i;
            const a = anim.frames[i], b = anim.frames[j];
            for (let n = 0; n < 16; n++) {
                if (a[n * 2] < 0) { balls.potted[n] = true; continue; }
                balls.potted[n] = false;
                const ox = balls.x[n], oy = balls.y[n];
                balls.x[n] = (a[n * 2] + ((b[n * 2] < 0 ? a[n * 2] : b[n * 2]) - a[n * 2]) * k) / 10;
                balls.y[n] = (a[n * 2 + 1] + ((b[n * 2 + 1] < 0 ? a[n * 2 + 1] : b[n * 2 + 1]) - a[n * 2 + 1]) * k) / 10;
                if (isFinite(ox) && isFinite(oy) && Math.abs(balls.x[n] - ox) < 30 && Math.abs(balls.y[n] - oy) < 30) { roll[n][0] += (balls.x[n] - ox) / R; roll[n][1] += (balls.y[n] - oy) / R; }
            }
            while (anim.next < anim.events.length && anim.events[anim.next][0] <= f) {
                const [, type, ball, other, strength] = anim.events[anim.next++];
                if (type === 2) {
                    const prev = anim.frames[Math.max(0, Math.floor(f) - 1)];
                    falling[ball] = { pocket: other, x: Math.max(0, prev[ball * 2]) / 10, y: Math.max(0, prev[ball * 2 + 1]) / 10, t0: performance.now() };
                }
                sound(type, strength);
            }
            if (f >= anim.frames.length - 1) finishAnim();
        }
        draw();
        if (anim || Object.keys(falling).length) raf = requestAnimationFrame(frame);
    }
    let anim_final = null;

    function applyState(s) {
        if (!s) return;
        balls = { x: s.ballX.slice(), y: s.ballY.slice(), potted: s.ballPotted.slice() };
        interactive = !!s.interactive; inHand = s.ballInHand || "None"; variant = s.variant || "EightBall";
        mustCall = interactive && !!s.mustCall; if (!mustCall) calledPocket = null;
        const startOfTurn = interactive && !wasInteractive;
        wasInteractive = interactive;
        if (s.felt) feltLook = s.felt;
        if (s.cue) cueLook = s.cue;
        if (!interactive || inHand === "None") placing = false;
        if (startOfTurn && inHand !== "None" && s.startPlacing) { placing = true; placement = null; }   // only when the turn starts: a reload must not undo a placed ball
        if (!interactive) placement = null;
        if (balls.potted[0] && !placement && interactive) placing = true;
        if (startOfTurn) aimAtNearestBall();
    }

    // ---- the page talks to the table through this ----
    window.beerPool = {
        init(id, dotnet, powerId) {
            host = dotnet || null;
            if (powerId && document.getElementById(powerId)) {
                powerBar = document.getElementById(powerId);
                powerBar.style.touchAction = "none";
                const set = ev => {
                    if (!interactive || anim) return;
                    const box = powerBar.getBoundingClientRect();
                    if (box.width > box.height) power = Math.max(0.05, Math.min(1, (ev.clientX - box.left) / box.width));   // lying down under the table on a narrow phone: right is hard
                    else power = Math.max(0.05, Math.min(1, 1 - (ev.clientY - box.top) / box.height));
                    tellPower(); draw();
                };
                powerBar.onpointerdown = ev => { powerBar.setPointerCapture(ev.pointerId); powerBar._drag = true; set(ev); };
                powerBar.onpointermove = ev => { if (powerBar._drag) set(ev); };
                powerBar.onpointerup = () => { powerBar._drag = false; };
                powerBar.onpointercancel = () => { powerBar._drag = false; };
            }
            cv = document.getElementById(id);
            if (!cv) return;
            ctx = cv.getContext("2d");
            resize();
            window.removeEventListener("resize", resize);
            window.addEventListener("resize", resize);

            const point = ev => { ev.preventDefault(); return toWorld(ev); };
            cv.onpointerdown = ev => {
                if (!interactive || anim) return;
                cv.setPointerCapture(ev.pointerId);
                dragging = true;
                const [x, y] = point(ev);
                if (placing) { hover = [Math.min(Math.max(x, R), W - R), Math.min(Math.max(y, R), H - R)]; draw(); return; }
                if (mustCall) { const pk = pocketAt(x, y); if (pk >= 0) { calledPocket = pk; dragging = false; draw(); return; } }
                if (nearCue(x, y)) { pulling = true; pullCancel = false; savedPower = power; draw(); return; }
                const c = cuePos();
                if (c) { aimDrag = true; dragMoved = 0; downAt = [x, y]; dragOffset = normAngle(aimTarget - Math.atan2(y - c[1], x - c[0])); }
            };
            cv.onpointermove = ev => {
                if (!interactive || anim || !dragging) return;
                const [x, y] = point(ev);
                if (placing) { hover = [Math.min(Math.max(x, R), W - R), Math.min(Math.max(y, R), H - R)]; queueDraw(); return; }
                const c = cuePos();
                if (pulling && c) {
                    const vx = x - c[0], vy = y - c[1], ux = Math.cos(aimAngle), uy = Math.sin(aimAngle);
                    const along = -(vx * ux + vy * uy), lateral = Math.abs(-vx * uy + vy * ux);
                    pullCancel = lateral > along * 0.8 + 14;   // moved sideways instead of back: let go to cancel
                    power = Math.max(0, Math.min(1, (along - (R + 3)) / 60));
                    tellPower(); queueDraw(); return;
                }
                if (c && aimDrag && downAt) {
                    dragMoved = Math.max(dragMoved, Math.hypot(x - downAt[0], y - downAt[1]));
                    setAim(snapAim(Math.atan2(y - c[1], x - c[0]) + dragOffset, c), true);   // follows the finger without jumping
                }
            };
            cv.onpointerup = ev => {
                dragging = false;
                if (aimDrag) {
                    aimDrag = false;
                    const c = cuePos();
                    if (c && downAt && dragMoved < 2) setAim(snapAim(Math.atan2(downAt[1] - c[1], downAt[0] - c[0]), c), false);   // a tap: glide to point at that spot
                    downAt = null;
                    return;
                }
                if (pulling) {
                    pulling = false;
                    const shoot = !pullCancel && power >= 0.06 && interactive && !anim;
                    if (shoot && host) host.invokeMethodAsync("OnPullShoot", power).catch(() => { });
                    else { power = savedPower; tellPower(); }
                    draw(); return;
                }
                if (!interactive || anim || !placing || !hover) return;
                if (spotFree(hover[0], hover[1])) { placement = hover; placing = false; }
                hover = null; draw();
            };
            cv.onpointercancel = () => { dragging = false; aimDrag = false; if (pulling) { pulling = false; power = savedPower; tellPower(); draw(); } };
            cv.addEventListener("wheel", ev => {
                if (!interactive || anim) return;
                ev.preventDefault();
                setAim(aimTarget + Math.sign(ev.deltaY) * (ev.shiftKey ? 0.0012 : 0.005), false);
            }, { passive: false });

            if (onKey) window.removeEventListener("keydown", onKey);
            onKey = ev => {
                if (!interactive || anim || /^(INPUT|TEXTAREA|SELECT)$/.test(ev.target?.tagName || "")) return;
                const fine = ev.shiftKey ? 0.2 : 1;
                if (ev.key === "ArrowLeft") { ev.preventDefault(); setAim(aimTarget - 0.01 * fine, false); }
                else if (ev.key === "ArrowRight") { ev.preventDefault(); setAim(aimTarget + 0.01 * fine, false); }
                else if (ev.key === "ArrowUp") { ev.preventDefault(); power = Math.min(1, power + 0.05); tellPower(); queueDraw(); }
                else if (ev.key === "ArrowDown") { ev.preventDefault(); power = Math.max(0.05, power - 0.05); tellPower(); queueDraw(); }
                else if ((ev.key === " " || ev.key === "Enter") && host && power >= 0.06) { ev.preventDefault(); host.invokeMethodAsync("OnPullShoot", power).catch(() => { }); }
            };
            window.addEventListener("keydown", onKey);
            cv.style.touchAction = "none";
        },

        /** Shows the balls as they stand. state: { ballX, ballY, ballPotted, interactive, ballInHand, variant, startPlacing } */
        setState(state) {
            if (anim) { pending = state; return; }
            applyState(state);
            resize();
        },

        /** Plays a shot (json from the server), then shows the final state. Resolves when it is over. */
        play(json, finalState, shooterCue) {
            return new Promise(resolve => {
                try {
                    const data = JSON.parse(json);
                    if (!data.f || data.f.length < 2) { applyState(finalState); draw(); resolve(); return; }
                    if (data.enc === "delta") {   // each frame is the change since the one before: add them up
                        for (let n = 1; n < data.f.length; n++) { const prev = data.f[n - 1], fr = data.f[n]; for (let k = 0; k < fr.length; k++) fr[k] += prev[k]; }
                    }
                    placement = null; placing = false; hover = null; calledPocket = null;
                    anim_final = finalState;
                    // which way the cue ball was hit, from how it moved first
                    const f0 = data.f[0]; let angle = 0;
                    for (const fr of data.f) { const dx = fr[0] - f0[0], dy = fr[1] - f0[1]; if (Math.hypot(dx, dy) > 5) { angle = Math.atan2(dy, dx); break; } }
                    anim = {
                        frames: data.f, fps: data.fps || DEFAULT_FPS, events: data.e || [], next: 0, start: performance.now() + STRIKE_MS, hit: false,
                        strike: { angle, look: shooterCue || cueLook },
                        done: () => { if (pending) { applyState(pending); pending = null; } resolve(); },
                    };
                    cancelAnimationFrame(raf);
                    raf = requestAnimationFrame(frame);
                    // a page in the background does not draw frames: the shot is ended anyway, so the turn is never left hanging
                    const mine = anim;
                    setTimeout(() => { if (anim === mine) { finishAnim(); draw(); } }, STRIKE_MS + data.f.length / (data.fps || DEFAULT_FPS) * 1000 + 2500);
                } catch { applyState(finalState); draw(); resolve(); }
            });
        },

        /** The shot to take: angle, where the cue ball goes (when it is in hand) and whether that is needed. */
        aim() {
            const c = cuePos();
            return { angle: aimTarget, cueX: placement ? placement[0] : null, cueY: placement ? placement[1] : null, needsPlacement: !c, calledPocket: mustCall ? calledPocket : null, mustCall };
        },

        /** Full screen, in landscape. If the phone cannot be locked to landscape the whole game is turned with CSS instead. */
        fullscreen(on) {
            const root = document.documentElement;
            const update = () => {
                const portrait = window.matchMedia("(orientation: portrait)").matches;
                root.classList.toggle("pool-fs--rotate", root.classList.contains("pool-fs") && portrait);
                resize();
            };
            root.classList.toggle("pool-fs", !!on);
            if (on) {
                try { root.requestFullscreen?.()?.catch?.(() => { }); } catch { /* not allowed here */ }
                try { screen.orientation?.lock?.("landscape")?.catch?.(() => { }); } catch { /* not supported */ }
                window.addEventListener("resize", update);
                window.addEventListener("orientationchange", update);
                document.onfullscreenchange = () => { if (!document.fullscreenElement && root.classList.contains("pool-fs") && host) host.invokeMethodAsync("OnFullscreenEnded").catch(() => { }); };
            } else {
                window.removeEventListener("resize", update);
                window.removeEventListener("orientationchange", update);
                document.onfullscreenchange = null;
                try { if (document.fullscreenElement) document.exitFullscreen(); screen.orientation?.unlock?.(); } catch { /* ignore */ }
                root.classList.remove("pool-fs--rotate");
            }
            update();
            setTimeout(update, 120); setTimeout(update, 500);
        },

        setSpin(side, follow) { spin = [+side || 0, +follow || 0]; if (!anim) draw(); },
        setPower(p) { power = Math.max(0, Math.min(1, p)); if (!anim) draw(); },
        nudge(delta) { if (!anim) setAim(aimTarget + delta, false); },
        /** Starts moving the cue ball; pressed again (with the ball still on the table) it goes back to aiming. */
        startPlacing() {
            if (inHand === "None") return;
            if (placing && cuePos()) { placing = false; hover = null; draw(); return; }
            placing = true; hover = null; draw();
        },
        isPlacing() { return placing; },
        isBusy() { return !!anim; },
        dispose() {
            host = null;
            if (onKey) { window.removeEventListener("keydown", onKey); onKey = null; }
            cancelAnimationFrame(aimLoop); aimLoop = 0;
            window.removeEventListener("resize", resize);
            cancelAnimationFrame(raf);
            anim = null; cv = null; ctx = null;
        },
    };
})();
