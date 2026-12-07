// A real 3D look at a knife (or any weapon) from a .glb file exported from the game. The animations in the file become buttons
// (inspect, draw and so on), and the model can be turned with a finger. With no file for the weapon, init says so and the flat view is used.
import * as THREE from "/lib/three/three.module.js";
import { GLTFLoader } from "/lib/three/GLTFLoader.js";
import { RoomEnvironment } from "/lib/three/RoomEnvironment.js";

let renderer = null, scene = null, camera = null, mixer = null, clock = null, pivot = null, env = null;
let raf = 0, el = null, idle = null, running = null, clips = [], dragging = false, lastX = 0, lastY = 0;
let yaw = -0.6, pitch = 0.1, vyaw = 0, ro = null;
const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

function size() {
    const w = Math.max(1, el.clientWidth), h = Math.max(1, el.clientHeight);
    renderer.setSize(w, h, false);
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
}

function loop() {
    raf = requestAnimationFrame(loop);
    const dt = Math.min(0.05, clock.getDelta());
    if (mixer) mixer.update(dt);
    if (!dragging) {
        if (Math.abs(vyaw) > 0.0004) { yaw += vyaw; vyaw *= 0.95; }
        else if (!reduced && !running) yaw += dt * 0.15;   // a slow turn while nothing is going on
        pitch += (0.1 - pitch) * 0.05;
    }
    pivot.rotation.set(pitch, yaw, 0);
    renderer.render(scene, camera);
}

function bind() {
    el.style.touchAction = "none";
    el.onpointerdown = ev => { dragging = true; lastX = ev.clientX; lastY = ev.clientY; vyaw = 0; el.setPointerCapture?.(ev.pointerId); };
    el.onpointermove = ev => {
        if (!dragging) return;
        const dx = ev.clientX - lastX, dy = ev.clientY - lastY;
        lastX = ev.clientX; lastY = ev.clientY;
        yaw += dx * 0.012; vyaw = dx * 0.012;
        pitch = Math.max(-0.9, Math.min(0.9, pitch + dy * 0.008));
    };
    const end = () => { dragging = false; };
    el.onpointerup = end; el.onpointercancel = end;
}

/** Shows the model in the element. Resolves to { ok, clips } where clips are the names of the animations in the file. */
export async function init(elementId, url, colorHex) {
    dispose();
    el = document.getElementById(elementId);
    if (!el) return { ok: false, clips: [] };

    let gltf;
    try { gltf = await new GLTFLoader().loadAsync(url); }
    catch { el = null; return { ok: false, clips: [] }; }     // no file for this weapon

    try { renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true }); }
    catch { el = null; return { ok: false, clips: [] }; }     // no WebGL on this device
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
    const light = new THREE.DirectionalLight(accent.clone().lerp(new THREE.Color("#ffffff"), 0.75), 1.4);   // mostly white, so the metal keeps its look
    light.position.set(2, 3, 4);
    scene.add(light);

    // centre the model and back the camera off until all of it fits
    const model = gltf.scene;
    const box = new THREE.Box3().setFromObject(model);
    const centre = box.getCenter(new THREE.Vector3()), extent = box.getSize(new THREE.Vector3());
    model.position.sub(centre);
    pivot = new THREE.Group();
    pivot.add(model);
    scene.add(pivot);

    camera = new THREE.PerspectiveCamera(32, 1, 0.01, 100);
    const radius = Math.max(extent.x, extent.y, extent.z) / 2;
    camera.position.set(0, 0, radius / Math.tan(THREE.MathUtils.degToRad(16)) * 1.25);
    camera.lookAt(0, 0, 0);

    // a faint glow of the rarity colour, since the paint of the skin itself is not part of the model
    model.traverse(o => {
        if (!o.isMesh) return;
        const m = Array.isArray(o.material) ? o.material : [o.material];
        m.forEach(mat => { if (mat && "emissive" in mat) { mat.emissive = accent.clone(); mat.emissiveIntensity = 0.02; } });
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
    return { ok: true, clips: clips.filter(c => c !== idle).map(c => c.name) };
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

export function dispose() {
    cancelAnimationFrame(raf);
    if (ro) { ro.disconnect(); ro = null; }
    if (el) { el.onpointerdown = el.onpointermove = el.onpointerup = el.onpointercancel = null; }
    if (scene) scene.traverse(o => {
        if (o.geometry) o.geometry.dispose();
        const m = o.material ? (Array.isArray(o.material) ? o.material : [o.material]) : [];
        m.forEach(x => { for (const k in x) if (x[k] && x[k].isTexture) x[k].dispose(); x.dispose?.(); });
    });
    if (env) env.dispose();
    if (renderer) { renderer.dispose(); renderer.domElement.remove(); }
    renderer = scene = camera = mixer = clock = pivot = env = el = idle = running = null;
    clips = []; dragging = false; vyaw = 0;
}
