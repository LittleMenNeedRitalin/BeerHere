// "Split the G": a photo of the pint taken with the camera, then three lines the person drags into place:
// the top of the G, the bottom of the G and the beer line. The score is worked out on the server from those.
import { start as camStart, stop as camStop } from "./camera.js";

export const startCamera = camStart;
export const stopCamera = camStop;

const LINES = [
    { key: "top", label: "G topp", color: "#7ee08a" },
    { key: "bottom", label: "G botten", color: "#7ee08a" },
    { key: "line", label: "Ölen", color: "#ffb347" },
];

let canvas = null, shot = null, blob = null, host = null, active = null, grabOffset = 0, queued = 0, pointer = null;
const marks = { top: 0.2, bottom: 0.45, line: 0.6 };
// the G's lines must be moved by the person before saving, so the starting positions can never be a good score by themselves
const touched = { top: false, bottom: false };
let edges = null;   // how strong the light changes are on each row of the photo, for snapping and for the first guess

/** Row by row: the average brightness down the middle of the photo, and how much it changes from row to row. */
function analyse() {
    const rows = 240, cols = 48;
    const small = document.createElement("canvas");
    small.width = cols; small.height = rows;
    const sctx = small.getContext("2d", { willReadFrequently: true });
    // the glass is in the middle, so the sides (table, people) are left out
    sctx.drawImage(shot, shot.width * 0.3, 0, shot.width * 0.4, shot.height, 0, 0, cols, rows);
    const data = sctx.getImageData(0, 0, cols, rows).data;
    const prof = new Float32Array(rows);
    for (let y = 0; y < rows; y++) {
        let sum = 0;
        for (let x = 0; x < cols; x++) { const i = (y * cols + x) * 4; sum += 0.299 * data[i] + 0.587 * data[i + 1] + 0.114 * data[i + 2]; }
        prof[y] = sum / cols;
    }
    const grad = new Float32Array(rows);   // positive where it gets darker going down
    for (let y = 3; y < rows - 3; y++) grad[y] = (prof[y - 3] + prof[y - 2] + prof[y - 1]) / 3 - (prof[y + 1] + prof[y + 2] + prof[y + 3]) / 3;
    const mag = Math.max(1, ...Array.from(grad, Math.abs));
    return { rows, grad, mag };
}

/** The strongest edge near a height, or the height itself when there is none worth snapping to. */
function snap(y) {
    if (!edges) return y;
    const centre = Math.round(y * edges.rows), reach = Math.round(edges.rows * 0.018);
    let best = -1, bestV = 0;
    for (let i = Math.max(3, centre - reach); i <= Math.min(edges.rows - 4, centre + reach); i++) {
        const v = Math.abs(edges.grad[i]);
        if (v > bestV) { bestV = v; best = i; }
    }
    return best >= 0 && bestV > edges.mag * 0.35 ? (best + 0.5) / edges.rows : y;
}

/** A first guess at the beer line: where it gets clearly darker going down (cream above, stout below). */
function guessLine() {
    if (!edges) return 0.6;
    let best = -1, bestV = 0;
    for (let i = Math.round(edges.rows * 0.15); i < Math.round(edges.rows * 0.92); i++) if (edges.grad[i] > bestV) { bestV = edges.grad[i]; best = i; }
    return best >= 0 && bestV > edges.mag * 0.3 ? (best + 0.5) / edges.rows : 0.6;
}

/** A magnifying glass beside the finger, so the line can be placed exactly. */
function loupe(ctx, w, h) {
    if (!active || !pointer) return;
    const r = Math.max(50, w * 0.14), zoom = 3;
    const cx = pointer.x < w / 2 ? w - r - 12 : r + 12, cy = Math.min(Math.max(r + 8, marks[active] * h - r * 1.4), h - r - 8);
    const sx = pointer.x - r / zoom, sy = marks[active] * h - r / zoom;
    ctx.save();
    ctx.beginPath(); ctx.arc(cx, cy, r, 0, Math.PI * 2); ctx.clip();
    ctx.drawImage(shot, Math.min(Math.max(0, sx), w - 2 * r / zoom), Math.min(Math.max(0, sy), h - 2 * r / zoom), 2 * r / zoom, 2 * r / zoom, cx - r, cy - r, 2 * r, 2 * r);
    ctx.strokeStyle = LINES.find(l => l.key === active).color; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.moveTo(cx - r, cy); ctx.lineTo(cx + r, cy); ctx.stroke();
    ctx.restore();
    ctx.strokeStyle = "#fff"; ctx.lineWidth = 3;
    ctx.beginPath(); ctx.arc(cx, cy, r, 0, Math.PI * 2); ctx.stroke();
}

function draw() {
    queued = 0;
    if (!canvas || !shot) return;
    const ctx = canvas.getContext("2d");
    const w = canvas.width, h = canvas.height;
    ctx.drawImage(shot, 0, 0, w, h);

    // the middle of the G: where the beer line should be
    const mid = (marks.top + marks.bottom) / 2;
    if (touched.top && touched.bottom) {
        ctx.fillStyle = "rgba(126,224,138,.14)";
        ctx.fillRect(0, marks.top * h, w, (marks.bottom - marks.top) * h);
        ctx.setLineDash([10, 8]);
        ctx.strokeStyle = "rgba(255,255,255,.85)";
        ctx.lineWidth = Math.max(1, w / 500);
        ctx.beginPath(); ctx.moveTo(0, mid * h); ctx.lineTo(w, mid * h); ctx.stroke();
        ctx.setLineDash([]);
    }

    const size = Math.max(13, w / 34);
    ctx.font = `700 ${size}px system-ui, sans-serif`;
    for (const l of LINES) {
        const y = marks[l.key] * h;
        ctx.strokeStyle = l.color;
        ctx.lineWidth = Math.max(2, w / 300) * (active === l.key ? 1.6 : 1);
        ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y); ctx.stroke();
        ctx.fillStyle = l.color;
        ctx.beginPath(); ctx.arc(size * 1.1, y, size * 0.8, 0, Math.PI * 2); ctx.fill();
        ctx.fillStyle = "#101713";
        ctx.textBaseline = "middle"; ctx.textAlign = "center";
        ctx.fillText("↕", size * 1.1, y + 1);
        ctx.fillStyle = l.color; ctx.textAlign = "left";
        ctx.fillText(l.label, size * 2.3, y + (l.key === "top" ? -size * 0.9 : size * 0.9));
    }
    loupe(ctx, w, h);
}

function queueDraw() { if (!queued) queued = requestAnimationFrame(draw); }

function tell() {
    if (host) host.invokeMethodAsync("OnMarks", marks.top, marks.bottom, marks.line, touched.top && touched.bottom).catch(() => { });
}

function fraction(ev) {
    const r = canvas.getBoundingClientRect();
    return Math.min(1, Math.max(0, (ev.clientY - r.top) / r.height));
}

function bind() {
    canvas.onpointerdown = ev => {
        const y = fraction(ev);
        // the closest line wins, so two lines close together can still be told apart
        active = LINES.reduce((best, l) => Math.abs(marks[l.key] - y) < Math.abs(marks[best.key] - y) ? l : best).key;
        grabOffset = marks[active] - y;
        pointer = { x: ev.clientX - canvas.getBoundingClientRect().left, y };
        pointer.x *= canvas.width / canvas.getBoundingClientRect().width;
        canvas.setPointerCapture?.(ev.pointerId);
        queueDraw();
        ev.preventDefault();
    };
    canvas.onpointermove = ev => {
        if (!active) return;
        const r = canvas.getBoundingClientRect();
        pointer = { x: (ev.clientX - r.left) * canvas.width / r.width, y: fraction(ev) };
        marks[active] = snap(Math.min(1, Math.max(0, fraction(ev) + grabOffset)));
        if (active !== "line") touched[active] = true;
        queueDraw();
        tell();
    };
    const end = () => { active = null; pointer = null; queueDraw(); tell(); };
    canvas.onpointerup = end;
    canvas.onpointercancel = end;
    canvas.style.touchAction = "none";
}

/** Freezes the live video into a photo (at most 1024 px) the person can mark. Resolves to the starting marks. */
export function capture(videoId, canvasId, dotnet) {
    const video = document.getElementById(videoId);
    canvas = document.getElementById(canvasId);
    if (!video || !video.videoWidth || !canvas) return Promise.resolve(null);

    const scale = Math.min(1, 1024 / Math.max(video.videoWidth, video.videoHeight));
    shot = document.createElement("canvas");
    shot.width = Math.round(video.videoWidth * scale);
    shot.height = Math.round(video.videoHeight * scale);
    shot.getContext("2d").drawImage(video, 0, 0, shot.width, shot.height);
    canvas.width = shot.width;
    canvas.height = shot.height;
    host = dotnet;
    edges = analyse();
    Object.assign(marks, { top: 0.2, bottom: 0.45, line: guessLine() });
    touched.top = touched.bottom = false;
    bind();
    draw();

    return new Promise(resolve => shot.toBlob(b => {
        blob = b;
        resolve(b ? { ...marks } : null);
    }, "image/jpeg", 0.72));
}

/** Sends the photo with the three marks to the given address (extra query text, if any, comes first). Resolves to the server's answer, or { error }. */
export async function submit(url, extra) {
    if (!blob) return { error: "Ta en bild först." };
    const q = new URLSearchParams(extra || "");
    // where the person is, for the week's challenge (best effort: a bar that does not need it ignores it)
    const here = await position();
    if (here) { q.set("ulat", String(here.lat)); q.set("ulon", String(here.lon)); }
    q.set("top", marks.top.toFixed(4));
    q.set("bottom", marks.bottom.toFixed(4));
    q.set("line", marks.line.toFixed(4));
    try {
        const response = await fetch(url + "?" + q, { method: "POST", body: blob, headers: { "X-Requested-With": "beerhere" }, credentials: "same-origin" });
        const body = await response.json().catch(() => ({}));
        return response.ok ? body : { error: body.error || "Det gick inte att spara. Testa igen." };
    } catch {
        return { error: "Ingen kontakt med servern. Testa igen." };
    }
}

let qrLoaded = null;
function loadQr() {
    if (window.qrcode) return Promise.resolve();
    return qrLoaded ??= new Promise((resolve, reject) => {
        const tag = document.createElement("script");
        tag.src = "/lib/qrcode.js";
        tag.onload = () => resolve();
        tag.onerror = () => { qrLoaded = null; reject(new Error("qr")); };
        document.head.appendChild(tag);
    });
}

/** Draws a QR code for the text into the element, as a crisp SVG on a white square. */
export async function drawQr(elementId, text) {
    await loadQr();
    const el = document.getElementById(elementId);
    if (!el) return;
    const qr = window.qrcode(0, "M");
    qr.addData(text);
    qr.make();
    el.innerHTML = qr.createSvgTag({ cellSize: 6, margin: 4, scalable: true });
    const svg = el.querySelector("svg");
    if (svg) { svg.removeAttribute("width"); svg.removeAttribute("height"); svg.setAttribute("role", "img"); svg.setAttribute("aria-label", "QR-kod"); }
}

/** The address of this app, for the code (so a phone's own camera app can open it). */
export function origin() { return location.origin; }

/** Where the person is, or null. */
// The phone's position. Quick and rough first (wifi and masts work inside a bar, where GPS often finds nothing), then GPS. Null if both fail.
export function position() {
    if (!navigator.geolocation) return Promise.resolve(null);
    const ask = (high, timeout) => new Promise(resolve => navigator.geolocation.getCurrentPosition(
        p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude }),
        () => resolve(null),
        { enableHighAccuracy: high, timeout, maximumAge: 60000 }));
    return ask(false, 8000).then(found => found ?? ask(true, 15000));
}

export function release() {
    host = null;
    blob = null;
    shot = null;
    if (canvas) { canvas.onpointerdown = canvas.onpointermove = canvas.onpointerup = canvas.onpointercancel = null; }
    canvas = null;
    camStop();
}
