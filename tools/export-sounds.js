// Puts the game's own weapon sounds (the shots, the draw and the inspect sounds) into BeerHere/models/sounds, straight from an installed Counter-Strike 2.
//
//   node tools/export-sounds.js ["<Counter-Strike folder>"]
//
// Runs tools/Cs2Models --sounds and copies the result. models/sounds/index.json says which file is which; the inspect view (wwwroot/js/knife3d.js) plays them
// with the animations and the spray, and uses its own synthetic sounds for anything that has no file.
"use strict";
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");

const game = process.argv.find((a, i) => i >= 2 && !a.startsWith("--")) ?? "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Counter-Strike Global Offensive";
const raw = path.join(os.tmpdir(), "beerhere-sounds-raw");
const out = path.join(__dirname, "..", "BeerHere", "BeerHere", "models", "sounds");

fs.rmSync(path.join(raw, "sounds"), { recursive: true, force: true });
fs.mkdirSync(raw, { recursive: true });
const run = spawnSync("dotnet", ["run", "--project", path.join(__dirname, "Cs2Models"), "--", game, raw, "--sounds"], { stdio: "inherit" });
if (run.status !== 0) { console.error("The sounds could not be read from the game."); process.exit(1); }

fs.rmSync(out, { recursive: true, force: true });
fs.cpSync(path.join(raw, "sounds"), out, { recursive: true });
console.log("copied to", out);
