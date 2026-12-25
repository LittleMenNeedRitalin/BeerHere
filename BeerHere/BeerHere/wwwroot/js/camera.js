// Live camera for check-in: a photo or a short film (no sound) taken right now. There is no file picker, so it has to be
// taken with the camera. The result is sent straight to the server over HTTP (a film is too big for the live connection).
let stream = null;
let recorder = null;
let videoEl = null;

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
    videoEl = video;
    video.srcObject = stream;
    video.setAttribute('playsinline', '');
    video.muted = true;
    try { await video.play(); } catch { /* shown anyway once it can play */ }
    return { ok: true };
}

// A small JPEG preview (at most 360 px on the long side) of a canvas or video frame, so lists can load fast.
function makeThumb(source, width, height) {
    try {
        const scale = Math.min(1, 360 / Math.max(width, height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1, Math.round(width * scale));
        canvas.height = Math.max(1, Math.round(height * scale));
        canvas.getContext('2d').drawImage(source, 0, 0, canvas.width, canvas.height);
        return new Promise(resolve => canvas.toBlob(blob => resolve(blob), 'image/jpeg', 0.6));
    } catch { return Promise.resolve(null); }
}

// Sent after the check-in itself went through. Failing is fine: the list then just loads the full picture.
async function sendThumb(pingId, blob) {
    if (!blob) return;
    try { await fetch('/checkin/' + pingId + '/thumb', { method: 'POST', body: blob, headers: { 'X-Requested-With': 'beerhere' }, credentials: 'same-origin' }); } catch { /* ignore */ }
}

// target is a ping id, or "here?barId=..&lat=..&lon=.." for a check-in at the bar the phone is at (the server then answers with an id for the visit).
async function send(target, blob) {

    try {
        const response = await fetch('/checkin/' + target, { method: 'POST', body: blob, headers: { 'X-Requested-With': 'beerhere' }, credentials: 'same-origin' });
        if (response.ok) { let id = null; try { id = (await response.json()).id ?? null; } catch { /* a ping check-in has no id */ } return { ok: true, id }; }
        let error = 'Det gick inte att checka in. Testa igen.';
        try { const body = await response.json(); if (body && body.error) error = body.error; } catch { /* keep the generic text */ }
        return { ok: false, error };
    } catch {
        return { ok: false, error: 'Ingen kontakt med servern. Testa igen.' };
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
    return makeThumb(canvas, canvas.width, canvas.height).then(thumb => new Promise(resolve => canvas.toBlob(async blob => {
        if (!blob) return resolve({ ok: false, error: 'Kunde inte ta bilden.' });
        const result = await send(pingId, blob);
        if (result.ok) await sendThumb(result.id ?? pingId, thumb);
        resolve({ ok: result.ok, error: result.error });
    }, 'image/jpeg', 0.72)));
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
        const thumbPromise = videoEl && videoEl.videoWidth ? makeThumb(videoEl, videoEl.videoWidth, videoEl.videoHeight) : Promise.resolve(null);
        recorder = new MediaRecorder(stream, { mimeType: type, videoBitsPerSecond: 900000 });
        recorder.ondataavailable = e => { if (e.data && e.data.size) chunks.push(e.data); };
        recorder.onstop = async () => {
            clearTimeout(timer);
            recorder = null;
            const blob = new Blob(chunks, { type: type.split(';')[0] });
            if (!blob.size) return resolve({ ok: false, error: 'Filmen blev tom. Testa igen.' });
            const result = await send(pingId, blob);
            if (result.ok) await sendThumb(result.id ?? pingId, await thumbPromise);
            resolve({ ok: result.ok, error: result.error });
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
