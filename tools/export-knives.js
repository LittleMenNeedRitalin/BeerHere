// Puts every knife in the game into the inspect view, straight from an installed Counter-Strike 2.
//
//   node tools/export-knives.js ["<Counter-Strike folder>"]
//
// 1. tools/Cs2Models reads the knife models and their animations out of the game.
// 2. Each one is merged into a single shape, turned so the blade points up and the flat side faces the camera, scaled to one
//    unit and centred, and saved in BeerHere/models under the name the inspect view looks for ("karambit.glb", "butterfly-knife.glb").
//
// 3. The same knives are also written with the game's own animations (inspect and draw) as "karambit.anim.glb", which the inspect view plays
//    as the game does, and models/anim-index.json lists which animations each knife has.
//
// Only the shapes are used. The paint of a skin is not part of them: the inspect view lays the skin picture over the shape.
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");
const { orient, toGlb } = require("./knifeglb.js");
const { addAnimations } = require("./knifeanim.js");

const game = process.argv[2] ?? "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Counter-Strike Global Offensive";
const raw = path.join(os.tmpdir(), "beerhere-knives-raw");
const out = path.join(__dirname, "..", "BeerHere", "BeerHere", "models");

// the folder name in the game, and the name of the weapon in the skin list
const NAMES = {
    bayonet: "bayonet", bowie: "bowie-knife", butterfly: "butterfly-knife", canis: "survival-knife", cord: "paracord-knife", css: "classic-knife",
    falchion: "falchion-knife", flip: "flip-knife", gut: "gut-knife", karambit: "karambit", kukri: "kukri-knife", m9: "m9-bayonet", navaja: "navaja-knife",
    outdoor: "nomad-knife", push: "shadow-daggers", skeleton: "skeleton-knife", stiletto: "stiletto-knife", tactical: "huntsman-knife", talon: "talon-knife", ursus: "ursus-knife",
};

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

function readShape(glb) {
    const { json } = glb;
    const positions = [], normals = [], uvs = [], triangles = [];
    const visit = (index, parent) => {
        const node = json.nodes[index], world = mul(parent, nodeMatrix(node));
        if (node.mesh !== undefined) {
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

// ---- go ----
if (!process.argv.includes("--skip-export")) {
    fs.mkdirSync(raw, { recursive: true });
    for (const extra of [[], ["--animations"]]) {
        const run = spawnSync("dotnet", ["run", "--project", path.join(__dirname, "Cs2Models"), "--", game, raw, ...extra], { stdio: "inherit" });
        if (run.status !== 0) { console.error("The models could not be read from the game."); process.exit(1); }
    }
}

fs.mkdirSync(out, { recursive: true });
const index = {};
for (const [folder, name] of Object.entries(NAMES)) {
    const file = path.join(raw, folder + ".glb");
    if (!fs.existsSync(file)) { console.log("missing", folder); continue; }
    const mesh = readShape(readGlb(file));
    if (mesh.corners === 0) { console.log(name.padEnd(16), "has no mesh"); continue; }
    const bounds = orient(mesh);
    const glb = toGlb(mesh, bounds, name);
    fs.writeFileSync(path.join(out, name + ".glb"), glb);
    console.log(name.padEnd(16), String(mesh.triangles.length / 3).padStart(6), "triangles", String((glb.length / 1024) | 0).padStart(5), "KB");

    // the same knife with the game's animations: the inspects and the draw (the idle and attack ones are not needed)
    const animFile = path.join(raw, "animations", folder + ".json");
    if (fs.existsSync(animFile)) {
        const anim = JSON.parse(fs.readFileSync(animFile, "utf8"));
        anim.clips = anim.clips.filter(c => /^(lookat[0-9]+|draw[0-9]*)$/.test(c.name));   // the inspects and the draws (not the ones that lead into or out of them)
        const animated = anim.clips.length > 0 ? addAnimations(file, anim) : null;
        if (animated) {
            fs.writeFileSync(path.join(out, name + ".anim.glb"), animated);
            index[name] = anim.clips.map(c => c.name);
            console.log("   animations:", index[name].join(", "), "(" + ((animated.length / 1024) | 0) + " KB)");
        }
    }
}

fs.writeFileSync(path.join(out, "anim-index.json"), JSON.stringify(index, null, 1));
