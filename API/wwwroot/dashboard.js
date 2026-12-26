// The live dashboard. It loads the read models once, then keeps them current from SignalR.

const $ = id => document.getElementById(id);

const vehicles = new Map();     // vehicleId -> { ...vehicle, trip, row, marker }
let summary = { trips: 0, distanceKm: 0, stopsCompleted: 0, alerts: 0 };
let selected = null;            // { vehicleId, tripId, stops, events, trail, ... }

// ---- Formatting ------------------------------------------------------------

const clock = new Intl.DateTimeFormat([], { hour: '2-digit', minute: '2-digit' });
const clockWithSeconds = new Intl.DateTimeFormat([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
const whole = new Intl.NumberFormat([], { maximumFractionDigits: 0 });
const oneDecimal = new Intl.NumberFormat([], { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const time = value => value ? clock.format(new Date(value)) : '';

/** Creates an element. Text goes in as text, so names from the API can't inject HTML. */
function element(tag, className, text = '') {
    const node = document.createElement(tag);
    node.className = className;
    node.textContent = text;
    return node;
}

async function get(path) {
    const response = await fetch(path);
    if (!response.ok) throw new Error(`${path}: ${response.status}`);
    return response.json();
}

// ---- Map -------------------------------------------------------------------

const map = L.map('map', { zoomControl: false }).setView([41.9981, 21.4254], 12);
L.control.zoom({ position: 'bottomright' }).addTo(map);
L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
    maxZoom: 19,
    attribution: '© <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
}).addTo(map);
map.on('zoomstart', () => map.getContainer().classList.add('zooming'));
map.on('zoomend', () => setTimeout(() => map.getContainer().classList.remove('zooming'), 50));
map.on('click', () => select(null));

const tripLayer = L.layerGroup().addTo(map);

function createMarker(vehicle) {
    const icon = L.divIcon({
        className: 'marker',
        iconSize: [28, 28],
        html: `<svg viewBox="0 0 28 28"><path d="M14 3l8.5 21L14 19.5 5.5 24z"/><circle cx="14" cy="14" r="7"/></svg>`
    });
    const marker = L.marker([vehicle.latitude, vehicle.longitude], { icon, title: vehicle.vehicleName, alt: vehicle.vehicleName })
        .on('click', () => select(vehicle.vehicleId))
        .addTo(map);
    marker.angle = 0;
    return marker;
}

function drawMarker(vehicle) {
    if (vehicle.latitude === 0 && vehicle.longitude === 0) return;      // hasn't reported yet

    vehicle.marker ??= createMarker(vehicle);
    const icon = vehicle.marker.getElement();
    icon.style.setProperty('--glide', `${vehicle.glideSeconds ?? 0}s`);
    vehicle.marker.setLatLng([vehicle.latitude, vehicle.longitude]);

    // Turn the short way round: from 350° to 10° is 20°, not 340°
    const { marker } = vehicle;
    marker.angle += (((vehicle.heading ?? 0) - marker.angle) % 360 + 540) % 360 - 180;
    icon.firstElementChild.style.rotate = `${marker.angle}deg`;

    icon.classList.toggle('standing', !(vehicle.speed > 0));
    icon.classList.toggle('parked', !vehicle.trip);
    icon.classList.toggle('selected', selected?.vehicleId === vehicle.vehicleId);
}

function showAll() {
    const positions = [...vehicles.values()].filter(v => v.marker).map(v => v.marker.getLatLng());
    if (positions.length > 0) map.fitBounds(L.latLngBounds(positions), { padding: [60, 60], maxZoom: 15 });
}

// ---- Side panel ------------------------------------------------------------

function drawSummary() {
    const driving = [...vehicles.values()].filter(v => v.trip).length;
    $('on-the-road').textContent = `${driving} of ${vehicles.size}`;
    $('distance').textContent = whole.format(summary.distanceKm);
    $('stops').textContent = whole.format(summary.stopsCompleted);
    $('alerts').textContent = whole.format(summary.alerts);
    $('no-vehicles').hidden = vehicles.size > 0;
}

function createRow(vehicle) {
    const row = $('vehicle-row').content.cloneNode(true).firstElementChild;
    row.firstElementChild.addEventListener('click', () =>
        select(selected?.vehicleId === vehicle.vehicleId ? null : vehicle.vehicleId));
    $('vehicles').append(row);
    return row;
}

function drawRow(vehicle) {
    vehicle.row ??= createRow(vehicle);
    const { row, trip } = vehicle;
    const set = (part, text) => { row.querySelector(part).textContent = text; };

    set('.name', vehicle.vehicleName);
    set('.speed', !trip ? 'Parked' : vehicle.speed > 0 ? `${whole.format(vehicle.speed)} km/h` : 'At a stop');
    set('.driver', trip?.driverName ?? 'Between trips');
    set('.arrival', !trip ? '' : trip.stopsCompleted >= trip.stopsTotal
        ? 'All stops done'
        : [`Stop ${trip.stopsCompleted + 1} of ${trip.stopsTotal}`, time(trip.estimatedArrival)].filter(Boolean).join(', '));

    const button = row.firstElementChild;
    button.classList.toggle('parked', !trip);
    button.setAttribute('aria-pressed', selected?.vehicleId === vehicle.vehicleId);

    const progress = row.querySelector('.progress');
    const total = trip?.stopsTotal ?? 0;
    if (progress.childElementCount !== total)
        progress.replaceChildren(...Array.from({ length: total }, () => document.createElement('i')));
    [...progress.children].forEach((piece, i) => { piece.className = i < trip.stopsCompleted ? 'done' : ''; });
}

function draw(vehicle) {
    drawRow(vehicle);
    drawMarker(vehicle);
    if (selected?.vehicleId === vehicle.vehicleId) drawTripFigures(vehicle);
}

const activityIcons = { start: '▸', stop: '✓', alert: '!', end: '■' };

function addActivity(kind, text, at = new Date()) {
    const item = element('li', kind);
    item.append(element('span', 'icon', activityIcons[kind]), element('span', '', text), element('time', '', time(at)));
    $('activity').prepend(item);
    while ($('activity').childElementCount > 30) $('activity').lastElementChild.remove();
    $('no-activity').hidden = true;
}

function addAlert({ vehicleName, decelerationG, occurredAt }) {
    addActivity('alert', `${vehicleName} braked harshly (${oneDecimal.format(decelerationG)} g)`, occurredAt);
}

// ---- Selected trip ---------------------------------------------------------

async function select(vehicleId) {
    const previous = vehicles.get(selected?.vehicleId);
    const vehicle = vehicles.get(vehicleId);

    selected = vehicle ? { vehicleId, tripId: vehicle.trip?.tripId, stops: [], events: [], eventCount: 0, waiting: [] } : null;
    tripLayer.clearLayers();
    if (previous) draw(previous);
    $('trip').hidden = !vehicle?.trip;
    if (!vehicle) return;

    draw(vehicle);
    if (vehicle.marker) map.flyTo(vehicle.marker.getLatLng(), Math.max(map.getZoom(), 14), { duration: .8 });
    if (vehicle.trip) await loadTrip(selected, vehicle);
}

async function loadTrip(selection, vehicle) {
    $('trip-vehicle').textContent = vehicle.vehicleName;
    $('trip-driver').textContent = vehicle.trip.driverName;
    $('trip-stops').replaceChildren();
    $('trip-events').replaceChildren();
    $('trip-event-count').textContent = '';

    // The trip so far comes from its events, the same ones a replay uses
    const [stops, replay] = await Promise.all([
        get(`/api/trips/${selection.tripId}/stops`),
        get(`/api/trips/${selection.tripId}/replay`)
    ]);
    if (selected !== selection) return;     // something else was picked meanwhile

    // Updates that arrived while loading, unless the replay already has them
    const lastLoaded = Date.parse(replay.events.at(-1)?.timestamp ?? 0);
    const missed = selection.waiting.filter(e => Date.parse(e.timestamp) > lastLoaded);
    selection.waiting = null;

    selection.stops = stops;
    selection.trail = L.polyline([], { color: '#0B6EF3', weight: 5, opacity: .75, interactive: false }).addTo(tripLayer);
    for (const event of [...replay.events, ...missed]) addTripEvent(selection, event);

    drawStops();
    drawTripEvents();
}

function addTripEvent(selection, event) {
    if (selection.waiting) {
        selection.waiting.push(event);
        return;
    }

    selection.eventCount++;
    selection.events.push(event);
    if (selection.events.length > 6) selection.events.shift();

    if (event.eventType === 'LocationUpdated') {
        // One update behind, because the marker is still gliding to the newest position
        if (selection.nextPoint) selection.trail.addLatLng(selection.nextPoint);
        selection.nextPoint = [event.latitude, event.longitude];
    }
}

/** Adds a live event to the open trip, if it is about that one. */
function onTripEvent(tripId, event) {
    if (selected?.tripId !== tripId) return;
    addTripEvent(selected, event);
    if (!selected.waiting) drawTripEvents();
}

function drawTripFigures(vehicle) {
    if (!vehicle.trip) return;
    $('trip-speed').textContent = whole.format(vehicle.speed ?? 0);
    $('trip-distance').textContent = oneDecimal.format(vehicle.trip.distanceTraveled);
    $('trip-alerts').textContent = whole.format(vehicle.trip.alertsCount);
}

function drawStops() {
    const next = selected.stops.find(s => s.status !== 'Completed');
    selected.stopLayer?.remove();
    selected.stopLayer = L.layerGroup().addTo(tripLayer);

    $('trip-stops').replaceChildren(...selected.stops.map(stop => {
        const state = stop.status === 'Completed' ? 'completed' : stop === next ? 'next' : 'pending';
        const label = state === 'completed' ? '✓' : String(stop.sequenceNumber);

        L.marker([stop.latitude, stop.longitude], {
            icon: L.divIcon({ className: `stop-marker ${state}`, iconSize: [24, 24], html: label }),
            zIndexOffset: -500, title: stop.name, alt: `Stop ${stop.sequenceNumber}: ${stop.name}`
        }).addTo(selected.stopLayer);

        const item = element('li', state);
        item.append(
            element('span', 'number', label),
            element('span', 'place', stop.name),
            element('time', '', state === 'completed' ? time(stop.actualArrival)
                : state === 'next' && stop.estimatedArrival ? `about ${time(stop.estimatedArrival)}` : ''));
        return item;
    }));
}

function drawTripEvents() {
    $('trip-event-count').textContent = `(${whole.format(selected.eventCount)})`;
    $('trip-events').replaceChildren(...[...selected.events].reverse().map(event => {
        const item = element('li', '');
        const detail = event.eventType === 'LocationUpdated' ? `${whole.format(event.speed)} km/h`
            : event.eventType === 'HarshBrakeReported' ? `${oneDecimal.format(event.decelerationG)} g`
            : event.stopName ?? '';
        item.append(
            element('time', '', clockWithSeconds.format(new Date(event.timestamp))),
            element('span', '', event.eventType),
            element('span', 'detail', detail));
        return item;
    }));
}

// ---- Live updates ----------------------------------------------------------

const vehicleOf = tripId => [...vehicles.values()].find(v => v.trip?.tripId === tripId);

const handlers = {
    FleetUpdate(update) {
        const vehicle = vehicles.get(update.vehicleId);
        if (!vehicle) return loadSoon();        // registered after this page was opened

        const at = Date.parse(update.timestamp);
        const sinceLast = (at - Date.parse(vehicle.lastUpdateUtc)) / 1000;
        if (sinceLast <= 0) return;             // already in what we loaded

        Object.assign(vehicle, {
            latitude: update.latitude, longitude: update.longitude,
            speed: update.speed, heading: update.heading,
            lastUpdateUtc: update.timestamp, glideSeconds: Math.min(sinceLast, 3)
        });
        if (vehicle.trip) vehicle.trip.distanceTraveled += update.distanceDelta;
        summary.distanceKm += update.distanceDelta;

        onTripEvent(update.tripId, { eventType: 'LocationUpdated', ...update });
        draw(vehicle);
        drawSummary();
        if (selected?.vehicleId === vehicle.vehicleId) keepInView(vehicle);
    },

    EtaChanged({ tripId, stopId, estimatedArrival }) {
        const vehicle = vehicleOf(tripId);
        if (!vehicle) return;
        vehicle.trip.estimatedArrival = estimatedArrival;
        drawRow(vehicle);

        const stop = selected?.tripId === tripId && selected.stops.find(s => s.stopId === stopId);
        if (!stop) return;
        const changed = time(stop.estimatedArrival) !== time(estimatedArrival);
        stop.estimatedArrival = estimatedArrival;
        if (changed) drawStops();
    },

    StopCompleted({ tripId, stopId, stopName, arrivedAt }) {
        const vehicle = vehicleOf(tripId);
        if (!vehicle || Date.parse(arrivedAt) <= vehicle.loadedUntil) return;
        vehicle.trip.stopsCompleted = Math.min(vehicle.trip.stopsCompleted + 1, vehicle.trip.stopsTotal);
        addActivity('stop', `${vehicle.vehicleName} reached ${stopName}`, arrivedAt);
        drawRow(vehicle);
        loadSummarySoon();

        onTripEvent(tripId, { eventType: 'StopCompleted', stopName, timestamp: arrivedAt });
        const stop = selected?.tripId === tripId && selected.stops.find(s => s.stopId === stopId);
        if (!stop) return;
        Object.assign(stop, { status: 'Completed', actualArrival: arrivedAt });
        drawStops();
    },

    SafetyAlert(alert) {
        const { tripId, vehicleId, decelerationG, occurredAt } = alert;
        const vehicle = vehicles.get(vehicleId);
        addAlert(alert);
        loadSummarySoon();
        if (!vehicle) return;

        if (vehicle.trip?.tripId === tripId) vehicle.trip.alertsCount++;
        const icon = vehicle.marker?.getElement();
        icon?.classList.add('alerting');
        setTimeout(() => icon?.classList.remove('alerting'), 4000);
        onTripEvent(tripId, { eventType: 'HarshBrakeReported', decelerationG, timestamp: occurredAt });
        draw(vehicle);
    },

    TripStatusChanged(trip) {
        const vehicle = vehicles.get(trip.vehicleId);
        if (!vehicle) return loadSoon();

        const started = trip.status === 'InProgress';
        if (started && vehicle.trip?.tripId === trip.tripId) return;    // already in what we loaded

        vehicle.trip = started ? trip : null;
        if (!started) vehicle.speed = 0;
        addActivity(started ? 'start' : 'end', started
            ? `${vehicle.vehicleName} left with ${trip.driverName}`
            : `${vehicle.vehicleName} finished, ${oneDecimal.format(trip.distanceTraveled)} km`);
        loadSummarySoon();

        // The open trip ended, or the open vehicle set off again
        if (selected?.vehicleId === vehicle.vehicleId) select(started ? vehicle.vehicleId : null);
        draw(vehicle);
        drawSummary();
    }
};

function keepInView(vehicle) {
    const position = map.latLngToContainerPoint([vehicle.latitude, vehicle.longitude]);
    const size = map.getSize();
    const right = $('trip').hidden || size.x < 700 ? 60 : 360;      // the trip card covers this part
    if (position.x < 60 || position.y < 60 || position.x > size.x - right || position.y > size.y - 60)
        map.panTo([vehicle.latitude, vehicle.longitude]);
}

// ---- Loading and connecting ------------------------------------------------

let early = [];         // live updates that arrive while loading; null when loaded
let firstLoad = true;

async function load() {
    early ??= [];
    const [all, active] = await Promise.all([get('/api/vehicles'), get('/api/trips/active'), loadSummary()]);

    // Gone when the API came back with another database, like a restarted demo
    for (const [id, vehicle] of vehicles) {
        if (all.some(v => v.vehicleId === id)) continue;
        if (selected?.vehicleId === id) select(null);
        vehicle.row.remove();
        vehicle.marker?.remove();
        vehicles.delete(id);
    }

    for (const loaded of all) {
        const vehicle = vehicles.get(loaded.vehicleId) ?? {};
        vehicles.set(loaded.vehicleId, Object.assign(vehicle, loaded, {
            trip: active.find(t => t.tripId === loaded.activeTripId) ?? null,
            loadedUntil: Date.parse(loaded.lastUpdateUtc), glideSeconds: 0
        }));
        draw(vehicle);
    }
    drawSummary();

    if (firstLoad) {
        firstLoad = false;
        showAll();
        for (const alert of (await get('/api/dashboard/alerts?limit=10')).reverse()) addAlert(alert);
    } else if (selected) {
        select(selected.vehicleId);     // it may have moved on while we were disconnected
    }

    const missed = early;
    early = null;
    for (const [method, payload] of missed) handlers[method](payload);
}

async function loadSummary() {
    const midnight = new Date();
    midnight.setHours(0, 0, 0, 0);
    summary = await get(`/api/dashboard/summary?since=${encodeURIComponent(midnight.toISOString())}`);
    drawSummary();
}

/** Runs once, shortly after the last of several calls in a row. */
function soon(action) {
    let timer;
    return () => {
        clearTimeout(timer);
        timer = setTimeout(() => action().catch(console.error), 300);
    };
}
const loadSoon = soon(load);
const loadSummarySoon = soon(loadSummary);

function showConnection(text, live = false) {
    $('connection').textContent = text;
    $('connection').classList.toggle('live', live);
}

const connection = new signalR.HubConnectionBuilder()
    .withUrl('/fleetHub')
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 })
    .configureLogging(signalR.LogLevel.Error)
    .build();

for (const [method, handle] of Object.entries(handlers))
    connection.on(method, payload => early ? early.push([method, payload]) : handle(payload));

async function connect() {
    try {
        if (connection.state === signalR.HubConnectionState.Disconnected) await connection.start();
        await load();       // after connecting, so nothing falls in between
        showConnection('Live', true);
    } catch (error) {
        console.error(error);
        showConnection('Can’t reach the API');
        setTimeout(connect, 3000);
    }
}

connection.onreconnecting(() => showConnection('Reconnecting'));
connection.onreconnected(connect);

$('show-all').addEventListener('click', () => { select(null); showAll(); });
$('close-trip').addEventListener('click', () => select(null));
document.addEventListener('keydown', e => { if (e.key === 'Escape') select(null); });

connect();
