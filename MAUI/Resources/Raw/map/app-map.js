// Connects the map of the dashboard to the app. MapView.cs sends the messages in "actions".

import { $ } from './dom.js';
import {
    createMap, updateMapColors, drawPin, removePin, showAlert, show, showArea, follow, keepInView,
    extendTrail, drawTripMarks, clearTrip
} from './map.js';

const vehicles = new Map();     // vehicleId -> vehicle, with its trip and stops
let selected = null;            // the vehicle whose stops are on the map
let hasRoute = false;           // whether its route is there too
let mode = 'fleet';             // or "trip" for one trip, or "place" to choose where a stop is
let tripArea = [];              // everything that has to fit when showing one trip
let stopNumber = 1;             // of the stop that is being placed

const send = message => window.HybridWebView.SendRawMessage(JSON.stringify(message));

function setMode(value) {
    mode = value;
    document.body.className = value;
}

function setRoute(positions) {
    hasRoute = positions.length > 0;
    document.body.classList.toggle('route', hasRoute);      // shows the key
    clearTrip();
    extendTrail(positions);
}

function onTap(vehicleId, place) {
    if (mode === 'place') {
        if (place) choosePlace(place);
    } else if (mode === 'trip') {
        if (vehicleId) follow(vehicles.get(vehicleId));
    } else {
        select(vehicles.get(vehicleId) ?? null);
        send({ type: 'selected', vehicleId });
    }
}

function select(vehicle) {
    const previous = selected;
    selected = vehicle;
    setRoute([]);
    if (previous) drawPin(previous, false);
    if (!vehicle) return;
    drawPin(vehicle, true);
    if (vehicle.trip) drawTripMarks(vehicle.trip);
    follow(vehicle);
}

async function choosePlace({ lat, lng }) {
    const stop = { sequenceNumber: stopNumber, latitude: lat, longitude: lng, name: 'New stop', status: 'Pending' };
    selected = stop;
    drawTripMarks({ stops: [stop], alerts: [] });

    const place = { type: 'picked', latitude: lat, longitude: lng };
    send(place);
    let address = `${lat.toFixed(5)}, ${lng.toFixed(5)}`;
    try {
        const response = await fetch(`https://nominatim.openstreetmap.org/reverse?lat=${lat}&lon=${lng}&format=json`);
        address = (await response.json()).display_name || address;
    } catch (error) {
        console.error(error);       // the coordinates will do
    }
    if (selected === stop) send({ ...place, address });     // unless another place was tapped meanwhile
}

const actions = {
    async start(isNight) {
        document.documentElement.dataset.theme = isNight ? 'dark' : 'light';
        await createMap(onTap);
        send({ type: 'ready' });
    },

    setNight(isNight) {
        document.documentElement.dataset.theme = isNight ? 'dark' : 'light';
        updateMapColors();
    },

    showVehicles(all) {
        const wasEmpty = vehicles.size === 0;
        for (const [id, vehicle] of vehicles) {
            if (all.some(v => v.vehicleId === id)) continue;
            removePin(vehicle);
            vehicles.delete(id);
        }
        for (const vehicle of all) actions.updateVehicle(vehicle);
        if (wasEmpty) show(all, false);
    },

    updateVehicle(changed) {
        const vehicle = Object.assign(vehicles.get(changed.vehicleId) ?? {}, changed);
        vehicles.set(vehicle.vehicleId, vehicle);
        drawPin(vehicle, vehicle === selected);
        if (vehicle !== selected) return;
        if (vehicle.trip) drawTripMarks(vehicle.trip);
        else setRoute([]);
    },

    showRoute(vehicleId, route) {
        if (selected?.vehicleId !== vehicleId || !selected.trip) return;
        setRoute(route);
        drawTripMarks(selected.trip);
    },

    move(vehicleId, position) {
        const vehicle = vehicles.get(vehicleId);
        if (!vehicle) return;
        Object.assign(vehicle, position);
        if (mode === 'trip' || (vehicle === selected && hasRoute)) extendTrail([position]);
        drawPin(vehicle, vehicle === selected);
        if (vehicle === selected || mode === 'trip') keepInView(vehicle);
    },

    follow(vehicleId) {
        if (vehicles.has(vehicleId)) follow(vehicles.get(vehicleId));
    },

    showAlert(vehicleId) {
        if (vehicles.has(vehicleId)) showAlert(vehicles.get(vehicleId));
    },

    clearSelection() {
        select(null);
    },

    showTrip(trip, route, fit) {
        setMode('trip');
        for (const vehicle of vehicles.values()) removePin(vehicle);
        vehicles.clear();
        clearTrip();
        vehicles.set(trip.vehicleId, { vehicleId: trip.vehicleId, vehicleName: trip.vehicleName, ...route.at(-1) });
        tripArea = [...trip.stops, ...route].map(place => [place.longitude, place.latitude]);
        extendTrail(route);
        actions.updateTrip(trip);
        if (fit) showArea(tripArea, { animate: false, following: true });
    },

    updateTrip(trip) {
        drawTripMarks(trip);
        const vehicle = vehicles.get(trip.vehicleId);
        if (!vehicle) return;
        vehicle.trip = trip.isOver ? null : trip;
        if (vehicle.latitude) drawPin(vehicle, false);
    },

    pickPlace(number) {
        setMode('place');
        stopNumber = number;
    }
};

$('show-all').addEventListener('click', () => {
    if (mode === 'trip') return showArea(tripArea, { following: true });
    onTap(null);
    show([...vehicles.values()]);
});

window.addEventListener('HybridWebViewMessageReceived', event => {
    const { action, arguments: values } = JSON.parse(event.detail.message);
    actions[action](...values);
});

send({ type: 'loaded' });
