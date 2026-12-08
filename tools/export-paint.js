// Puts the game's own paint of the weapon skins into BeerHere/models/paintkits, straight from an installed Counter-Strike 2.
//
//   node tools/export-paint.js ["<Counter-Strike folder>"] [--all-styles] [--skip-export]
//
// Runs tools/Cs2Models (--dump-text, then --paintkits), then keeps only what the app can use: the skins that are in the skin list
// (BeerHere/skins/skins.json, if it has been downloaded) and the paint styles it can draw.
// The styles the viewer can draw are kept (see USABLE_STYLES in wwwroot/js/knife3d.js); --all-styles keeps the rest too. The inspect view (wwwroot/js/knife3d.js) reads the index by skin name.
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");

const game = process.argv.find((a, i) => i >= 2 && !a.startsWith("--")) ?? "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Counter-Strike Global Offensive";
const raw = path.join(os.tmpdir(), "beerhere-paint-raw");
const out = path.join(__dirname, "..", "BeerHere", "BeerHere", "models", "paintkits");
const skinList = path.join(__dirname, "..", "BeerHere", "BeerHere", "skins", "skins.json");

if (!process.argv.includes("--skip-export")) {
    fs.mkdirSync(path.join(raw, "text"), { recursive: true });
    const run = extra => spawnSync("dotnet", ["run", "--project", path.join(__dirname, "Cs2Models"), "--", game, extra === "--dump-text" ? path.join(raw, "text") : raw, extra], { stdio: "inherit" });
    if (run("--dump-text").status !== 0 || run("--paintkits").status !== 0) { console.error("The paint could not be read from the game."); process.exit(1); }
}

const index = JSON.parse(fs.readFileSync(path.join(raw, "paintkits", "index.json"), "utf8"));
let wanted = null;
if (fs.existsSync(skinList)) {
    const list = JSON.parse(fs.readFileSync(skinList, "utf8"));
    // the skins the app can give: Classified (red-pink) and up, like the curated list (tools only look at the grade, not the hand-picked favourites)
    wanted = new Set((Array.isArray(list) ? list : list.skins ?? Object.values(list)).filter(s => s.Grade >= 4).map(s => s.Name));
}

fs.rmSync(out, { recursive: true, force: true });
fs.mkdirSync(out, { recursive: true });
const kept = {};
for (const [name, entry] of Object.entries(index)) {
    if (wanted && !wanted.has(name)) continue;
    if (!process.argv.includes("--all-styles") && ![1, 2, 4, 5, 6, 7, 8].includes(entry.style)) continue;
    kept[name] = entry;
    const folder = path.join(out, entry.kit);
    fs.mkdirSync(folder, { recursive: true });
    for (const file of Object.values(entry.pictures)) fs.copyFileSync(path.join(raw, "paintkits", file), path.join(out, file));
}
fs.writeFileSync(path.join(out, "index.json"), JSON.stringify(kept));
console.log(Object.keys(kept).length, "skins kept of", Object.keys(index).length);
