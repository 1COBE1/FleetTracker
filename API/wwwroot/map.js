// The map: the background in our own colors, a pin per vehicle, and the route,
// stops and alerts of the selected trip. The dashboard and the app both use this file.

import { $, element, icon, plate, isCompleted, nextStop, canMove } from './dom.js';

// ---- Background ------------------------------------------------------------

const day = {
    land: '#e2e8e3', wood: '#d3e0cf', park: '#c8dbc3', water: '#a3c7d3', building: '#d7dfd9', rail: '#c2ccc6',
    street: '#f3f6f4', road: '#ffffff', motorway: '#edca62', place: '#3d4e47', label: '#5d6e67'
};
const night = {
    land: '#16211e', wood: '#1a2a23', park: '#1c3125', water: '#17394a', building: '#1c2925', rail: '#2a3833',
    street: '#25322e', road: '#33443e', motorway: '#77652a', place: '#b4c5bd', label: '#879a92'
};

const FONT = 'Overpass Variable';
const name = ['coalesce', ['get', 'name:latin'], ['get', 'name:en'], ['get', 'name']];
const isOneOf = (...classes) => ['in', ['get', 'class'], ['literal', classes]];
const byZoom = (...stops) => ['interpolate', ['exponential', 1.5], ['zoom'], ...stops];

/** A MapLibre style on OpenFreeMap's tiles, which hold OpenStreetMap data and need no key. */
function mapStyle(colors) {
    const area = (id, sourceLayer, color, filter = ['literal', true]) => ({
        id, type: 'fill', source: 'map', 'source-layer': sourceLayer, filter, paint: { 'fill-color': color }
    });
    const road = (id, classes, color, width, minzoom = 0) => ({
        id, type: 'line', source: 'map', 'source-layer': 'transportation', minzoom, filter: isOneOf(...classes),
        layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': color, 'line-width': width }
    });
    const label = (id, sourceLayer, color, size, extra, layout = {}) => ({
        id, type: 'symbol', source: 'map', 'source-layer': sourceLayer, ...extra,
        layout: { 'text-field': name, 'text-font': [FONT], 'text-size': size, 'text-max-width': 8, 'text-padding': 6, ...layout },
        paint: { 'text-color': color, 'text-halo-color': colors.land, 'text-halo-width': 1.6 }
    });
    const speedColor = ['match', ['get', 'speed'], 'slow', keyColor('slow'), 'fast', keyColor('fast'), keyColor('normal')];

    return {
        version: 8,
        sources: {
            map: { type: 'vector', url: 'https://tiles.openfreemap.org/planet' },
            trail: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } }
        },
        layers: [
            { id: 'land', type: 'background', paint: { 'background-color': colors.land } },
            area('wood', 'landcover', colors.wood, isOneOf('wood')),
            area('park', 'park', colors.park),
            area('grass', 'landcover', colors.park, ['in', ['get', 'subclass'], ['literal', ['park', 'garden', 'recreation_ground', 'village_green']]]),
            area('water', 'water', colors.water),
            {
                id: 'river', type: 'line', source: 'map', 'source-layer': 'waterway',
                paint: { 'line-color': colors.water, 'line-width': byZoom(10, .8, 16, 4) }
            },
            { ...area('building', 'building', colors.building), minzoom: 14 },
            road('rail', ['rail'], colors.rail, byZoom(10, .6, 16, 2.5)),
            road('street', ['minor', 'service'], colors.street, byZoom(11, .4, 14, 2.5, 18, 16), 11),
            road('road', ['tertiary', 'secondary', 'primary', 'trunk'], colors.road, byZoom(9, .8, 12, 2.4, 14, 5, 18, 26)),
            road('motorway', ['motorway'], colors.motorway, byZoom(7, 1, 12, 3.4, 14, 6, 18, 28)),
            {
                id: 'trail-edge', type: 'line', source: 'trail',
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': keyColor('edge'), 'line-width': 9 }
            },
            {
                id: 'trail', type: 'line', source: 'trail',
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': speedColor, 'line-width': 5 }
            },
            label('street-name', 'transportation_name', colors.label, 11, { minzoom: 14 }, { 'symbol-placement': 'line' }),
            label('village', 'place', colors.label, 12, { minzoom: 10, filter: isOneOf('village', 'hamlet') }),
            label('neighbourhood', 'place', colors.label, 12, { minzoom: 12.5, filter: isOneOf('neighbourhood', 'quarter') }),
            label('suburb', 'place', colors.place, 13, { minzoom: 10.5, filter: isOneOf('suburb') }),
            label('city', 'place', colors.place, byZoom(7, 13, 12, 19), { filter: isOneOf('city', 'town') })
        ]
    };
}

/** The key on the page decides the speed colors, so the two can't differ. */
const keyColor = speed => getComputedStyle(document.querySelector(`#key .${speed}`)).backgroundColor;

let map = null;         // stays null when the browser can't draw it; the rest of the page works without

/** Selecting a pin calls onSelect with the vehicle's id, and a click beside them with null and the place. */
export async function createMap(onSelect) {
    // Map labels are drawn once, so the font has to be there first. "š" is in another file than "A".
    const font = document.fonts.load(`16px "${FONT}"`, 'Aš').catch(() => {});
    await Promise.race([font, new Promise(done => setTimeout(done, 1500))]);

    try {
        map = new maplibregl.Map({
            container: 'map', style: mapStyle(isNight() ? night : day), center: [21.4254, 41.9981], zoom: 11.5,
            dragRotate: false, pitchWithRotate: false, touchPitch: false,
            attributionControl: { compact: isSmall() }
        });
    } catch (error) {
        console.error(error);
        $('no-map').hidden = false;
        return;
    }

    map.touchZoomRotate.disableRotation();
    map.keyboard.disableRotation();
    map.getCanvasContainer().append(overlay);
    map.on('move', () => place());
    map.on('resize', () => place());
    map.on('load', () => {
        drawTrail();
        // On a phone the credits fold into their button after a while
        if (isSmall()) setTimeout(() => $('map').querySelector('.maplibregl-compact-show')?.classList.remove('maplibregl-compact-show'), 5000);
    });
    map.on('dragstart', () => { isFollowing = false; });
    map.on('click', event => onSelect(null, event.lngLat));

    overlay.addEventListener('click', event => {
        const pin = event.target.closest('.pin, .edge');
        if (!pin) return;
        event.stopPropagation();        // or the map would take it as a click beside the pins
        const { vehicles } = pin;
        if (vehicles.length === 1) onSelect(vehicles[0].vehicleId);
        else show(vehicles);
    });

    $('zoom-in').addEventListener('click', () => map.zoomIn());
    $('zoom-out').addEventListener('click', () => map.zoomOut());
}

const isSmall = () => $('map').clientWidth < 760;
const isNight = () => getComputedStyle(document.documentElement).getPropertyValue('--night').trim() === '1';

/** Call this after the page switched between day and night. */
export function updateMapColors() {
    map?.setStyle(mapStyle(isNight() ? night : day));
    drawTrail();
}

// ---- Everything on top of the map ------------------------------------------

const overlay = element('div', 'overlay');
const pins = new Map();         // vehicleId -> { element, vehicles, from, to, start, duration, angle }
const edges = [];               // arrows to vehicles outside the view, reused
let marks = [];                 // stops and alerts of the selected trip: { element, at }

/** The part of the map that no button or card covers. */
function visibleArea() {
    const { clientWidth: width, clientHeight: height } = map.getContainer();
    const card = $('trip');         // only the dashboard has one
    const covered = card && !card.hidden && getComputedStyle(card).position === 'absolute' ? card.offsetWidth + 12 : 0;
    return { width, height, covered, cardHeight: covered && card.offsetHeight + 24, left: 26, top: 72, right: width - covered - 34, bottom: height - 54 };
}

const progress = (pin, now) => pin.duration > 0 ? Math.min(Math.max((now - pin.start) / pin.duration, 0), 1) : 1;

function positionOf(pin, now) {
    const done = progress(pin, now);
    return pin.from.map((value, i) => value + (pin.to[i] - value) * done);
}

let nextFrame = 0;
const placeSoon = () => { nextFrame ||= requestAnimationFrame(place); };

/** Puts everything where it belongs on the screen, again and again while something glides. */
function place(now = performance.now()) {
    cancelAnimationFrame(nextFrame);
    nextFrame = 0;
    if (!map) return;
    const area = visibleArea();
    const outside = [];
    let isGliding = false;

    for (const pin of pins.values()) {
        isGliding ||= progress(pin, now) < 1;
        const { x, y } = map.project(positionOf(pin, now));
        const isBehindCard = area.covered > 0 && x > area.width - area.covered && y < area.cardHeight;
        const isOutside = isBehindCard || x < 12 || y < 12 || x > area.width - 12 || y > area.height - 12;
        pin.element.hidden = isOutside;
        if (isOutside) outside.push({ pin, x, y });
        else pin.element.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px)`;
    }

    for (const mark of marks) {
        const { x, y } = map.project(mark.at);
        mark.element.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px)`;
    }

    placeEdges(outside, area);
    if (isGliding) placeSoon();
}

/** Vehicles outside the view get an arrow at the edge. Those close together share one. */
function placeEdges(outside, area) {
    const groups = [];
    for (const { pin, x, y } of outside) {
        const at = { x: Math.max(Math.min(x, area.right), area.left), y: Math.max(Math.min(y, area.bottom), area.top) };
        const near = groups.find(group => Math.hypot(group.x - at.x, group.y - at.y) < 36);
        if (near) near.vehicles.push(...pin.vehicles);
        else groups.push({ ...at, vehicles: [...pin.vehicles], angle: Math.atan2(x - (area.left + area.right) / 2, (area.top + area.bottom) / 2 - y) });
    }

    while (edges.length < groups.length) {
        const edge = element('button', 'edge');
        edge.type = 'button';
        edge.tabIndex = -1;         // the list has the same vehicles, and stays put
        edge.innerHTML = '<svg viewBox="-15 -15 30 30"><circle r="13"/><path d="M0-8L6.5 5L0 2L-6.5 5z"/></svg><span></span>';
        overlay.append(edge);
        edges.push(edge);
    }

    edges.forEach((edge, i) => {
        const group = groups[i];
        edge.hidden = !group;
        if (!group) return;
        edge.vehicles = group.vehicles;
        edge.style.transform = `translate(${group.x.toFixed(1)}px, ${group.y.toFixed(1)}px)`;
        edge.querySelector('path').style.rotate = `${group.angle}rad`;
        const names = group.vehicles.map(plate).join(', ');
        const count = group.vehicles.length > 1 ? String(group.vehicles.length) : '';
        if (edge.title !== names) edge.title = names;
        if (edge.lastChild.textContent !== count) edge.lastChild.textContent = count;
    });
}

// ---- Vehicles --------------------------------------------------------------

function createPin(vehicle) {
    const button = element('button', 'pin');
    button.type = 'button';
    button.append(element('span', 'face'), element('span', 'badge', '!'), element('span', 'plate', plate(vehicle)));
    overlay.append(button);
    const at = [vehicle.longitude, vehicle.latitude];
    const pin = { element: button, vehicles: [vehicle], from: at, to: at, start: 0, duration: 0, angle: 0, face: '' };
    button.vehicles = pin.vehicles;
    pins.set(vehicle.vehicleId, pin);
    return pin;
}

/** A ring with one piece per stop around an arrow, pause bars or a P. */
function pinFace(state, total, done) {
    const ring = total === 0 ? '' : `
        <circle class="edge-ring" r="19"/>
        <circle class="ring" r="15.5" pathLength="${total * 10}" stroke-dasharray="${total > 1 ? '8.7 1.3' : 'none'}"/>
        <circle class="ring done" r="15.5" pathLength="${total * 10}" stroke-dasharray="${'8.7 1.3 '.repeat(done)}0 ${total * 10}"/>`;
    const middle = {
        driving: '<circle class="core" r="11.5"/><path class="arrow" d="M0-8L6 6L0 2.8L-6 6z"/>',
        standing: '<circle class="core" r="11.5"/><path class="bars" d="M-3.2-4.5v9M3.2-4.5v9"/>',
        parked: '<circle class="core" r="10.5"/><text y="4.3">P</text>'
    }[state];
    return `<svg viewBox="-20 -20 40 40">${ring}${middle}</svg>`;
}

export function drawPin(vehicle, isSelected) {
    if (vehicle.latitude === 0 && vehicle.longitude === 0) return;      // hasn't reported yet
    const pin = pins.get(vehicle.vehicleId) ?? createPin(vehicle);
    const { trip } = vehicle;

    const to = [vehicle.longitude, vehicle.latitude];
    if (to[0] !== pin.to[0] || to[1] !== pin.to[1]) {
        const now = performance.now();
        pin.from = positionOf(pin, now);
        pin.to = to;
        pin.start = now;
        pin.duration = canMove() ? (vehicle.glideSeconds ?? 0) * 1000 : 0;
    }

    const state = !trip ? 'parked' : vehicle.speed > 0 ? 'driving' : 'standing';
    const face = pinFace(state, trip?.stops.length ?? 0, trip?.stops.filter(isCompleted).length ?? 0);
    if (face !== pin.face) {
        pin.face = face;
        pin.element.firstChild.innerHTML = face;
    }

    // Turn the short way round: from 350° to 10° is 20°, not 340°
    pin.angle += (((vehicle.heading ?? 0) - pin.angle) % 360 + 540) % 360 - 180;
    pin.element.style.setProperty('--angle', `${pin.angle}deg`);

    pin.element.classList.toggle('parked', state === 'parked');
    pin.element.classList.toggle('selected', isSelected);
    pin.element.setAttribute('aria-label', [plate(vehicle), trip?.driverName ?? 'parked'].join(', '));
    placeSoon();
}

export function removePin(vehicle) {
    pins.get(vehicle.vehicleId)?.element.remove();
    pins.delete(vehicle.vehicleId);
    placeSoon();
}

export function showAlert(vehicle) {
    const pin = pins.get(vehicle.vehicleId);
    if (!pin) return;
    clearTimeout(pin.alertTimer);
    pin.element.classList.add('alerting');
    pin.alertTimer = setTimeout(() => pin.element.classList.remove('alerting'), 6000);
}

// ---- Moving the view -------------------------------------------------------

let isFollowing = false;        // until the user drags the map away

export function show(vehicles, animate = true) {
    showArea(vehicles.map(v => pins.get(v.vehicleId)?.to).filter(Boolean), { animate });
}

/** Fits all positions in the view. With "following" it then keeps the vehicle in view. */
export function showArea(positions, { animate = true, following = false } = {}) {
    if (!map || positions.length === 0) return;
    isFollowing = following;
    const bounds = positions.reduce((all, at) => all.extend(at), new maplibregl.LngLatBounds(positions[0], positions[0]));
    const { width, covered } = visibleArea();
    const side = Math.min(60, width / 8);
    map.fitBounds(bounds, { padding: { top: 80, bottom: 60, left: side, right: side + covered }, maxZoom: 14, animate });
}

export function follow(vehicle) {
    const pin = pins.get(vehicle.vehicleId);
    if (!map || !pin) return;
    isFollowing = true;
    map.flyTo({ center: pin.to, zoom: Math.max(map.getZoom(), 13.2), offset: [-visibleArea().covered / 2, 0], duration: 900 });
}

/** Moves along when the vehicle that is being followed gets near the edge. */
export function keepInView(vehicle) {
    if (!isFollowing || !map || map.isMoving()) return;
    const { x, y } = map.project([vehicle.longitude, vehicle.latitude]);
    const { left, top, right, bottom, covered } = visibleArea();
    if (x < left + 30 || y < top || x > right - 30 || y > bottom)
        map.easeTo({ center: [vehicle.longitude, vehicle.latitude], offset: [-covered / 2, 0], duration: 900 });
}

// ---- The selected trip -----------------------------------------------------

let trail = [];         // lines on the map, one per stretch at about the same speed
let newest = null;      // the last position, not on the trail yet

const speedOf = speed => speed < 30 ? 'slow' : speed <= 50 ? 'normal' : 'fast';

/** Adds positions to the trail. It stays one behind, because the pin is still gliding to the newest one. */
export function extendTrail(events) {
    for (const { longitude, latitude, speed } of events) {
        if (newest) {
            const line = trail.at(-1);
            const last = line?.geometry.coordinates.at(-1) ?? newest.at;
            if (line?.properties.speed === newest.speed) line.geometry.coordinates.push(newest.at);
            else trail.push({
                type: 'Feature', properties: { speed: newest.speed },
                geometry: { type: 'LineString', coordinates: [last, newest.at] }
            });
        }
        newest = { at: [longitude, latitude], speed: speedOf(speed) };
    }
    drawTrail();
}

function drawTrail() {
    map?.getSource('trail')?.setData({ type: 'FeatureCollection', features: trail });
}

export function drawTripMarks(trip) {
    for (const mark of marks) mark.element.remove();
    const next = nextStop(trip);
    const add = (longitude, latitude, node, title) => {
        node.title = title;
        overlay.prepend(node);          // under the vehicles
        return { element: node, at: [longitude, latitude] };
    };

    // A trip often ends where it began: show the visit that is still to come
    const stops = new Map(trip.stops.map(stop => [`${stop.latitude.toFixed(4)},${stop.longitude.toFixed(4)}`, stop]));
    marks = [
        ...[...stops.values()].map(stop => add(stop.longitude, stop.latitude, stopMark(stop, next), stop.name)),
        ...trip.alerts.map(alert => add(alert.longitude, alert.latitude, element('div', 'alert-mark'), 'Braked harshly'))
    ];
    placeSoon();
}

/** The square for a stop: a check, or its number. */
export function stopMark(stop, next) {
    const node = element('span', `stop-mark ${isCompleted(stop) ? 'done' : stop === next ? 'next' : ''}`);
    node.append(isCompleted(stop) ? icon('check') : String(stop.sequenceNumber));
    return node;
}

export function clearTrip() {
    for (const mark of marks) mark.element.remove();
    marks = [];
    trail = [];
    newest = null;
    drawTrail();
    placeSoon();
}
