// Live camera for check-in: a photo or a short film (no sound) taken right now. There is no file picker, so it has to be
// taken with the camera. The result is sent straight to the server over HTTP (a film is too big for the live connection).
let stream = null;
let recorder = null;

// Returns { ok: true } or { ok: false, reason: "denied" | "unavailable" }.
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

async function send(pingId, blob) {
    try {
        const response = await fetch('/checkin/' + pingId, { method: 'POST', body: blob, headers: { 'X-Requested-With': 'beerhere' }, credentials: 'same-origin' });
        if (response.ok) return { ok: true };
        let error = 'Det gick inte att checka in. Försök igen.';
        try { const body = await response.json(); if (body && body.error) error = body.error; } catch { /* keep the generic text */ }
        return { ok: false, error };
    } catch {
        return { ok: false, error: 'Ingen kontakt med servern. Försök igen.' };
    }
}

// Takes a still from the live video (at most 1024 px on the long side) and checks in with it.
export function takePhotoAndSend(videoId, pingId) {
    const video = document.getElementById(videoId);
    if (!video || !video.videoWidth) return Promise.resolve({ ok: false, error: 'Kameran är inte redo än. Vänta en sekund och försök igen.' });
    const scale = Math.min(1, 1024 / Math.max(video.videoWidth, video.videoHeight));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(video.videoWidth * scale);
    canvas.height = Math.round(video.videoHeight * scale);
    canvas.getContext('2d').drawImage(video, 0, 0, canvas.width, canvas.height);
    return new Promise(resolve => canvas.toBlob(blob => resolve(blob ? send(pingId, blob) : { ok: false, error: 'Kunde inte ta bilden.' }), 'image/jpeg', 0.72));
}

function clipType() {
    const types = ['video/webm;codecs=vp8', 'video/webm', 'video/mp4'];
    return (window.MediaRecorder && types.find(t => MediaRecorder.isTypeSupported(t))) || null;
}

export function canFilm() {
    return !!clipType();
}

// Films for at most `seconds` seconds (stop earlier with stopFilming) and checks in with the clip. Resolves when it is sent.
export function filmAndSend(pingId, seconds) {
    const type = clipType();
    if (!stream || !type) return Promise.resolve({ ok: false, error: 'Filmning stöds inte i den här webbläsaren. Ta en bild i stället.' });
    return new Promise(resolve => {
        const chunks = [];
        recorder = new MediaRecorder(stream, { mimeType: type, videoBitsPerSecond: 900000 });
        recorder.ondataavailable = e => { if (e.data && e.data.size) chunks.push(e.data); };
        recorder.onstop = async () => {
            clearTimeout(timer);
            recorder = null;
            const blob = new Blob(chunks, { type: type.split(';')[0] });
            resolve(blob.size ? await send(pingId, blob) : { ok: false, error: 'Filmen blev tom. Försök igen.' });
        };
        const timer = setTimeout(() => { if (recorder && recorder.state === 'recording') recorder.stop(); }, seconds * 1000);
        recorder.start(500);
    });
}

export function stopFilming() {
    if (recorder && recorder.state === 'recording') recorder.stop();
}

export function stop() {
    if (recorder && recorder.state === 'recording') { try { recorder.ondataavailable = null; recorder.onstop = null; recorder.stop(); } catch { /* ignore */ } }
    recorder = null;
    if (stream) { stream.getTracks().forEach(t => t.stop()); stream = null; }
}
