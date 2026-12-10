// A real 3D look at a knife (or any weapon) from a .glb file exported from the game. The animations in the file become buttons
// (inspect, draw and so on), and the model can be turned with a finger. With no file for the weapon, init says so and the flat view is used.
import * as THREE from "/lib/three/three.module.js";
import { GLTFLoader } from "/lib/three/GLTFLoader.js";
import { RoomEnvironment } from "/lib/three/RoomEnvironment.js";
import { MeshoptDecoder } from "/lib/three/meshopt_decoder.module.js";

/** A loader that can also read the packed (meshopt) models. */
const loader = () => new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);

let renderer = null, scene = null, camera = null, mixer = null, clock = null, pivot = null, env = null;
let raf = 0, el = null, idle = null, running = null, clips = [], dragging = false, lastX = 0, lastY = 0;
let game = null, gameModel = null, shown = { slug: "", imageUrl: "", match: false, color: "#ffffff", wear: 0, seed: 0, name: "" }, animIndex = null;
let trickRoot = null, holder = null, modelHeight = 1, modelMinY = -0.5, trick = null, pendingTrick = null;
let yaw = -0.6, pitch = 0.1, vyaw = 0, ro = null;
let zoom = 1, camDist = 1, camLift = 0.2, gloves = false, pointers = new Map(), pinchStart = 0, audio = null;
const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

const ease = t => t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
const easeOut = t => 1 - Math.pow(1 - t, 3);
const wob = (p, k) => Math.sin(p * Math.PI * 2 * k);
const DEG = Math.PI / 180;

// ms: how long; f: where it turns, as a share of the length from the handle end (none = the middle); centre: bring that point to the middle
// at(p): the turn in degrees (rx, ry, rz), the lift (x, y, in knife lengths) and the size, for a moment p from 0 to 1
const TRICKS = {
    inspect: { ms: 3400, at: p => ({ rx: wob(p, 1) * 16, ry: 360 * ease(p), rz: wob(p, 1) * 9, x: 0, y: 0, sc: 1 + Math.sin(p * Math.PI) * 0.06 }) },
    spin: { ms: 2000, at: p => ({ rx: 0, ry: 900 * easeOut(p), rz: 0, x: 0, y: 0, sc: 1 }) },
    toss: { ms: 1500, at: p => ({ rx: 540 * ease(p), ry: 360 * ease(p), rz: 0, x: 0, y: 0.5 * 4 * p * (1 - p), sc: 1 + Math.sin(p * Math.PI) * 0.14 }) },
    twirl: { ms: 2300, center: true, f: 0.5, at: p => ({ rx: wob(p, 5) * 9 * (1 - p), ry: 0, rz: 1800 * easeOut(p), x: 0, y: 0, sc: 1 - 0.3 * Math.min(1, p * 6, (1 - p) * 6) }) },
    // a balisong: swings round the pivot where the blade meets the handles, twice, and snaps shut
    balisong: { ms: 2800, f: 0.55, center: true, at: p => ({ rx: wob(p, 4) * 7 * (1 - p), ry: 0, rz: -720 * ease(p) + (p > 0.9 ? Math.sin((p - 0.9) * 60) * 3 : 0), x: 0, y: 0, sc: 1 - 0.25 * Math.min(1, p * 6, (1 - p) * 6) }) },
    flips: { ms: 2200, f: 0.55, center: true, at: p => ({ rx: 1080 * ease(p), ry: 0, rz: wob(p, 2) * 6, x: 0, y: 0, sc: 1 - 0.25 * Math.min(1, p * 6, (1 - p) * 6) }) },
    // a karambit on the finger: the ring is the axis, and it spins fast then slows
    ring: { ms: 2600, f: 0.04, center: true, at: p => ({ rx: wob(p, 5) * 5 * (1 - p), ry: 0, rz: 1440 * easeOut(p), x: 0, y: 0, sc: 1 - 0.42 * Math.min(1, p * 8, (1 - p) * 8) }) },
    roll: { ms: 2600, f: 0.04, center: true, at: p => ({ rx: 0, ry: 0, rz: wob(p, 3) * 70 * (1 - p * 0.5) + 360 * ease(Math.max(0, (p - 0.55) / 0.45)), x: 0, y: 0, sc: 1 - 0.42 * Math.min(1, p * 8, (1 - p) * 8) }) },
    draw: { ms: 1500, at: p => { const q = easeOut(Math.min(1, p * 1.25)); return { rx: 0, ry: 14 * (1 - q), rz: 0, x: 0, y: -1.1 * (1 - q), sc: 0.9 + 0.1 * q }; } },
    unfold: { ms: 2000, f: 0.55, center: true, at: p => ({ rx: 0, ry: 360 * ease(p), rz: -110 * (1 - easeOut(Math.min(1, p * 1.5))) + wob(p, 1.5) * 5 * (1 - p), x: 0, y: 0, sc: 1 - 0.2 * Math.min(1, p * 6, (1 - p) * 6) }) },
    balance: { ms: 3000, at: p => ({ rx: 0, ry: 360 * ease(Math.max(0, (p - 0.45) / 0.55)), rz: wob(p, 1.5) * 14 * (1 - p), x: 0, y: 0.06 + wob(p, 1) * 0.02, sc: 1.04 }) },
    heavy: { ms: 4600, at: p => ({ rx: wob(p, 1) * 12, ry: 360 * ease(p), rz: wob(p, 1) * 5, x: 0, y: 0, sc: 1 + Math.sin(p * Math.PI) * 0.1 }) },
    juggle: { ms: 2600, at: p => { const q = (p * 2) % 1; return { rx: 0, ry: 360 * p, rz: 720 * p, x: 0, y: 0.35 * 4 * q * (1 - q), sc: 1 + 0.1 * Math.sin(q * Math.PI) }; } },
};

const LABELS = {
    balisong: "🦋 Balisong", ring: "💍 Ringfinger", inspect: "🔍 Inspect", spin: "🌀 Snurra", toss: "🤹 Kasta", twirl: "⚡ Twirl", flips: "🦋 Flips",
    draw: "🗡️ Dra", unfold: "📖 Fäll ut", roll: "👆 Fingerrull", balance: "⚖️ Balans", heavy: "🏋️ Tung inspect", juggle: "🎪 Juggla",
};
// How each knife is handled in the game: which of the motions fit it
const PROFILES = {
    "butterfly-knife": ["balisong", "flips", "inspect"], "karambit": ["ring", "roll", "inspect"], "talon-knife": ["ring", "roll", "inspect"],
    "m9-bayonet": ["draw", "heavy", "inspect"], "bayonet": ["draw", "inspect"], "flip-knife": ["unfold", "inspect"], "falchion-knife": ["balance", "inspect"],
    "bowie-knife": ["heavy", "draw", "inspect"], "huntsman-knife": ["draw", "heavy", "inspect"], "gut-knife": ["spin", "inspect"],
    "shadow-daggers": ["spin", "inspect"], "stiletto-knife": ["roll", "inspect"], "navaja-knife": ["unfold", "inspect"], "ursus-knife": ["juggle", "toss", "inspect"],
    "skeleton-knife": ["roll", "ring", "inspect"], "nomad-knife": ["balance", "toss", "inspect"], "paracord-knife": ["roll", "toss", "inspect"],
    "survival-knife": ["unfold", "inspect"], "classic-knife": ["draw", "inspect"], "kukri-knife": ["heavy", "spin", "inspect"],
};
const DEFAULT_TRICKS = ["inspect", "spin", "toss", "twirl"];
// ---- The game's own animations: the knife as the player sees it in the game, flipped and turned in front of the camera ----

const GAME_LABELS = { draw: "🗡️ Dra", draw2: "🗡️ Dra 2" };
const gameLabel = id => GAME_LABELS[id] ?? (id.startsWith("lookat") ? `🔍 Inspect ${parseInt(id.slice(6), 10) || 1}` : id);

async function loadIndex() {
    if (animIndex) return animIndex;
    try { const r = await fetch("/models/anim-index.json", { credentials: "same-origin" }); animIndex = r.ok ? await r.json() : {}; }
    catch { animIndex = {}; }
    return animIndex;
}

/** Plays one of the game's animations for the knife that is shown, in front of the player's eye. Returns false when this knife has none. */
export async function playGame(clipName) {
    if (!renderer || !shown.slug) return "3D-vyn är inte igång.";
    sprayStop();
    if (game) return "";
    try {
        if (!gameModel) {
            const gltf = await loader().loadAsync(`/models/anim/${shown.slug}.glb`);
            // the skin picture is laid over this one too (it is found from the shape alone, so it fits the same way)
            const paint = await paintFor(shown.name);
            let painted = false;
            if (paint) { try { painted = await applyPaint(gltf.scene, paint); } catch { painted = false; } }
            if (!painted && shown.match && shown.imageUrl) { try { await applySkin(gltf.scene, shown.imageUrl); } catch { /* the plain steel is shown */ } }
            // A moving model is never skipped for being "out of view": the box it is tested against is worked out from the pose of the first picture,
            // and a draw begins below the picture, so that box would be wrong for the rest of it and the weapon would never show.
            gltf.scene.traverse(o => { o.frustumCulled = false; });
            gameModel = gltf;
        }
        if (!renderer) return "";   // closed while it loaded

        const clip = gameModel.animations.find(c => c.name === clipName);
        if (!clip) return "Den animationen finns inte för den här kniven.";

        const scene2 = new THREE.Scene();
        scene2.environment = env;
        const light = new THREE.DirectionalLight(new THREE.Color(shown.color).lerp(new THREE.Color("#ffffff"), 0.75), 1.6);
        light.position.set(1, 2, -1);
        scene2.add(light, gameModel.scene);

        // the player's eye is at the middle, looking forward, which is +Z once the game's axes are turned to glTF's
        const camera2 = new THREE.PerspectiveCamera(48, el.clientWidth / Math.max(1, el.clientHeight), 0.01, 10);
        camera2.position.set(0, 0, 0);
        camera2.lookAt(0, 0, 1);

        const mixer2 = new THREE.AnimationMixer(gameModel.scene);
        const action = mixer2.clipAction(clip);
        action.setLoop(THREE.LoopOnce, 1);
        action.clampWhenFinished = true;
        action.play();
        mixer2.addEventListener("finished", () => { setTimeout(() => { if (game?.mixer === mixer2) stopGame(); }, 350); });

        pendingTrick = null; trick = null;
        game = { scene: scene2, camera: camera2, mixer: mixer2 };
        gameSounds(clipName);
        return "";
    } catch (e) { gameModel = null; console.warn("3D:", e); return "Animationen kunde inte laddas (" + (e && e.message ? String(e.message).slice(0, 90) : "okänt fel") + ")."; }
}

function stopGame() {
    stopSounds();
    if (!game) return;
    game.mixer.stopAllAction();
    game.scene.remove(gameModel.scene);
    game = null;
}

export const tricksFor = slug => (PROFILES[slug] || DEFAULT_TRICKS).map(id => ({ id, label: LABELS[id] }));

/** Starts a motion. It begins from the knife standing straight, so the first moment is a short turn back to rest. */
export function trickPlay(name) {
    if (!TRICKS[name] || !trickRoot) return;
    sprayStop();
    pendingTrick = name;
    feedback("trick");
}

/** Shows one moment (0 to 1) of a motion, without any timing. For looking at a motion frame by frame. */
export function trickAt(name, p) {
    if (!TRICKS[name] || !trickRoot) return;
    startTrick(name);
    trick.start = performance.now() - p * TRICKS[name].ms;
    pendingTrick = null;
    applyTrick(performance.now());
    trick = null;   // frozen: the loop does not move it on
}

function startTrick(name) {
    const spec = TRICKS[name];
    // the point the knife turns about: a share of the way up from the handle end
    const f = spec.f ?? 0.5, py = modelMinY + f * modelHeight;
    trickRoot.position.set(0, py, 0);
    holder.position.set(0, -py, 0);
    trick = { spec, start: performance.now(), py };
}

function applyTrick(now) {
    if (!trick) return;
    const p = Math.min(1, (now - trick.start) / trick.spec.ms), d = trick.spec.at(p);
    const k = trick.spec.center ? Math.min(1, p / 0.1, (1 - p) / 0.1) : 0;   // the turning point glides to the middle at the start and back at the end
    trickRoot.position.set(d.x, trick.py * (1 - k) + d.y, 0);
    trickRoot.rotation.set(d.rx * DEG, d.ry * DEG, d.rz * DEG, "YXZ");
    trickRoot.scale.setScalar(d.sc);
    if (p >= 1) endTrick();
}

function endTrick() {
    trick = null;
    trickRoot.position.set(0, 0, 0);
    holder.position.set(0, 0, 0);
    trickRoot.rotation.set(0, 0, 0);
    trickRoot.scale.setScalar(1);
}

/** The camera sits a little above the middle and looks at it; zooming moves it nearer or further. */
function placeCamera() {
    const d = camDist / zoom;
    camera.position.set(0, Math.sin(camLift) * d, Math.cos(camLift) * d);
    camera.lookAt(0, 0, 0);
}

function size() {
    const w = Math.max(1, el.clientWidth), h = Math.max(1, el.clientHeight);
    renderer.setSize(w, h, false);
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
    if (game) { game.camera.aspect = w / h; game.camera.updateProjectionMatrix(); }
}

function loop() {
    raf = requestAnimationFrame(loop);
    const dt = Math.min(0.05, clock.getDelta());
    if (game) { game.mixer.update(dt); renderer.render(game.scene, game.camera); return; }
    if (mixer) mixer.update(dt);
    if (spray) { sprayFrame(dt, performance.now()); pivot.rotation.set(pitch, yaw, 0); renderer.render(scene, camera); return; }
    if (pendingTrick) {
        // first back to standing straight (the shortest way round), then the motion
        const target = Math.round(yaw / (Math.PI * 2)) * Math.PI * 2;
        yaw += (target - yaw) * 0.25; pitch += (0 - pitch) * 0.25; vyaw = 0;
        if (Math.abs(target - yaw) < 0.03 && Math.abs(pitch) < 0.03) { yaw = target; pitch = 0; startTrick(pendingTrick); pendingTrick = null; }
    }
    if (trick) applyTrick(performance.now());
    if (!dragging && !pendingTrick) {
        if (Math.abs(vyaw) > 0.0004) { yaw += vyaw; vyaw *= 0.95; }
        else if (!reduced && !running && !trick) yaw += dt * (gloves ? 0.35 : 0.15);   // a slow turn while nothing is going on
        pitch += (0.1 - pitch) * 0.05;
    }
    pivot.rotation.set(pitch, yaw, 0);
    renderer.render(scene, camera);
}

function bind() {
    el.style.touchAction = "none";
    const gap = () => { const [a, b] = [...pointers.values()]; return Math.hypot(a.x - b.x, a.y - b.y); };
    el.onpointerdown = ev => {
        if (game) return;
        pointers.set(ev.pointerId, { x: ev.clientX, y: ev.clientY });
        el.setPointerCapture?.(ev.pointerId);
        if (pointers.size === 2) { dragging = false; pinchStart = gap() / zoom; return; }
        dragging = true; lastX = ev.clientX; lastY = ev.clientY; vyaw = 0;
    };
    el.onwheel = ev => { if (game || !camera) return; ev.preventDefault(); zoom = Math.min(2.4, Math.max(0.6, zoom * Math.exp(-ev.deltaY * 0.0012))); placeCamera(); };
    el.ondblclick = () => { if (game || !camera) return; zoom = 1; pitch = 0.1; vyaw = 0; placeCamera(); };   // back to how it began
    el.onpointermove = ev => {
        if (pointers.has(ev.pointerId)) pointers.set(ev.pointerId, { x: ev.clientX, y: ev.clientY });
        if (pointers.size === 2 && pinchStart > 0) { zoom = Math.min(2.4, Math.max(0.6, gap() / pinchStart)); placeCamera(); return; }
        if (!dragging) return;
        const dx = ev.clientX - lastX, dy = ev.clientY - lastY;
        lastX = ev.clientX; lastY = ev.clientY;
        yaw += dx * 0.012; vyaw = dx * 0.012;
        pitch = Math.max(-0.9, Math.min(0.9, pitch + dy * 0.008));
    };
    const end = ev => { pointers.delete(ev.pointerId); dragging = false; if (pointers.size === 1) { const [only] = pointers.values(); lastX = only.x; lastY = only.y; dragging = true; } };
    el.onpointerup = end; el.onpointercancel = end;
}

// ---- Wear ----
// The float decides how worn a weapon looks: nothing at Factory New, then more scratches, grime and a duller finish up to Battle-Scarred.
// The pattern number seeds the marks, so two copies of the same skin with the same float still differ a little.

/** 0 (clean) to 1 (battle-scarred) from the float value. */
const wearOf = f => Math.min(1, Math.max(0, ((Number.isFinite(f) ? f : 0) - 0.02) / 0.7));

function seeded(seed) {
    let a = (seed * 2654435761 + 12345) >>> 0;
    return () => { a = (a + 0x6D2B79F5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

/** Draws grime, scratches and worn edges onto the skin picture. */
function wearify(canvas, wear, seed) {
    if (wear <= 0.02) return;
    const w = canvas.width, h = canvas.height, ctx = canvas.getContext("2d"), rnd = seeded(seed + 7);
    // grime: soft dark patches
    for (let i = 0, n = Math.round(6 + wear * 36); i < n; i++) {
        const x = rnd() * w, y = rnd() * h, r = (0.03 + rnd() * 0.1) * Math.max(w, h);
        const g = ctx.createRadialGradient(x, y, 0, x, y, r);
        g.addColorStop(0, "rgba(28,22,16," + (0.1 + wear * 0.3) * rnd() + ")");
        g.addColorStop(1, "rgba(28,22,16,0)");
        ctx.fillStyle = g; ctx.fillRect(x - r, y - r, r * 2, r * 2);
    }
    // scratches: thin pale lines, mostly in one direction, a few across
    ctx.lineCap = "round";
    const lean = rnd() * Math.PI;
    for (let i = 0, n = Math.round(wear * wear * 140 + wear * 20); i < n; i++) {
        const x = rnd() * w, y = rnd() * h, len = (0.02 + rnd() * 0.12) * Math.max(w, h);
        const a = lean + (rnd() < 0.8 ? (rnd() - 0.5) * 0.5 : rnd() * Math.PI);
        ctx.strokeStyle = "rgba(235,232,225," + (0.15 + rnd() * 0.35) + ")";
        ctx.lineWidth = 0.4 + rnd() * 1.1;
        ctx.beginPath(); ctx.moveTo(x, y); ctx.lineTo(x + Math.cos(a) * len, y + Math.sin(a) * len); ctx.stroke();
    }
    // the paint is rubbed through at the edges: a pale, matte frame
    const edge = ctx.createLinearGradient(0, 0, 0, h);
    const rub = "rgba(170,166,158," + wear * 0.35 + ")";
    edge.addColorStop(0, rub); edge.addColorStop(0.12, "rgba(170,166,158,0)"); edge.addColorStop(0.88, "rgba(170,166,158,0)"); edge.addColorStop(1, rub);
    ctx.fillStyle = edge; ctx.fillRect(0, 0, w, h);
}

/** A worn weapon is duller and less mirror-like. */
function finish(mat, wear) {
    if ("roughness" in mat) mat.roughness = Math.min(1, (mat.roughness ?? 0.4) + wear * 0.45);
    if ("metalness" in mat) mat.metalness = Math.max(0.1, (mat.metalness ?? 0.5) - wear * 0.25);
    mat.envMapIntensity = 1.25 - wear * 0.5;
}

// ---- Sound and touch ----
// Small sounds made on the spot (no files to load): a metal click, and a short swish. Only after a button press, and quiet.
function tone(freq, ms, type, gain, slide) {
    try {
        audio ??= new (window.AudioContext || window.webkitAudioContext)();
        if (audio.state === "suspended") audio.resume();
        const t = audio.currentTime, o = audio.createOscillator(), g = audio.createGain();
        o.type = type; o.frequency.setValueAtTime(freq, t);
        if (slide) o.frequency.exponentialRampToValueAtTime(slide, t + ms / 1000);
        g.gain.setValueAtTime(gain, t); g.gain.exponentialRampToValueAtTime(0.0001, t + ms / 1000);
        o.connect(g).connect(audio.destination); o.start(t); o.stop(t + ms / 1000 + 0.02);
    } catch { /* no sound, no harm */ }
}

function feedback(kind) {
    if (reduced) return;
    try { navigator.vibrate?.(kind === "draw" ? [18, 40, 12] : 14); } catch { }
    if (kind === "draw") { tone(900, 70, "square", 0.05, 300); setTimeout(() => tone(2400, 40, "triangle", 0.04, 1800), 90); }
    else if (kind === "inspect") { tone(2600, 45, "triangle", 0.05, 1500); setTimeout(() => tone(380, 160, "sawtooth", 0.015, 220), 60); setTimeout(() => tone(2000, 35, "triangle", 0.035, 1300), 700); }
    else tone(520, 110, "sine", 0.03, 260);
}

// ---- The game's own paint ----
// For the weapon skins that have it, the paint is the picture the game itself uses, laid out the way the weapon's surface is unfolded (its own
// UV map), so every side of the weapon is painted correctly. tools/export-weapons.js --paint writes the pictures and an index by skin name.
// Only the paint style that is a finished colour picture (style 6, such as Redline and Dragon Lore) is used so far; the other skins keep the projection below.

let paintIndex = null;

// The paint styles that are drawn here (the numbers are the game's own):
//   6 and 8: a picture laid out on the weapon's own surface map, used as it is (8 has see-through parts, where the metal shows)
//   1, 2, 4, 5: a pattern whose red, green and blue stand for three of the paint's four colours (black is the fourth), projected on from the side
//   7: a pattern in colour, projected on from the side (Case Hardened and its kind)
const USABLE_STYLES = [1, 2, 4, 5, 6, 7, 8];

async function loadPaintIndex() {
    if (paintIndex) return paintIndex;
    try { const r = await fetch("/models/paint/index.json", { credentials: "same-origin" }); paintIndex = r.ok ? await r.json() : {}; }
    catch { paintIndex = {}; }
    return paintIndex;
}

/** The game's paint for a skin ("AK-47 | Redline"), or null when there is none that can be used. */
async function paintFor(name) {
    const clean = (name || "").replace("★", "").replace("StatTrak™", "").replace(/\s+/g, " ").trim();
    const entry = (await loadPaintIndex())[clean];
    return entry && USABLE_STYLES.includes(entry.style) && entry.pictures && entry.pictures.pattern ? entry : null;
}

async function applyProjectedPaint(model, entry, img) {
    const map = new THREE.Texture(img);
    map.needsUpdate = true; map.wrapS = map.wrapT = THREE.RepeatWrapping; map.anisotropy = 4; map.colorSpace = entry.style === 7 ? THREE.SRGBColorSpace : THREE.LinearSRGBColorSpace;
    model.updateMatrixWorld(true);
    model.traverse(o => {
        if (!o.isMesh) return;
        const mat = new THREE.MeshStandardMaterial({ metalness: entry.metalness >= 0 ? Math.min(0.9, entry.metalness * 0.8) : 0.4, roughness: entry.roughness >= 0 ? entry.roughness : 0.45, side: THREE.DoubleSide });
        projectedPaint(mat, entry, map, o.matrixWorld.clone());
        finish(mat, shown.wear);
        o.material = mat;
    });
    return true;
}

/** The pattern placed on the weapon from the side. The pattern number moves it about, so two copies of the same skin do not look the same. */
function projectedPaint(mat, entry, map, unit) {
    const rnd = seeded(shown.seed + 31);
    const offset = [rnd(), rnd()], turn = entry.style === 7 || entry.style === 5 ? (rnd() - 0.5) * 0.6 : 0;
    const c = i => new THREE.Color().setRGB(...(entry.colors[i] || [1, 1, 1]), THREE.SRGBColorSpace);
    mat.onBeforeCompile = sh => {
        Object.assign(sh.uniforms, {
            pPattern: { value: map }, pUnit: { value: unit }, pC: { value: [c(0), c(1), c(2), c(3)] }, pOffset: { value: new THREE.Vector2(...offset) },
            pTurn: { value: turn }, pScale: { value: entry.patternScale || 1 }, pMode: { value: entry.style === 7 ? 1 : 0 },
        });
        sh.vertexShader = "uniform mat4 pUnit;\nvarying vec3 vUnitPos;\nvarying vec3 vUnitNormal;\n" + sh.vertexShader.replace("#include <begin_vertex>",
            "#include <begin_vertex>\nvUnitPos = (pUnit * vec4(position, 1.0)).xyz;\nvUnitNormal = normalize(mat3(pUnit) * normal);");
        sh.fragmentShader = [
            "uniform sampler2D pPattern; uniform vec3 pC[4]; uniform vec2 pOffset; uniform float pTurn; uniform float pScale; uniform float pMode;",
            "varying vec3 vUnitPos; varying vec3 vUnitNormal;",
            "vec4 pSample(vec2 q) { float a = pTurn, ca = cos(a), sa = sin(a); q = mat2(ca, -sa, sa, ca) * (q * pScale) + pOffset; return texture2D(pPattern, q); }",
            "vec4 pTri() { vec3 n = abs(normalize(vUnitNormal)); n = n / (n.x + n.y + n.z + 1e-4);",
            "  return pSample(vUnitPos.xy + 0.5) * n.z + pSample(vUnitPos.zy + 0.5) * n.x + pSample(vUnitPos.xz + 0.5) * n.y; }",
        ].join("\n") + "\n" + sh.fragmentShader.replace("#include <map_fragment>", [
            "vec4 pt = pTri();",
            "vec3 paint = pMode > 0.5 ? pt.rgb : mix(mix(mix(pC[0], pC[1], pt.r), pC[2], pt.g), pC[3], pt.b);",
            "diffuseColor.rgb = paint;",
        ].join("\n"));
    };
}

async function applyPaint(model, entry) {
    const base = "/models/paint/", pictures = entry.pictures;
    const img = await loadImage(base + pictures.pattern);
    if (entry.style !== 6 && entry.style !== 8) return applyProjectedPaint(model, entry, img);
    const canvas = document.createElement("canvas");
    canvas.width = img.naturalWidth; canvas.height = img.naturalHeight;
    const g2 = canvas.getContext("2d");
    if (entry.style === 8) { const b = entry.colors[0] || [0.2, 0.2, 0.22]; g2.fillStyle = "rgb(" + b.map(v => Math.round(Math.pow(v, 1 / 2.2) * 255)).join(",") + ")"; g2.fillRect(0, 0, canvas.width, canvas.height); }   // the see-through parts show the first colour of the paint
    g2.drawImage(img, 0, 0);
    wearify(canvas, shown.wear, shown.seed);   // the scratches fall where the weapon really is, since this is its own surface map

    const map = new THREE.CanvasTexture(canvas);
    map.colorSpace = THREE.SRGBColorSpace; map.flipY = false; map.anisotropy = 4;
    const loader = new THREE.TextureLoader();
    const load = async (key, srgb) => { if (!pictures[key]) return null; try { const t = await loader.loadAsync(base + pictures[key]); t.flipY = false; t.anisotropy = 4; if (srgb) t.colorSpace = THREE.SRGBColorSpace; return t; } catch { return null; } };
    const normalMap = await load("normal", false), roughnessMap = await load("paintroughness", false);

    model.traverse(o => {
        if (!o.isMesh) return;
        const mat = new THREE.MeshStandardMaterial({
            map, normalMap: normalMap || null, roughnessMap: roughnessMap || null,
            metalness: entry.metalness >= 0 ? Math.min(0.9, entry.metalness * 0.8) : 0.35, roughness: roughnessMap ? 1 : 0.5, side: THREE.DoubleSide,
        });
        finish(mat, shown.wear);
        o.material = mat;
    });
    return true;
}

// ---- Putting the skin on the model ----
// The picture of a skin is the weapon seen from the side. It is laid over the model like a slide projector: the model's outline from the
// side is matched to the outline in the picture (turned, scaled and perhaps flipped until they overlap best), and every point of the
// model then takes its colour from where it falls in the picture. It is the skin as seen from the side, not the game's own paint files.

const MASK = 256;

function loadImage(url) {
    return new Promise((resolve, reject) => {
        const img = new Image();
        img.onload = () => resolve(img);
        img.onerror = reject;
        img.src = url;
    });
}

/** Centre, direction of the long axis and the length along it, for the pixels in a mask (an array of 0/1). */
function moments(mask, w, h) {
    let n = 0, sx = 0, sy = 0;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (mask[y * w + x]) { n++; sx += x; sy += y; }
    if (n < 20) return null;
    const cx = sx / n, cy = sy / n;
    let mxx = 0, myy = 0, mxy = 0;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (mask[y * w + x]) { const dx = x - cx, dy = y - cy; mxx += dx * dx; myy += dy * dy; mxy += dx * dy; }
    const theta = 0.5 * Math.atan2(2 * mxy, mxx - myy);
    const c = Math.cos(theta), sn = Math.sin(theta);
    let lo = 1e9, hi = -1e9;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (mask[y * w + x]) { const u = (x - cx) * c + (y - cy) * sn; if (u < lo) lo = u; if (u > hi) hi = u; }
    return { cx, cy, theta, length: hi - lo, area: n };
}

/** The meshes' points as the model stands now: [{ mesh, pos: Float32Array of x,y,z in the model's space }]. */
function modelPoints(model) {
    model.updateMatrixWorld(true);
    const v = new THREE.Vector3(), out = [];
    model.traverse(o => {
        if (!o.isMesh || !o.geometry.attributes.position) return;
        if (o.isSkinnedMesh) o.skeleton.update();
        const attr = o.geometry.attributes.position, pos = new Float32Array(attr.count * 3);
        for (let i = 0; i < attr.count; i++) {
            v.fromBufferAttribute(attr, i);
            if (o.isSkinnedMesh) o.applyBoneTransform(i, v);
            v.applyMatrix4(o.matrixWorld);
            pos[i * 3] = v.x; pos[i * 3 + 1] = v.y; pos[i * 3 + 2] = v.z;
        }
        out.push({ mesh: o, pos });
    });
    return out;
}

/** The two coordinates that are left when looking along an axis (0 = x, 1 = y, 2 = z). */
const DROP = [[1, 2], [0, 2], [0, 1]];

function silhouette(points, axis) {
    const [a, b] = DROP[axis];
    let minA = 1e9, maxA = -1e9, minB = 1e9, maxB = -1e9;
    for (const { pos } of points) for (let i = 0; i < pos.length; i += 3) {
        minA = Math.min(minA, pos[i + a]); maxA = Math.max(maxA, pos[i + a]);
        minB = Math.min(minB, pos[i + b]); maxB = Math.max(maxB, pos[i + b]);
    }
    const scale = (MASK - 16) / Math.max(maxA - minA, maxB - minB, 1e-6);
    const ox = (MASK - (maxA - minA) * scale) / 2 - minA * scale, oy = (MASK - (maxB - minB) * scale) / 2 - minB * scale;
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = MASK;
    const ctx = canvas.getContext("2d", { willReadFrequently: true });
    ctx.fillStyle = "#fff";
    for (const { mesh, pos } of points) {
        const index = mesh.geometry.index, count = index ? index.count : pos.length / 3;
        for (let t = 0; t + 2 < count; t += 3) {
            const i0 = index ? index.getX(t) : t, i1 = index ? index.getX(t + 1) : t + 1, i2 = index ? index.getX(t + 2) : t + 2;
            const x0 = pos[i0 * 3 + a] * scale + ox, y0 = pos[i0 * 3 + b] * scale + oy;
            let x1 = pos[i1 * 3 + a] * scale + ox, y1 = pos[i1 * 3 + b] * scale + oy;
            let x2 = pos[i2 * 3 + a] * scale + ox, y2 = pos[i2 * 3 + b] * scale + oy;
            // every triangle the same way round, so front and back faces fill instead of cancelling out
            if ((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0) < 0) { [x1, x2] = [x2, x1]; [y1, y2] = [y2, y1]; }
            ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x1, y1); ctx.lineTo(x2, y2); ctx.closePath(); ctx.fill();
        }
    }
    const data = ctx.getImageData(0, 0, MASK, MASK).data, mask = new Uint8Array(MASK * MASK);
    for (let i = 0; i < mask.length; i++) mask[i] = data[i * 4] > 128 ? 1 : 0;
    return { canvas, mask, axis, scale, ox, oy, m: moments(mask, MASK, MASK) };
}

/** Fills the see-through parts of the picture with the colours next to them, so the model has no holes where the outline does not reach. */
function bleed(canvas, passes) {
    const ctx = canvas.getContext("2d", { willReadFrequently: true }), w = canvas.width, h = canvas.height;
    const img = ctx.getImageData(0, 0, w, h), d = img.data;
    let filled = new Uint8Array(w * h);
    for (let i = 0; i < w * h; i++) filled[i] = d[i * 4 + 3] > 40 ? 1 : 0;
    for (let k = 0; k < passes; k++) {
        const next = filled.slice();
        for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
            const i = y * w + x;
            if (filled[i]) continue;
            let r = 0, g = 0, b = 0, c = 0;
            for (const j of [i - 1, i + 1, i - w, i + w]) if (filled[j]) { r += d[j * 4]; g += d[j * 4 + 1]; b += d[j * 4 + 2]; c++; }
            if (c) { d[i * 4] = r / c; d[i * 4 + 1] = g / c; d[i * 4 + 2] = b / c; d[i * 4 + 3] = 255; next[i] = 1; }
        }
        filled = next;
    }
    for (let i = 0; i < w * h; i++) d[i * 4 + 3] = 255;
    ctx.putImageData(img, 0, 0);
}

/** Lays the skin picture over the model. Resolves to true when it fitted well enough to use. */
async function applySkin(model, imageUrl) {
    const img = await loadImage(imageUrl);
    const iw = img.naturalWidth, ih = img.naturalHeight;
    const pic = document.createElement("canvas");
    pic.width = iw; pic.height = ih;
    const pctx = pic.getContext("2d", { willReadFrequently: true });
    pctx.drawImage(img, 0, 0);
    const alpha = pctx.getImageData(0, 0, iw, ih).data, picMask = new Uint8Array(iw * ih);
    for (let i = 0; i < picMask.length; i++) picMask[i] = alpha[i * 4 + 3] > 40 ? 1 : 0;
    const pm = moments(picMask, iw, ih);
    if (!pm) return false;

    const points = modelPoints(model);
    if (points.length === 0) return false;

    // try each side to look from, and each way of turning, and keep the one whose outline overlaps the picture best
    const probe = document.createElement("canvas");
    probe.width = iw; probe.height = ih;
    const qctx = probe.getContext("2d", { willReadFrequently: true });
    let best = null;
    const views = [0, 1, 2].map(axis => silhouette(points, axis)), real = v => (v.m ? v.m.area / (v.scale * v.scale) : 0), biggest = Math.max(...views.map(real), 1e-9);   // the real area (each view is drawn at its own size)
    for (let axis = 0; axis < 3; axis++) {
        const sil = views[axis];
        if (!sil.m) continue;
        for (const k of [0, 1]) for (const mirror of [1, -1]) {
            const sc = pm.length / sil.m.length;
            const rot = (a) => [Math.cos(a), -Math.sin(a), Math.sin(a), Math.cos(a)];   // row-major 2x2
            const mul = (A, B) => [A[0] * B[0] + A[1] * B[2], A[0] * B[1] + A[1] * B[3], A[2] * B[0] + A[3] * B[2], A[2] * B[1] + A[3] * B[3]];
            let A = mul(rot(pm.theta + k * Math.PI), mul([1, 0, 0, mirror], rot(-sil.m.theta)));
            A = A.map(x => x * sc);
            const bx = pm.cx - (A[0] * sil.m.cx + A[1] * sil.m.cy), by = pm.cy - (A[2] * sil.m.cx + A[3] * sil.m.cy);
            qctx.setTransform(1, 0, 0, 1, 0, 0);
            qctx.clearRect(0, 0, iw, ih);
            qctx.setTransform(A[0], A[2], A[1], A[3], bx, by);
            qctx.drawImage(sil.canvas, 0, 0);
            const d = qctx.getImageData(0, 0, iw, ih).data;
            let inter = 0, union = 0;
            for (let i = 0; i < picMask.length; i++) {
                const a = d[i * 4] > 128 ? 1 : 0, b = picMask[i];
                if (a & b) inter++;
                if (a | b) union++;
            }
            const iou = union ? inter / union : 0;
            // The right side to look from also has about the same area as the picture once it is the same size. A view from the end (thin, with
            // the same length) can overlap by luck and then smears the skin, so it is marked down by how far the areas are apart.
            const ratio = (sil.m.area * sc * sc) / pm.area, score = iou * Math.min(ratio, 1 / ratio) * (real(sil) / biggest);   // the side of a long thing is also the one that shows the most
            if (!best || score > best.score) best = { iou, score, sil, A, bx, by };
        }
    }
    if (!best || best.iou < 0.35) return false;   // the outlines do not look alike (gloves, say), so the skin is not forced on

    // the average colour of the picture, for the surfaces the picture cannot reach (see below)
    let ar = 0, ag = 0, ab = 0, an = 0;
    for (let i = 0; i < picMask.length; i++) if (picMask[i]) { ar += alpha[i * 4]; ag += alpha[i * 4 + 1]; ab += alpha[i * 4 + 2]; an++; }
    const average = new THREE.Color(ar / an / 255, ag / an / 255, ab / an / 255).multiplyScalar(0.6);

    bleed(pic, 14);
    wearify(pic, shown.wear, shown.seed);
    const tex = new THREE.CanvasTexture(pic);
    tex.colorSpace = THREE.SRGBColorSpace;
    tex.anisotropy = 4;
    const { sil, A, bx, by } = best, [a, b] = DROP[sil.axis];
    for (const { mesh, pos } of points) {
        const n = pos.length / 3, uv = new Float32Array(n * 2);
        for (let i = 0; i < n; i++) {
            const sx = pos[i * 3 + a] * sil.scale + sil.ox, sy = pos[i * 3 + b] * sil.scale + sil.oy;
            const qx = A[0] * sx + A[1] * sy + bx, qy = A[2] * sx + A[3] * sy + by;
            uv[i * 2] = Math.min(1, Math.max(0, qx / iw));
            uv[i * 2 + 1] = 1 - Math.min(1, Math.max(0, qy / ih));
        }
        mesh.geometry = mesh.geometry.clone();
        mesh.geometry.setAttribute("uv", new THREE.BufferAttribute(uv, 2));
        // A picture seen from the side smears over surfaces that face up, down or forwards (every pixel is stretched along the way of looking).
        // How much each point faces the viewer is kept, and the smeared parts fade to the picture's average colour instead of streaks.
        if (!mesh.geometry.attributes.normal) mesh.geometry.computeVertexNormals();
        const nrm = mesh.geometry.attributes.normal, face = new Float32Array(n), nv = new THREE.Vector3(), nmat = new THREE.Matrix3().getNormalMatrix(mesh.matrixWorld);
        for (let i = 0; i < n; i++) { nv.fromBufferAttribute(nrm, i).applyMatrix3(nmat).normalize(); face[i] = Math.abs(nv.getComponent(sil.axis)); }
        mesh.geometry.setAttribute("facing", new THREE.BufferAttribute(face, 1));
        mesh.material = new THREE.MeshStandardMaterial({ map: tex, metalness: 0.5, roughness: 0.42, side: THREE.DoubleSide, flatShading: !mesh.geometry.attributes.normal });
        finish(mesh.material, shown.wear);
        mesh.material.onBeforeCompile = sh => {
            sh.uniforms.smearColor = { value: average };
            sh.vertexShader = "attribute float facing;\nvarying float vFacing;\n" + sh.vertexShader.replace("#include <begin_vertex>", "#include <begin_vertex>\nvFacing = facing;");
            sh.fragmentShader = "uniform vec3 smearColor;\nvarying float vFacing;\n" + sh.fragmentShader.replace("#include <map_fragment>", "#include <map_fragment>\ndiffuseColor.rgb = mix(smearColor, diffuseColor.rgb, smoothstep(0.25, 0.7, vFacing));");
        };
    }
    return true;
}

/** Shows the model in the element. Resolves to { ok, clips } where clips are the names of the animations in the file. */
function fail(reason) {
    if (reason) console.warn("3D:", reason);
    return { ok: false, clips: [], tricks: [], gameClips: [], canSpray: false, reason };
}

export async function init(elementId, url, colorHex, imageUrl, match, slug, floatValue, patternSeed, skinName) {
    dispose();
    shown = { slug: slug || "", imageUrl: imageUrl || "", match: !!match, color: colorHex || "#ffffff", wear: wearOf(floatValue), seed: patternSeed | 0, name: skinName || "" };
    gloves = /gloves$|wraps$/.test(slug || "");
    el = document.getElementById(elementId);
    if (!el) return fail("Hittar inte rutan för 3D.");

    let gltf;
    try { gltf = await loader().loadAsync(url); }
    catch (e) { el = null; return fail("Ingen 3D-modell för " + (slug || "det här vapnet") + " (" + (e && e.message ? String(e.message).slice(0, 90) : "kunde inte laddas") + ")."); }     // no file for this weapon

    try { renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true }); }
    catch { el = null; return fail("Webbläsaren kan inte visa 3D (WebGL)."); }     // no WebGL on this device
    renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1));
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    el.appendChild(renderer.domElement);
    renderer.domElement.style.cssText = "width:100%;height:100%;display:block";

    scene = new THREE.Scene();
    const pmrem = new THREE.PMREMGenerator(renderer);
    env = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;   // soft studio light, so metal has something to reflect
    scene.environment = env;

    const accent = new THREE.Color(colorHex || "#ffffff");
    const light = new THREE.DirectionalLight(accent.clone().lerp(new THREE.Color("#ffffff"), 0.75), 1.5);   // mostly white, so the metal keeps its look
    light.position.set(2, 3, 4);
    const rim = new THREE.DirectionalLight(accent.clone().lerp(new THREE.Color("#ffffff"), 0.3), 1.1);       // from behind, so the edge stands out
    rim.position.set(-3, 1.5, -3);
    const fill = new THREE.DirectionalLight(0xbfd4ff, 0.35);
    fill.position.set(-3, 0, 3);
    scene.add(light, rim, fill);
    scene.environmentIntensity = 1.15;

    // centre the model and back the camera off until all of it fits
    const model = gltf.scene;
    const box = new THREE.Box3().setFromObject(model);
    const centre = box.getCenter(new THREE.Vector3()), extent = box.getSize(new THREE.Vector3());
    model.position.sub(centre);
    pivot = new THREE.Group();
    pivot.add(model);
    holder = new THREE.Group();
    holder.add(pivot);
    trickRoot = new THREE.Group();
    trickRoot.add(holder);
    scene.add(trickRoot);
    modelHeight = extent.y; sprayExtent = extent.clone();
    modelMinY = -extent.y / 2;

    // the skin itself, when the picture can be matched to the model
    let matched = false;
    const paint = await paintFor(shown.name);
    if (paint) { try { matched = await applyPaint(model, paint); } catch (e) { console.warn("3D paint:", e); matched = false; } }
    if (!matched && match && imageUrl) { try { matched = await applySkin(model, imageUrl); } catch { matched = false; } }
    if (!renderer) return fail("");   // closed while the picture was being matched

    camera = new THREE.PerspectiveCamera(32, 1, 0.01, 100);
    const radius = Math.max(extent.x, extent.y, extent.z) / 2;
    camDist = radius / Math.tan(THREE.MathUtils.degToRad(16)) * (gloves ? 0.95 : 1.25);   // gloves are shown larger
    camLift = 0.2; zoom = 1;
    placeCamera();

    // a soft glow of the rarity colour behind, and a blurred shadow on the "floor" under it
    const radial = (inner, outer, a) => {
        const c = document.createElement("canvas"); c.width = c.height = 128;
        const x = c.getContext("2d"), g = x.createRadialGradient(64, 64, 0, 64, 64, 64);
        g.addColorStop(0, inner); g.addColorStop(1, outer); x.fillStyle = g; x.fillRect(0, 0, 128, 128);
        const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
    };
    const glow = new THREE.Mesh(new THREE.PlaneGeometry(radius * 5, radius * 5),
        new THREE.MeshBasicMaterial({ map: radial("rgba(" + [accent.r, accent.g, accent.b].map(v => Math.round(v * 255)).join(",") + ",0.28)", "rgba(0,0,0,0)"), transparent: true, depthWrite: false }));
    glow.position.set(0, 0, -radius * 1.5);
    const floorY = -extent.y / 2 - radius * 0.12;
    const shadow = new THREE.Mesh(new THREE.PlaneGeometry(radius * 3.2, radius * 3.2),
        new THREE.MeshBasicMaterial({ map: radial("rgba(0,0,0,0.55)", "rgba(0,0,0,0)"), transparent: true, depthWrite: false }));
    shadow.rotation.x = -Math.PI / 2;
    shadow.position.set(0, floorY, 0);
    shadow.scale.set(1, extent.x > extent.y ? 0.5 : 0.35, 1);
    scene.add(glow, shadow);

    // a faint glow of the rarity colour, since the paint of the skin itself is not part of the model
    if (!matched) model.traverse(o => {
        if (!o.isMesh) return;
        const m = Array.isArray(o.material) ? o.material : [o.material];
        m.forEach(mat => { if (mat && "emissive" in mat) { mat.emissive = accent.clone(); mat.emissiveIntensity = 0.02; } if (mat) finish(mat, shown.wear); });
    });

    clock = new THREE.Clock();
    mixer = new THREE.AnimationMixer(model);
    clips = gltf.animations || [];
    idle = clips.find(c => /idle/i.test(c.name)) || null;
    if (idle) mixer.clipAction(idle).play();

    size();
    ro = new ResizeObserver(() => { if (renderer) size(); });
    ro.observe(el);
    bind();
    raf = requestAnimationFrame(loop);
    const gameClips = (await loadIndex())[slug] ?? [];
    return { ok: true, matched, clips: clips.filter(c => c !== idle).map(c => c.name), tricks: tricksFor(slug || ""), gameClips: gameClips.map(id => ({ id, label: gameLabel(id) })), canSpray: !!SPRAYS[slug || ""] };
}

/** Plays one animation once, then goes back to the idle one (or just stops). */
export function play(name) {
    if (!mixer) return;
    const clip = clips.find(c => c.name === name);
    if (!clip) return;
    if (running) running.stop();
    const action = mixer.clipAction(clip);
    action.reset();
    action.setLoop(THREE.LoopOnce, 1);
    action.clampWhenFinished = false;
    action.play();
    if (idle) { const i = mixer.clipAction(idle); i.reset().play(); i.setEffectiveWeight(0); action.setEffectiveWeight(1); }
    running = action;
    const done = e => {
        if (e.action !== action) return;
        mixer.removeEventListener("finished", done);
        action.stop();
        running = null;
        if (idle) mixer.clipAction(idle).setEffectiveWeight(1);
    };
    mixer.addEventListener("finished", done);
}

// ---- The game's own sounds ----
// models/sounds (tools/export-sounds.js) holds the shots, the draw and the inspect sounds of the weapons as the game has them. They are played with the
// animations and the spray. Anything without a file keeps the small synthetic sounds above.

let soundIndex = null, soundTimers = [];
const soundBuffers = new Map();

async function loadSoundIndex() {
    if (soundIndex) return soundIndex;
    try { const r = await fetch("/models/sound/index.json", { credentials: "same-origin" }); soundIndex = r.ok ? await r.json() : {}; }
    catch { soundIndex = {}; }
    return soundIndex;
}

function audioContext() {
    sprayAudio ??= new (window.AudioContext || window.webkitAudioContext)();
    if (sprayAudio.state === "suspended") sprayAudio.resume();
    return sprayAudio;
}

/** The decoded sound of a file, fetched once. Null when it cannot be had. */
async function soundBuffer(file) {
    if (soundBuffers.has(file)) return soundBuffers.get(file);
    const job = (async () => {
        try {
            const r = await fetch("/models/sound/" + file, { credentials: "same-origin" });
            if (!r.ok) return null;
            return await audioContext().decodeAudioData(await r.arrayBuffer());
        } catch { return null; }
    })();
    soundBuffers.set(file, job);
    return job;
}

/** Plays a sound; with a length it fades out after that many seconds (a shot has a long tail that would pile up in a spray). */
async function playBuffer(buffer, gain = 0.8, rate = 1, seconds = 0) {
    if (!buffer || reduced) return;
    try {
        const ctx = audioContext(), src = ctx.createBufferSource(), g = ctx.createGain();
        src.buffer = buffer; src.playbackRate.value = rate; g.gain.value = gain;
        if (seconds > 0) { g.gain.setValueAtTime(gain, ctx.currentTime + seconds * 0.6); g.gain.linearRampToValueAtTime(0.0001, ctx.currentTime + seconds); }
        src.connect(g).connect(ctx.destination); src.start(); if (seconds > 0) src.stop(ctx.currentTime + seconds + 0.02);
    } catch { /* silent */ }
}

function stopSounds() { soundTimers.forEach(clearTimeout); soundTimers = []; }

/** The sounds that go with one of the game's animations: the draw, and the clicks of the inspect at the frames they belong to (30 to the second). */
async function gameSounds(clipName) {
    const all = await loadSoundIndex(), own = all[shown.slug];
    const knife = !own && /knife|bayonet|karambit|dagger/.test(shown.slug) ? all.knife : null;
    stopSounds();
    if (clipName.startsWith("draw")) {
        const files = own?.draw ? [own.draw] : knife?.drawAll ?? [];
        if (files.length === 0) { feedback("draw"); return; }
        playBuffer(await soundBuffer(files[(shown.seed | 0) % files.length]));
        try { navigator.vibrate?.([18, 40, 12]); } catch { }
        return;
    }
    if (clipName === "lookat01" && own?.inspect?.length) {
        for (const e of own.inspect) soundTimers.push(setTimeout(async () => playBuffer(await soundBuffer(e.file)), Math.max(0, e.frame / 30 * 1000)));
        for (const e of own.inspect) soundBuffer(e.file);   // fetched now, so each is ready when its time comes
        try { navigator.vibrate?.(14); } catch { }
        return;
    }
    feedback("inspect");
}

/** The shots of a weapon, loaded before the spray starts. */
async function loadFire(slug) {
    const files = (await loadSoundIndex())[slug]?.fire ?? [];
    return (await Promise.all(files.map(soundBuffer))).filter(Boolean);
}

// ---- Spray ----
// Empties the magazine the way the weapon sprays in Counter-Strike: the weapon kicks and flashes at its real rate of fire while the hits build up
// on a wall, following the weapon's spray pattern. The patterns are drawn from memory of how the weapons behave (not read from the game), so they are
// close but not exact. x is to the right and y up, in the units of the wall; the first shot is at the bottom.

const SPRAYS = {
    "ak-47": { name: "AK-47", rpm: 600, size: 30, points: [[0, 0], [0, 40], [2, 90], [0, 130], [-4, 150], [-30, 158], [-52, 165], [-28, 168], [10, 170], [40, 172], [20, 170], [-14, 168], [-48, 166], [-60, 172], [-30, 170], [0, 168], [26, 170], [40, 166]] },
    "m4a4": { name: "M4A4", rpm: 666, size: 30, points: [[0, 0], [0, 30], [2, 60], [0, 80], [-10, 95], [-30, 102], [-18, 108], [14, 112], [34, 116], [10, 118], [-20, 120], [-26, 122]] },
    "m4a1-s": { name: "M4A1-S", rpm: 600, size: 25, points: [[0, 0], [0, 26], [0, 52], [1, 70], [-6, 84], [-18, 92], [-6, 98], [12, 102], [20, 106], [4, 108]] },
    "desert-eagle": { name: "Desert Eagle", rpm: 267, size: 7, points: [[0, 0], [0, 40], [4, 85], [-4, 120], [8, 150], [-6, 172], [2, 190]] },
};

let spray = null, sprayFlash = null, sprayExtent = null, sprayAudio = null;

/** The shot positions: the path through the points, cut into one place per bullet, with a little scatter that grows with the shots. */
function sprayShots(def, seed) {
    const rnd = seeded(seed + 101), n = def.size, pts = def.points, out = [];
    for (let i = 0; i < n; i++) {
        const t = n === 1 ? 0 : (i / (n - 1)) * (pts.length - 1), k = Math.min(pts.length - 2, Math.floor(t)), f = t - k;
        const x = pts[k][0] + (pts[k + 1][0] - pts[k][0]) * f, y = pts[k][1] + (pts[k + 1][1] - pts[k][1]) * f;
        const scatter = i < 3 ? 0 : 3 + i * 0.12;
        out.push([x + (rnd() - 0.5) * scatter * 2, y + (rnd() - 0.5) * scatter]);
    }
    return out;
}

function shotSound() {
    if (reduced) return;
    if (spray?.fire?.length) { playBuffer(spray.fire[Math.floor(Math.random() * spray.fire.length)], 0.7, 0.97 + Math.random() * 0.06, 0.55); return; }
    try {
        sprayAudio ??= new (window.AudioContext || window.webkitAudioContext)();
        if (sprayAudio.state === "suspended") sprayAudio.resume();
        const t = sprayAudio.currentTime, len = Math.floor(sprayAudio.sampleRate * 0.12);
        const buf = sprayAudio.createBuffer(1, len, sprayAudio.sampleRate), d = buf.getChannelData(0);
        for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 2.5);
        const src = sprayAudio.createBufferSource(), lp = sprayAudio.createBiquadFilter(), g = sprayAudio.createGain();
        src.buffer = buf; lp.type = "lowpass"; lp.frequency.value = 2200; g.gain.value = 0.16;
        src.connect(lp).connect(g).connect(sprayAudio.destination); src.start(t);
        tone(110, 70, "sine", 0.12, 50);
    } catch { /* silent */ }
}

function sprayWall() {
    const box = document.createElement("div");
    box.className = "spraywall";
    box.style.cssText = "position:absolute;right:.5rem;top:.5rem;width:min(42%,170px);pointer-events:none;font:600 11px system-ui,sans-serif;color:#fff;text-shadow:0 1px 2px #000;z-index:3";
    const cv = document.createElement("canvas");
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    cv.width = 170 * dpr; cv.height = 230 * dpr; cv.style.cssText = "width:100%;height:auto;aspect-ratio:170/230;border-radius:8px;background:rgba(10,12,14,.78);display:block";
    const label = document.createElement("div"); label.style.cssText = "text-align:center;margin-top:2px";
    box.append(cv, label);
    return { box, cv, label, dpr };
}

function sprayDraw(done) {
    const { cv, dpr } = spray.wall, g = cv.getContext("2d"), w = cv.width, h = cv.height;
    g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, w, h);
    const X = x => w / 2 + x * (w / 190), Y = y => h - 16 * dpr - y * ((h - 36 * dpr) / 200);
    g.strokeStyle = "rgba(255,255,255,.12)"; g.lineWidth = dpr;
    for (let i = -80; i <= 80; i += 40) { g.beginPath(); g.moveTo(X(i), 0); g.lineTo(X(i), h); g.stroke(); }
    for (let j = 0; j <= 200; j += 50) { g.beginPath(); g.moveTo(0, Y(j)); g.lineTo(w, Y(j)); g.stroke(); }
    g.strokeStyle = "rgba(255,90,90,.55)"; g.beginPath(); g.moveTo(X(-8), Y(0)); g.lineTo(X(8), Y(0)); g.moveTo(X(0), Y(-8)); g.lineTo(X(0), Y(8)); g.stroke();
    const hits = spray.shots.slice(0, spray.fired);
    if (hits.length > 1) { g.strokeStyle = "rgba(255,200,90,.35)"; g.beginPath(); hits.forEach(([x, y], i) => (i ? g.lineTo(X(x), Y(y)) : g.moveTo(X(x), Y(y)))); g.stroke(); }
    hits.forEach(([x, y], i) => {
        g.fillStyle = i === hits.length - 1 ? "#ffe27a" : "#ff6a3d"; g.beginPath(); g.arc(X(x), Y(y), 4 * dpr, 0, 7); g.fill();
        g.strokeStyle = "rgba(0,0,0,.6)"; g.lineWidth = dpr; g.stroke();
    });
    spray.wall.label.textContent = spray.def.name + " · " + spray.fired + "/" + spray.def.size + (done ? " · tomt" : "");
}

/** Starts (or stops, when it is already going) the spray of the weapon that is shown. Returns "" or why it cannot. */
export function sprayStart() {
    if (spray) { sprayStop(); return ""; }
    if (!renderer || !shown.slug) return "3D-vyn är inte igång.";
    const def = SPRAYS[shown.slug];
    if (!def) return "Det finns inget spraymönster för det här vapnet.";
    stopGame(); pendingTrick = null; endTrickIfAny();

    const wall = sprayWall();
    if (getComputedStyle(el).position === "static") el.style.position = "relative";
    el.appendChild(wall.box);
    if (!sprayFlash) {
        const c = document.createElement("canvas"); c.width = c.height = 64;
        const x = c.getContext("2d"), gr = x.createRadialGradient(32, 32, 0, 32, 32, 32);
        gr.addColorStop(0, "rgba(255,250,210,1)"); gr.addColorStop(0.35, "rgba(255,190,80,.85)"); gr.addColorStop(1, "rgba(255,120,20,0)");
        x.fillStyle = gr; x.fillRect(0, 0, 64, 64);
        sprayFlash = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), blending: THREE.AdditiveBlending, transparent: true, depthWrite: false }));
        sprayFlash.visible = false; pivot.add(sprayFlash);
    }
    const ex = sprayExtent;
    sprayFlash.position.set(-ex.x / 2 - 0.03, ex.y * 0.12, 0); sprayFlash.scale.setScalar(0.22);
    spray = { def, wall, fire: [], shots: sprayShots(def, shown.seed), fired: 0, next: performance.now() + 700, kick: 0, flashUntil: 0, endAt: 0 };
    sprayDraw(false);
    loadFire(shown.slug).then(f => { if (spray) spray.fire = f; });   // the real shots, as soon as they are loaded
    return "";
}

function endTrickIfAny() { if (trick) endTrick(); }

export function sprayStop() {
    if (!spray) return;
    spray.wall.box.remove();
    if (sprayFlash) sprayFlash.visible = false;
    if (trickRoot) { trickRoot.rotation.set(0, 0, 0); trickRoot.position.set(0, 0, 0); }
    spray = null;
}

/** One frame of the spray: the weapon is turned side-on, fires at its rate, kicks back and recovers. */
function sprayFrame(dt, now) {
    const target = Math.round(yaw / (Math.PI * 2)) * Math.PI * 2;
    yaw += (target - yaw) * 0.2; pitch += (0.04 - pitch) * 0.2; vyaw = 0;

    const interval = 60000 / spray.def.rpm;
    while (spray.fired < spray.def.size && now >= spray.next) {
        spray.fired++; spray.next += interval; spray.kick = Math.min(0.16, spray.kick + 0.07); spray.flashUntil = now + 45;
        shotSound(); if (!reduced) { try { navigator.vibrate?.(10); } catch { } }
        sprayDraw(false);
        if (spray.fired === spray.def.size) { spray.endAt = now + 1800; sprayDraw(true); }
    }
    spray.kick -= spray.kick * Math.min(1, dt * 16);
    trickRoot.rotation.set(0, 0, -spray.kick * 0.6);       // the muzzle lifts
    trickRoot.position.set(spray.kick * 0.25, 0, 0);       // and the weapon is pushed back
    sprayFlash.visible = now < spray.flashUntil;
    if (spray.endAt && now > spray.endAt && spray.kick < 0.002) { trickRoot.rotation.set(0, 0, 0); trickRoot.position.set(0, 0, 0); sprayFlash.visible = false; }
}

export function dispose() {
    sprayStop(); sprayFlash = null; stopSounds();
    cancelAnimationFrame(raf);
    if (ro) { ro.disconnect(); ro = null; }
    if (el) { el.onpointerdown = el.onpointermove = el.onpointerup = el.onpointercancel = el.onwheel = el.ondblclick = null; }
    pointers.clear(); zoom = 1; gloves = false;
    if (scene) scene.traverse(o => {
        if (o.geometry) o.geometry.dispose();
        const m = o.material ? (Array.isArray(o.material) ? o.material : [o.material]) : [];
        m.forEach(x => { for (const k in x) if (x[k] && x[k].isTexture) x[k].dispose(); x.dispose?.(); });
    });
    if (env) env.dispose();
    if (renderer) { renderer.dispose(); renderer.domElement.remove(); }
    renderer = scene = camera = mixer = clock = pivot = env = el = idle = running = null;
    trickRoot = holder = trick = pendingTrick = null;
    game = null; gameModel = null;
    clips = []; dragging = false; vyaw = 0;
}

/** Turns the model to a given angle (radians) and stops the slow turn. For looking at it from a fixed side. */
export function view(y, p) { yaw = y; pitch = p ?? 0.1; vyaw = 0; dragging = true; }

/** Jumps the game's animation to a given second (and holds it there). For looking at one moment of it. */
export function gameAt(seconds) { if (game) { game.mixer.setTime(seconds); } }
