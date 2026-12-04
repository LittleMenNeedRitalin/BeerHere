// Inspecting an item: it floats in the air, turns when you drag, and flips over when you tap it, like the inspect view in the game.
(function () {
    let stage = null, card = null, raf = 0;
    let ry = -18, rx = -6, vy = 0;          // angles in degrees and the speed of the turn
    let target = null;                       // where a flip is heading
    let dragging = false, lastX = 0, lastY = 0, moved = 0, pointerId = null;
    const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function apply() {
        card.style.transform = "rotateY(" + ry + "deg) rotateX(" + rx + "deg)";
        // the shine slides over the picture as it turns
        stage.style.setProperty("--sheen", (50 + Math.sin(ry * Math.PI / 180) * 60) + "%");
    }

    function loop(now) {
        raf = requestAnimationFrame(loop);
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

    function flip() { target = (Math.round(ry / 180) + 1) * 180; vy = 0; }

    window.beerInspect = {
        init(stageId, cardId) {
            this.dispose();
            stage = document.getElementById(stageId);
            card = document.getElementById(cardId);
            if (!stage || !card) return;
            stage.style.touchAction = "none";

            stage.onpointerdown = ev => {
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

            ry = -18; rx = -6; vy = 0; target = null;
            cancelAnimationFrame(raf);
            raf = requestAnimationFrame(loop);
        },
        flip() { if (card) flip(); },
        dispose() {
            cancelAnimationFrame(raf);
            if (stage) { stage.onpointerdown = stage.onpointermove = stage.onpointerup = stage.onpointercancel = null; }
            stage = card = null;
        },
    };
})();
