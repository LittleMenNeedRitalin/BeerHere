// Live camera for check-in photos. A photo must be taken with the camera right now: there is no file picker.
// Returns { ok: true } or { ok: false, reason: "denied" | "unavailable" }.
let stream = null;

export async function start(videoId) {
    stop();
    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return { ok: false, reason: 'unavailable' };
    try {
        stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 960 } }, audio: false });
    } catch (e) {
        return { ok: false, reason: e && (e.name === 'NotAllowedError' || e.name === 'SecurityError') ? 'denied' : 'unavailable' };
    }
    const video = document.getElementById(videoId);
    if (!video) { stop(); return { ok: false, reason: 'unavailable' }; }
    video.srcObject = stream;
    video.setAttribute('playsinline', '');
    video.muted = true;
    try { await video.play(); } catch { /* shown anyway once it can play */ }
    return { ok: true };
}

// Takes a still from the live video, at most 1024 px on the long side, as a base64 JPEG (without the data: prefix).
export function capture(videoId) {
    const video = document.getElementById(videoId);
    if (!video || !video.videoWidth) return null;
    const scale = Math.min(1, 1024 / Math.max(video.videoWidth, video.videoHeight));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(video.videoWidth * scale);
    canvas.height = Math.round(video.videoHeight * scale);
    canvas.getContext('2d').drawImage(video, 0, 0, canvas.width, canvas.height);
    const url = canvas.toDataURL('image/jpeg', 0.72);
    return url.slice(url.indexOf(',') + 1);
}

export function stop() {
    if (stream) { stream.getTracks().forEach(t => t.stop()); stream = null; }
}
