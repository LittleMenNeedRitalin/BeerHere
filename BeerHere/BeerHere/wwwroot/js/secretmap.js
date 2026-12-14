// The private map (see SecretMapService): a MapLibre map with the markers of the few people who can see it. A tap on the map picks a place for a
// new marker; a tap on a marker selects it. The page tells the map what to draw, and the map tells the page what was tapped.
let map = null, ref = null, markers = new Map(), picked = null;

const STYLE = "https://tiles.openfreemap.org/styles/dark";

function dot(pin, selected) {
    const el = document.createElement("button");
    el.type = "button";
    el.setAttribute("aria-label", pin.title);
    el.style.cssText = "width:22px;height:22px;border-radius:50%;border:2px solid #fff;padding:0;cursor:pointer;box-shadow:0 0 0 2px rgba(0,0,0,.5)," + (selected ? "0 0 14px 4px rgba(255,255,255,.7)" : "0 0 8px rgba(0,0,0,.6)") + ";background:" + (pin.calm ? "#3aa6ff" : "#c1123a");
    el.addEventListener("click", ev => { ev.stopPropagation(); ref?.invokeMethodAsync("OnSelect", pin.id); });
    return el;
}

export async function init(elementId, dotNetRef, pins, lat, lng) {
    await window.beerLoadMapLibre();
    dispose();
    ref = dotNetRef;
    map = new maplibregl.Map({ container: elementId, style: STYLE, center: [lng, lat], zoom: 13, attributionControl: { compact: true } });
    map.addControl(new maplibregl.NavigationControl({ showCompass: false }), "top-right");
    map.addControl(new maplibregl.GeolocateControl({ positionOptions: { enableHighAccuracy: true }, trackUserLocation: false }), "top-right");
    map.on("click", ev => {
        picked?.remove();
        picked = new maplibregl.Marker({ color: "#ffffff" }).setLngLat(ev.lngLat).addTo(map);
        ref?.invokeMethodAsync("OnPick", ev.lngLat.lat, ev.lngLat.lng);
    });
    map.on("load", () => setPins(pins, null));
    return true;
}

export function setPins(pins, selectedId) {
    if (!map) return;
    for (const m of markers.values()) m.remove();
    markers.clear();
    for (const pin of pins) markers.set(pin.id, new maplibregl.Marker({ element: dot(pin, pin.id === selectedId) }).setLngLat([pin.longitude, pin.latitude]).addTo(map));
}

export function clearPick() { picked?.remove(); picked = null; }

export function flyTo(lat, lng) { map?.flyTo({ center: [lng, lat], zoom: Math.max(map.getZoom(), 15) }); }

export function dispose() {
    for (const m of markers.values()) m.remove();
    markers.clear();
    picked?.remove(); picked = null;
    if (map) { map.remove(); map = null; }
    ref = null;
}
