// The live dashboard. It loads the read models once, then keeps them current from SignalR.

import { $, element, icon, time, plate, isCompleted, nextStop } from './dom.js';
import { HISTORY_MINUTES, createScale, drawAxis, drawTrack } from './timeline.js';
import {
    createMap, updateMapColors, drawPin, removePin, showAlert, show, follow, keepInView,
    extendTrail, drawTripMarks, stopMark, clearTrip
} from './map.js';

const vehicles = new Map();     // vehicleId -> { ...vehicle, trips, trip, row }
let summary = { trips: 0, distanceKm: 0, stopsCompleted: 0, alerts: 0 };
let selected = null;            // { vehicle, trip, events, eventCount, waiting }

const clockWithSeconds = new Intl.DateTimeFormat([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
const whole = new Intl.NumberFormat([], { maximumFractionDigits: 0 });
const oneDecimal = new Intl.NumberFormat([], { minimumFractionDigits: 1, maximumFractionDigits: 1 });

async function get(path) {
    const response = await fetch(path);
    if (!response.ok) throw new Error(`${path}: ${response.status}`);
    return response.json();
}

// ---- Drawing vehicles ------------------------------------------------------

const changed = new Set();

/** Draws a vehicle once per frame, however many updates came in. */
function draw(vehicle) {
    if (changed.size === 0) requestAnimationFrame(drawChanged);
    changed.add(vehicle);
}

function drawChanged() {
    const scale = createScale($('axis').clientWidth);
    for (const vehicle of changed) {
        if (!vehicles.has(vehicle.vehicleId)) continue;     // removed meanwhile
        const isSelected = selected?.vehicle === vehicle;
        drawRow(vehicle, isSelected, scale);
        drawPin(vehicle, isSelected);
        if (isSelected) drawTripFigures();
    }
    changed.clear();
    drawSummary();
}

function drawBoard() {
    drawAxis($('axis'), createScale($('axis').clientWidth));
    for (const vehicle of vehicles.values()) draw(vehicle);
}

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
        select(selected?.vehicle === vehicle ? null : vehicle.vehicleId));
    $('vehicles').append(row);
    return row;
}

function drawRow(vehicle, isSelected, scale) {
    vehicle.row ??= createRow(vehicle);
    const { row, trip, trips } = vehicle;
    const set = (part, text) => { row.querySelector(part).textContent = text; };

    set('.plate', plate(vehicle));
    set('.driver', trip?.driverName ?? 'Between trips');
    set('.speed', !trip ? 'Parked' : vehicle.speed > 0 ? `${whole.format(vehicle.speed)} km/h` : 'At a stop');

    const next = trip && nextStop(trip);
    set('.arrival', !trip ? parkedSince(vehicle) : !next ? 'All stops done'
        : [`Stop ${next.sequenceNumber} of ${trip.stops.length}`, time(next.estimatedArrival)].filter(Boolean).join(', '));

    row.firstElementChild.setAttribute('aria-pressed', isSelected);
    drawTrack(row.querySelector('.track'), trips, scale);
}

const lastTrip = vehicle => vehicle.trips.findLast(trip => trip.endedAt);
const parkedSince = vehicle => lastTrip(vehicle) ? `since ${time(lastTrip(vehicle).endedAt)}` : '';

// ---- Activity --------------------------------------------------------------

const activityIcons = { start: 'start', stop: 'check', alert: 'alert', end: 'end' };

function addActivity(kind, text, at) {
    const item = element('li', kind);
    item.append(icon(activityIcons[kind]), element('span', '', text), element('time', '', time(at)));
    $('activity').prepend(item);
    while ($('activity').childElementCount > 30) $('activity').lastElementChild.remove();
    $('no-activity').hidden = true;
}

const describe = {
    start: (vehicle, trip) => ['start', `${plate(vehicle)} left with ${trip.driverName}`, trip.startedAt],
    stop: (vehicle, stop) => ['stop', `${plate(vehicle)} reached ${stop.name}`, stop.actualArrival],
    alert: (vehicle, alert) => ['alert', `${plate(vehicle)} braked harshly (${oneDecimal.format(alert.decelerationG)} g)`, alert.occurredAt],
    end: (vehicle, trip) => ['end', `${plate(vehicle)} finished, ${oneDecimal.format(trip.distanceTraveled)} km`, trip.endedAt]
};

/** What happened before this page was opened, from the trips it loaded. */
function addEarlierActivity() {
    const earlier = [...vehicles.values()].flatMap(vehicle => vehicle.trips.flatMap(trip => [
        describe.start(vehicle, trip),
        ...trip.stops.filter(isCompleted).map(stop => describe.stop(vehicle, stop)),
        ...trip.alerts.map(alert => describe.alert(vehicle, alert)),
        ...(trip.endedAt ? [describe.end(vehicle, trip)] : [])
    ]));
    earlier.sort((a, b) => Date.parse(a[2]) - Date.parse(b[2]));
    for (const activity of earlier.slice(-30)) addActivity(...activity);
}

// ---- Selected vehicle ------------------------------------------------------

async function select(vehicleId, { move = true } = {}) {
    const previous = selected?.vehicle;
    const vehicle = vehicles.get(vehicleId);

    selected = vehicle ? { vehicle, trip: vehicle.trip, events: [], eventCount: 0, waiting: [] } : null;
    clearTrip();
    if (previous) draw(previous);
    $('trip').hidden = !vehicle;
    if (!vehicle) return;

    draw(vehicle);
    drawTrip();
    if (move) {
        follow(vehicle);
        if ($('vehicles').closest('.board').scrollHeight > $('vehicles').closest('.board').clientHeight)
            vehicle.row?.scrollIntoView({ block: 'nearest' });
    }
    if (vehicle.trip) await loadEvents(selected);
}

function drawTrip() {
    const { vehicle, trip } = selected;
    $('trip').classList.toggle('driving', Boolean(trip));
    $('trip-vehicle').textContent = plate(vehicle);
    $('trip-driver').textContent = [trip?.driverName ?? 'Between trips', vehicle.vehicleName]
        .filter(text => text && text !== plate(vehicle)).join(', ');
    $('trip-details').hidden = !trip;
    $('trip-parked').hidden = Boolean(trip);

    if (trip) {
        drawStops();
        drawEvents();
        return;
    }
    const last = lastTrip(vehicle);
    $('trip-parked').textContent = last
        ? `Parked since ${time(last.endedAt)}, after ${oneDecimal.format(last.distanceTraveled)} km with ${last.driverName}.`
        : 'Parked. No trips in the last hours.';
}

function drawTripFigures() {
    const { vehicle, trip } = selected;
    if (!trip) return;
    $('trip-speed').textContent = whole.format(vehicle.speed ?? 0);
    $('trip-distance').textContent = oneDecimal.format(trip.distanceTraveled);
    $('trip-alerts').textContent = whole.format(trip.alerts.length);
}

function drawStops() {
    const { trip } = selected;
    const next = nextStop(trip);
    drawTripMarks(trip);
    $('trip-stops').replaceChildren(...trip.stops.map(stop => {
        const item = element('li');
        item.append(
            stopMark(stop, next),
            element('span', '', stop.name),
            element('time', '', isCompleted(stop) ? time(stop.actualArrival)
                : stop === next && stop.estimatedArrival ? `about ${time(stop.estimatedArrival)}` : ''));
        return item;
    }));
}

/** The trip so far comes from its events, the same ones a replay uses. */
async function loadEvents(selection) {
    const replay = await get(`/api/trips/${selection.trip.tripId}/replay`);
    if (selected !== selection) return;     // something else was picked meanwhile

    // Updates that arrived while loading, unless the replay already has them
    const lastLoaded = Date.parse(replay.events.at(-1)?.timestamp ?? 0);
    const missed = selection.waiting.filter(e => Date.parse(e.timestamp) > lastLoaded);
    selection.waiting = null;
    addEvents(selection, [...replay.events, ...missed]);
}

function addEvents(selection, events) {
    selection.eventCount += events.length;
    selection.events = [...selection.events, ...events].slice(-4);
    extendTrail(events.filter(e => e.eventType === 'LocationUpdated'));
    drawEvents();
}

/** Adds a live event to the open trip, if it is about that one. */
function onTripEvent(tripId, event) {
    if (selected?.trip?.tripId !== tripId) return;
    if (selected.waiting) selected.waiting.push(event);
    else addEvents(selected, [event]);
}

function drawEvents() {
    $('trip-event-count').textContent = selected.waiting ? '' : `(${whole.format(selected.eventCount)})`;
    $('trip-events').replaceChildren(...[...selected.events].reverse().map(event => {
        const item = element('li');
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
        if (selected?.vehicle === vehicle) keepInView(vehicle);
    },

    EtaChanged({ tripId, stopId, estimatedArrival }) {
        const vehicle = vehicleOf(tripId);
        const stop = vehicle?.trip.stops.find(s => s.stopId === stopId);
        if (!stop) return;
        const isNewTime = time(stop.estimatedArrival) !== time(estimatedArrival);
        stop.estimatedArrival = estimatedArrival;
        draw(vehicle);
        if (isNewTime && selected?.vehicle === vehicle) drawStops();
    },

    StopCompleted({ tripId, stopId, stopName, arrivedAt }) {
        const vehicle = vehicleOf(tripId);
        const stop = vehicle?.trip.stops.find(s => s.stopId === stopId);
        if (!stop || isCompleted(stop)) return;     // completed: already in what we loaded
        Object.assign(stop, { status: 'Completed', actualArrival: arrivedAt });
        addActivity(...describe.stop(vehicle, stop));
        draw(vehicle);
        loadSummarySoon();

        onTripEvent(tripId, { eventType: 'StopCompleted', stopName, timestamp: arrivedAt });
        if (selected?.vehicle === vehicle) drawStops();
    },

    SafetyAlert(alert) {
        const vehicle = vehicles.get(alert.vehicleId);
        const { trip } = vehicle ?? {};
        const isKnown = a => Date.parse(a.occurredAt) === Date.parse(alert.occurredAt);
        if (trip?.tripId !== alert.tripId || trip.alerts.some(isKnown)) return;
        trip.alerts.push(alert);
        addActivity(...describe.alert(vehicle, alert));
        draw(vehicle);
        showAlert(vehicle);
        loadSummarySoon();

        onTripEvent(alert.tripId, { eventType: 'HarshBrakeReported', decelerationG: alert.decelerationG, timestamp: alert.occurredAt });
        if (selected?.vehicle === vehicle) drawTripMarks(trip);
    },

    TripStatusChanged(trip) {
        const vehicle = vehicles.get(trip.vehicleId);
        if (!vehicle) return loadSoon();

        const known = vehicle.trips.find(t => t.tripId === trip.tripId);
        if (known?.status === trip.status) return;      // already in what we loaded
        setTrips(vehicle, [...vehicle.trips.filter(t => t !== known), trip]);
        if (trip.endedAt) vehicle.speed = 0;
        addActivity(...describe[trip.endedAt ? 'end' : 'start'](vehicle, trip));
        draw(vehicle);
        loadSummarySoon();
        if (selected?.vehicle === vehicle) select(vehicle.vehicleId, { move: false }).catch(console.error);
    }
};

function setTrips(vehicle, trips) {
    vehicle.trips = trips;
    vehicle.trip = trips.find(trip => !trip.endedAt) ?? null;
}

// ---- Loading and connecting ------------------------------------------------

let early = [];         // live updates that arrive while loading; null when loaded
let firstLoad = true;

async function load() {
    early ??= [];
    const since = new Date(Date.now() - HISTORY_MINUTES * 60_000).toISOString();
    const [all, trips] = await Promise.all([
        get('/api/vehicles'), get(`/api/dashboard/timeline?since=${since}`), loadSummary()]);

    const wasEmpty = vehicles.size === 0;

    // Gone when the API came back with another database, like a restarted demo
    for (const [id, vehicle] of vehicles) {
        if (all.some(v => v.vehicleId === id)) continue;
        if (selected?.vehicle === vehicle) select(null);
        vehicle.row?.remove();
        removePin(vehicle);
        vehicles.delete(id);
    }

    for (const loaded of all) {
        const vehicle = Object.assign(vehicles.get(loaded.vehicleId) ?? {}, loaded, { glideSeconds: 0 });
        setTrips(vehicle, trips.filter(trip => trip.vehicleId === loaded.vehicleId));
        vehicles.set(loaded.vehicleId, vehicle);
        drawPin(vehicle, false);
    }
    drawBoard();

    if (wasEmpty) show([...vehicles.values()], false);
    if (firstLoad) {
        firstLoad = false;
        addEarlierActivity();
    } else if (selected) {
        await select(selected.vehicle.vehicleId, { move: false });      // it may have moved on while we were disconnected
    }

    const missed = early;
    early = null;
    for (const [method, payload] of missed) handlers[method](payload);
}

async function loadSummary() {
    const midnight = new Date();
    midnight.setHours(0, 0, 0, 0);
    summary = await get(`/api/dashboard/summary?since=${midnight.toISOString()}`);
    drawSummary();
}

/** Several calls in a row run it once. It doesn't wait for them to end: with many vehicles they never do. */
function soon(action) {
    let timer = 0;
    return () => {
        timer ||= setTimeout(() => {
            timer = 0;
            action().catch(console.error);
        }, 300);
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
    connection.on(method, payload => { early ? early.push([method, payload]) : handle(payload); });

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

// ---- Buttons, keys and colors ----------------------------------------------

const pick = vehicleId => select(vehicleId).catch(console.error);

$('show-all').addEventListener('click', () => { pick(null); show([...vehicles.values()]); });
$('close-trip').addEventListener('click', () => pick(null));
document.addEventListener('keydown', e => { if (e.key === 'Escape') pick(null); });

const systemIsDark = matchMedia('(prefers-color-scheme: dark)');
systemIsDark.addEventListener('change', updateMapColors);

$('theme').addEventListener('click', () => {
    const { dataset } = document.documentElement;
    const isDark = dataset.theme ? dataset.theme === 'dark' : systemIsDark.matches;
    if (isDark === systemIsDark.matches) localStorage.theme = dataset.theme = isDark ? 'light' : 'dark';
    else {      // back to what the system uses, so follow that again
        delete dataset.theme;
        delete localStorage.theme;
    }
    updateMapColors();
});

window.addEventListener('resize', drawBoard);
setInterval(drawBoard, 10_000);     // "now" moves on, also when nothing happens

await createMap(pick);
connect();
