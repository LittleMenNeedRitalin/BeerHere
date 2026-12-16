// An interactive 3D xenomorph, drawn from code (no model file): ribbed tubes, a lathed dome, bone and black glossy "biomechanical" materials.
// Inspired by H.R. Giger's creature design, not copied from any film model. Drag to turn, pinch or wheel to zoom, tap a part to read about it,
// and a few buttons: jaw, tail strike, acid, scan mode, and the stages of the life cycle (egg, facehugger, chestburster, adult).
import * as THREE from "/lib/three/three.module.js";
import { RoomEnvironment } from "/lib/three/RoomEnvironment.js";

const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
const TAU = Math.PI * 2;
const lerp = (a, b, t) => a + (b - a) * t;
const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
const smooth = t => t * t * (3 - 2 * t);
const V = (x, y, z) => new THREE.Vector3(x, y, z);

let host = null, dotnet = null, renderer = null, scene = null, camera = null, clock = null, raf = 0, ro = null, io = null, visible = true;
let env = null, stageRoot = null, stage = "adult", parts = {}, meshes = [], selected = null, hover = null;
let yaw = -0.6, pitch = 0.12, vyaw = 0, dist = 8.6, target = V(-0.9, 1, 0), goalTarget = V(-0.9, 1, 0), goalDist = 8.6, goalYaw = null;
let pointers = new Map(), pinch = 0, down = null, auto = true, scan = false, resumeAt = 0;
let anim = null, tail = null, jaw = null, inner = null, innerT = 0, jawOpen = 0, jawGoal = 0, strike = 0, drops = [], dropGroup = null, egg = null, eggOpen = 0, eggGoal = 0, chest = null, head = null;
let mats = [], xrayMat = null, ground = null;

// ---------- materials ----------
const matBody = () => new THREE.MeshPhysicalMaterial({ color: 0x0b0f10, metalness: 0.55, roughness: 0.34, clearcoat: 1, clearcoatRoughness: 0.28, envMapIntensity: 1.15 });
const matDome = () => new THREE.MeshPhysicalMaterial({ color: 0x05080a, metalness: 0.3, roughness: 0.16, clearcoat: 1, clearcoatRoughness: 0.08, iridescence: 0.35, iridescenceIOR: 1.6, envMapIntensity: 1.5 });
const matBone = () => new THREE.MeshPhysicalMaterial({ color: 0x9a9684, metalness: 0.2, roughness: 0.42, clearcoat: 0.4, envMapIntensity: 0.9 });
const matSkin = () => new THREE.MeshPhysicalMaterial({ color: 0xa8957b, metalness: 0.05, roughness: 0.5, clearcoat: 0.7, clearcoatRoughness: 0.35, sheen: 1, sheenColor: new THREE.Color(0xe8d9bd) });
const matLeather = () => new THREE.MeshPhysicalMaterial({ color: 0x4d3f2f, metalness: 0.05, roughness: 0.55, clearcoat: 0.55, clearcoatRoughness: 0.4, envMapIntensity: 0.8 });
const matInside = () => new THREE.MeshStandardMaterial({ color: 0x0a1a10, emissive: 0x1d6b3c, emissiveIntensity: 0.9, roughness: 0.4 });

/** A mesh in a part group. Every group has its own copy of the material, so selecting one part lights only that part. */
function mesh(group, geometry, material) {
    const m = new THREE.Mesh(geometry, material.clone());
    m.userData.orig = m.material;
    m.userData.baseEmissive = m.material.emissive ? m.material.emissive.clone() : null;
    group.add(m);
    meshes.push(m);
    return m;
}

// ---------- geometry helpers ----------
/** A tube along a curve with its own radius in two directions, and optional rings. radius(t) gives [ry, rz]. */
function tubeGeometry(curve, radius, { segs = 72, around = 14, rings = 0, ringAmp = 0.08 } = {}) {
    const frames = curve.computeFrenetFrames(segs, false);
    const pos = [], idx = [], P = new THREE.Vector3();
    for (let i = 0; i <= segs; i++) {
        const t = i / segs;
        curve.getPointAt(t, P);
        const [ry, rz] = radius(t);
        const k = rings ? 1 + ringAmp * Math.cos(t * rings * TAU) : 1;
        const N = frames.normals[i], B = frames.binormals[i];
        for (let j = 0; j < around; j++) {
            const a = (j / around) * TAU;
            pos.push(P.x + (N.x * Math.cos(a) * ry + B.x * Math.sin(a) * rz) * k,
                     P.y + (N.y * Math.cos(a) * ry + B.y * Math.sin(a) * rz) * k,
                     P.z + (N.z * Math.cos(a) * ry + B.z * Math.sin(a) * rz) * k);
        }
    }
    for (let i = 0; i < segs; i++) for (let j = 0; j < around; j++) {
        const a = i * around + j, b = i * around + (j + 1) % around, c = (i + 1) * around + j, d = (i + 1) * around + (j + 1) % around;
        idx.push(a, c, b, b, c, d);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
    g.setIndex(idx);
    g.computeVertexNormals();
    return g;
}
const curveOf = pts => new THREE.CatmullRomCurve3(pts, false, "centripetal");

/** A limb: a smooth tube through the points, radius r0 to r1 with a swelling at each joint. */
function limbGeometry(pts, r0, r1, { rings = 0, joint = 0.18, ...o } = {}) {
    const n = pts.length;
    return tubeGeometry(curveOf(pts), t => {
        const base = lerp(r0, r1, t);
        const swell = 1 + joint * Math.pow(Math.abs(Math.sin(t * (n - 1) * Math.PI)), 6);
        return [base * swell, base * swell];
    }, { rings, ...o });
}
const ball = (group, p, r, material) => { const m = mesh(group, new THREE.SphereGeometry(r, 18, 14), material); m.position.copy(p); return m; };
function claw(group, from, dir, len, r, material) {
    const m = mesh(group, new THREE.ConeGeometry(r, len, 10), material);
    m.position.copy(from).addScaledVector(dir, len / 2);
    m.quaternion.setFromUnitVectors(V(0, 1, 0), dir.clone().normalize());
    return m;
}
/** A long hand: palm and several fingers that curl, each ending in a claw. */
function hand(group, wrist, forward, side, material, boneMat, spread = 1) {
    const fingers = [[0.0, 0.8], [0.12 * spread, 0.8], [-0.12 * spread, 0.8], [0.2 * spread, 0.55]];
    fingers.forEach(([off, k], i) => {
        const base = wrist.clone().add(V(0, 0, off * side));
        const pts = [base, base.clone().add(forward.clone().multiplyScalar(0.28 * k)).add(V(0, -0.02, off * side * 0.5)),
            base.clone().add(forward.clone().multiplyScalar(0.55 * k)).add(V(0, -0.11 * k, off * side * 0.9)),
            base.clone().add(forward.clone().multiplyScalar(0.74 * k)).add(V(0, -0.26 * k, off * side * 1.1))];
        mesh(group, limbGeometry(pts, 0.032, 0.014, { segs: 24, around: 8, joint: 0.25 }), material);
        const tip = pts[3], dir = pts[3].clone().sub(pts[2]).normalize();
        claw(group, tip, dir, 0.12, 0.014, boneMat);
    });
}

// ---------- the adult ----------
function buildAdult() {
    const root = new THREE.Group();
    const part = (id, label) => { const g = new THREE.Group(); g.userData.part = id; g.userData.label = label; parts[id] = g; root.add(g); return g; };
    const body = matBody(), dome = matDome(), bone = matBone();

    // --- spine, torso and neck
    const spineCurve = curveOf([V(-0.8, 0.98, 0), V(-0.4, 1.15, 0), V(0.0, 1.42, 0), V(0.38, 1.78, 0), V(0.72, 2.05, 0)]);
    const torso = part("body", "Kropp");
    chest = new THREE.Group(); torso.add(chest);
    mesh(chest, tubeGeometry(spineCurve, t => {
        const prof = [0.4, 0.34, 0.58, 0.46, 0.3];   // hips, waist, chest, base of the neck
        const f = t * (prof.length - 1), i = Math.min(prof.length - 2, Math.floor(f));
        const r = lerp(prof[i], prof[i + 1], smooth(f - i));
        return [r * 1.05, r * 0.8];
    }, { segs: 90, rings: 9, ringAmp: 0.035 }), body);
    // vertebrae along the back
    for (let i = 0; i < 16; i++) {
        const t = 0.05 + i * 0.058, p = spineCurve.getPointAt(t), tan = spineCurve.getTangentAt(t);
        const v = mesh(torso, new THREE.SphereGeometry(0.052, 12, 10), bone);
        v.position.copy(p).add(V(0, 0.2 - Math.abs(t - 0.5) * 0.04, 0)); v.position.y += (t > 0.5 ? 0.0 : 0.0);
        v.scale.set(1.5, 0.9, 1);
        v.quaternion.setFromUnitVectors(V(1, 0, 0), tan);
    }

    // --- ribs: half arcs round the chest, open at the top
    const ribs = part("ribs", "Revben");
    for (let i = 0; i < 8; i++) {
        const t = 0.3 + i * 0.075, p = spineCurve.getPointAt(t), tan = spineCurve.getTangentAt(t);
        const r = lerp(0.5, 0.34, Math.abs(t - 0.55) * 2);
        const rib = mesh(ribs, new THREE.TorusGeometry(r, 0.016, 8, 28, Math.PI * 1.45), bone);
        rib.position.copy(p).add(V(0, -0.02, 0));
        rib.quaternion.setFromUnitVectors(V(0, 0, 1), tan);
        rib.rotateZ(-Math.PI * 0.225 - Math.PI / 2 + Math.PI * 0.0);
        rib.scale.set(1.0, 1.0, 1);
    }
    // pipes along the belly, the biomechanical touch
    for (const s of [-1, 1]) for (let k = 0; k < 2; k++) {
        const pts = [V(-0.8, 0.88 + k * 0.05, s * (0.2 + k * 0.05)), V(-0.3, 0.98 + k * 0.05, s * (0.27 + k * 0.04)), V(0.2, 1.1 + k * 0.05, s * (0.33 + k * 0.03)), V(0.6, 1.3 + k * 0.04, s * (0.25 + k * 0.03))];
        mesh(torso, limbGeometry(pts, 0.026, 0.02, { segs: 40, around: 8, rings: 14, ringAmp: 0.18, joint: 0 }), bone);
    }

    // --- dorsal tubes
    const dorsal = part("dorsal", "Ryggrör");
    for (const s of [-1, 1]) {
        const pts = [V(0.1, 1.55, s * 0.14), V(-0.3, 2.0, s * 0.24), V(-0.85, 2.4, s * 0.34), V(-1.4, 2.6, s * 0.4), V(-1.85, 2.55, s * 0.42)];
        mesh(dorsal, limbGeometry(pts, 0.07, 0.045, { segs: 60, around: 12, rings: 12, ringAmp: 0.12, joint: 0 }), body);
        const end = pts[4], d = pts[4].clone().sub(pts[3]).normalize();
        const rim = mesh(dorsal, new THREE.TorusGeometry(0.043, 0.014, 8, 16), bone);
        rim.position.copy(end); rim.quaternion.setFromUnitVectors(V(0, 0, 1), d);
        const hole = mesh(dorsal, new THREE.CircleGeometry(0.04, 16), matInside());
        hole.position.copy(end).addScaledVector(d, 0.004); hole.quaternion.setFromUnitVectors(V(0, 0, 1), d);
    }

    // --- head: a long smooth dome (no eyes), a lower jaw, an outer row of teeth and the hidden inner jaw
    head = part("head", "Huvud");
    const headPivot = new THREE.Group(); headPivot.position.set(0.62, 1.92, 0); headPivot.rotation.z = -0.3; headPivot.scale.setScalar(0.8); head.add(headPivot);
    {
        // the dome is a lathe along x: a pointed back, the fullest part early, a blunt snout
        const prof = [];
        const N = 48, L = 3.0;
        for (let i = 0; i <= N; i++) {
            const u = i / N;
            const r = 0.012 + 0.4 * Math.pow(Math.max(0, Math.sin(Math.pow(u, 0.55) * Math.PI * 0.92)), 0.8) * (1 - 0.3 * Math.pow(u, 3));
            prof.push(new THREE.Vector2(Math.max(0.012, r), u * L));
        }
        const g = new THREE.LatheGeometry(prof, 48);
        g.rotateZ(-Math.PI / 2);                       // the lathe axis (y) now points forwards (+x)
        const p = g.attributes.position;
        for (let i = 0; i < p.count; i++) {
            let x = p.getX(i), y = p.getY(i), z = p.getZ(i);
            const u = x / L;
            if (y < 0) y *= 0.55;                        // flat underneath
            z *= 0.86;                                   // narrower than tall
            y += 0.7 * Math.pow(Math.max(0, 1 - u), 2.2) - 0.1 * Math.sin(u * Math.PI);            // the back sweeps up
            y += 0.05 * Math.sin(u * Math.PI) * 0;
            // fine ribs along the dome
            const rib = 1 + 0.012 * Math.cos(u * 60) * Math.pow(Math.sin(u * Math.PI), 1);
            p.setXYZ(i, x - 1.75, y * rib, z * rib);
        }
        g.computeVertexNormals();
        mesh(headPivot, g, dome);
    }
    // the ridge on the face and the cheekbones
    for (const s of [-1, 1]) {
        const cheek = mesh(headPivot, new THREE.SphereGeometry(0.13, 16, 12), dome);
        cheek.position.set(0.85, -0.07, s * 0.14); cheek.scale.set(2.0, 0.65, 0.5);
        const nostril = mesh(headPivot, new THREE.SphereGeometry(0.018, 8, 6), matInside());
        nostril.position.set(1.2, 0.03, s * 0.05);
    }
    // lower jaw, hinged at the back of the cheek
    jaw = new THREE.Group(); jaw.position.set(0.3, -0.09, 0); headPivot.add(jaw);
    {
        const lj = mesh(jaw, new THREE.SphereGeometry(0.2, 24, 16), dome);
        lj.scale.set(3.0, 0.34, 0.74); lj.position.set(0.6, -0.06, 0);
        const chin = mesh(jaw, new THREE.SphereGeometry(0.1, 14, 10), dome); chin.position.set(1.2, -0.06, 0); chin.scale.set(1.2, 0.7, 0.9);
        for (const s of [-1, 1]) for (let i = 0; i < 9; i++) {
            const tooth = mesh(jaw, new THREE.ConeGeometry(0.014, 0.075 - i * 0.003, 8), bone);
            tooth.position.set(0.3 + i * 0.1, 0.05, s * (0.1 - Math.abs(i - 4.5) * 0.004));
            tooth.rotation.z = Math.PI;                  // points up
        }
    }
    for (const s of [-1, 1]) for (let i = 0; i < 9; i++) {  // the upper teeth hang down from the lip
        const tooth = mesh(headPivot, new THREE.ConeGeometry(0.013, 0.065 - i * 0.003, 8), bone);
        tooth.position.set(0.5 + i * 0.085, -0.03, s * (0.1 - Math.abs(i - 4.5) * 0.004));
    }
    // the inner jaw: a piston with a small mouth that shoots out
    const innerPart = part("inner", "Inre käke");
    inner = new THREE.Group(); inner.position.set(0.7, -0.03, 0); headPivot.add(innerPart); innerPart.add(inner);
    {
        mesh(inner, limbGeometry([V(0, 0, 0), V(0.12, 0, 0), V(0.24, 0, 0)], 0.045, 0.045, { segs: 8, around: 10, joint: 0 }), body);
        const mouthHead = mesh(inner, new THREE.SphereGeometry(0.075, 16, 12), bone); mouthHead.position.set(0.3, 0, 0); mouthHead.scale.set(1.5, 0.8, 0.8);
        for (let i = 0; i < 6; i++) {
            const a = (i / 6) * TAU;
            const t = mesh(inner, new THREE.ConeGeometry(0.012, 0.06, 6), bone);
            t.position.set(0.4, Math.sin(a) * 0.04, Math.cos(a) * 0.04); t.rotation.z = -Math.PI / 2;
        }
    }
    parts.head.userData.pivot = headPivot;
    buildDrool(headPivot);
    inner.visible = true; inner.scale.setScalar(0.001);

    // --- arms
    const arms = part("arms", "Armar och händer");
    for (const s of [-1, 1]) {
        const sh = V(0.3, 1.62, s * 0.33), el = V(0.5, 1.12, s * 0.5), wr = V(1.15, 1.2, s * 0.46);
        mesh(arms, limbGeometry([sh, V(0.4, 1.4, s * 0.42), el, V(0.85, 1.12, s * 0.48), wr], 0.095, 0.04, { segs: 40, around: 12, rings: 6, ringAmp: 0.05 }), body);
        ball(arms, sh, 0.11, body); ball(arms, el, 0.065, body); ball(arms, wr, 0.05, body);
        hand(arms, wr, V(1, 0, 0), s, body, bone);
    }
    // --- legs (they walk on their toes)
    const legs = part("legs", "Ben och fötter");
    for (const s of [-1, 1]) {
        const hip = V(-0.75, 1.0, s * 0.32), knee = V(-0.2, 0.82, s * 0.5), ankle = V(-0.88, 0.34, s * 0.42), ball1 = V(-0.5, 0.06, s * 0.42);
        mesh(legs, limbGeometry([hip, V(-0.5, 0.96, s * 0.4), knee, V(-0.55, 0.55, s * 0.47), ankle], 0.24, 0.065, { segs: 50, around: 12, rings: 5, ringAmp: 0.04, joint: 0.1 }), body);
        ball(legs, hip, 0.15, body); ball(legs, knee, 0.085, body); ball(legs, ankle, 0.05, body);
        for (const [off, k] of [[0, 1], [0.1, 0.85], [-0.1, 0.85]]) {
            const toe = [ankle.clone(), V(-0.78, 0.16, s * 0.42 + off * s), V(-0.55 + 0.1 * k, 0.07, s * 0.42 + off * 1.4 * s), V(-0.28 * k - 0.1, 0.04, s * 0.42 + off * 1.8 * s)];
            mesh(legs, limbGeometry(toe, 0.034, 0.014, { segs: 24, around: 8, joint: 0.1 }), body);
            claw(legs, toe[3], V(1, -0.1, 0), 0.1, 0.014, bone);
        }
        const heel = mesh(legs, new THREE.ConeGeometry(0.02, 0.12, 8), bone); heel.position.set(-0.98, 0.24, s * 0.42); heel.rotation.z = 0.9;
    }

    // --- tail with a blade, bent every frame
    const tailPart = part("tail", "Svans");
    tail = { group: tailPart, mesh: null, blade: null, N: 60 };
    tail.mesh = mesh(tailPart, new THREE.BufferGeometry(), body);
    tail.blade = mesh(tailPart, bladeGeometry(), bone);
    updateTail(0);

    // the whole animal is placed so it stands on the ground
    root.position.y = 0;
    root.userData.height = 2.1;
    return root;
}

function bladeGeometry() {
    const s = new THREE.Shape();
    s.moveTo(0, 0); s.quadraticCurveTo(0.06, 0.05, 0.62, 0); s.quadraticCurveTo(0.06, -0.05, 0, 0);
    const g = new THREE.ExtrudeGeometry(s, { depth: 0.022, bevelEnabled: true, bevelSize: 0.008, bevelThickness: 0.01, bevelSegments: 2, steps: 1 });
    g.translate(0, 0, -0.011);
    return g;
}
const tailCtl = [V(-0.85, 1.0, 0), V(-1.35, 0.8, 0), V(-1.95, 0.45, 0), V(-2.6, 0.32, 0), V(-3.2, 0.55, 0), V(-3.6, 1.0, 0)];
/** Re-bends the tail: a wave that grows towards the tip, and a whip when the tail strikes. */
function updateTail(time) {
    const pts = tailCtl.map((p, i) => {
        const k = i / (tailCtl.length - 1), amp = (reduced ? 0 : 1) * k * k;
        const whip = strike > 0 ? Math.sin(strike * Math.PI) : 0;
        return V(p.x + whip * k * 0.9, p.y + Math.sin(time * 1.3 + k * 3) * 0.07 * amp + whip * k * 1.1, p.z + Math.sin(time * 0.9 + k * 4) * 0.35 * amp * (1 - whip * 0.7));
    });
    const curve = curveOf(pts);
    const g = tubeGeometry(curve, t => { const r = 0.28 * Math.pow(1 - t, 1.3) + 0.014; return [r, r * 0.9]; }, { segs: tail.N, around: 12, rings: 22, ringAmp: 0.16 });
    tail.mesh.geometry.dispose();
    tail.mesh.geometry = g;
    const end = curve.getPointAt(1), dir = curve.getTangentAt(1);
    tail.blade.position.copy(end).addScaledVector(dir, -0.01);
    tail.blade.quaternion.setFromUnitVectors(V(1, 0, 0), dir);
}

// ---------- the other stages ----------
function buildEgg() {
    const root = new THREE.Group();
    const g = new THREE.Group(); g.userData.part = "egg"; g.userData.label = "Ägget"; parts.egg = g; root.add(g);
    const skin = matLeather();
    // the stem and the roots it grows from
    const prof = [[0.6, 0], [0.52, 0.12], [0.44, 0.45], [0.47, 0.8], [0.43, 1.05], [0.39, 1.2]].map(([r, y]) => new THREE.Vector2(r, y));
    const body = new THREE.LatheGeometry(prof, 32);
    mesh(g, body, skin);
    for (let i = 0; i < 7; i++) {
        const a = (i / 7) * TAU, d = V(Math.cos(a), 0, Math.sin(a));
        mesh(g, limbGeometry([d.clone().multiplyScalar(0.45), d.clone().multiplyScalar(0.8).add(V(0, 0.05, 0)), d.clone().multiplyScalar(1.15).add(V(0, 0.03, 0)), d.clone().multiplyScalar(1.45).add(V(0, 0.1, 0))], 0.13, 0.025, { segs: 24, around: 10, joint: 0 }), skin);
    }
    // the inside, with a facehugger waiting
    const glow = mesh(g, new THREE.SphereGeometry(0.28, 18, 14), matInside()); glow.position.y = 1.18;
    const waiting = buildFacehugger(); waiting.scale.setScalar(0.5); waiting.position.set(0, 1.12, 0); g.add(waiting);
    // four petals that open: sectors of a cap, each turning about the rim
    egg = { petals: [] };
    const R = 0.46, theta = 1.0;
    for (let k = 0; k < 4; k++) {
        const ang = k * Math.PI / 2 + Math.PI / 4;
        const geo = new THREE.SphereGeometry(R, 20, 12, k * Math.PI / 2 - 0.0, Math.PI / 2, 0, theta);
        geo.scale(1, 1.05, 1);
        const petal = new THREE.Mesh(geo, skin.clone()); petal.material.side = THREE.DoubleSide; petal.userData.orig = petal.material; petal.userData.baseEmissive = petal.material.emissive.clone();
        meshes.push(petal);
        const hinge = V(Math.sin(theta) * R * Math.sin(ang) * 0 + Math.cos(ang) * R * Math.sin(theta), 0, Math.sin(ang) * R * Math.sin(theta));
        hinge.y = Math.cos(theta) * R * 1.05;
        const pivot = new THREE.Group();
        pivot.position.copy(hinge).add(V(0, 0.95, 0));
        pivot.rotation.y = -ang;
        petal.rotation.y = 0;
        petal.position.copy(hinge).negate().applyAxisAngle(V(0, 1, 0), ang);
        petal.rotation.y = ang;
        pivot.add(petal); g.add(pivot);
        egg.petals.push(pivot);
    }
    root.userData.height = 1.8;
    return root;
}

function buildFacehugger() {
    const g = new THREE.Group();
    const skin = matSkin(), bone = matBone();
    const b = mesh(g, new THREE.SphereGeometry(0.3, 24, 16), skin); b.scale.set(1.15, 0.38, 0.8); b.position.y = 0.2;
    for (let i = 0; i < 8; i++) {
        const s = i < 4 ? 1 : -1, k = i % 4, a = -0.5 + k * 0.33;
        const root = V(Math.sin(a) * 0.3, 0.2, s * 0.17);
        const pts = [root, V(root.x + Math.sin(a) * 0.12, 0.3, s * 0.45), V(root.x + Math.sin(a) * 0.22, 0.16, s * 0.82), V(root.x + Math.sin(a) * 0.14, 0.04, s * 0.62)];
        mesh(g, limbGeometry(pts, 0.04, 0.012, { segs: 24, around: 8, joint: 0.2 }), skin);
        claw(g, pts[3], pts[3].clone().sub(pts[2]).normalize(), 0.05, 0.01, bone);
    }
    const tailPts = [V(-0.3, 0.2, 0), V(-0.65, 0.18, 0.1), V(-0.95, 0.1, -0.12), V(-1.1, 0.25, -0.02), V(-1.0, 0.4, 0.08)];
    mesh(g, limbGeometry(tailPts, 0.055, 0.016, { segs: 40, around: 8, rings: 12, ringAmp: 0.15, joint: 0 }), skin);
    g.position.y = 0.0;
    return g;
}
function buildFacehuggerStage() {
    const root = new THREE.Group();
    const g = new THREE.Group(); g.userData.part = "facehugger"; g.userData.label = "Facehugger"; parts.facehugger = g; root.add(g);
    const fh = buildFacehugger(); fh.scale.setScalar(1.4); g.add(fh);
    root.userData.height = 0.7;
    return root;
}

function buildBurster() {
    const root = new THREE.Group();
    const g = new THREE.Group(); g.userData.part = "burster"; g.userData.label = "Chestburster"; parts.burster = g; root.add(g);
    const skin = matSkin(), bone = matBone();
    skin.color.set(0x9c8670);
    const pts = [V(-1.5, 0.1, 0.1), V(-1.0, 0.16, -0.15), V(-0.4, 0.34, 0.1), V(0.2, 0.5, 0), V(0.7, 0.85, 0)];
    mesh(g, tubeGeometry(curveOf(pts), t => { const r = 0.012 + 0.085 * Math.pow(Math.min(1, t / 0.55), 0.7) * (1 - 0.35 * Math.max(0, (t - 0.85) / 0.15)); return [r, r * 0.92]; }, { segs: 60, around: 12, rings: 22, ringAmp: 0.07 }), skin);
    const headG = new THREE.Group(); headG.position.set(0.78, 0.9, 0); headG.rotation.z = 0.45; g.add(headG);
    const hd = mesh(headG, new THREE.SphereGeometry(0.12, 24, 16), skin); hd.scale.set(2.4, 0.85, 0.8); hd.position.x = 0.1;
    for (const s of [-1, 1]) for (let i = 0; i < 6; i++) {
        const t = mesh(headG, new THREE.ConeGeometry(0.008, 0.04, 6), bone);
        t.position.set(0.18 + i * 0.04, -0.07, s * 0.045); t.rotation.z = Math.PI;
    }
    for (const s of [-1, 1]) {
        const arm = [V(0.45, 0.62, s * 0.04), V(0.52, 0.5, s * 0.14), V(0.62, 0.42, s * 0.2)];
        mesh(g, limbGeometry(arm, 0.025, 0.012, { segs: 12, around: 6, joint: 0 }), skin);
    }
    root.userData.height = 1.2;
    return root;
}

// ---------- scene ----------
const STAGES = {
    adult: { build: buildAdult, target: V(-1.15, 1.0, 0), dist: 8.6, width: 7.4, yaw: -0.6 },
    egg: { build: buildEgg, target: V(0, 0.8, 0), dist: 4.2, width: 3.8, yaw: -0.4 },
    facehugger: { build: buildFacehuggerStage, target: V(0, 0.25, 0), dist: 3.3, width: 3.6, yaw: -0.5 },
    burster: { build: buildBurster, target: V(-0.4, 0.45, 0), dist: 4.2, width: 3.8, yaw: -0.5 },
};
// where the camera looks when a part is picked (target) and how close it goes
const FOCUS = {
    adult: { head: [V(1.5, 1.7, 0), 3.2], inner: [V(1.9, 1.6, 0), 2.4], dorsal: [V(-0.8, 1.95, 0), 4.2], ribs: [V(0.1, 1.25, 0), 3.6], arms: [V(0.85, 0.95, 0), 3.6], legs: [V(-0.6, 0.5, 0), 3.8], tail: [V(-2.6, 0.6, 0), 6], body: [V(-0.3, 1.25, 0), 5] },
};

/** How far back the camera must be for the whole animal to fit the width of the screen (a phone is narrow). */
function fitFor(name) {
    const hHalf = Math.atan(Math.tan(camera.fov * Math.PI / 360) * camera.aspect);
    return Math.max(STAGES[name].dist, (STAGES[name].width / 2) / Math.tan(hHalf));
}
/** Close-ups also have to back off on a narrow screen. */
const closeMul = () => clamp(0.95 / camera.aspect, 1, 1.8);

function setStage(name) {
    if (!STAGES[name] || !scene) return;
    if (stageRoot) { scene.remove(stageRoot); stageRoot.traverse(o => { o.geometry?.dispose?.(); }); }
    parts = {}; meshes = []; drool = []; tail = jaw = inner = chest = head = egg = null; selected = null; jawOpen = jawGoal = 0; innerT = 0; strike = 0; eggOpen = eggGoal = 0;
    stage = name;
    stageRoot = STAGES[name].build();
    scene.add(stageRoot);
    const s = STAGES[name];
    goalTarget.copy(s.target); goalDist = fitFor(name); goalYaw = null;
    yaw = s.yaw; pitch = 0.12;
    if (scan) applyScan();
    dotnet?.invokeMethodAsync("OnPartPicked", "");
}

function applyScan() {
    for (const m of meshes) {
        if (scan) { m.material = xrayMat; } else { m.material = m.userData.orig; }
    }
}

function highlight(id) {
    selected = id;
    for (const m of meshes) {
        const e = m.userData.orig?.emissive;
        if (!e) continue;
        let g = m, on = false;
        while (g) { if (g.userData?.part === id) { on = true; break; } g = g.parent; }
        e.copy(on ? new THREE.Color(0x0e4a2b) : m.userData.baseEmissive);
        m.userData.orig.emissiveIntensity = on ? 0.6 : (m.userData.orig.emissiveIntensity ?? 1);
    }
}

function focus(id) {
    if (!scene) return;
    highlight(id || null);
    const f = FOCUS[stage]?.[id];
    const s = STAGES[stage];
    if (f) { goalTarget.copy(f[0]); goalDist = f[1] * closeMul(); } else { goalTarget.copy(s.target); goalDist = fitFor(stage); }
    auto = false; resumeAt = performance.now() + 9000;
}

// ---------- animation ----------
function spawnAcid() {
    if (!dropGroup || !head) return;
    const pivot = parts.head.userData.pivot;
    const origin = V(0.5, -0.1, 0); pivot.localToWorld(origin);
    const mat = new THREE.MeshStandardMaterial({ color: 0x7dff5a, emissive: 0x45d020, emissiveIntensity: 1.4, roughness: 0.2 });
    for (let i = 0; i < 14; i++) {
        const m = new THREE.Mesh(new THREE.SphereGeometry(0.02 + Math.random() * 0.025, 8, 6), mat);
        m.position.copy(origin).add(V((Math.random() - 0.5) * 0.4, 0, (Math.random() - 0.5) * 0.12));
        dropGroup.add(m);
        drops.push({ m, vy: -0.2 - Math.random() * 0.5, vx: 0.2 + Math.random() * 0.5, vz: (Math.random() - 0.5) * 0.4, born: performance.now() + i * 90, puddle: 0 });
        m.visible = false;
    }
}
function stepDrops(dt, now) {
    for (let i = drops.length - 1; i >= 0; i--) {
        const d = drops[i];
        if (now < d.born) continue;
        d.m.visible = true;
        if (d.puddle === 0) {
            d.vy -= 5.2 * dt; d.m.position.x += d.vx * dt; d.m.position.z += d.vz * dt; d.m.position.y += d.vy * dt;
            if (d.m.position.y <= 0.02) { d.m.position.y = 0.012; d.m.scale.set(2.4, 0.15, 2.4); d.puddle = now; }
        } else {
            const age = (now - d.puddle) / 1000;
            d.m.scale.set(2.4 + age * 3, 0.15, 2.4 + age * 3);
            d.m.material = d.m.material.clone(); d.m.material.opacity = 1 - age / 2.2; d.m.material.transparent = true;
            if (age > 2.2) { dropGroup.remove(d.m); d.m.material.dispose(); drops.splice(i, 1); }
        }
    }
}

// ---------- atmosphere, sound and the motion tracker ----------
let mist = null, alarm = null, drool = [], flash = null, tracker = null, trackerOn = false, sweep = 0, blip = { a: 1, r: 0.6, lit: 0 };
let audio = null, soundOn = false, shake = 0, screechT = 0, lastPing = 0;

function softDot() {
    const c = document.createElement("canvas"); c.width = c.height = 64;
    const x = c.getContext("2d"), g = x.createRadialGradient(32, 32, 0, 32, 32, 32);
    g.addColorStop(0, "rgba(255,255,255,0.9)"); g.addColorStop(1, "rgba(255,255,255,0)");
    x.fillStyle = g; x.fillRect(0, 0, 64, 64);
    const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}

function buildAtmosphere() {
    // drifting mist and spores
    const n = 140, pos = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) { pos[i * 3] = (Math.random() - 0.5) * 14; pos[i * 3 + 1] = Math.random() * 4.5; pos[i * 3 + 2] = (Math.random() - 0.5) * 14; }
    const g = new THREE.BufferGeometry(); g.setAttribute("position", new THREE.BufferAttribute(pos, 3));
    mist = new THREE.Points(g, new THREE.PointsMaterial({ map: softDot(), size: 0.9, transparent: true, opacity: 0.12, depthWrite: false, color: 0x7fe0b0, blending: THREE.AdditiveBlending, sizeAttenuation: true }));
    scene.add(mist);
    // a red emergency light that pulses behind the creature
    alarm = new THREE.PointLight(0xff2a1a, 0, 14, 2); alarm.position.set(-3.5, 2.6, -3); scene.add(alarm);
    // a red flash for the screech, over the canvas
    flash = document.createElement("div");
    Object.assign(flash.style, { position: "absolute", inset: "0", pointerEvents: "none", background: "radial-gradient(circle at 50% 55%, rgba(255,40,30,.55), rgba(120,0,0,.0) 70%)", opacity: "0", mixBlendMode: "screen" });
    host.appendChild(flash);
}

function buildDrool(headPivot) {
    const m = new THREE.MeshPhysicalMaterial({ color: 0xcfe9dc, roughness: 0.05, metalness: 0, transmission: 0, transparent: true, opacity: 0.55, clearcoat: 1 });
    const geo = new THREE.CylinderGeometry(0.0045, 0.0035, 1, 6); geo.translate(0, -0.5, 0);
    for (let i = 0; i < 7; i++) {
        const s = new THREE.Mesh(geo, m); s.position.set(0.45 + i * 0.1, -0.095, (i % 2 ? 0.04 : -0.04)); s.visible = false; s.userData.k = Math.random() * 6;
        headPivot.add(s); drool.push(s);
    }
}

function updateDrool(time) {
    for (const s of drool) {
        const open = jawOpen;
        s.visible = open > 0.25;
        if (!s.visible) continue;
        const len = open * (0.1 + 0.07 * Math.sin(time * 1.4 + s.userData.k)) + 0.03;
        s.scale.set(1 - open * 0.3, len, 1 - open * 0.3);
    }
}

function ensureAudio() {
    if (audio) return audio;
    const AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return null;
    audio = new AC();
    return audio;
}
function noiseBuffer(ctx, secs) {
    const b = ctx.createBuffer(1, Math.floor(ctx.sampleRate * secs), ctx.sampleRate), d = b.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    return b;
}
function beep(freq = 1900, len = 0.07, vol = 0.12) {
    if (!soundOn) return; const ctx = ensureAudio(); if (!ctx) return;
    const o = ctx.createOscillator(), g = ctx.createGain(), t = ctx.currentTime;
    o.type = "sine"; o.frequency.value = freq;
    g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + 0.005); g.gain.exponentialRampToValueAtTime(0.0001, t + len);
    o.connect(g).connect(ctx.destination); o.start(t); o.stop(t + len + 0.02);
}
/** A hiss (breathy noise) and optionally a rasping scream made of detuned saws through a moving filter. */
function hiss(len = 0.9, vol = 0.18, scream = false) {
    if (!soundOn) return; const ctx = ensureAudio(); if (!ctx) return;
    const t = ctx.currentTime, src = ctx.createBufferSource(); src.buffer = noiseBuffer(ctx, len + 0.1);
    const bp = ctx.createBiquadFilter(); bp.type = "bandpass"; bp.frequency.setValueAtTime(3500, t); bp.frequency.exponentialRampToValueAtTime(scream ? 1400 : 6500, t + len); bp.Q.value = 0.9;
    const g = ctx.createGain(); g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + 0.05); g.gain.exponentialRampToValueAtTime(0.0001, t + len);
    src.connect(bp).connect(g).connect(ctx.destination); src.start(t); src.stop(t + len + 0.1);
    if (scream) {
        for (const f of [420, 433, 690]) {
            const o = ctx.createOscillator(), og = ctx.createGain(), lp = ctx.createBiquadFilter();
            o.type = "sawtooth"; o.frequency.setValueAtTime(f * 1.6, t); o.frequency.exponentialRampToValueAtTime(f * 0.7, t + len);
            lp.type = "lowpass"; lp.frequency.setValueAtTime(5000, t); lp.frequency.exponentialRampToValueAtTime(700, t + len);
            og.gain.setValueAtTime(0, t); og.gain.linearRampToValueAtTime(vol * 0.5, t + 0.04); og.gain.exponentialRampToValueAtTime(0.0001, t + len);
            o.connect(lp).connect(og).connect(ctx.destination); o.start(t); o.stop(t + len + 0.05);
        }
    }
}
function whoosh() { hiss(0.35, 0.12, false); }

// The tracker is a little round radar in the corner: the blip is the creature, the sweep speeds up as you zoom in.
function buildTracker() {
    tracker = document.createElement("canvas"); tracker.width = tracker.height = 200;
    Object.assign(tracker.style, { position: "absolute", left: "10px", bottom: "10px", width: "92px", height: "92px", borderRadius: "50%", pointerEvents: "none", opacity: "0", transition: "opacity .3s", boxShadow: "0 0 18px rgba(80,255,170,.25)" });
    host.appendChild(tracker);
}
function drawTracker(dt, time) {
    if (!tracker) return;
    tracker.style.opacity = trackerOn ? "1" : "0";
    if (!trackerOn) return;
    const closeness = clamp(1 - (dist - 1.6) / 12, 0.05, 1);
    const prev = sweep; sweep = (sweep + dt * (1.4 + closeness * 3.2)) % TAU;
    blip.a = (time * 0.35) % TAU; blip.r = clamp(0.18 + (1 - closeness) * 0.72 + Math.sin(time * 0.9) * 0.04, 0.12, 0.92);
    const swept = (sweep < prev) ? (blip.a >= prev || blip.a <= sweep) : (blip.a >= prev && blip.a <= sweep);
    if (swept) { blip.lit = 1; beep(1350 + closeness * 900, 0.09, 0.14); }
    blip.lit = Math.max(0, blip.lit - dt * 0.8);
    const x = tracker.getContext("2d"), S = 200, c = S / 2;
    x.clearRect(0, 0, S, S);
    x.fillStyle = "rgba(2,16,10,.82)"; x.beginPath(); x.arc(c, c, c - 2, 0, TAU); x.fill();
    x.strokeStyle = "rgba(90,255,170,.35)"; x.lineWidth = 2;
    for (const r of [0.33, 0.66, 1]) { x.beginPath(); x.arc(c, c, (c - 3) * r, 0, TAU); x.stroke(); }
    x.beginPath(); x.moveTo(c, 4); x.lineTo(c, S - 4); x.moveTo(4, c); x.lineTo(S - 4, c); x.stroke();
    // sweep wedge
    const grad = x.createConicGradient ? x.createConicGradient(sweep - 0.9, c, c) : null;
    if (grad) { grad.addColorStop(0, "rgba(90,255,170,0)"); grad.addColorStop(0.14, "rgba(90,255,170,.55)"); grad.addColorStop(0.15, "rgba(90,255,170,0)"); grad.addColorStop(1, "rgba(90,255,170,0)"); x.fillStyle = grad; x.beginPath(); x.arc(c, c, c - 3, 0, TAU); x.fill(); }
    x.strokeStyle = "rgba(160,255,210,.9)"; x.beginPath(); x.moveTo(c, c); x.lineTo(c + Math.cos(sweep - Math.PI / 2) * (c - 3), c + Math.sin(sweep - Math.PI / 2) * (c - 3)); x.stroke();
    // the blip
    const bx = c + Math.cos(blip.a - Math.PI / 2) * (c - 10) * blip.r, by = c + Math.sin(blip.a - Math.PI / 2) * (c - 10) * blip.r;
    x.fillStyle = `rgba(190,255,220,${0.15 + blip.lit * 0.85})`; x.beginPath(); x.arc(bx, by, 5 + blip.lit * 5, 0, TAU); x.fill();
    x.strokeStyle = "rgba(90,255,170,.9)"; x.lineWidth = 3; x.beginPath(); x.arc(c, c, c - 2, 0, TAU); x.stroke();
}

function updateFx(dt, time) {
    if (mist) {
        const p = mist.geometry.attributes.position;
        for (let i = 0; i < p.count; i++) {
            p.setX(i, p.getX(i) + Math.sin(time * 0.2 + i) * dt * 0.08);
            let y = p.getY(i) + dt * (0.05 + (i % 5) * 0.015); if (y > 4.5) y = 0; p.setY(i, y);
        }
        p.needsUpdate = true;
    }
    if (alarm) {
        // slow pulse with the odd flicker, stronger during the screech
        const base = (Math.sin(time * 2.2) * 0.5 + 0.5) * 2.2, flick = Math.random() < 0.02 ? 0 : 1;
        alarm.intensity = reduced ? 1 : (base + screechT * 14) * flick;
    }
    if (screechT > 0) screechT = Math.max(0, screechT - dt / 1.3);
    if (flash) flash.style.opacity = String(clamp(screechT * 1.1, 0, 1));
    shake = Math.max(0, shake - dt * 1.4);
    updateDrool(time);
    drawTracker(dt, time);
}

function frame(now) {
    raf = requestAnimationFrame(frame);
    if (!visible || document.hidden) { clock.getDelta(); return; }
    const dt = Math.min(0.05, clock.getDelta()), time = clock.elapsedTime;

    // camera
    if (!pointers.size) {
        yaw += vyaw; vyaw *= 0.94;
        if (auto && !reduced && Math.abs(vyaw) < 0.001) yaw += dt * 0.18;
        if (!auto && now > resumeAt && !selected) auto = true;
    }
    target.lerp(goalTarget, 1 - Math.pow(0.001, dt));
    dist = lerp(dist, goalDist, 1 - Math.pow(0.002, dt));
    const cp = Math.cos(pitch);
    camera.position.set(target.x + Math.sin(yaw) * cp * dist, target.y + Math.sin(pitch) * dist, target.z + Math.cos(yaw) * cp * dist);
    if (shake > 0 && !reduced) camera.position.add(V((Math.random() - 0.5) * shake * 0.12, (Math.random() - 0.5) * shake * 0.12, (Math.random() - 0.5) * shake * 0.12));
    camera.lookAt(target);

    // life in the model
    if (stage === "adult") {
        if (chest) { const b = reduced ? 0 : Math.sin(time * 1.6); chest.scale.set(1 + b * 0.008, 1 + b * 0.02, 1 + b * 0.012); }
        if (parts.head) {
            const pv = parts.head.userData.pivot;
            pv.rotation.y = reduced ? 0 : Math.sin(time * 0.5) * 0.12;
            pv.rotation.z = -0.1 + (reduced ? 0 : Math.sin(time * 0.8) * 0.015) + (screechT > 0 ? Math.sin(Math.min(1, screechT * 1.4) * Math.PI) * 0.22 : 0);
            pv.position.x = 0.95 + (screechT > 0 ? Math.sin(Math.min(1, screechT * 1.4) * Math.PI) * 0.16 : 0);
        }
        jawOpen = lerp(jawOpen, jawGoal, 1 - Math.pow(0.002, dt));
        jaw.rotation.z = -jawOpen * 0.38;
        innerT = lerp(innerT, jawGoal > 0.5 ? 1 : 0, 1 - Math.pow(jawGoal > 0.5 ? 0.0004 : 0.01, dt));
        inner.scale.setScalar(Math.max(0.001, innerT));
        inner.scale.x = Math.max(0.001, innerT * (1 + innerT * 1.6));
        if (strike > 0) strike = Math.max(0, strike - dt / 0.9);
        updateTail(time);
    }
    if (stage === "egg" && egg) {
        eggOpen = lerp(eggOpen, eggGoal, 1 - Math.pow(0.02, dt));
        egg.petals.forEach((p, k) => { p.rotation.z = -eggOpen * 1.15 + Math.sin(time * 2 + k) * 0.01 * eggOpen; });
    }
    if (stage === "facehugger" && parts.facehugger) parts.facehugger.rotation.y = 0;
    if (stage === "burster" && parts.burster) parts.burster.position.y = Math.sin(time * 2) * 0.01;
    stepDrops(dt, performance.now());
    updateFx(dt, time);

    // glow on the ground follows the selection
    if (ground) ground.rotation.z += dt * 0.05;
    renderer.render(scene, camera);
}

// ---------- input ----------
function pick(ev) {
    const r = renderer.domElement.getBoundingClientRect();
    const ndc = new THREE.Vector2(((ev.clientX - r.left) / r.width) * 2 - 1, -((ev.clientY - r.top) / r.height) * 2 + 1);
    const ray = new THREE.Raycaster(); ray.setFromCamera(ndc, camera);
    const hit = ray.intersectObjects(meshes, false)[0];
    if (!hit) return null;
    let o = hit.object;
    while (o && !o.userData.part) o = o.parent;
    return o?.userData.part ?? null;
}
function onDown(e) {
    renderer.domElement.setPointerCapture(e.pointerId);
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    down = { x: e.clientX, y: e.clientY, moved: false, t: performance.now() };
    if (pointers.size === 2) { const [a, b] = [...pointers.values()]; pinch = Math.hypot(a.x - b.x, a.y - b.y); }
    vyaw = 0; auto = false; resumeAt = performance.now() + 6000;
}
function onMove(e) {
    const p = pointers.get(e.pointerId);
    if (!p) { return; }
    const dx = e.clientX - p.x, dy = e.clientY - p.y;
    p.x = e.clientX; p.y = e.clientY;
    if (pointers.size === 2) {
        const [a, b] = [...pointers.values()], d = Math.hypot(a.x - b.x, a.y - b.y);
        if (pinch) goalDist = dist = clamp(dist * pinch / d, 1.6, 14);
        pinch = d; down && (down.moved = true);
        return;
    }
    if (down && Math.hypot(e.clientX - down.x, e.clientY - down.y) > 6) down.moved = true;
    yaw -= dx * 0.008; vyaw = -dx * 0.0008;
    pitch = clamp(pitch + dy * 0.006, -0.25, 1.2);
}
function onUp(e) {
    pointers.delete(e.pointerId);
    if (pointers.size < 2) pinch = 0;
    if (down && !down.moved && performance.now() - down.t < 500) {
        const id = pick(e);
        focus(id);
        dotnet?.invokeMethodAsync("OnPartPicked", id ?? "");
    }
    if (!pointers.size) down = null;
}
function onWheel(e) { e.preventDefault(); goalDist = clamp(goalDist * (1 + Math.sign(e.deltaY) * 0.1), 1.6, 14); auto = false; resumeAt = performance.now() + 6000; }
function onDbl() { focus(null); const s = STAGES[stage]; yaw = s.yaw; dotnet?.invokeMethodAsync("OnPartPicked", ""); }

function backdrop() {
    const c = document.createElement("canvas"); c.width = 4; c.height = 256;
    const x = c.getContext("2d"), g = x.createLinearGradient(0, 0, 0, 256);
    g.addColorStop(0, "#020504"); g.addColorStop(0.6, "#07110d"); g.addColorStop(1, "#0b1a13");
    x.fillStyle = g; x.fillRect(0, 0, 4, 256);
    const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}

export function init(element, dotnetRef) {
    dispose();
    host = element; dotnet = dotnetRef;
    renderer = new THREE.WebGLRenderer({ antialias: true, alpha: false, powerPreference: "high-performance" });
    renderer.setPixelRatio(Math.min(devicePixelRatio || 1, 2));
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.toneMapping = THREE.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.3;
    host.appendChild(renderer.domElement);
    Object.assign(renderer.domElement.style, { width: "100%", height: "100%", display: "block", touchAction: "none", cursor: "grab" });
    scene = new THREE.Scene();
    scene.background = backdrop();
    scene.fog = new THREE.FogExp2(0x06100c, 0.045);
    camera = new THREE.PerspectiveCamera(36, 1, 0.1, 80);
    clock = new THREE.Clock();
    host.style.position ||= "relative";

    const pm = new THREE.PMREMGenerator(renderer);
    env = pm.fromScene(new RoomEnvironment(), 0.04).texture; scene.environment = env; pm.dispose();
    scene.add(new THREE.HemisphereLight(0x6fa088, 0x0a0c0a, 0.35));
    const rim = new THREE.DirectionalLight(0x7affc4, 2.2); rim.position.set(-4, 3, -4); scene.add(rim);
    const key = new THREE.DirectionalLight(0xdfe9ff, 1.4); key.position.set(3, 5, 4); scene.add(key);
    const low = new THREE.PointLight(0x46ffa0, 1.2, 8, 2); low.position.set(2, 0.5, 2.5); scene.add(low);

    // the floor: dark metal with a ring and a few lines, like a deck
    ground = new THREE.Group();
    const pool = document.createElement("canvas"); pool.width = pool.height = 256;
    { const x = pool.getContext("2d"), g = x.createRadialGradient(128, 128, 4, 128, 128, 128); g.addColorStop(0, "#14281f"); g.addColorStop(0.55, "#09120f"); g.addColorStop(1, "#030504"); x.fillStyle = g; x.fillRect(0, 0, 256, 256); }
    const poolTex = new THREE.CanvasTexture(pool); poolTex.colorSpace = THREE.SRGBColorSpace;
    const disc = new THREE.Mesh(new THREE.CircleGeometry(9, 64), new THREE.MeshBasicMaterial({ map: poolTex, fog: true }));
    disc.rotation.x = -Math.PI / 2; disc.position.y = -0.002; scene.add(disc);
    for (const r of [2.2, 3.4, 5, 7]) {
        const ring = new THREE.Mesh(new THREE.RingGeometry(r, r + 0.012, 96), new THREE.MeshBasicMaterial({ color: 0x1c4a38, transparent: true, opacity: 0.55 }));
        ring.rotation.x = -Math.PI / 2; ring.position.y = 0.002; ground.add(ring);
    }
    for (let i = 0; i < 24; i++) {
        const ln = new THREE.Mesh(new THREE.PlaneGeometry(0.01, 7), new THREE.MeshBasicMaterial({ color: 0x143a2c, transparent: true, opacity: 0.4 }));
        ln.rotation.x = -Math.PI / 2; ln.rotation.z = (i / 24) * Math.PI * 2; ln.position.y = 0.002; ground.add(ln);
    }
    scene.add(ground);
    dropGroup = new THREE.Group(); scene.add(dropGroup);
    buildAtmosphere(); buildTracker();
    xrayMat = new THREE.MeshBasicMaterial({ color: 0x66ffb0, wireframe: true, transparent: true, opacity: 0.38, blending: THREE.AdditiveBlending, depthWrite: false });

    const el = renderer.domElement;
    el.addEventListener("pointerdown", onDown); el.addEventListener("pointermove", onMove);
    el.addEventListener("pointerup", onUp); el.addEventListener("pointercancel", onUp);
    el.addEventListener("wheel", onWheel, { passive: false }); el.addEventListener("dblclick", onDbl);
    ro = new ResizeObserver(() => resize()); ro.observe(host);
    io = new IntersectionObserver(es => { visible = es.some(x => x.isIntersecting); }); io.observe(host);
    resize();
    setStage("adult");
    target.copy(goalTarget); dist = goalDist;
    raf = requestAnimationFrame(frame);
}

function resize() {
    if (!host || !renderer) return;
    const w = Math.max(1, host.clientWidth), h = Math.max(1, host.clientHeight);
    renderer.setSize(w, h, false);
    camera.aspect = w / h; camera.updateProjectionMatrix();
    if (stageRoot && !selected) goalDist = fitFor(stage);
}

export function view(y, p) { yaw = y; pitch = p; vyaw = 0; auto = false; resumeAt = performance.now() + 60000; }
export function setStageName(name) { setStage(name); }
export function focusPart(id) { focus(id); }
export function setScan(on) { scan = !!on; applyScan(); }
export function setAuto(on) { auto = !!on; if (on) resumeAt = 0; }
export function act(name) {
    if (name === "jaw") { jawGoal = jawGoal > 0.5 ? 0 : 1; if (jawGoal) hiss(0.7, 0.12); }
    else if (name === "strike") { strike = 1; whoosh(); }
    else if (name === "acid") { jawGoal = 1; spawnAcid(); hiss(1.6, 0.14); setTimeout(() => { if (stage === "adult") jawGoal = 0; }, 2600); }
    else if (name === "screech") { jawGoal = 1; screechT = 1; shake = 1; hiss(1.3, 0.3, true); setTimeout(() => { if (stage === "adult") jawGoal = 0; }, 1900); }
    else if (name === "egg") eggGoal = eggGoal > 0.5 ? 0 : 1;
}

export function setTracker(on) { trackerOn = !!on; if (on) { sweep = 0; ensureAudio()?.resume?.(); } }
export function setSound(on) { soundOn = !!on; if (on) { ensureAudio()?.resume?.(); beep(1200, 0.08, 0.1); } }

export function dispose() {
    cancelAnimationFrame(raf); raf = 0;
    ro?.disconnect(); io?.disconnect(); ro = io = null;
    if (renderer) {
        const el = renderer.domElement;
        scene?.traverse(o => { o.geometry?.dispose?.(); const m = o.material; if (m) (Array.isArray(m) ? m : [m]).forEach(x => x.dispose?.()); });
        env?.dispose();
        renderer.dispose(); renderer.forceContextLoss?.();
        el.remove();
    }
    flash?.remove(); tracker?.remove(); audio?.close?.(); audio = null; flash = tracker = mist = alarm = null; drool = []; trackerOn = false; soundOn = false; shake = screechT = 0;
    renderer = scene = camera = stageRoot = env = tail = jaw = inner = chest = head = egg = ground = dropGroup = null;
    parts = {}; meshes = []; drops = []; pointers.clear(); host = dotnet = null; selected = null;
}
