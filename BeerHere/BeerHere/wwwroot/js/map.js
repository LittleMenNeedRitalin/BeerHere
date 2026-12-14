// Map helpers for BarMap, built on MapLibre GL (vector tiles: sharp on every screen).
// MapLibre itself (global `maplibregl`) is loaded from /lib/maplibre.

// Free, no API key. Map "skins" are OpenFreeMap styles (liberty, bright, positron, dark, fiord) plus our own Christmas
// skin ("jul"). theme.js decides which one is wanted and writes it to <html data-mapskin>: by default dark tiles in the
// dark theme, lighter ones otherwise, and the Christmas skin from 1 to 24 December.
const root = document.documentElement;
const isLight = () => root.dataset.theme === 'light';
const skinName = () => root.dataset.mapskin || (isLight() ? 'liberty' : 'dark');
const OFM = 'https://tiles.openfreemap.org/styles/';

// What decides which style is loaded: the Christmas skin has a light (snowy day) and a dark (snowy night) version.
const styleKey = () => { const s = skinName(); return s === 'jul' ? (isLight() ? 'jul-light' : 'jul-dark') : s; };
const styleUrl = key => OFM + ({ 'jul-light': 'positron', 'jul-dark': 'dark' }[key] || key);
const isChristmas = () => root.dataset.season === 'christmas';
const EMPTY_STYLE = { version: 8, sources: {}, layers: [] };

// Recolours a base style: snow-white land, icy water, frosted pines, and cosy dark blue at night.
const SNOW = {
    light: { bg: '#f2f7fc', water: '#c4def0', snow: '#fbfdff', pine: '#d6e8de', town: '#eaf1f8', building: '#dfe6ef', buildingLine: '#c9d4e2',
        road: '#ffffff', casing: '#bccbdd', path: '#cbd8e8', rail: '#b9c6d8', line: '#c1cee0', text: '#33465f', halo: '#ffffff', waterText: '#4f86ad' },
    dark: { bg: '#0e1a2b', water: '#12304d', snow: '#1c2c40', pine: '#143a33', town: '#122036', building: '#1d2e47', buildingLine: '#2a4062',
        road: '#34507a', casing: '#0b1524', path: '#2b4263', rail: '#2b4263', line: '#2d4566', text: '#dce8f7', halo: '#0e1a2b', waterText: '#7fb2dd' },
};

function christmasStyle(style, light) {
    const c = SNOW[light ? 'light' : 'dark'];
    for (const layer of style.layers) {
        const id = layer.id, paint = (layer.paint = layer.paint || {});
        if (layer.type === 'background') paint['background-color'] = c.bg;
        else if (layer.type === 'fill') {
            let color = null;
            if (/^water/.test(id)) color = c.water;
            else if (/wood|forest/.test(id)) color = c.pine;
            else if (/park|grass|ice|glacier/.test(id)) color = c.snow;
            else if (/landuse|residential/.test(id)) color = c.town;
            else if (/building/.test(id)) { color = c.building; paint['fill-outline-color'] = c.buildingLine; }
            else if (/aeroway|pier/.test(id)) color = c.town;
            if (color) { paint['fill-color'] = color; delete paint['fill-pattern']; paint['fill-opacity'] = 1; }
        } else if (layer.type === 'line') {
            if (/waterway/.test(id)) paint['line-color'] = c.water;
            else if (/railway/.test(id)) paint['line-color'] = c.rail;
            else if (/boundary/.test(id)) paint['line-color'] = c.line;
            else if (/casing/.test(id)) paint['line-color'] = c.casing;
            else if (/path/.test(id)) paint['line-color'] = c.path;
            else if (/highway|road|motorway|tunnel|bridge|aeroway/.test(id)) paint['line-color'] = c.road;
        } else if (layer.type === 'symbol') {
            paint['text-color'] = /water/.test(id) ? c.waterText : c.text;
            paint['text-halo-color'] = c.halo;
        }
    }
    return style;
}

// Satellite view (Esri World Imagery with place names on top), a choice the user keeps on this device.
const SAT_KEY = 'beerhere-satellite';
const isSatellite = () => { try { return localStorage.getItem(SAT_KEY) === '1'; } catch { return false; } };
const SATELLITE_STYLE = {
    version: 8,
    sources: {
        imagery: { type: 'raster', tileSize: 256, maxzoom: 19, attribution: 'Imagery © Esri, Maxar, Earthstar Geographics',
            tiles: ['https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}'] },
        places: { type: 'raster', tileSize: 256, maxzoom: 19,
            tiles: ['https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}'] },
        roads: { type: 'raster', tileSize: 256, maxzoom: 19,
            tiles: ['https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Transportation/MapServer/tile/{z}/{y}/{x}'] },
    },
    layers: [
        { id: 'imagery', type: 'raster', source: 'imagery' },
        { id: 'roads', type: 'raster', source: 'roads' },
        { id: 'places', type: 'raster', source: 'places' },
    ],
};

// A small button on the map that switches between the normal map and the satellite.
class SatelliteControl {
    onAdd(map) {
        this.map = map;
        const box = document.createElement('div');
        box.className = 'maplibregl-ctrl maplibregl-ctrl-group';
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'satbtn';
        const paint = () => { btn.textContent = isSatellite() ? '🗺' : '🛰'; btn.title = btn.ariaLabel = isSatellite() ? 'Vanlig karta' : 'Satellitvy'; };
        paint();
        btn.addEventListener('click', () => {
            try { localStorage.setItem(SAT_KEY, isSatellite() ? '0' : '1'); } catch { }
            applySkin(map);
            paint();
        });
        box.appendChild(btn);
        this.box = box;
        return box;
    }
    onRemove() { this.box?.remove(); }
}

// Loads the wanted skin into the map.
function applySkin(map) {
    if (isSatellite()) { map.setStyle(SATELLITE_STYLE); return; }
    const key = styleKey();
    if (key.startsWith('jul')) map.setStyle(styleUrl(key), { transformStyle: (_prev, next) => christmasStyle(next, key === 'jul-light') });
    else map.setStyle(styleUrl(key));
}

const views = new Map();

// Zoom levels (MapLibre zoom: one step lower than Leaflet's for the same view)
const LABEL_ALL_ZOOM = 14.5;    // every place shows its name
const LABEL_BEER_ZOOM = 13.5;  // beer places show their name from here

function el(tag, text, className) {
    const node = document.createElement(tag);
    if (text) node.textContent = text;   // textContent, never innerHTML: names come from OpenStreetMap
    if (className) node.className = className;
    return node;
}

function createPin(bar, onClick) {
    const pin = el('button', null, 'pin' + (bar.beer ? ' pin--beer' : '') + (bar.drop ? ' pin--drop' + bar.drop : ''));
    pin.type = 'button';
    pin.title = bar.drop ? bar.name + (bar.drop === 2 ? ' – het dropp den här veckan' : ' – varmt dropp den här veckan') : bar.name;
    const icon = bar.beer || !isChristmas() ? '🍺' : '🎄';
    pin.append(el('span', icon, 'pin__icon'), el('span', bar.name, 'pin__label'));
    if (bar.drop) pin.firstChild.append(el('span', bar.drop === 2 ? '🔥' : '✨', 'pin__drop'));
    pin.addEventListener('click', e => { e.stopPropagation(); onClick(bar.id); });
    return pin;
}

const ICON = 34;            // px, matches .pin__icon
const LABEL_GAP = 4;
const LABEL_H = 20;

function estimateLabelWidth(name) {
    return Math.min(176, name.length * 7.2 + 20);
}

function rectsOverlap(a, b) {
    return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
}

// Shows a name only where it does not cover another name.
// Selected place first, then beer places, then the rest.
function applyLabels(view) {
    if (view.labelFrame) return;
    view.labelFrame = requestAnimationFrame(() => {
        view.labelFrame = 0;
        const zoom = view.map.getZoom();
        const items = [];
        for (const [id, entry] of view.markers) {
            const p = view.map.project([entry.bar.lon, entry.bar.lat]);
            const selected = id === view.selectedId;
            const allowed = selected || zoom >= LABEL_ALL_ZOOM || (zoom >= LABEL_BEER_ZOOM && entry.bar.beer);
            items.push({
                id, entry, selected, allowed,
                prio: selected ? 3 : entry.bar.beer ? 2 : 1,
                icon: { x: p.x - ICON / 2, y: p.y - ICON, w: ICON, h: ICON },
                label: { x: p.x + ICON / 2 + LABEL_GAP, y: p.y - ICON / 2 - LABEL_H / 2, w: estimateLabelWidth(entry.bar.name), h: LABEL_H },
            });
        }

        const placed = [];
        for (const it of items.sort((a, b) => b.prio - a.prio || a.icon.y - b.icon.y)) {
            let show = false;
            if (it.allowed) {
                show = it.selected || !placed.some(r => rectsOverlap(it.label, r));
                if (show) placed.push(it.label);
            }
            const el = it.entry.el;
            el.classList.toggle("pin--label", show);
            el.classList.toggle("pin--selected", it.selected);
            it.entry.marker.getElement().style.zIndex = it.selected ? 25 : it.entry.bar.beer ? 10 : 5;
        }
    });
}

// opts: { lat, lon, zoom }
export async function initView(elementId, opts, dotnetRef) {
    await window.beerLoadMapLibre();
    const container = document.getElementById(elementId);
    if (!container) return;
    disposeView(elementId);

    const map = new maplibregl.Map({
        container,
        style: EMPTY_STYLE,
        center: [opts.lon, opts.lat],
        zoom: opts.zoom,
        attributionControl: { compact: true },
    });
    map.addControl(new maplibregl.NavigationControl({ showCompass: false }), 'bottom-right');
    map.addControl(new SatelliteControl(), 'bottom-right');
    applySkin(map);

    const view = { map, markers: new Map(), pingMarkers: new Map(), selectedPingId: null, selectedId: null, timer: null, me: null, dotnetRef };
    views.set(elementId, view);

    const notify = () => {
        const b = map.getBounds();
        dotnetRef.invokeMethodAsync('OnViewportChanged', b.getSouth(), b.getWest(), b.getNorth(), b.getEast(), map.getZoom());
    };
    map.on('moveend', () => { clearTimeout(view.timer); view.timer = setTimeout(notify, 350); applyLabels(view); });
    map.on('zoom', () => applyLabels(view));
    watchLongPress(map, view, dotnetRef);
    map.once('load', notify);

    // Switching theme or skin swaps the map style. The markers are ordinary page elements, so they stay.
    let current = styleKey();
    view.themeWatcher = new MutationObserver(() => {
        const next = styleKey();
        if (next !== current) { current = next; applySkin(map); }
    });
    view.themeWatcher.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme', 'data-mapskin'] });
}

// Holding a finger (or the right mouse button) on the map drops a pin and tells the page, which can show the street view there.
function watchLongPress(map, view, dotnetRef) {
    let timer = null;
    const cancel = () => { clearTimeout(timer); timer = null; };
    const hold = ll => { cancel(); dotnetRef.invokeMethodAsync('OnMapHeld', ll.lat, ll.lng); };
    map.on('contextmenu', e => hold(e.lngLat));
    map.on('touchstart', e => {
        if (e.points && e.points.length > 1) return cancel();
        const ll = e.lngLat;
        cancel();
        timer = setTimeout(() => hold(ll), 600);
    });
    for (const ev of ['touchend', 'touchcancel', 'touchmove', 'dragstart', 'zoomstart', 'pitchstart']) map.on(ev, cancel);
}

export function dropPin(elementId, lat, lon) {
    const view = views.get(elementId);
    if (!view) return;
    view.dropped?.remove();
    view.dropped = new maplibregl.Marker({ color: '#e0245e' }).setLngLat([lon, lat]).addTo(view.map);
}

export function clearDroppedPin(elementId) {
    const view = views.get(elementId);
    if (view?.dropped) { view.dropped.remove(); view.dropped = null; }
}

// bars: [{id,name,lat,lon,beer}]. Only changes what differs, so markers do not flicker while panning.
export function setBars(elementId, bars, selectedId) {
    const view = views.get(elementId);
    if (!view) return;
    view.selectedId = selectedId;

    const wanted = new Set(bars.map(b => b.id));
    for (const [id, entry] of view.markers) {
        if (!wanted.has(id)) { entry.marker.remove(); view.markers.delete(id); }
    }
    for (const bar of bars) {
        if (view.markers.has(bar.id)) continue;
        const pin = createPin(bar, id => view.dotnetRef.invokeMethodAsync('OnBarClicked', id));
        const marker = new maplibregl.Marker({ element: pin, anchor: 'bottom-left', offset: [-17, 0] })
            .setLngLat([bar.lon, bar.lat])
            .addTo(view.map);
        view.markers.set(bar.id, { marker, el: pin, bar });
    }
    applyLabels(view);
}

function createPingPin(ping, onClick) {
    const pin = el('button', null, 'pingpin' + (ping.mine ? ' pingpin--mine' : ''));
    pin.type = 'button';
    pin.title = ping.mine ? 'Din ping: ' + ping.venue : ping.name + ' pingar: ' + ping.venue;
    const body = el('span', null, 'pingpin__body');
    body.append(document.createTextNode((ping.name || '?').trim().charAt(0).toUpperCase()), el('span', '🍻', 'pingpin__beer'));
    pin.append(body);
    pin.addEventListener('click', e => { e.stopPropagation(); onClick(ping.id); });
    return pin;
}

// pings: [{id, lat, lon, name, venue, mine}]. Active pings are shown on the map as pulsing bubbles.
export function setPings(elementId, pings, selectedId) {
    const view = views.get(elementId);
    if (!view) return;
    view.selectedPingId = selectedId;

    const wanted = new Set(pings.map(p => p.id));
    for (const [id, entry] of view.pingMarkers) {
        if (!wanted.has(id)) { entry.marker.remove(); view.pingMarkers.delete(id); }
    }
    for (const ping of pings) {
        let entry = view.pingMarkers.get(ping.id);
        if (!entry) {
            const pin = createPingPin(ping, id => view.dotnetRef.invokeMethodAsync('OnPingClicked', id));
            const marker = new maplibregl.Marker({ element: pin, anchor: 'center' })
                .setLngLat([ping.lon, ping.lat])
                .addTo(view.map);
            entry = { marker, el: pin };
            view.pingMarkers.set(ping.id, entry);
        }
        entry.el.classList.toggle('pingpin--selected', ping.id === selectedId);
        entry.marker.getElement().style.zIndex = ping.id === selectedId ? 2000 : 900;
    }
}

export function focusOn(elementId, lat, lon) {
    const view = views.get(elementId);
    if (!view) return;
    const phone = window.innerWidth < 720;
    view.map.easeTo({
        center: [lon, lat],
        offset: phone ? [0, -Math.round(view.map.getContainer().clientHeight * 0.2)] : [-Math.round(window.innerWidth * 0.12), 0],
        duration: 450,
    });
}

export function setSelected(elementId, selectedId) {
    const view = views.get(elementId);
    if (!view) return;
    view.selectedId = selectedId;
    applyLabels(view);

    const entry = selectedId ? view.markers.get(selectedId) : null;
    if (entry) {
        // On phones the bottom sheet covers the lower part of the map: move the place into the upper part.
        const phone = window.innerWidth < 720;
        view.map.easeTo({
            center: [entry.bar.lon, entry.bar.lat],
            offset: phone ? [0, -Math.round(view.map.getContainer().clientHeight * 0.2)] : [-Math.round(window.innerWidth * 0.12), 0],
            duration: 400,
        });
    }
}

export function flyTo(elementId, lat, lon, zoom) {
    views.get(elementId)?.map.flyTo({ center: [lon, lat], zoom, duration: 800 });
}

export function showMe(elementId, lat, lon) {
    const view = views.get(elementId);
    if (!view) return;
    view.me?.remove();
    view.me = new maplibregl.Marker({ element: el('div', null, 'me-dot') }).setLngLat([lon, lat]).addTo(view.map);
}

export function disposeView(elementId) {
    const view = views.get(elementId);
    if (view) {
        clearTimeout(view.timer);
        if (view.themeWatcher) view.themeWatcher.disconnect();
        view.map.remove();
        views.delete(elementId);
    }
}

// Resolves to {lat, lon}, or null if denied/unavailable.
export function getPosition() {
    return new Promise(resolve => {
        if (!navigator.geolocation) return resolve(null);
        navigator.geolocation.getCurrentPosition(
            p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude }),
            () => resolve(null),
            { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 });
    });
}
