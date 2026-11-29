// Web push helpers used by the settings page. Needs HTTPS (or localhost) and a browser with push support.

function urlBase64ToUint8Array(base64) {
    const padding = '='.repeat((4 - (base64.length % 4)) % 4);
    const raw = atob((base64 + padding).replace(/-/g, '+').replace(/_/g, '/'));
    return Uint8Array.from(raw, c => c.charCodeAt(0));
}

export function isSupported() {
    return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
}

// { supported, permission: 'default'|'granted'|'denied'|'unsupported', subscribed, endpoint }
export async function getState() {
    if (!isSupported()) return { supported: false, permission: 'unsupported', subscribed: false, endpoint: null };
    const reg = await navigator.serviceWorker.getRegistration('/');
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    return { supported: true, permission: Notification.permission, subscribed: !!sub, endpoint: sub ? sub.endpoint : null };
}

// Asks for permission, registers the service worker and subscribes. Returns { ok, reason?, endpoint?, p256dh?, auth? }.
export async function subscribe(publicKey) {
    if (!isSupported()) return { ok: false, reason: 'unsupported' };
    localStorage.removeItem(OPT_OUT_KEY);

    const permission = await Notification.requestPermission();
    if (permission !== 'granted') return { ok: false, reason: 'denied' };

    try {
        const reg = await navigator.serviceWorker.register('/service-worker.js');
        await navigator.serviceWorker.ready;

        const key = urlBase64ToUint8Array(publicKey);
        let sub = await reg.pushManager.getSubscription();
        if (!sub) {
            sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
        }

        const json = sub.toJSON();
        return { ok: true, endpoint: json.endpoint, p256dh: json.keys.p256dh, auth: json.keys.auth };
    } catch (e) {
        // Typically an old subscription made with a different server key: drop it so the next try starts clean.
        try {
            const reg = await navigator.serviceWorker.getRegistration('/');
            const old = reg ? await reg.pushManager.getSubscription() : null;
            if (old) await old.unsubscribe();
        } catch { /* ignore */ }
        return { ok: false, reason: 'error', message: String(e && e.message ? e.message : e) };
    }
}

// Reports whether this tab is in the foreground, so the server sends push when it is hidden
// (background tab, locked phone). Calls dotnetRef.OnVisibilityChanged(visible).
let stopVisibility = null;
export function trackVisibility(dotnetRef) {
    stopTrackingVisibility();
    const report = () => dotnetRef.invokeMethodAsync('OnVisibilityChanged', document.visibilityState === 'visible').catch(() => { });
    document.addEventListener('visibilitychange', report);
    report();
    reportNow = report;
    stopVisibility = () => document.removeEventListener('visibilitychange', report);
}

// Reports the current visibility again, e.g. after the connection to the server came back.
let reportNow = null;
export function reportVisibility() {
    if (reportNow) reportNow();
}

export function stopTrackingVisibility() {
    if (stopVisibility) stopVisibility();
    stopVisibility = null;
}

const OPT_OUT_KEY = 'beerhere.push.optout';

// Notifications are on by default: once signed in, subscribe automatically (unless the user turned them off
// on this device). Browsers only allow the permission prompt after a user gesture, so when permission has not
// been decided yet we ask on the first tap/click. Calls dotnetRef.OnPushSubscribed(endpoint, p256dh, auth).
export async function autoSubscribe(publicKey, dotnetRef) {
    if (!isSupported() || !publicKey) return;
    if (localStorage.getItem(OPT_OUT_KEY) === '1') return;
    if (Notification.permission === 'denied') return;

    const run = async () => {
        const result = await subscribe(publicKey);
        if (result.ok) await dotnetRef.invokeMethodAsync('OnPushSubscribed', result.endpoint, result.p256dh, result.auth);
    };

    if (Notification.permission === 'granted') {
        await run();
        return;
    }

    const once = () => {
        document.removeEventListener('pointerdown', once, true);
        run().catch(() => { /* ignore; the user can still enable it in settings */ });
    };
    document.addEventListener('pointerdown', once, true);
}

// Returns the endpoint that was removed (so the server can forget it), or null.
export async function unsubscribe() {
    localStorage.setItem(OPT_OUT_KEY, '1'); // respect an explicit "turn off" on this device
    const reg = await navigator.serviceWorker.getRegistration('/');
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    if (!sub) return null;
    const endpoint = sub.endpoint;
    await sub.unsubscribe();
    return endpoint;
}
