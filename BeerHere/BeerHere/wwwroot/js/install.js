// "Add BeerHere to your home screen".
//
// Chrome/Edge/Android send a "beforeinstallprompt" event once the app can be installed; it is kept here until the user
// presses our own button. iPhones and iPads have no such event, so there the page shows the two Safari steps instead.
(() => {
    const DISMISSED_KEY = 'beerhere-install-dismissed';
    const SNOOZE_DAYS = 14;
    let deferred = null;
    let installed = false;

    const standalone = () =>
        installed ||
        window.matchMedia('(display-mode: standalone)').matches ||
        window.matchMedia('(display-mode: fullscreen)').matches ||
        window.navigator.standalone === true;

    const isIos = () => {
        const ua = navigator.userAgent || '';
        // iPadOS reports itself as a Mac but has a touch screen.
        return /iPad|iPhone|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
    };

    const snoozed = () => {
        try {
            const at = Number(localStorage.getItem(DISMISSED_KEY) || 0);
            return at > 0 && Date.now() - at < SNOOZE_DAYS * 86400000;
        } catch { return false; }
    };

    window.addEventListener('beforeinstallprompt', event => { event.preventDefault(); deferred = event; });
    window.addEventListener('appinstalled', () => { installed = true; deferred = null; });

    window.beerInstall = {
        // 'installed' | 'snoozed' | 'prompt' (one-tap install) | 'ios' (manual steps) | 'unsupported'
        state(ignoreSnooze) {
            if (standalone()) return 'installed';
            if (!ignoreSnooze && snoozed()) return 'snoozed';
            if (deferred) return 'prompt';
            if (isIos()) return 'ios';
            return 'unsupported';
        },
        async prompt() {
            if (!deferred) return 'unavailable';
            const event = deferred;
            deferred = null;                       // the browser allows one use per event
            try {
                await event.prompt();
                const choice = await event.userChoice;
                return choice && choice.outcome === 'accepted' ? 'accepted' : 'dismissed';
            } catch { return 'unavailable'; }
        },
        snooze() { try { localStorage.setItem(DISMISSED_KEY, String(Date.now())); } catch { } },
    };


    // The first-visit welcome (notifications + home screen) is shown once per device.
    const WELCOME_KEY = 'beerhere-welcome-seen';
    window.beerWelcome = {
        seen() { try { return localStorage.getItem(WELCOME_KEY) === '1'; } catch { return true; } },
        markSeen() { try { localStorage.setItem(WELCOME_KEY, '1'); } catch { } },
    };
})();
