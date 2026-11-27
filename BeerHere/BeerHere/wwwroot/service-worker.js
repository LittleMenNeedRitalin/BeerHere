// BeerHere service worker: shows web-push notifications and opens the app when one is tapped.
// It does not cache anything, so the app always loads the newest version.

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('push', event => {
    let data = { title: 'BeerHere', body: '', url: '/' };
    try {
        if (event.data) data = { ...data, ...event.data.json() };
    } catch { /* not JSON: keep the defaults */ }

    event.waitUntil(self.registration.showNotification(data.title, {
        body: data.body,
        icon: '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        tag: data.url,            // a new ping to the same page replaces the previous notification
        renotify: true,
        data: { url: data.url },
    }));
});

self.addEventListener('notificationclick', event => {
    event.notification.close();

    // Only ever open pages on our own site, whatever the payload says.
    let target = new URL('/', self.location.origin);
    try {
        const requested = new URL((event.notification.data && event.notification.data.url) || '/', self.location.origin);
        if (requested.origin === self.location.origin) target = requested;
    } catch { /* keep "/" */ }

    event.waitUntil((async () => {
        const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
        for (const client of windows) {
            if ('focus' in client) {
                await client.focus();
                if ('navigate' in client) await client.navigate(target.href);
                return;
            }
        }
        await self.clients.openWindow(target.href);
    })());
});
