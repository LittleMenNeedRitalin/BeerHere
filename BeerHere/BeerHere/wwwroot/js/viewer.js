// Behaviour for the full-screen picture viewer (Components/Shared/ImageViewer.razor):
// Esc / arrow keys, focus kept inside and restored afterwards, page scroll locked,
// pinch / wheel / double-tap zoom, drag to pan when zoomed, swipe down to close, swipe sideways to step.

let s = null;

const MAX_SCALE = 5;
const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
const media = () => s?.root.querySelector('.viewer__media');

function apply() {
    const m = media();
    if (m) m.style.transform = `translate(${s.x}px, ${s.y}px) scale(${s.scale})`;
    s.root.style.setProperty('--va', String(s.alpha));
}

function resetState() {
    s.scale = 1; s.x = 0; s.y = 0; s.alpha = .88;
    s.pointers.clear();
    s.gesture = null;
    const m = media();
    if (m) m.style.transition = '';
    apply();
}

function snapBack() {
    const m = media();
    if (m) { m.style.transition = 'transform .18s ease'; setTimeout(() => { if (m) m.style.transition = ''; }, 200); }
    s.x = 0; s.y = 0; s.alpha = .88;
    apply();
}

function dist(a, b) { return Math.hypot(a.x - b.x, a.y - b.y); }

function onDown(e) {
    if (e.target.closest('button') || e.target.closest('video')) return;
    s.moved = false;
    s.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    try { s.root.setPointerCapture(e.pointerId); } catch { }
    const pts = [...s.pointers.values()];
    if (pts.length === 2) {
        s.gesture = { type: 'pinch', d: dist(pts[0], pts[1]), scale: s.scale };
    } else if (pts.length === 1) {
        s.gesture = { type: 'drag', sx: e.clientX, sy: e.clientY, bx: s.x, by: s.y, t: Date.now() };
    }
}

function onMove(e) {
    const p = s.pointers.get(e.pointerId);
    if (!p || !s.gesture) return;
    p.x = e.clientX; p.y = e.clientY;
    const g = s.gesture;

    if (g.type === 'pinch' && s.pointers.size >= 2) {
        const [a, b] = [...s.pointers.values()];
        s.scale = clamp(g.scale * dist(a, b) / g.d, 1, MAX_SCALE);
        s.moved = true;
        apply();
    } else if (g.type === 'drag') {
        const dx = e.clientX - g.sx, dy = e.clientY - g.sy;
        if (Math.abs(dx) + Math.abs(dy) > 6) s.moved = true;
        if (s.scale > 1) {
            s.x = g.bx + dx; s.y = g.by + dy;
        } else if (g.axis === 'x' || (!g.axis && Math.abs(dx) > Math.abs(dy) && Math.abs(dx) > 10)) {
            g.axis = 'x';
            s.x = dx; s.y = 0;
        } else if (g.axis === 'y' || (!g.axis && dy > 10)) {
            g.axis = 'y';
            s.y = Math.max(0, dy); s.x = 0;
            s.alpha = .88 * (1 - clamp(s.y / 400, 0, .8));
        }
        apply();
    }
}

function onUp(e) {
    if (!s.pointers.has(e.pointerId)) return;
    s.pointers.delete(e.pointerId);
    const g = s.gesture;
    if (s.pointers.size > 0) {
        // Went from two fingers to one: carry on dragging from where it is now.
        const [r] = [...s.pointers.values()];
        s.gesture = { type: 'drag', sx: r.x, sy: r.y, bx: s.x, by: s.y, t: Date.now() };
        return;
    }
    s.gesture = null;
    if (!g) return;

    if (s.scale < 1.05) { s.scale = 1; }

    if (g.type === 'drag' && s.scale === 1) {
        if (g.axis === 'y' && s.y > 110) { s.dotnet.invokeMethodAsync('CloseAsync'); return; }
        if (g.axis === 'x' && Math.abs(s.x) > 70) {
            const by = s.x < 0 ? 1 : -1;
            s.x = 0; apply();
            s.dotnet.invokeMethodAsync('StepAsync', by);
            return;
        }
        snapBack();

        // Double tap zooms in.
        if (!s.moved) {
            const now = Date.now();
            if (now - s.lastTap < 300) { s.scale = 2.5; s.lastTap = 0; apply(); return; }
            s.lastTap = now;
        }
    } else if (g.type === 'drag' && !s.moved) {
        const now = Date.now();
        if (now - s.lastTap < 300) { resetState(); s.lastTap = 0; return; }   // double tap zooms back out
        s.lastTap = now;
    }
    if (s.scale === 1) { s.x = 0; s.y = 0; }
    apply();
}

function onWheel(e) {
    if (e.target.closest('video')) return;
    e.preventDefault();
    s.scale = clamp(s.scale * Math.exp(-e.deltaY * 0.0025), 1, MAX_SCALE);
    if (s.scale === 1) { s.x = 0; s.y = 0; }
    apply();
}

// A drag or pinch also produces a click on the backdrop; that must not close the viewer.
function onClickCapture(e) {
    if (s.moved) { e.stopPropagation(); e.preventDefault(); s.moved = false; }
}

function onKey(e) {
    if (e.key === 'Escape') { e.preventDefault(); s.dotnet.invokeMethodAsync('CloseAsync'); }
    else if (e.key === 'ArrowLeft') { s.dotnet.invokeMethodAsync('StepAsync', -1); }
    else if (e.key === 'ArrowRight') { s.dotnet.invokeMethodAsync('StepAsync', 1); }
    else if (e.key === 'Tab') {
        const items = [...s.root.querySelectorAll('button, video[controls]')];
        if (items.length === 0) { e.preventDefault(); return; }
        const i = items.indexOf(document.activeElement);
        e.preventDefault();
        items[(i + (e.shiftKey ? -1 : 1) + items.length) % items.length].focus();
    }
}

export function attach(root, dotnet) {
    detach();
    s = {
        root, dotnet,
        prevFocus: document.activeElement,
        prevOverflow: document.body.style.overflow,
        scale: 1, x: 0, y: 0, alpha: .88,
        pointers: new Map(), gesture: null, moved: false, lastTap: 0,
    };
    document.body.style.overflow = 'hidden';
    root.querySelector('.viewer__close')?.focus();

    s.handlers = [
        [root, 'pointerdown', onDown, {}],
        [root, 'pointermove', onMove, {}],
        [root, 'pointerup', onUp, {}],
        [root, 'pointercancel', onUp, {}],
        [root, 'wheel', onWheel, { passive: false }],
        [root, 'click', onClickCapture, { capture: true }],
        [document, 'keydown', onKey, {}],
    ];
    for (const [t, ev, fn, o] of s.handlers) t.addEventListener(ev, fn, o);
}

export function reset(root) {
    if (!s || s.root !== root) return;
    resetState();
}

export function detach() {
    if (!s) return;
    for (const [t, ev, fn, o] of s.handlers) t.removeEventListener(ev, fn, o);
    document.body.style.overflow = s.prevOverflow;
    const back = s.prevFocus;
    s = null;
    if (back && document.contains(back) && typeof back.focus === 'function') back.focus();
}
