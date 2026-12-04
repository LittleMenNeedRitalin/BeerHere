// The pool table: draws the balls, lets you aim and place the cue ball, and plays back a shot that the server has worked out.
// The server decides everything that happens; this only shows it.
(function () {
    const W = 200, H = 100, R = 4.5, RAIL = 9, KITCHEN = W / 4;
    const POCKETS = [[0, 0, 9.5], [W / 2, 0, 8], [W, 0, 9.5], [0, H, 9.5], [W / 2, H, 8], [W, H, 9.5]];
    const COLOURS = ["#f4f1e6", "#f2c200", "#1f5fd1", "#d62b2b", "#6b2fa0", "#f07a14", "#1c8a3c", "#8b1d1d", "#151515"];
    const FPS = 30;
    const SOUND_KEY = "beerhere-chess-sound";   // one switch for all game sounds

    let cv, ctx, scale = 1, dpr = 1, raf = 0, audioCtx;
    let balls = { x: [], y: [], potted: [] };
    let interactive = false, inHand = "None", variant = "EightBall";
    let aimAngle = 0, power = 0, placement = null, placing = false, dragging = false;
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
        const r = cv.getBoundingClientRect();
        return [(ev.clientX - r.left) / r.width * (W + 2 * RAIL) - RAIL, (ev.clientY - r.top) / r.height * (H + 2 * RAIL) - RAIL];
    }
    function resize() {
        if (!cv) return;
        dpr = window.devicePixelRatio || 1;
        const w = cv.parentElement.clientWidth;
        const h = w * (H + 2 * RAIL) / (W + 2 * RAIL);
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

    function drawBall(x, y, n, r, alpha, turned) {
        const [sx, sy] = toScreen(x, y), pr = r * scale;
        if (!isFinite(sx) || !isFinite(sy) || !isFinite(pr)) return;
        ctx.save();
        ctx.globalAlpha = alpha === undefined ? 1 : alpha;
        ctx.beginPath(); ctx.ellipse(sx + pr * 0.18, sy + pr * 0.25, pr, pr * 0.92, 0, 0, 7); ctx.fillStyle = "rgba(0,0,0,.28)"; ctx.fill();
        ctx.beginPath(); ctx.arc(sx, sy, pr, 0, 7); ctx.clip();
        ctx.fillStyle = n === 0 ? "#f4f1e6" : (n > 8 ? "#f4f1e6" : ballColour(n));
        ctx.fillRect(sx - pr, sy - pr, pr * 2, pr * 2);
        if (n > 8) { ctx.fillStyle = ballColour(n); ctx.fillRect(sx - pr, sy - pr * 0.58, pr * 2, pr * 1.16); }
        if (n > 0) {
            const [rx, ry] = turned || [0, 0], depth = Math.cos(rx) * Math.cos(ry);
            if (depth > 0.12) {
                const bx = sx + Math.sin(rx) * pr * 0.62, by = sy + Math.sin(ry) * pr * 0.62, k = 0.55 + 0.45 * depth;
                ctx.beginPath(); ctx.ellipse(bx, by, pr * 0.46 * k, pr * 0.46 * k * (0.7 + 0.3 * depth), 0, 0, 7); ctx.fillStyle = "#f4f1e6"; ctx.fill();
                ctx.fillStyle = "#151515"; ctx.font = "800 " + Math.round(pr * 0.62 * k) + "px system-ui, sans-serif";
                ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillText(String(n), bx, by + pr * 0.04);
            }
        }
        const g = ctx.createRadialGradient(sx - pr * 0.35, sy - pr * 0.4, pr * 0.05, sx, sy, pr);
        g.addColorStop(0, "rgba(255,255,255,.65)"); g.addColorStop(0.3, "rgba(255,255,255,.08)"); g.addColorStop(1, "rgba(0,0,0,.35)");
        ctx.fillStyle = g; ctx.fillRect(sx - pr, sy - pr, pr * 2, pr * 2);
        ctx.restore();
    }

    function drawTable() {
        const w = cv.width, h = cv.height;
        ctx.clearRect(0, 0, w, h);
        // the wooden frame
        const wood = ctx.createLinearGradient(0, 0, 0, h);
        wood.addColorStop(0, "#9a3040"); wood.addColorStop(0.5, "#70202e"); wood.addColorStop(1, "#4d1520");
        ctx.fillStyle = wood; roundRect(0, 0, w, h, RAIL * 0.9 * scale); ctx.fill();
        // the cloth
        const [fx, fy] = toScreen(0, 0), [fx2, fy2] = toScreen(W, H);
        const felt = ctx.createRadialGradient(w / 2, h / 2, h * 0.1, w / 2, h / 2, w * 0.6);
        felt.addColorStop(0, feltLook.centre); felt.addColorStop(1, feltLook.edge);
        ctx.fillStyle = felt; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
        drawFeltWear(fx, fy, fx2, fy2);
        // cushions
        ctx.strokeStyle = "rgba(0,0,0,.35)"; ctx.lineWidth = 2 * dpr; ctx.strokeRect(fx, fy, fx2 - fx, fy2 - fy);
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
            ctx.beginPath(); ctx.arc(sx, sy, (cap + 0.8) * scale, 0, 7); ctx.fillStyle = "#0b0b0b"; ctx.fill();
        }
        // the line behind which the opening shot is placed
        if (interactive && inHand === "Behind") {
            const [lx, ly] = toScreen(KITCHEN, 0), [, ly2] = toScreen(KITCHEN, H);
            ctx.setLineDash([6 * dpr, 6 * dpr]); ctx.strokeStyle = "rgba(255,255,255,.35)"; ctx.lineWidth = 1.5 * dpr;
            ctx.beginPath(); ctx.moveTo(lx, ly); ctx.lineTo(lx, ly2); ctx.stroke(); ctx.setLineDash([]);
        }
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
        return Math.hypot(x - (g.bx0 + vx * t), y - (g.by0 + vy * t)) < 9;   // generous, it is a finger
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
            ctx.beginPath(); ctx.moveTo(bx, by); ctx.lineTo(bx + nx / len * 30 * scale, by + ny / len * 30 * scale); ctx.stroke();
            const ux = nx / len, uy = ny / len, along = dx * ux + dy * uy, tx2 = dx - along * ux, ty2 = dy - along * uy, tl = Math.hypot(tx2, ty2);
            if (tl > 0.08) {
                ctx.strokeStyle = "rgba(255,255,255,.7)";
                ctx.beginPath(); ctx.moveTo(tx, ty); ctx.lineTo(tx + tx2 / tl * 18 * scale * (tl), ty + ty2 / tl * 18 * scale * (tl)); ctx.stroke();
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
    function frame(now) {
        raf = 0;
        if (anim) {
            if (now >= anim.start && !anim.hit) { anim.hit = true; sound(3, 60); }
            const f = Math.max(0, (now - anim.start) / 1000 * FPS), i = Math.min(Math.floor(f), anim.frames.length - 1), j = Math.min(i + 1, anim.frames.length - 1), k = f - i;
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
            if (f >= anim.frames.length - 1) {
                const done = anim.done;
                anim = null;
                applyState(anim_final);
                done();
            }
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
        if (s.felt) feltLook = s.felt;
        if (s.cue) cueLook = s.cue;
        if (!interactive || inHand === "None") placing = false;
        if (interactive && inHand !== "None" && s.startPlacing) { placing = true; placement = null; }
        if (!interactive) placement = null;
        if (balls.potted[0] && !placement && interactive) placing = true;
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
                    const r = powerBar.getBoundingClientRect();
                    power = Math.max(0.05, Math.min(1, 1 - (ev.clientY - r.top) / r.height));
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
                const c = cuePos(); if (c) aimAngle = Math.atan2(y - c[1], x - c[0]);
                draw();
            };
            cv.onpointermove = ev => {
                if (!interactive || anim || !dragging) return;
                const [x, y] = point(ev);
                if (placing) { hover = [Math.min(Math.max(x, R), W - R), Math.min(Math.max(y, R), H - R)]; draw(); return; }
                const c = cuePos();
                if (pulling && c) {
                    const vx = x - c[0], vy = y - c[1], ux = Math.cos(aimAngle), uy = Math.sin(aimAngle);
                    const along = -(vx * ux + vy * uy), lateral = Math.abs(-vx * uy + vy * ux);
                    pullCancel = lateral > along * 0.8 + 14;   // moved sideways instead of back: let go to cancel
                    power = Math.max(0, Math.min(1, (along - (R + 3)) / 60));
                    tellPower(); draw(); return;
                }
                if (c) aimAngle = Math.atan2(y - c[1], x - c[0]);
                draw();
            };
            cv.onpointerup = ev => {
                dragging = false;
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
            cv.onpointercancel = () => { dragging = false; if (pulling) { pulling = false; power = savedPower; tellPower(); draw(); } };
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
                    placement = null; placing = false; hover = null; calledPocket = null;
                    anim_final = finalState;
                    // which way the cue ball was hit, from how it moved first
                    const f0 = data.f[0]; let angle = 0;
                    for (const fr of data.f) { const dx = fr[0] - f0[0], dy = fr[1] - f0[1]; if (Math.hypot(dx, dy) > 5) { angle = Math.atan2(dy, dx); break; } }
                    anim = {
                        frames: data.f, events: data.e || [], next: 0, start: performance.now() + STRIKE_MS, hit: false,
                        strike: { angle, look: shooterCue || cueLook },
                        done: () => { if (pending) { applyState(pending); pending = null; } resolve(); },
                    };
                    cancelAnimationFrame(raf);
                    raf = requestAnimationFrame(frame);
                } catch { applyState(finalState); draw(); resolve(); }
            });
        },

        /** The shot to take: angle, where the cue ball goes (when it is in hand) and whether that is needed. */
        aim() {
            const c = cuePos();
            return { angle: aimAngle, cueX: placement ? placement[0] : null, cueY: placement ? placement[1] : null, needsPlacement: !c, calledPocket: mustCall ? calledPocket : null, mustCall };
        },

        setPower(p) { power = Math.max(0, Math.min(1, p)); if (!anim) draw(); },
        nudge(delta) { aimAngle += delta; if (!anim) draw(); },
        startPlacing() { if (inHand !== "None") { placing = true; hover = null; draw(); } },
        isPlacing() { return placing; },
        isBusy() { return !!anim; },
        dispose() {
            host = null;
            window.removeEventListener("resize", resize);
            cancelAnimationFrame(raf);
            anim = null; cv = null; ctx = null;
        },
    };
})();
