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

    function drawBall(x, y, n, r, alpha) {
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
            ctx.beginPath(); ctx.arc(sx, sy, pr * 0.46, 0, 7); ctx.fillStyle = "#f4f1e6"; ctx.fill();
            ctx.fillStyle = "#151515"; ctx.font = "800 " + Math.round(pr * 0.62) + "px system-ui, sans-serif";
            ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillText(String(n), sx, sy + pr * 0.04);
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
        wood.addColorStop(0, "#7b5232"); wood.addColorStop(0.5, "#5d3a21"); wood.addColorStop(1, "#47291a");
        ctx.fillStyle = wood; roundRect(0, 0, w, h, RAIL * 0.9 * scale); ctx.fill();
        // the cloth
        const [fx, fy] = toScreen(0, 0), [fx2, fy2] = toScreen(W, H);
        const felt = ctx.createRadialGradient(w / 2, h / 2, h * 0.1, w / 2, h / 2, w * 0.6);
        felt.addColorStop(0, "#2f9a62"); felt.addColorStop(1, "#1d7248");
        ctx.fillStyle = felt; ctx.fillRect(fx, fy, fx2 - fx, fy2 - fy);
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
        if (hit.ball > 0) {   // where the object ball will go
            const nx = balls.x[hit.ball] - ex, ny = balls.y[hit.ball] - ey, len = Math.hypot(nx, ny) || 1;
            const [bx, by] = toScreen(balls.x[hit.ball], balls.y[hit.ball]);
            ctx.strokeStyle = "rgba(255,230,120,.9)";
            ctx.beginPath(); ctx.moveTo(bx, by); ctx.lineTo(bx + nx / len * 22 * scale, by + ny / len * 22 * scale); ctx.stroke();
        }
        // the cue, pulled back more the harder the shot
        const { bx0, by0, bx1, by1 } = cueGeometry(cx, cy);
        const [a, b] = toScreen(bx0, by0), [c, d] = toScreen(bx1, by1);
        ctx.lineCap = "round";
        ctx.strokeStyle = "#2b1a10"; ctx.lineWidth = 4.2 * scale * 0.55; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(c, d); ctx.stroke();
        ctx.strokeStyle = "#d9b27c"; ctx.lineWidth = 3 * scale * 0.55; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(a + (c - a) * 0.8, b + (d - b) * 0.8); ctx.stroke();
        ctx.strokeStyle = "#6fb8ff"; ctx.lineWidth = 3.2 * scale * 0.55; ctx.beginPath(); ctx.moveTo(a, b); ctx.lineTo(a + (c - a) * 0.04, b + (d - b) * 0.04); ctx.stroke();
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
            drawBall(balls.x[i], balls.y[i], i, R);
        }
        drawAim();
        drawPlacement();
    }

    // ---- playing back a shot ----
    function frame(now) {
        raf = 0;
        if (anim) {
            const f = (now - anim.start) / 1000 * FPS, i = Math.min(Math.floor(f), anim.frames.length - 1), j = Math.min(i + 1, anim.frames.length - 1), k = f - i;
            const a = anim.frames[i], b = anim.frames[j];
            for (let n = 0; n < 16; n++) {
                if (a[n * 2] < 0) { balls.potted[n] = true; continue; }
                balls.potted[n] = false;
                balls.x[n] = (a[n * 2] + ((b[n * 2] < 0 ? a[n * 2] : b[n * 2]) - a[n * 2]) * k) / 10;
                balls.y[n] = (a[n * 2 + 1] + ((b[n * 2 + 1] < 0 ? a[n * 2 + 1] : b[n * 2 + 1]) - a[n * 2 + 1]) * k) / 10;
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
        if (!interactive || inHand === "None") placing = false;
        if (interactive && inHand !== "None" && s.startPlacing) { placing = true; placement = null; }
        if (!interactive) placement = null;
        if (balls.potted[0] && !placement && interactive) placing = true;
    }

    // ---- the page talks to the table through this ----
    window.beerPool = {
        init(id, dotnet) {
            host = dotnet || null;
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
        play(json, finalState) {
            return new Promise(resolve => {
                try {
                    const data = JSON.parse(json);
                    if (!data.f || data.f.length < 2) { applyState(finalState); draw(); resolve(); return; }
                    placement = null; placing = false; hover = null;
                    anim_final = finalState;
                    sound(3, 60);
                    anim = {
                        frames: data.f, events: data.e || [], next: 0, start: performance.now(),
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
            return { angle: aimAngle, cueX: placement ? placement[0] : null, cueY: placement ? placement[1] : null, needsPlacement: !c };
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
