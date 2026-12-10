// Puts every gun and every pair of gloves in the game into the inspect view, straight from an installed Counter-Strike 2.
//
//   node tools/export-weapons.js ["<Counter-Strike folder>"] [--skip-export]
//
// Like tools/export-knives.js: the shapes are turned and scaled and saved in BeerHere/models under the name the inspect view looks for
// ("ak-47.glb", "sport-gloves.glb"), and the guns are also written with the game's own inspect and draw animations ("ak-47.anim.glb").
// models/anim-index.json is added to, so the knives keep theirs.
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");
const { orient, toGlb } = require("./knifeglb.js");
const { readGlb, readShape, dropLoosePieces, keepOneOfPair } = require("./glbshape.js");
const { addAnimations } = require("./knifeanim.js");

const game = process.argv.find((a, i) => i >= 2 && !a.startsWith("--")) ?? "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Counter-Strike Global Offensive";
const raw = path.join(os.tmpdir(), "beerhere-weapons-raw");
const out = path.join(__dirname, "..", "BeerHere", "BeerHere", "models");

// the folder name in the game, and the name of the weapon in the skin list
const GUNS = {
    ak47: "ak-47", aug: "aug", awp: "awp", bizon: "pp-bizon", cz75a: "cz75-auto", deagle: "desert-eagle", elite: "dual-berettas", famas: "famas",
    fiveseven: "five-seven", g3sg1: "g3sg1", galilar: "galil-ar", glock18: "glock-18", hkp2000: "p2000", m249: "m249", m4a1_silencer: "m4a1-s",
    m4a4: "m4a4", mac10: "mac-10", mag7: "mag-7", mp5sd: "mp5-sd", mp7: "mp7", mp9: "mp9", negev: "negev", nova: "nova", p250: "p250", p90: "p90",
    revolver: "r8-revolver", sawedoff: "sawed-off", scar20: "scar-20", sg556: "sg-553", ssg08: "ssg-08", taser: "zeus-x27", tec9: "tec-9",
    ump45: "ump-45", usp_silencer: "usp-s", xm1014: "xm1014",
};
// the skeleton the animations were written for is not always named like the folder
const ANIMATION_NAMES = { galilar: "galil" };
const GLOVES = {
    bloodhound: "bloodhound-gloves", brokenfang: "broken-fang-gloves", handwrap: "hand-wraps", hydra: "hydra-gloves", motorcycle: "moto-gloves",
    specialist: "specialist-gloves", sporty: "sport-gloves", slick: "driver-gloves",
};

if (!process.argv.includes("--skip-export")) {
    fs.mkdirSync(raw, { recursive: true });
    for (const extra of [["--weapons"], ["--animations"]]) {
        const run = spawnSync("dotnet", ["run", "--project", path.join(__dirname, "Cs2Models"), "--", game, raw, ...extra], { stdio: "inherit" });
        if (run.status !== 0) { console.error("The models could not be read from the game."); process.exit(1); }
    }
}

fs.mkdirSync(out, { recursive: true });
const indexFile = path.join(out, "anim-index.json");
const index = fs.existsSync(indexFile) ? JSON.parse(fs.readFileSync(indexFile, "utf8")) : {};

// the plain body of a gun, not the heavier copy of it (the "hd" one) and not the first-person copy
const lighter = name => !/_hd$|viewmodel|holster/.test(name);
// the gloves: the world model, not the first-person arms
const glove = name => /worldmodel/.test(name);

for (const [folder, name] of Object.entries(GUNS)) {
    const file = path.join(raw, "weapons", folder + ".glb");
    if (!fs.existsSync(file)) { console.log("missing", folder); continue; }
    const whole = readShape(readGlb(file), lighter);
    // the model of the Dual Berettas holds both pistols: one is shown (and gets the skin). The others are cleaned of loose pieces such as shells.
    const mesh = folder === "elite" && whole.corners > 0 ? keepOneOfPair(whole) : dropLoosePieces(whole);
    if (mesh.corners === 0) { console.log(name.padEnd(16), "has no mesh"); continue; }
    const bounds = orient(mesh, { horizontal: true });
    const glb = toGlb(mesh, bounds, name);
    fs.writeFileSync(path.join(out, name + ".glb"), glb);
    console.log(name.padEnd(16), String(mesh.triangles.length / 3).padStart(6), "triangles", String((glb.length / 1024) | 0).padStart(5), "KB");

    const animFile = path.join(raw, "animations", (ANIMATION_NAMES[folder] ?? folder) + ".json");
    if (fs.existsSync(animFile)) {
        const anim = JSON.parse(fs.readFileSync(animFile, "utf8"));
        anim.clips = anim.clips.filter(c => /^(lookat[0-9]+|draw[0-9]*)$/.test(c.name));
        const animated = anim.clips.length > 0 ? addAnimations(file, anim, { drop: name => !lighter(name) }) : null;
        if (animated) {
            fs.writeFileSync(path.join(out, name + ".anim.glb"), animated);
            index[name] = anim.clips.map(c => c.name);
            console.log("   animations:", index[name].join(", "), "(" + ((animated.length / 1024) | 0) + " KB)");
        }
    }
}

/**
 * The two gloves of a pair sit far apart in the game's model. They are moved close together (the widest empty stretch between them is cut down)
 * and the pair is scaled and centred again, so the gloves fill the picture.
 */
function closeGap(mesh) {
    const n = mesh.positions.length / 3;
    const xs = Array.from({ length: n }, (_, i) => mesh.positions[i * 3]).sort((a, b) => a - b);
    let gap = 0, at = 0;
    for (let i = 1; i < n; i++) if (xs[i] - xs[i - 1] > gap) { gap = xs[i] - xs[i - 1]; at = xs[i]; }
    const width = xs[n - 1] - xs[0];
    if (gap < width * 0.1) return;   // one piece: nothing to close
    const cut = gap * 0.85;
    for (let i = 0; i < n; i++) if (mesh.positions[i * 3] >= at) mesh.positions[i * 3] -= cut;
    const min = [1e9, 1e9, 1e9], max = [-1e9, -1e9, -1e9];
    for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) { min[k] = Math.min(min[k], mesh.positions[i * 3 + k]); max[k] = Math.max(max[k], mesh.positions[i * 3 + k]); }
    const scale = 1 / Math.max(max[0] - min[0], max[1] - min[1], max[2] - min[2]);
    for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) mesh.positions[i * 3 + k] = (mesh.positions[i * 3 + k] - (min[k] + max[k]) / 2) * scale;
}

for (const [folder, name] of Object.entries(GLOVES)) {
    const file = path.join(raw, "gloves", folder + ".glb");
    if (!fs.existsSync(file)) { console.log("missing", folder); continue; }
    const mesh = readShape(readGlb(file), glove);
    if (mesh.corners === 0) { console.log(name.padEnd(18), "has no mesh"); continue; }
    orient(mesh, { horizontal: true });   // the pair side by side
    closeGap(mesh);
    const bounds = (() => { const mn = [1e9, 1e9, 1e9], mx = [-1e9, -1e9, -1e9]; for (let i = 0; i < mesh.corners; i++) for (let k = 0; k < 3; k++) { mn[k] = Math.min(mn[k], mesh.positions[i * 3 + k]); mx[k] = Math.max(mx[k], mesh.positions[i * 3 + k]); } return { min: mn, max: mx }; })();
    const glb = toGlb(mesh, bounds, name);
    fs.writeFileSync(path.join(out, name + ".glb"), glb);
    console.log(name.padEnd(18), String(mesh.triangles.length / 3).padStart(6), "triangles", String((glb.length / 1024) | 0).padStart(5), "KB");
}

fs.writeFileSync(indexFile, JSON.stringify(index, null, 1));
