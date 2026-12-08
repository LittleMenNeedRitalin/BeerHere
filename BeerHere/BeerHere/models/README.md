# 3D-modeller för inspect

Här ligger `.glb`-filer som inspect-vyn visar i 3D. Filnamnet är vapnets namn med små bokstäver och bindestreck
(`karambit.glb`, `butterfly-knife.glb`, `ak-47.glb`). Finns ingen fil för ett vapen visas den platta bilden i stället.

## Knivarna: hämta dem ur spelet

Alla knivar läses direkt ur din installerade Counter-Strike 2, så du behöver inte exportera något för hand:

```
node tools/export-knives.js
node tools/export-knives.js "D:\Spel\Steam\steamapps\common\Counter-Strike Global Offensive"   # om spelet ligger någon annanstans
```

Verktyget `tools/Cs2Models` (som använder Source 2 Viewers bibliotek, ValveResourceFormat) läser modellerna, och
`tools/export-knives.js` vrider dem med spetsen uppåt, skalar dem och sparar dem här. Det är bara formen som används. Skinets
mönster lägger inspect-vyn på själv, från skinbilden.

## Animationerna

Samma kommando läser också spelets egna animationer för varje kniv (`lookat01`, `lookat02` och så vidare för inspect, och `draw` för att dra kniven)
som benrörelser, och sparar dem på kniven som `karambit.anim.glb`. `anim-index.json` listar vilka animationer varje kniv har.
Inspect-vyn spelar dem från förstapersonsvinkel, som i spelet, och visar skinet på kniven. Armarna ingår inte, bara kniven.

Filerna är spelets egna modeller, så de är bara för din privata app.

## Smaller files

After `export-knives.js` and `export-weapons.js`, run `node tools/compress-models.js` (once: `cd tools && npm install`). It stores the points in 16 bits and
packs the meshes with meshopt, which takes the folder from about 80 MB to about 17 MB. The viewer unpacks them in the browser
(`wwwroot/lib/three/meshopt_decoder.module.js`). Files that are already packed are skipped.

## The game's own paint (weapon skins)

`node tools/export-paint.js` reads the paint of the weapon skins from the installed game (tools/Cs2Models `--dump-text` and `--paintkits`): the pattern picture of each skin
laid out on the weapon's own surface map, a normal map and a roughness map, as small JPEGs in `models/paintkits/<kit>/`, and `models/paintkits/index.json` by skin name.
Only the skins in the skin list are kept, and so far only paint style 6 (a finished colour picture: Redline, Dragon Lore, Asiimov, ...); `--all-styles` keeps the rest too.
The inspect view uses it when a skin is in the index, and otherwise lays the skin's picture over the model as before.
