// Inspecting an item: it floats in the air, turns when you drag, and flips over when you tap it, like the inspect view in the game.
(function () {
    let stage = null, card = null, raf = 0;
    let ry = -18, rx = -6, vy = 0;          // angles in degrees and the speed of the turn
    let rz = 0, ty = 0, tx = 0, sc = 1, trick = null, knife = null;
    let fl = 0, flTarget = null;   // the roll about the knife's own length, in degrees, and where it is heading   // knife: where the handle and blade are in the picture   // a trick lays its own turn, lift and size on top of the resting pose
    /**
     * Where the knife is in its picture: the picture shows it with the tip to the upper left and the handle to the lower right, so the
     * end of the outline that lies lower right is the handle. Gives the handle end and the tip as shares (0 to 1) of the picture.
     */
    function findKnife(img) {
        try {
            const W = 128, scale = W / Math.max(img.naturalWidth, img.naturalHeight);
            const w = Math.max(2, Math.round(img.naturalWidth * scale)), h = Math.max(2, Math.round(img.naturalHeight * scale));
            const c = document.createElement("canvas");
            c.width = w; c.height = h;
            const g = c.getContext("2d", { willReadFrequently: true });
            g.drawImage(img, 0, 0, w, h);
            const d = g.getImageData(0, 0, w, h).data, pts = [];
            for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (d[(y * w + x) * 4 + 3] > 40) pts.push([x, y]);
            if (pts.length < 30) return null;
            let cx = 0, cy = 0;
            for (const [x, y] of pts) { cx += x; cy += y; }
            cx /= pts.length; cy /= pts.length;
            let mxx = 0, myy = 0, mxy = 0;
            for (const [x, y] of pts) { const dx = x - cx, dy = y - cy; mxx += dx * dx; myy += dy * dy; mxy += dx * dy; }
            const th = 0.5 * Math.atan2(2 * mxy, mxx - myy), ux = Math.cos(th), uy = Math.sin(th);
            let lo = [cx, cy], hi = [cx, cy], lov = 1e9, hiv = -1e9;
            for (const [x, y] of pts) { const v = (x - cx) * ux + (y - cy) * uy; if (v < lov) { lov = v; lo = [x, y]; } if (v > hiv) { hiv = v; hi = [x, y]; } }
            const [handle, tip] = (hi[0] + hi[1] > lo[0] + lo[1]) ? [hi, lo] : [lo, hi];
            const len = Math.hypot(tip[0] - handle[0], tip[1] - handle[1]) || 1;
            return { handle: [handle[0] / w, handle[1] / h], tip: [tip[0] / w, tip[1] / h], ax: (tip[0] - handle[0]) / len, ay: (tip[1] - handle[1]) / len, len: len / Math.max(w, h) };
        } catch { return null; }
    }

    /** A point a share f of the way from the handle end to the tip, in pixels inside the card (the picture is fitted into the card, centred). */
    function pointOnKnife(f) {
        const img = card.querySelector("img");
        if (!knife || !img || !img.naturalWidth) return null;
        const cw = card.clientWidth, ch = card.clientHeight, fit = Math.min(cw / img.naturalWidth, ch / img.naturalHeight);
        const dw = img.naturalWidth * fit, dh = img.naturalHeight * fit, ox = (cw - dw) / 2, oy = (ch - dh) / 2;
        const nx = knife.handle[0] + (knife.tip[0] - knife.handle[0]) * f, ny = knife.handle[1] + (knife.tip[1] - knife.handle[1]) * f;
        return [ox + nx * dw, oy + ny * dh, dw, dh];
    }

    const ease = t => t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
    const easeOut = t => 1 - Math.pow(1 - t, 3);
    // Each trick says, for a moment p from 0 to 1, how much extra it turns and lifts the item.
    const wob = (p, k) => Math.sin(p * Math.PI * 2 * k);
    const TRICKS = {
        // a balisong: the knife swings round the pivot where the blade meets the handles, twice, and snaps shut
        balisong: { ms: 2800, f: 0.5, at: p => ({ ry: 0, rx: wob(p, 4) * 7 * (1 - p), rz: -720 * ease(p) + (p > 0.9 ? Math.sin((p - 0.9) * 60) * 3 : 0), ty: 0, sc: 1.03 }) },
        // a karambit on the finger: the ring is the axis, and it spins fast then slows
        ring: { ms: 2600, f: 0.03, center: true, at: p => ({ ry: 0, rx: wob(p, 5) * 5 * (1 - p), rz: 1440 * easeOut(p), ty: 0, sc: 1.02 }) },
        // rocked back and forth over the fingers, with the ring as the pivot
        roll: { ms: 2600, f: 0.03, center: true, at: p => ({ ry: 0, rx: 0, rz: wob(p, 3) * 70 * (1 - p * 0.5) + 360 * ease(Math.max(0, (p - 0.55) / 0.45)), ty: 0, sc: 1 }) },
        // quick balisong flips, one after the other
        flips: { ms: 2200, f: 0.5, at: p => ({ ry: 0, rx: 1080 * ease(p), rz: wob(p, 2) * 6, ty: -Math.sin(p * Math.PI) * 24, sc: 1 }) },
        // pulled out in one straight move
        // pulled out along its own length, from the handle side
        draw: { ms: 1500, at: p => { const q = easeOut(Math.min(1, p * 1.25)), k = knife || { ax: -0.7, ay: -0.7 }, dist = 150 * (1 - q); return { ry: 14 * (1 - q), rx: 0, rz: 0, tx: -k.ax * dist, ty: -k.ay * dist, sc: 0.85 + 0.15 * q + Math.sin(p * Math.PI) * 0.04 }; } },
        // the blade folds out and the knife turns in the hand
        unfold: { ms: 2000, f: 0.55, at: p => ({ ry: 360 * ease(p), rx: 0, rz: -110 * (1 - easeOut(Math.min(1, p * 1.5))) + wob(p, 1.5) * 5 * (1 - p), ty: 0, sc: 0.9 + 0.1 * easeOut(p) }) },
        // rolled over the fingers: it rocks and turns at the same time
        roll: { ms: 2600, at: p => ({ ry: 720 * ease(p), rx: wob(p, 3) * 10, rz: wob(p, 2) * 28 * (1 - p * 0.4), ty: -Math.abs(wob(p, 1.5)) * 10, sc: 1 }) },
        // held out and balanced on a fingertip, then spun round
        balance: { ms: 3000, at: p => ({ ry: 360 * ease(Math.max(0, (p - 0.45) / 0.55)), rx: 0, rz: wob(p, 1.5) * 14 * (1 - p), ty: -22 - wob(p, 1) * 8, sc: 1.04 }) },
        // heavy and slow: a long look from every side
        heavy: { ms: 4600, at: p => ({ ry: 360 * ease(p), rx: wob(p, 1) * 12, rz: wob(p, 1) * 5, ty: 0, sc: 1 + Math.sin(p * Math.PI) * 0.1 }) },
        // thrown around: up, over, up again
        juggle: { ms: 2600, at: p => { const q = (p * 2) % 1; return { ry: 360 * p, rx: 0, rz: 720 * p, ty: -110 * 4 * q * (1 - q), sc: 1 + 0.12 * Math.sin(q * Math.PI) }; } },
        // the slow look-over from the game: a full turn with a tilt
        inspect: { ms: 3400, at: p => ({ ry: 360 * ease(p), rx: Math.sin(p * Math.PI * 2) * 16, rz: Math.sin(p * Math.PI * 2) * 9, ty: 0, sc: 1 + Math.sin(p * Math.PI) * 0.06 }) },
        // flat on the table: spins like a coin
        spin: { ms: 1900, at: p => ({ ry: 0, rx: 0, rz: 900 * easeOut(p), ty: 0, sc: 1 }) },
        // thrown up and caught, turning as it goes
        toss: { ms: 1500, at: p => ({ ry: 360 * ease(p), rx: 0, rz: 360 * p, ty: -150 * 4 * p * (1 - p), sc: 1 + Math.sin(p * Math.PI) * 0.22 }) },
        // a fast twirl with a wobble, like a karambit on a finger
        twirl: { ms: 2300, at: p => ({ ry: 0, rx: Math.sin(p * 26) * 9 * (1 - p), rz: 1800 * easeOut(p), ty: -Math.sin(p * Math.PI) * 18, sc: 1 }) },
    };
    let target = null;                       // where a flip is heading
    let dragging = false, lastX = 0, lastY = 0, moved = 0, pointerId = null;
    const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function apply() {
        card.style.transform = "translate(" + tx + "px, " + ty + "px) scale(" + sc + ") rotateZ(" + rz + "deg) rotateY(" + ry + "deg) rotateX(" + rx + "deg)" + (knife ? " rotate3d(" + knife.ax + ", " + knife.ay + ", 0, " + fl + "deg)" : "");
        stage.style.setProperty("--lift", String(Math.min(1, -ty / 150)));
        // the shine slides over the picture as it turns
        stage.style.setProperty("--sheen", (50 + Math.sin(ry * Math.PI / 180) * 60) + "%");
    }

    function loop(now) {
        raf = requestAnimationFrame(loop);
        if (flTarget !== null) {
            fl += (flTarget - fl) * 0.11;
            if (Math.abs(flTarget - fl) < 0.25) { fl = flTarget; flTarget = null; }
        }
        if (trick) {
            const p = Math.min(1, (now - trick.start) / trick.spec.ms), d = trick.spec.at(p);
            ry = trick.ry0 + d.ry; rx = trick.rx0 + d.rx; rz = d.rz; ty = d.ty; tx = d.tx || 0; sc = d.sc;
            if (trick.centre) {
                // the pivot (the finger) glides to the middle and the knife shrinks a little, so the whole circle it draws is in view
                const k = Math.max(0, Math.min(1, p / 0.12, (1 - p) / 0.12));
                tx += trick.centre[0] * k; ty += trick.centre[1] * k; sc *= 1 - 0.42 * k;
            }
            if (p >= 1) {
                // land back on the nearest face, standing straight
                ry = Math.round((trick.ry0 + d.ry) / 180) * 180; rx = trick.rx0; rz = 0; ty = 0; tx = 0; sc = 1; trick = null; vy = 0; card.style.transformOrigin = "";
            }
            apply();
            return;
        }
        if (!dragging) {
            if (target !== null) {
                ry += (target - ry) * 0.14;
                if (Math.abs(target - ry) < 0.2) { ry = target; target = null; }
            } else if (Math.abs(vy) > 0.05) {
                ry += vy; vy *= 0.95;        // carries on turning after a flick
            } else if (!reduced) {
                const side = Math.round(ry / 180) * 180, sway = Math.sin(now / 1100) * 8;   // rests with a gentle sway
                ry += ((side + sway) - ry) * 0.05;
            }
            rx += ((-6 + (reduced ? 0 : Math.cos(now / 1500) * 3)) - rx) * 0.06;
        }
        apply();
    }

    const LABELS = {
        balisong: "🦋 Balisong", ring: "💍 Ringfinger", inspect: "🔍 Inspect", spin: "🌀 Snurra", toss: "🤹 Kasta", twirl: "⚡ Twirl", flips: "🦋 Flips", draw: "🗡️ Dra", unfold: "📖 Fäll ut",
        roll: "👆 Fingerrull", balance: "⚖️ Balans", heavy: "🏋️ Tung inspect", juggle: "🎪 Juggla",
    };
    // How each knife is handled in the game: which of the motions fit it
    const PROFILES = {
        "butterfly-knife": ["balisong", "flips", "inspect"],
        "karambit": ["ring", "roll", "inspect"],
        "talon-knife": ["ring", "roll", "inspect"],
        "m9-bayonet": ["draw", "heavy", "inspect"],
        "bayonet": ["draw", "inspect"],
        "flip-knife": ["unfold", "inspect"],
        "falchion-knife": ["balance", "inspect"],
        "bowie-knife": ["heavy", "draw", "inspect"],
        "huntsman-knife": ["draw", "heavy", "inspect"],
        "gut-knife": ["spin", "inspect"],
        "shadow-daggers": ["spin", "twirl", "inspect"],
        "stiletto-knife": ["roll", "inspect"],
        "navaja-knife": ["unfold", "inspect"],
        "ursus-knife": ["juggle", "toss", "inspect"],
        "skeleton-knife": ["roll", "ring", "inspect"],
        "nomad-knife": ["balance", "toss", "inspect"],
        "paracord-knife": ["roll", "toss", "inspect"],
        "survival-knife": ["unfold", "inspect"],
        "classic-knife": ["draw", "inspect"],
        "kukri-knife": ["heavy", "spin", "inspect"],
    };
    const DEFAULT_TRICKS = ["inspect", "spin", "toss", "twirl"];

    function play(name) {
        const spec = TRICKS[name];
        if (!spec || !card || dragging) return;
        target = null; vy = 0;
        ry = Math.round(ry / 180) * 180;   // starts from a clean face
        // a trick that turns round a point on the knife needs the card to turn round that point
        const at = spec.f !== undefined ? pointOnKnife(spec.f) : null;
        card.style.transformOrigin = at ? at[0] + "px " + at[1] + "px" : "";
        trick = { spec, start: performance.now(), ry0: ry, rx0: -6, centre: at && spec.center ? [card.clientWidth / 2 - at[0], card.clientHeight / 2 - at[1]] : null };
    }

    /**
     * A tap turns the item over. A knife rolls about its own length, so its edge faces the viewer halfway and it comes out the other
     * side the right way up, as a real knife does. Anything else turns about the upright axis.
     */
    function flip() {
        vy = 0;
        if (knife) { flTarget = (Math.round(fl / 180) + 1) * 180; return; }
        target = (Math.round(ry / 180) + 1) * 180;
    }

    window.beerInspect = {
        init(stageId, cardId) {
            this.dispose();
            stage = document.getElementById(stageId);
            card = document.getElementById(cardId);
            if (!stage || !card) return;
            stage.style.touchAction = "none";

            stage.onpointerdown = ev => {
                trick = null; rz = 0; ty = 0; tx = 0; sc = 1; card.style.transformOrigin = "";
                dragging = true; moved = 0; target = null; vy = 0; lastX = ev.clientX; lastY = ev.clientY; pointerId = ev.pointerId;
                stage.setPointerCapture(ev.pointerId);
                stage.classList.add("inspect__stage--grab");
            };
            stage.onpointermove = ev => {
                if (!dragging) return;
                const dx = ev.clientX - lastX, dy = ev.clientY - lastY;
                lastX = ev.clientX; lastY = ev.clientY; moved += Math.abs(dx) + Math.abs(dy);
                ry += dx * 0.7; vy = dx * 0.7;
                rx = Math.max(-35, Math.min(35, rx - dy * 0.35));
            };
            const end = () => {
                if (!dragging) return;
                dragging = false;
                stage.classList.remove("inspect__stage--grab");
                if (moved < 6) flip();       // a tap, not a drag
            };
            stage.onpointerup = end;
            stage.onpointercancel = () => { dragging = false; stage.classList.remove("inspect__stage--grab"); };

            ry = -18; rx = -6; vy = 0; target = null; trick = null; rz = 0; ty = 0; tx = 0; sc = 1; knife = null; fl = 0; flTarget = null;
            const pic = card.querySelector("img");
            if (pic) {
                const look = () => {
                    knife = findKnife(pic);
                    const back = card.querySelector(".inspect__face--back");
                    if (knife && back) {
                        // rolling about the knife: the card turns about its length through its middle, and the back face is turned the same way
                        const c = pointOnKnife(0.5);
                        if (c) card.style.transformOrigin = c[0] + "px " + c[1] + "px";
                        back.style.transformOrigin = c ? c[0] + "px " + c[1] + "px" : "";
                        back.style.transform = "rotate3d(" + knife.ax + ", " + knife.ay + ", 0, 180deg)";
                    }
                };
                if (pic.complete && pic.naturalWidth) look(); else pic.addEventListener("load", look, { once: true });
            }
            cancelAnimationFrame(raf);
            raf = requestAnimationFrame(loop);
        },
        flip() { if (card) flip(); },
        trick(name) { play(name); },
        /** The buttons for a knife (by its model name, like "karambit"), as [{ id, label }]. */
        tricksFor(slug) { return (PROFILES[slug] || DEFAULT_TRICKS).map(id => ({ id, label: LABELS[id] })); },
        dispose() {
            cancelAnimationFrame(raf);
            if (stage) { stage.onpointerdown = stage.onpointermove = stage.onpointerup = stage.onpointercancel = null; }
            stage = card = null;
        },
    };
})();
