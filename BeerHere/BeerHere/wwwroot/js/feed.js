// The feed of short films: only the film that is on the screen is loaded (and plays, without sound until it is tapped), the others are emptied,
// so that a long feed does not load a lot of players at once.
(function () {
    let observer = null;

    function frameHtml(id) {
        const q = new URLSearchParams({ autoplay: '1', mute: '1', playsinline: '1', loop: '1', playlist: id, rel: '0', modestbranding: '1', controls: '1', fs: '1' });
        return '<iframe src="https://www.youtube.com/embed/' + encodeURIComponent(id) + '?' + q + '" title="Klipp" allow="autoplay; encrypted-media; picture-in-picture; fullscreen" allowfullscreen referrerpolicy="strict-origin-when-cross-origin"></iframe>';
    }

    function watch(root) {
        root.querySelectorAll('.feed__frame').forEach(function (el) { observer.observe(el); });
    }

    window.beerFeed = {
        init: function (rootId) {
            const root = document.getElementById(rootId);
            if (!root) return;
            if (observer) observer.disconnect();
            observer = new IntersectionObserver(function (entries) {
                entries.forEach(function (e) {
                    const el = e.target;
                    if (e.isIntersecting && e.intersectionRatio >= 0.6) { if (!el.firstChild) el.innerHTML = frameHtml(el.dataset.id); }
                    else if (!e.isIntersecting && el.firstChild) el.innerHTML = '';
                });
            }, { root: root, threshold: [0, 0.6] });
            watch(root);
        },
        refresh: function (rootId) {
            const root = document.getElementById(rootId);
            if (root && observer) watch(root);
        },
        dispose: function () { if (observer) { observer.disconnect(); observer = null; } },
    };
})();
