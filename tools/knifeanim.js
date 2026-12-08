// Puts the game's own knife animations (inspect, draw, idle) onto a knife exported from the game.
//
// The animations come from tools/Cs2Models --animations as JSON: where the knife is in front of the camera at each moment (the "knife" track), and how
// its own parts move (handles, blade). Here they become glTF animations on the skinned knife:
//   - a new outer node "view" carries the knife's place in front of the camera,
//   - the joints of the knife carry the movement of its parts.
// Source is Z-up and measured in inches. The exported knife carries the turn to glTF's Y-up in its first joint, so the animation is turned the same way.
"use strict";

const INCH = 0.0254;
// the turn the game's knife joint carries: Z up becomes Y up (as found in the exported knife)
const RC = [-0.5, -0.5, -0.5, 0.5];

// ---- poses: a position and a turn, which is all a knife needs ----
const qmul = (a, b) => [
    a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
    a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
    a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
    a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
];
const qconj = q => [-q[0], -q[1], -q[2], q[3]];
const qrot = (q, v) => { const r = qmul(qmul(q, [v[0], v[1], v[2], 0]), qconj(q)); return [r[0], r[1], r[2]]; };
const qnorm = q => { const l = Math.hypot(q[0], q[1], q[2], q[3]) || 1; return q.map(x => x / l); };

const compose = (a, b) => ({ t: qrot(a.q, b.t).map((x, i) => x + a.t[i]), q: qnorm(qmul(a.q, b.q)) });   // a after b
const inverse = a => { const q = qconj(a.q); return { t: qrot(q, a.t).map(x => -x), q }; };
const fromArray = p => ({ t: [p[0], p[1], p[2]], q: qnorm([p[3], p[4], p[5], p[6]]) });

/** A pose in the game's space (inches, Z up) as it is in glTF (metres, Y up): turned by the knife's own turn, which also turns its movements. */
const toGltf = p => ({ t: qrot(RC, p.t).map(x => x * INCH), q: qnorm(qmul(qmul(RC, p.q), qconj(RC))) });

// ---- reading and writing a .glb ----
function readGlb(file) {
    const buf = require("fs").readFileSync(file);
    let off = 12, json = null, bin = null;
    while (off < buf.length) {
        const len = buf.readUInt32LE(off), type = buf.readUInt32LE(off + 4);
        const data = buf.subarray(off + 8, off + 8 + len);
        if (type === 0x4E4F534A) json = JSON.parse(data.toString("utf8")); else if (type === 0x004E4942) bin = Buffer.from(data);
        off += 8 + len;
    }
    return { json, bin };
}

function writeGlb(json, bin) {
    const pad = (b, fill = 0) => Buffer.concat([b, Buffer.alloc((4 - b.length % 4) % 4, fill)]);
    json.buffers = [{ byteLength: pad(bin).length }];
    const j = pad(Buffer.from(JSON.stringify(json)), 0x20), b = pad(bin);
    const head = Buffer.alloc(12); head.writeUInt32LE(0x46546C67, 0); head.writeUInt32LE(2, 4); head.writeUInt32LE(12 + 8 + j.length + 8 + b.length, 8);
    const jh = Buffer.alloc(8); jh.writeUInt32LE(j.length, 0); jh.writeUInt32LE(0x4E4F534A, 4);
    const bh = Buffer.alloc(8); bh.writeUInt32LE(b.length, 0); bh.writeUInt32LE(0x004E4942, 4);
    return Buffer.concat([head, jh, j, bh, b]);
}

/**
 * Throws away what the scene does not use (the heavier copy of a body, the game's own reload and shoot animations) and packs the rest, so the file
 * only holds what is shown. The accessors, buffer views and meshes that are left are numbered again.
 */
function compact(json, bin) {
    const reachable = new Set();
    const visit = i => { if (reachable.has(i)) return; reachable.add(i); (json.nodes[i].children ?? []).forEach(visit); };
    json.scenes[json.scene ?? 0].nodes.forEach(visit);

    const usedMeshes = [...new Set([...reachable].map(i => json.nodes[i].mesh).filter(m => m !== undefined))];
    const usedSkins = [...new Set([...reachable].map(i => json.nodes[i].skin).filter(k => k !== undefined))];
    json.nodes.forEach((n, i) => { if (!reachable.has(i)) { delete n.mesh; delete n.skin; } });

    const meshMap = new Map(usedMeshes.map((m, k) => [m, k])), skinMap = new Map(usedSkins.map((m, k) => [m, k]));
    json.nodes.forEach(n => { if (n.mesh !== undefined) n.mesh = meshMap.get(n.mesh); if (n.skin !== undefined) n.skin = skinMap.get(n.skin); });
    json.meshes = usedMeshes.map(m => json.meshes[m]);
    json.skins = usedSkins.map(k => json.skins[k]);

    // the accessors in use
    const accessors = new Map();
    const use = i => { if (i === undefined) return undefined; if (!accessors.has(i)) accessors.set(i, accessors.size); return accessors.get(i); };
    for (const mesh of json.meshes) for (const prim of mesh.primitives) {
        for (const k of Object.keys(prim.attributes)) prim.attributes[k] = use(prim.attributes[k]);
        if (prim.indices !== undefined) prim.indices = use(prim.indices);
    }
    for (const skin of json.skins) if (skin.inverseBindMatrices !== undefined) skin.inverseBindMatrices = use(skin.inverseBindMatrices);
    for (const anim of json.animations ?? []) for (const smp of anim.samplers) { smp.input = use(smp.input); smp.output = use(smp.output); }

    // the buffer views those accessors sit in, copied one after the other
    const oldAccessors = json.accessors, oldViews = json.bufferViews;
    const views = new Map(), chunks = [];
    let length = 0;
    const newAccessors = [];
    for (const [oldIndex, newIndex] of accessors) {
        const acc = { ...oldAccessors[oldIndex] };
        if (!views.has(acc.bufferView)) {
            const v = oldViews[acc.bufferView];
            const pad = (4 - length % 4) % 4;
            if (pad) { chunks.push(Buffer.alloc(pad)); length += pad; }
            chunks.push(bin.subarray(v.byteOffset ?? 0, (v.byteOffset ?? 0) + v.byteLength));
            views.set(acc.bufferView, { ...v, byteOffset: length });
            length += v.byteLength;
        }
        newAccessors[newIndex] = acc;
    }
    const order = [...views.keys()];
    const viewIndex = new Map(order.map((old, k) => [old, k]));
    json.bufferViews = order.map(old => views.get(old));
    newAccessors.forEach(a => { a.bufferView = viewIndex.get(a.bufferView); });
    json.accessors = newAccessors;
    return Buffer.concat(chunks);
}

const nodePose = n => ({ t: n.translation ?? [0, 0, 0], q: n.rotation ?? [0, 0, 0, 1] });

/** The knife with the animations on it. Returns null if the knife has no skeleton to animate. */
function addAnimations(glbFile, anim, options = {}) {
    const { json, bin } = readGlb(glbFile);
    if (!json.skins?.length) return null;
    // a model can come with a heavier copy of its body: it is left out of the scene
    if (options.drop) json.scenes[json.scene ?? 0].nodes = json.scenes[json.scene ?? 0].nodes.filter(i => !(json.nodes[i].mesh !== undefined && options.drop(json.meshes[json.nodes[i].mesh].name ?? json.nodes[i].name ?? "")));
    const byName = new Map(json.nodes.map((n, i) => [n.name, i]));
    const parentOf = new Map();
    json.nodes.forEach((n, i) => (n.children ?? []).forEach(c => parentOf.set(c, i)));

    // the resting position of every node in the exported knife
    const restWorld = new Map();
    const world = i => {
        if (restWorld.has(i)) return restWorld.get(i);
        const local = nodePose(json.nodes[i]);
        const w = parentOf.has(i) ? compose(world(parentOf.get(i)), local) : local;
        restWorld.set(i, w);
        return w;
    };
    json.nodes.forEach((_, i) => world(i));

    const chunks = [bin];
    let length = bin.length;
    const addData = (floats) => {
        const data = Buffer.from(new Float32Array(floats).buffer);
        const pad = (4 - length % 4) % 4;
        if (pad) { chunks.push(Buffer.alloc(pad)); length += pad; }
        chunks.push(data);
        const view = json.bufferViews.push({ buffer: 0, byteOffset: length, byteLength: data.length }) - 1;
        length += data.length;
        return view;
    };
    const accessor = (floats, type, count, min, max) => {
        const view = addData(floats);
        const a = { bufferView: view, componentType: 5126, count, type };
        if (min) { a.min = min; a.max = max; }
        return json.accessors.push(a) - 1;
    };

    // the knife's place in front of the camera hangs on a new outer node
    const roots = json.scenes[json.scene ?? 0].nodes.filter(i => json.nodes[i].mesh === undefined);
    const view = json.nodes.push({ name: "view", children: roots }) - 1;
    json.scenes[json.scene ?? 0].nodes = [view, ...json.scenes[json.scene ?? 0].nodes.filter(i => !roots.includes(i))];

    json.animations = [];
    for (const clip of anim.clips) {
        const n = clip.frames, times = Array.from({ length: n }, (_, f) => f / clip.fps);
        const timeAccessor = accessor(times, "SCALAR", n, [0], [times[n - 1]]);
        const samplers = [], channels = [];
        const track = (node, poses) => {
            const t = poses.flatMap(p => p.t), q = poses.flatMap(p => p.q);
            for (const [path, floats, type] of [["translation", t, "VEC3"], ["rotation", q, "VEC4"]]) {
                samplers.push({ input: timeAccessor, output: accessor(floats, type, n), interpolation: "LINEAR" });
                channels.push({ sampler: samplers.length - 1, target: { node, path } });
            }
        };

        track(view, clip.knife.map(p => toGltf(fromArray(p))));

        if (clip.parts) {
            const { names, parents, rest, frames } = clip.parts;
            // where each part of the game's own skeleton rests, in the game's space
            const restPose = rest.map(r => ({ t: [r[0], r[1], r[2]], q: qnorm([r[4], r[5], r[6], r[3]]) }));   // the resting rotations are written with w first
            const restWorldNm = [];
            for (let b = 0; b < names.length; b++) restWorldNm[b] = parents[b] >= 0 ? compose(restWorldNm[parents[b]], restPose[b]) : restPose[b];

            const joints = names.map(name => byName.get(name));
            // how far each part has moved from its rest, then applied to the part of the exported knife that has the same name
            const worlds = Array.from({ length: n }, (_, f) => {
                const nm = [];
                for (let b = 0; b < names.length; b++) {
                    const local = fromArray(frames[f][b]);
                    nm[b] = parents[b] >= 0 ? compose(nm[parents[b]], local) : local;
                }
                const out = new Map();
                names.forEach((name, b) => {
                    const j = joints[b];
                    if (j === undefined) return;
                    const delta = toGltf(compose(nm[b], inverse(restWorldNm[b])));
                    out.set(j, compose(delta, restWorld.get(j)));
                });
                return out;
            });
            for (const j of new Set(joints.filter(x => x !== undefined))) {
                const poses = worlds.map(w => {
                    const mine = w.get(j), parent = parentOf.get(j);
                    const parentWorld = parent === undefined ? null : (w.get(parent) ?? restWorld.get(parent));
                    return parentWorld ? compose(inverse(parentWorld), mine) : mine;
                });
                track(j, poses);
            }
        }
        json.animations.push({ name: clip.name, samplers, channels });
    }
    return writeGlb(json, compact(json, Buffer.concat(chunks)));
}

module.exports = { addAnimations };
