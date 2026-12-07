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

Filerna är spelets egna modeller, så de är bara för din privata app.
