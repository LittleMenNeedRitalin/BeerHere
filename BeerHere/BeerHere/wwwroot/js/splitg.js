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

let canvas = null, shot = null, blob = null, host = null, active = null, grabOffset = 0, queued = 0;
const marks = { top: 0.3, bottom: 0.62, line: 0.46 };

function draw() {
    queued = 0;
    if (!canvas || !shot) return;
    const ctx = canvas.getContext("2d");
    const w = canvas.width, h = canvas.height;
    ctx.drawImage(shot, 0, 0, w, h);

    // the middle of the G: where the beer line should be
    const mid = (marks.top + marks.bottom) / 2;
    ctx.fillStyle = "rgba(126,224,138,.14)";
    ctx.fillRect(0, marks.top * h, w, (marks.bottom - marks.top) * h);
    ctx.setLineDash([10, 8]);
    ctx.strokeStyle = "rgba(255,255,255,.85)";
    ctx.lineWidth = Math.max(1, w / 500);
    ctx.beginPath(); ctx.moveTo(0, mid * h); ctx.lineTo(w, mid * h); ctx.stroke();
    ctx.setLineDash([]);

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
}

function queueDraw() { if (!queued) queued = requestAnimationFrame(draw); }

function tell() {
    if (host) host.invokeMethodAsync("OnMarks", marks.top, marks.bottom, marks.line).catch(() => { });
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
        canvas.setPointerCapture?.(ev.pointerId);
        queueDraw();
        ev.preventDefault();
    };
    canvas.onpointermove = ev => {
        if (!active) return;
        marks[active] = Math.min(1, Math.max(0, fraction(ev) + grabOffset));
        queueDraw();
        tell();
    };
    const end = () => { active = null; queueDraw(); tell(); };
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
    Object.assign(marks, { top: 0.3, bottom: 0.62, line: 0.46 });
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
    q.set("top", marks.top.toFixed(4));
    q.set("bottom", marks.bottom.toFixed(4));
    q.set("line", marks.line.toFixed(4));
    try {
        const response = await fetch(url + "?" + q, { method: "POST", body: blob, headers: { "X-Requested-With": "beerhere" }, credentials: "same-origin" });
        const body = await response.json().catch(() => ({}));
        return response.ok ? body : { error: body.error || "Det gick inte att spara. Försök igen." };
    } catch {
        return { error: "Ingen kontakt med servern. Försök igen." };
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
export function position() {
    return new Promise(resolve => {
        if (!navigator.geolocation) return resolve(null);
        navigator.geolocation.getCurrentPosition(
            p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude }),
            () => resolve(null),
            { enableHighAccuracy: true, timeout: 15000, maximumAge: 10000 });
    });
}

export function release() {
    host = null;
    blob = null;
    shot = null;
    if (canvas) { canvas.onpointerdown = canvas.onpointermove = canvas.onpointerup = canvas.onpointercancel = null; }
    canvas = null;
    camStop();
}
