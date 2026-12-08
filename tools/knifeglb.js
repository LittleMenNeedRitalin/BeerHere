// Shape helpers shared by the knife exporter: turn a knife so the blade points up, and write it as a .glb.
"use strict";

/** The principal axes of the points (the long axis first), by the Jacobi method on the covariance matrix. */
function principalAxes(positions) {
    const n = positions.length / 3;
    const mean = [0, 0, 0];
    for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) mean[k] += positions[i * 3 + k] / n;
    const c = [[0, 0, 0], [0, 0, 0], [0, 0, 0]];
    for (let i = 0; i < n; i++) {
        const d = [positions[i * 3] - mean[0], positions[i * 3 + 1] - mean[1], positions[i * 3 + 2] - mean[2]];
        for (let r = 0; r < 3; r++) for (let q = 0; q < 3; q++) c[r][q] += d[r] * d[q] / n;
    }
    let v = [[1, 0, 0], [0, 1, 0], [0, 0, 1]];
    for (let sweep = 0; sweep < 30; sweep++) {
        for (const [p, q] of [[0, 1], [0, 2], [1, 2]]) {
            if (Math.abs(c[p][q]) < 1e-12) continue;
            const theta = (c[q][q] - c[p][p]) / (2 * c[p][q]);
            const t = Math.sign(theta || 1) / (Math.abs(theta) + Math.sqrt(theta * theta + 1));
            const cs = 1 / Math.sqrt(t * t + 1), sn = t * cs;
            for (let k = 0; k < 3; k++) { const a = c[k][p], b = c[k][q]; c[k][p] = cs * a - sn * b; c[k][q] = sn * a + cs * b; }
            for (let k = 0; k < 3; k++) { const a = c[p][k], b = c[q][k]; c[p][k] = cs * a - sn * b; c[q][k] = sn * a + cs * b; }
            for (let k = 0; k < 3; k++) { const a = v[k][p], b = v[k][q]; v[k][p] = cs * a - sn * b; v[k][q] = sn * a + cs * b; }
        }
    }
    const vals = [c[0][0], c[1][1], c[2][2]], order = [0, 1, 2].sort((a, b) => vals[b] - vals[a]);
    return { axes: order.map(o => [v[0][o], v[1][o], v[2][o]]), mean };
}

/** Turns the mesh so the long axis is Y (tip up), the thin direction is Z (towards the camera), centred and one unit long. */
function orient(mesh, options = {}) {
    const { axes, mean } = principalAxes(mesh.positions);
    let [up, side, thin] = axes;
    const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    const n = mesh.positions.length / 3;

    // the blade is the thinner end (a handle is always thicker than a blade): that end goes up
    const along = new Float32Array(n);
    let lo = 1e9, hi = -1e9;
    for (let i = 0; i < n; i++) {
        const d = [mesh.positions[i * 3] - mean[0], mesh.positions[i * 3 + 1] - mean[1], mesh.positions[i * 3 + 2] - mean[2]];
        along[i] = dot(d, up); lo = Math.min(lo, along[i]); hi = Math.max(hi, along[i]);
    }
    const width = (from, to) => {
        let sum = 0, count = 0;
        for (let i = 0; i < n; i++) if (along[i] >= from && along[i] <= to) {
            const d = [mesh.positions[i * 3] - mean[0], mesh.positions[i * 3 + 1] - mean[1], mesh.positions[i * 3 + 2] - mean[2]];
            sum += Math.abs(dot(d, thin)); count++;
        }
        return count ? sum / count : 0;
    };
    const span = hi - lo;
    if (width(lo, lo + span * 0.25) < width(hi - span * 0.25, hi)) up = up.map(x => -x);   // the thin end must be on top

    side = cross(up, thin);                // keep it right-handed
    thin = cross(side, up);
    const scale = 1 / Math.max(span, 1e-6);

    const rot = (p) => { const d = [p[0] - mean[0], p[1] - mean[1], p[2] - mean[2]]; return [dot(d, side) * scale, dot(d, up) * scale, dot(d, thin) * scale]; };
    const rotDir = (p) => [dot(p, side), dot(p, up), dot(p, thin)];

    for (let i = 0; i < n; i++) {
        mesh.positions.set(rot([mesh.positions[i * 3], mesh.positions[i * 3 + 1], mesh.positions[i * 3 + 2]]), i * 3);
        mesh.normals.set(rotDir([mesh.normals[i * 3], mesh.normals[i * 3 + 1], mesh.normals[i * 3 + 2]]), i * 3);
    }
    // centre the box (the mean is not the middle of the box)
    const min = [1e9, 1e9, 1e9], max = [-1e9, -1e9, -1e9];
    for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) { min[k] = Math.min(min[k], mesh.positions[i * 3 + k]); max[k] = Math.max(max[k], mesh.positions[i * 3 + k]); }
    const mid = min.map((m, k) => (m + max[k]) / 2);
    for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) mesh.positions[i * 3 + k] -= mid[k];
    let bounds = { min: min.map((m, k) => m - mid[k]), max: max.map((m, k) => m - mid[k]) };

    if (options.horizontal) {
        // a gun lies on its side: the thin end (the muzzle) to the left, and the grip and magazine down
        const turn = f => { for (let i = 0; i < n; i++) for (const arr of [mesh.positions, mesh.normals]) { const [x, y, z] = [arr[i * 3], arr[i * 3 + 1], arr[i * 3 + 2]]; arr.set(f(x, y, z), i * 3); } };
        turn((x, y, z) => [-y, x, z]);
        // a short, square gun (a pistol) has no clear long axis, so the principal axes can leave it tilted: turn the side view until its box is smallest
        let ex0 = 1e9, ex1 = -1e9, ey0 = 1e9, ey1 = -1e9;
        for (let i = 0; i < n; i++) { const x = mesh.positions[i * 3], y = mesh.positions[i * 3 + 1]; ex0 = Math.min(ex0, x); ex1 = Math.max(ex1, x); ey0 = Math.min(ey0, y); ey1 = Math.max(ey1, y); }
        const squat = (ex1 - ex0) / Math.max(ey1 - ey0, 1e-6) < 2.3;   // a long gun already has a clear direction
        let bestDeg = 0, bestArea = 1e18;
        for (let deg = squat ? -80 : 0; deg <= (squat ? 80 : 0); deg++) {
            const c = Math.cos(deg * Math.PI / 180), sn = Math.sin(deg * Math.PI / 180);
            let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            for (let i = 0; i < n; i += 3) { const x = mesh.positions[i * 3], y = mesh.positions[i * 3 + 1]; const u = x * c - y * sn, v = x * sn + y * c; x0 = Math.min(x0, u); x1 = Math.max(x1, u); y0 = Math.min(y0, v); y1 = Math.max(y1, v); }
            const area = (x1 - x0) * (y1 - y0);
            if (area < bestArea - 1e-9) { bestArea = area; bestDeg = deg; }
        }
        if (bestDeg !== 0) { const c = Math.cos(bestDeg * Math.PI / 180), sn = Math.sin(bestDeg * Math.PI / 180); turn((x, y, z) => [x * c - y * sn, x * sn + y * c, z]); }
        let sum = 0, lo2 = 1e9, hi2 = -1e9;
        for (let i = 0; i < n; i++) { const y = mesh.positions[i * 3 + 1]; sum += y; lo2 = Math.min(lo2, y); hi2 = Math.max(hi2, y); }
        if (sum / n < (lo2 + hi2) / 2) turn((x, y, z) => [x, -y, -z]);   // the body sits above the middle of the box, since the magazine and grip hang down from it
        const min2 = [1e9, 1e9, 1e9], max2 = [-1e9, -1e9, -1e9];
        for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) { min2[k] = Math.min(min2[k], mesh.positions[i * 3 + k]); max2[k] = Math.max(max2[k], mesh.positions[i * 3 + k]); }
        const mid2 = min2.map((m, k) => (m + max2[k]) / 2);
        for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) mesh.positions[i * 3 + k] -= mid2[k];
        bounds = { min: min2.map((m, k) => m - mid2[k]), max: max2.map((m, k) => m - mid2[k]) };
    }
    return bounds;
}

function toGlb(mesh, bounds, name) {
    const pad = (b) => Buffer.concat([b, Buffer.alloc((4 - b.length % 4) % 4)]);
    const parts = [
        Buffer.from(mesh.positions.buffer, mesh.positions.byteOffset, mesh.positions.byteLength),
        Buffer.from(mesh.normals.buffer, mesh.normals.byteOffset, mesh.normals.byteLength),
        Buffer.from(mesh.uvs.buffer, mesh.uvs.byteOffset, mesh.uvs.byteLength),
        Buffer.from(mesh.triangles.buffer, mesh.triangles.byteOffset, mesh.triangles.byteLength),
    ];
    let off = 0;
    const views = parts.map(b => { const v = { buffer: 0, byteOffset: off, byteLength: b.length }; off += pad(b).length; return v; });
    const bin = Buffer.concat(parts.map(pad));
    const json = {
        asset: { version: "2.0", generator: "tools/dmx2glb.js" }, scene: 0, scenes: [{ nodes: [0] }], nodes: [{ mesh: 0, name }],
        meshes: [{ name, primitives: [{ attributes: { POSITION: 0, NORMAL: 1, TEXCOORD_0: 2 }, indices: 3, material: 0 }] }],
        materials: [{ name: "steel", pbrMetallicRoughness: { baseColorFactor: [0.78, 0.8, 0.85, 1], metallicFactor: 0.9, roughnessFactor: 0.35 }, doubleSided: true }],
        buffers: [{ byteLength: bin.length }],
        bufferViews: [{ ...views[0], target: 34962 }, { ...views[1], target: 34962 }, { ...views[2], target: 34962 }, { ...views[3], target: 34963 }],
        accessors: [
            { bufferView: 0, componentType: 5126, count: mesh.corners, type: "VEC3", min: bounds.min, max: bounds.max },
            { bufferView: 1, componentType: 5126, count: mesh.corners, type: "VEC3" },
            { bufferView: 2, componentType: 5126, count: mesh.corners, type: "VEC2" },
            { bufferView: 3, componentType: 5125, count: mesh.triangles.length, type: "SCALAR" },
        ],
    };
    let j = Buffer.from(JSON.stringify(json)); j = Buffer.concat([j, Buffer.alloc((4 - j.length % 4) % 4, 0x20)]);
    const head = Buffer.alloc(12); head.writeUInt32LE(0x46546C67, 0); head.writeUInt32LE(2, 4); head.writeUInt32LE(12 + 8 + j.length + 8 + bin.length, 8);
    const jh = Buffer.alloc(8); jh.writeUInt32LE(j.length, 0); jh.writeUInt32LE(0x4E4F534A, 4);
    const bh = Buffer.alloc(8); bh.writeUInt32LE(bin.length, 0); bh.writeUInt32LE(0x004E4942, 4);
    return Buffer.concat([head, jh, j, bh, bin]);
}

module.exports = { orient, toGlb };
