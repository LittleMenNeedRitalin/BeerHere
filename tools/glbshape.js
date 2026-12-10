// Reads a .glb from the game into one shape: every mesh in the scene, with its place in the world, merged.
"use strict";
const fs = require("fs");

// ---- reading a .glb: every mesh in the scene, with the position of each in the world, merged into one shape ----
function readGlb(file) {
    const buf = fs.readFileSync(file);
    let off = 12, json = null, bin = null;
    while (off < buf.length) {
        const len = buf.readUInt32LE(off), type = buf.readUInt32LE(off + 4);
        const data = buf.subarray(off + 8, off + 8 + len);
        if (type === 0x4E4F534A) json = JSON.parse(data.toString("utf8")); else if (type === 0x004E4942) bin = data;
        off += 8 + len;
    }
    return { json, bin };
}

const SIZES = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4 };

function accessor({ json, bin }, index) {
    const acc = json.accessors[index], view = json.bufferViews[acc.bufferView], n = SIZES[acc.type];
    const comp = { 5126: [4, "readFloatLE"], 5125: [4, "readUInt32LE"], 5123: [2, "readUInt16LE"], 5121: [1, "readUInt8"], 5122: [2, "readInt16LE"], 5120: [1, "readInt8"] }[acc.componentType];
    const stride = view.byteStride || comp[0] * n, base = (view.byteOffset || 0) + (acc.byteOffset || 0);
    const out = new Float64Array(acc.count * n);
    for (let i = 0; i < acc.count; i++) for (let k = 0; k < n; k++) {
        let v = bin[comp[1]](base + i * stride + k * comp[0]);
        if (acc.normalized) v /= { 5121: 255, 5123: 65535, 5120: 127, 5122: 32767 }[acc.componentType];
        out[i * n + k] = v;
    }
    return out;
}

const identity = () => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
const mul = (a, b) => { const r = new Array(16).fill(0); for (let c = 0; c < 4; c++) for (let rr = 0; rr < 4; rr++) for (let k = 0; k < 4; k++) r[c * 4 + rr] += a[k * 4 + rr] * b[c * 4 + k]; return r; };
function nodeMatrix(node) {
    if (node.matrix) return node.matrix;
    const [x, y, z, w] = node.rotation ?? [0, 0, 0, 1], [sx, sy, sz] = node.scale ?? [1, 1, 1], [tx, ty, tz] = node.translation ?? [0, 0, 0];
    return [
        (1 - 2 * (y * y + z * z)) * sx, 2 * (x * y + z * w) * sx, 2 * (x * z - y * w) * sx, 0,
        2 * (x * y - z * w) * sy, (1 - 2 * (x * x + z * z)) * sy, 2 * (y * z + x * w) * sy, 0,
        2 * (x * z + y * w) * sz, 2 * (y * z - x * w) * sz, (1 - 2 * (x * x + y * y)) * sz, 0,
        tx, ty, tz, 1,
    ];
}

function readShape(glb, keep = () => true) {
    const { json } = glb;
    const positions = [], normals = [], uvs = [], triangles = [];
    const visit = (index, parent) => {
        const node = json.nodes[index], world = mul(parent, nodeMatrix(node));
        if (node.mesh !== undefined && keep(json.meshes[node.mesh].name ?? node.name ?? "")) {
            // a skinned mesh is already in the pose of the skeleton, so its node position does not count
            const m = node.skin !== undefined ? identity() : world;
            for (const prim of json.meshes[node.mesh].primitives) {
                if (prim.mode !== undefined && prim.mode !== 4) continue;
                const pos = accessor(glb, prim.attributes.POSITION), nor = prim.attributes.NORMAL !== undefined ? accessor(glb, prim.attributes.NORMAL) : null;
                const uv = prim.attributes.TEXCOORD_0 !== undefined ? accessor(glb, prim.attributes.TEXCOORD_0) : null;
                const base = positions.length / 3, count = pos.length / 3;
                for (let i = 0; i < count; i++) {
                    const x = pos[i * 3], y = pos[i * 3 + 1], z = pos[i * 3 + 2];
                    positions.push(m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]);
                    const nx = nor ? nor[i * 3] : 0, ny = nor ? nor[i * 3 + 1] : 1, nz = nor ? nor[i * 3 + 2] : 0;
                    normals.push(m[0] * nx + m[4] * ny + m[8] * nz, m[1] * nx + m[5] * ny + m[9] * nz, m[2] * nx + m[6] * ny + m[10] * nz);
                    uvs.push(uv ? uv[i * 2] : 0, uv ? uv[i * 2 + 1] : 0);
                }
                const idx = prim.indices !== undefined ? accessor(glb, prim.indices) : Array.from({ length: count }, (_, i) => i);
                for (const i of idx) triangles.push(base + i);
            }
        }
        for (const child of node.children ?? []) visit(child, world);
    };
    for (const root of json.scenes[json.scene ?? 0].nodes) visit(root, identity());
    return { positions: Float32Array.from(positions), normals: Float32Array.from(normals), uvs: Float32Array.from(uvs), triangles: Uint32Array.from(triangles), corners: positions.length / 3 };
}

/** The loose pieces of a mesh (parts that share no vertex position), each with its triangle count and box, and a way to find the piece of a vertex. */
function piecesOf(mesh) {
    const n = mesh.corners, key = i => Math.round(mesh.positions[i * 3] * 2e4) + "," + Math.round(mesh.positions[i * 3 + 1] * 2e4) + "," + Math.round(mesh.positions[i * 3 + 2] * 2e4);
    const root = new Int32Array(n).map((_, i) => i), seen = new Map();
    const find = i => { while (root[i] !== i) { root[i] = root[root[i]]; i = root[i]; } return i; };
    const join = (a, b) => { a = find(a); b = find(b); if (a !== b) root[a] = b; };
    for (let i = 0; i < n; i++) { const k = key(i); if (seen.has(k)) join(i, seen.get(k)); else seen.set(k, i); }
    const t = mesh.triangles;
    for (let i = 0; i + 2 < t.length; i += 3) { join(t[i], t[i + 1]); join(t[i], t[i + 2]); }

    const pieces = new Map();
    for (let i = 0; i + 2 < t.length; i += 3) {
        const r = find(t[i]);
        let c = pieces.get(r); if (!c) pieces.set(r, c = { tris: 0, min: [1e9, 1e9, 1e9], max: [-1e9, -1e9, -1e9] });
        c.tris++;
        for (let k = 0; k < 3; k++) for (let a = 0; a < 3; a++) { const v = mesh.positions[t[i + k] * 3 + a]; c.min[a] = Math.min(c.min[a], v); c.max[a] = Math.max(c.max[a], v); }
    }
    return { find, pieces };
}

/** A new mesh with only the triangles of the pieces that <paramref name="keep"/> says yes to (by the root of the piece). */
function keepPieces(mesh, find, keep) {
    const t = mesh.triangles, kept = [];
    for (let i = 0; i + 2 < t.length; i += 3) if (keep(find(t[i]))) kept.push(t[i], t[i + 1], t[i + 2]);
    const map = new Int32Array(mesh.corners).fill(-1), order = [];
    for (const v of kept) if (map[v] < 0) { map[v] = order.length; order.push(v); }
    const out = { positions: new Float32Array(order.length * 3), normals: new Float32Array(order.length * 3), uvs: new Float32Array(order.length * 2), triangles: Uint32Array.from(kept, v => map[v]), corners: order.length };
    order.forEach((v, j) => { for (let a = 0; a < 3; a++) { out.positions[j * 3 + a] = mesh.positions[v * 3 + a]; out.normals[j * 3 + a] = mesh.normals[v * 3 + a]; } out.uvs[j * 2] = mesh.uvs[v * 2]; out.uvs[j * 2 + 1] = mesh.uvs[v * 2 + 1]; });
    return out;
}

/**
 * Removes small loose pieces that float away from the gun (spent shells, a cylinder lying beside a revolver). The body is the biggest piece
 * and every piece that touches it (a magazine or a grip sits against it, a rail on a rail), grown until nothing more joins. What is left outside
 * is dropped when it is small.
 */
function dropLoosePieces(mesh) {
    const { find, pieces } = piecesOf(mesh);
    if (pieces.size < 2) return mesh;
    const list = [...pieces.entries()], total = list.reduce((a, [, c]) => a + c.tris, 0);
    const first = list.reduce((a, b) => (b[1].tris > a[1].tris ? b : a));
    const body = { min: [...first[1].min], max: [...first[1].max] }, inBody = new Set([first[0]]);
    const size = () => Math.max(...[0, 1, 2].map(a => body.max[a] - body.min[a]));
    for (let grew = true; grew;) {
        grew = false;
        const reach = size() * 0.02;
        for (const [r, c] of list) {
            if (inBody.has(r)) continue;
            if ([0, 1, 2].some(a => c.min[a] - body.max[a] > reach || body.min[a] - c.max[a] > reach)) continue;   // a clear gap: not part of the body
            inBody.add(r); grew = true;
            for (let a = 0; a < 3; a++) { body.min[a] = Math.min(body.min[a], c.min[a]); body.max[a] = Math.max(body.max[a], c.max[a]); }
        }
    }
    const gone = new Set(list.filter(([r, c]) => !inBody.has(r) && c.tris < total * 0.08).map(([r]) => r));
    return gone.size === 0 ? mesh : keepPieces(mesh, find, r => !gone.has(r));
}

/** Of a pair of the same thing side by side (the two pistols of the Dual Berettas), keeps the one on the low side of the long axis. */
function keepOneOfPair(mesh) {
    const { find, pieces } = piecesOf(mesh);
    const all = { min: [1e9, 1e9, 1e9], max: [-1e9, -1e9, -1e9] };
    for (const c of pieces.values()) for (let a = 0; a < 3; a++) { all.min[a] = Math.min(all.min[a], c.min[a]); all.max[a] = Math.max(all.max[a], c.max[a]); }
    const axis = [0, 1, 2].reduce((best, a) => (all.max[a] - all.min[a] > all.max[best] - all.min[best] ? a : best), 0);
    const cut = (all.min[axis] + all.max[axis]) / 2;
    return keepPieces(mesh, find, r => (pieces.get(r).min[axis] + pieces.get(r).max[axis]) / 2 < cut);
}

module.exports = { readGlb, readShape, dropLoosePieces, keepOneOfPair };
