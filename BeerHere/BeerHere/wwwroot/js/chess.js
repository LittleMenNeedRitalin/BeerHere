// Sounds for the chess game, made with the browser's own audio (no sound files needed).
(function () {
    const KEY = "beerhere-chess-sound";
    let ctx;

    function audio() {
        const Ctx = window.AudioContext || window.webkitAudioContext;
        if (!Ctx) return null;
        ctx = ctx || new Ctx();
        if (ctx.state === "suspended") ctx.resume();
        return ctx;
    }

    // browsers only allow sound after the person has touched the page
    document.addEventListener("pointerdown", audio, { once: true, passive: true });

    function tone(c, freq, at, dur, type, gain, endFreq) {
        const o = c.createOscillator(), g = c.createGain();
        o.type = type;
        o.frequency.setValueAtTime(freq, at);
        if (endFreq) o.frequency.exponentialRampToValueAtTime(endFreq, at + dur);
        g.gain.setValueAtTime(0.0001, at);
        g.gain.exponentialRampToValueAtTime(gain, at + 0.008);
        g.gain.exponentialRampToValueAtTime(0.0001, at + dur);
        o.connect(g).connect(c.destination);
        o.start(at);
        o.stop(at + dur + 0.02);
    }

    function click(c, freq, at, dur, gain) {
        const n = Math.max(1, Math.floor(c.sampleRate * dur));
        const buf = c.createBuffer(1, n, c.sampleRate), d = buf.getChannelData(0);
        for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * (1 - i / n);
        const s = c.createBufferSource(), f = c.createBiquadFilter(), g = c.createGain();
        s.buffer = buf;
        f.type = "bandpass"; f.frequency.value = freq; f.Q.value = 1.1;
        g.gain.value = gain;
        s.connect(f).connect(g).connect(c.destination);
        s.start(at);
    }

    const sounds = {
        move: c => { const t = c.currentTime; click(c, 1000, t, 0.05, 0.9); tone(c, 170, t, 0.1, "sine", 0.55, 75); },
        capture: c => { const t = c.currentTime; click(c, 750, t, 0.1, 1.3); tone(c, 130, t, 0.16, "sine", 0.8, 50); click(c, 1400, t + 0.045, 0.04, 0.5); },
        check: c => { const t = c.currentTime; click(c, 1000, t, 0.05, 0.8); tone(c, 700, t + 0.05, 0.1, "triangle", 0.35); tone(c, 960, t + 0.15, 0.14, "triangle", 0.35); },
        start: c => { const t = c.currentTime; tone(c, 440, t, 0.14, "sine", 0.3); tone(c, 660, t + 0.12, 0.2, "sine", 0.3); },
        end: c => { const t = c.currentTime; tone(c, 523, t, 0.22, "sine", 0.35); tone(c, 392, t + 0.18, 0.22, "sine", 0.35); tone(c, 262, t + 0.36, 0.4, "sine", 0.38); },
        low: c => { const t = c.currentTime; tone(c, 1200, t, 0.05, "square", 0.12); },
    };

    window.beerChessSoundOn = () => localStorage.getItem(KEY) !== "off";
    window.beerChessSoundSet = on => localStorage.setItem(KEY, on ? "on" : "off");
    window.beerChessSound = kind => {
        if (!window.beerChessSoundOn()) return;
        const c = audio();
        if (c && sounds[kind]) sounds[kind](c);
    };
})();
