// Friendly handling of a lost connection. Blazor Server keeps one live connection per tab; phones drop it when the
// screen locks or the network changes. This shows a small banner instead of Blazor's default overlay, tries again
// when the person comes back to the tab, and reloads the page when the session is gone for good.
(function () {
    let banner;

    function ensureBanner() {
        if (banner) return banner;
        banner = document.createElement('div');
        banner.id = 'beer-reconnect';
        banner.setAttribute('role', 'status');
        banner.setAttribute('aria-live', 'polite');
        banner.innerHTML =
            '<span class="reconnect__dot" aria-hidden="true"></span>' +
            '<span class="reconnect__text"></span>' +
            '<button type="button" class="reconnect__btn sm" hidden>Ladda om</button>';
        banner.querySelector('button').addEventListener('click', () => location.reload());
        document.body.appendChild(banner);
        return banner;
    }

    function show(text, withReload) {
        const b = ensureBanner();
        b.querySelector('.reconnect__text').textContent = text;
        b.querySelector('button').hidden = !withReload;
        b.classList.add('reconnect--on');
    }

    function hide() {
        if (banner) banner.classList.remove('reconnect--on');
    }

    document.addEventListener('components-reconnect-state-changed', event => {
        switch (event.detail && event.detail.state) {
            case 'show':
            case 'retrying':
                show('Tappade kontakten. Försöker igen…', false);
                break;
            case 'failed':
                show('Ingen kontakt med servern.', true);
                break;
            case 'paused':
                show('Pausad. Fortsätter när du är tillbaka.', false);
                break;
            case 'rejected':
            case 'resume-failed':
                location.reload();      // the session no longer exists on the server
                break;
            default:
                hide();
        }
    });

    // Coming back to the tab after the phone slept: do not wait for the next automatic retry.
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState !== 'visible') return;
        if (!banner || !banner.classList.contains('reconnect--on')) return;
        try {
            const attempt = window.Blazor && (window.Blazor.resumeCircuit || window.Blazor.reconnect);
            if (attempt) Promise.resolve(attempt.call(window.Blazor)).catch(() => { });
        } catch { /* the automatic retry continues */ }
    });
})();
