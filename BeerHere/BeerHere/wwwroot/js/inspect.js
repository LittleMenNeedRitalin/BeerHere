// Inspecting an item: it floats in the air, turns when you drag, and flips over when you tap it, like the inspect view in the game.
(function () {
    let stage = null, card = null, raf = 0;
    let ry = -18, rx = -6, vy = 0;          // angles in degrees and the speed of the turn
    let rz = 0, ty = 0, sc = 1, trick = null;   // a trick lays its own turn, lift and size on top of the resting pose
    const ease = t => t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
    const easeOut = t => 1 - Math.pow(1 - t, 3);
    // Each trick says, for a moment p from 0 to 1, how much extra it turns and lifts the item.
    const TRICKS = {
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
        card.style.transform = "translateY(" + ty + "px) scale(" + sc + ") rotateZ(" + rz + "deg) rotateY(" + ry + "deg) rotateX(" + rx + "deg)";
        stage.style.setProperty("--lift", String(Math.min(1, -ty / 150)));
        // the shine slides over the picture as it turns
        stage.style.setProperty("--sheen", (50 + Math.sin(ry * Math.PI / 180) * 60) + "%");
    }

    function loop(now) {
        raf = requestAnimationFrame(loop);
        if (trick) {
            const p = Math.min(1, (now - trick.start) / trick.spec.ms), d = trick.spec.at(p);
            ry = trick.ry0 + d.ry; rx = trick.rx0 + d.rx; rz = d.rz; ty = d.ty; sc = d.sc;
            if (p >= 1) {
                // land back on the nearest face, standing straight
                ry = Math.round((trick.ry0 + d.ry) / 180) * 180; rz = 0; ty = 0; sc = 1; trick = null; vy = 0;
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

    function play(name) {
        const spec = TRICKS[name];
        if (!spec || !card || dragging) return;
        target = null; vy = 0;
        ry = Math.round(ry / 180) * 180;   // starts from a clean face
        trick = { spec, start: performance.now(), ry0: ry, rx0: -6 };
    }

    function flip() { target = (Math.round(ry / 180) + 1) * 180; vy = 0; }

    window.beerInspect = {
        init(stageId, cardId) {
            this.dispose();
            stage = document.getElementById(stageId);
            card = document.getElementById(cardId);
            if (!stage || !card) return;
            stage.style.touchAction = "none";

            stage.onpointerdown = ev => {
                trick = null; rz = 0; ty = 0; sc = 1;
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

            ry = -18; rx = -6; vy = 0; target = null; trick = null; rz = 0; ty = 0; sc = 1;
            cancelAnimationFrame(raf);
            raf = requestAnimationFrame(loop);
        },
        flip() { if (card) flip(); },
        trick(name) { play(name); },
        dispose() {
            cancelAnimationFrame(raf);
            if (stage) { stage.onpointerdown = stage.onpointermove = stage.onpointerup = stage.onpointercancel = null; }
            stage = card = null;
        },
    };
})();
