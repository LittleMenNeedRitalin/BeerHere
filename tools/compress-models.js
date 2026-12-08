// Makes the 3D models smaller: the points are stored in 16 bits instead of 32, and the whole mesh is packed with meshopt.
// The viewer (wwwroot/js/knife3d.js) unpacks it again in the browser.
//
//   cd tools && npm install        (once)
//   node tools/compress-models.js  (after export-knives.js / export-weapons.js)
//
// Files that are already packed are left alone, so it is safe to run twice.
"use strict";
const fs = require("fs");
const path = require("path");

(async () => {
    const { NodeIO } = require("@gltf-transform/core");
    const { EXTMeshoptCompression, KHRMeshQuantization } = require("@gltf-transform/extensions");
    const { quantize, meshopt } = require("@gltf-transform/functions");
    const { MeshoptEncoder, MeshoptDecoder } = require("meshoptimizer");
    await MeshoptEncoder.ready; await MeshoptDecoder.ready;

    const dir = process.argv[2] ?? path.join(__dirname, "..", "BeerHere", "BeerHere", "models");
    const io = new NodeIO().registerExtensions([EXTMeshoptCompression, KHRMeshQuantization]).registerDependencies({ "meshopt.encoder": MeshoptEncoder, "meshopt.decoder": MeshoptDecoder });

    let before = 0, after = 0;
    for (const file of fs.readdirSync(dir).filter(f => f.endsWith(".glb"))) {
        const full = path.join(dir, file);
        const size = fs.statSync(full).size;
        const doc = await io.read(full);
        if (doc.getRoot().listExtensionsUsed().some(e => e.extensionName === "EXT_meshopt_compression")) { before += size; after += size; continue; }
        await doc.transform(quantize({ quantizePosition: 14, quantizeNormal: 10, quantizeTexcoord: 12 }), meshopt({ encoder: MeshoptEncoder, level: "high" }));
        const glb = await io.writeBinary(doc);
        fs.writeFileSync(full, glb);
        before += size; after += glb.length;
        console.log(file.padEnd(34), String((size / 1024) | 0).padStart(6), "KB ->", String((glb.length / 1024) | 0).padStart(6), "KB");
    }
    console.log("total", (before / 1048576).toFixed(1), "MB ->", (after / 1048576).toFixed(1), "MB");
})().catch(e => { console.error(e); process.exit(1); });
