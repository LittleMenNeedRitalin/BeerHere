// Map helpers for BarMap, built on MapLibre GL (vector tiles: sharp on every screen).
// MapLibre itself (global `maplibregl`) is loaded from /lib/maplibre.

// Free, no API key. The map follows the colour theme: dark tiles in the dark theme, the lighter ones otherwise.
const styleFor = () => `https://tiles.openfreemap.org/styles/${document.documentElement.dataset.theme === 'light' ? 'liberty' : 'dark'}`;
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
    const pin = el('button', null, 'pin' + (bar.beer ? ' pin--beer' : ''));
    pin.type = 'button';
    pin.title = bar.name;
    pin.append(el('span', '🍺', 'pin__icon'), el('span', bar.name, 'pin__label'));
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
export function initView(elementId, opts, dotnetRef) {
    const container = document.getElementById(elementId);
    if (!container) return;
    disposeView(elementId);

    const map = new maplibregl.Map({
        container,
        style: styleFor(),
        center: [opts.lon, opts.lat],
        zoom: opts.zoom,
        attributionControl: { compact: true },
    });
    map.addControl(new maplibregl.NavigationControl({ showCompass: false }), 'bottom-right');

    const view = { map, markers: new Map(), pingMarkers: new Map(), selectedPingId: null, selectedId: null, timer: null, me: null, dotnetRef };
    views.set(elementId, view);

    const notify = () => {
        const b = map.getBounds();
        dotnetRef.invokeMethodAsync('OnViewportChanged', b.getSouth(), b.getWest(), b.getNorth(), b.getEast(), map.getZoom());
    };
    map.on('moveend', () => { clearTimeout(view.timer); view.timer = setTimeout(notify, 350); applyLabels(view); });
    map.on('zoom', () => applyLabels(view));
    map.once('load', notify);

    // Switching theme swaps the map style. The markers are ordinary page elements, so they stay.
    let current = styleFor();
    view.themeWatcher = new MutationObserver(() => {
        const next = styleFor();
        if (next !== current) { current = next; map.setStyle(next); }
    });
    view.themeWatcher.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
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
