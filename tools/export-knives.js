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
const { readGlb, readShape } = require("./glbshape.js");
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
