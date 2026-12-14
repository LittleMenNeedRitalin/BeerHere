// Music quiz: drives the Spotify embed for the host (play, pause, restart, skip).
// Uses Spotify's iFrame API; logged in to Spotify in the browser it plays the full track, otherwise a 30 s preview.
(function () {
    let api = null, controller = null, waiting = [], startAt = 0, pending = false;

    window.onSpotifyIframeApiReady = function (IFrameAPI) {
        api = IFrameAPI;
        waiting.forEach(f => f());
        waiting = [];
    };

    function whenReady(f) { api ? f() : waiting.push(f); }

    function ensureScript() {
        if (document.getElementById('spotify-iframe-api')) return;
        const s = document.createElement('script');
        s.id = 'spotify-iframe-api';
        s.src = 'https://open.spotify.com/embed/iframe-api/v1';
        s.async = true;
        document.head.appendChild(s);
    }

    window.beerQuiz = {
        load: function (host, trackId, autoplay, start) {
            startAt = start || 0; pending = startAt > 0;
            ensureScript();
            whenReady(function () {
                const uri = 'spotify:track:' + trackId;
                if (controller && document.body.contains(host.querySelector('iframe'))) {
                    controller.loadUri(uri);
                    if (autoplay) setTimeout(() => controller.play(), 400);
                    return;
                }
                host.innerHTML = '<div></div>';
                api.createController(host.firstChild, { uri: uri, width: '100%', height: 152 }, function (c) {
                    controller = c;
                    c.addListener('playback_update', e => {
                        if (pending && e.data && !e.data.isPaused && !e.data.isBuffering) { pending = false; c.seek(startAt); }
                    });
                    if (autoplay) c.addListener('ready', () => c.play());
                });
            });
        },
        play: function () { controller && controller.resume(); },
        pause: function () { controller && controller.pause(); },
        toggle: function () { controller && controller.togglePlay(); },
        restart: function () { if (controller) { controller.seek(startAt); controller.resume(); } },
        skip: function (seconds) { if (controller) controller.seek(seconds); },
        stop: function () { if (controller) { controller.pause(); controller.seek(startAt); pending = startAt > 0; } },
        dispose: function () { if (controller) { try { controller.destroy(); } catch (e) { } controller = null; } }
    };
})();
