// The trips on a time axis: what happened up to now, and the next stop each vehicle is heading for.

import { element, time, isCompleted, nextStop } from './dom.js';

const MINUTE = 60_000;

/** The axis never goes back further than this, so older trips don't have to be loaded. */
export const HISTORY_MINUTES = 120;

/** Shows as many minutes as fit the width. Most of them are before now: only the next stop lies ahead. */
export function createScale(width, now = Date.now()) {
    const minutes = Math.max(width / 6, 45);
    const ahead = Math.min(minutes / 3, 25);
    const start = now - Math.min(minutes - ahead, HISTORY_MINUTES) * MINUTE;
    const end = now + ahead * MINUTE;
    const position = at => (Math.min(Math.max(at, start), end) - start) / (end - start) * 100;
    return { now, start, end, width, position };
}

function mark(className, left, title = '') {
    const node = element('i', className);
    node.style.left = `${left}%`;
    if (title) node.title = title;
    return node;
}

function line(className, from, to) {
    const node = mark(className, from);
    node.style.width = `${Math.max(to - from, 0)}%`;
    return node;
}

export function drawAxis(axis, scale) {
    const labels = [];
    const nowAt = scale.position(scale.now);

    for (let at = Math.ceil(scale.start / (15 * MINUTE)) * 15 * MINUTE; at < scale.end; at += 15 * MINUTE) {
        const left = scale.position(at);
        const room = Math.min(left, 100 - left) / 100 * scale.width;
        const fromNow = Math.abs(left - nowAt) / 100 * scale.width;
        if (room < 16 || fromNow < 74) continue;       // it would be cut off, or run into "now"
        const label = element('span', '', time(at));
        label.style.left = `${left}%`;
        labels.push(label);
    }

    const now = element('span', 'now', `now ${time(scale.now)}`);
    now.style.left = `${nowAt}%`;
    axis.replaceChildren(...labels, now);
}

export function drawTrack(track, trips, scale) {
    const at = value => scale.position(Date.parse(value));
    const isVisible = value => Date.parse(value) >= scale.start;
    const now = scale.position(scale.now);
    const marks = [mark('now', now)];

    for (const trip of trips) {
        if (trip.endedAt && !isVisible(trip.endedAt)) continue;
        const age = trip.endedAt ? ' earlier' : '';
        marks.push(line(`driven${age}`, at(trip.startedAt), trip.endedAt ? at(trip.endedAt) : now));

        for (const stop of trip.stops)
            if (isCompleted(stop) && isVisible(stop.actualArrival))
                marks.push(mark(`stop${age}`, at(stop.actualArrival), `${stop.name}, ${time(stop.actualArrival)}`));

        for (const alert of trip.alerts)
            if (isVisible(alert.occurredAt))
                marks.push(mark(`alert${age}`, at(alert.occurredAt), `Braked harshly, ${time(alert.occurredAt)}`));

        const next = trip.endedAt ? null : nextStop(trip);
        if (!next) continue;
        let left = trip.stops.filter(stop => !isCompleted(stop)).length;
        let end = now;
        if (next.estimatedArrival) {
            end = Math.max(at(next.estimatedArrival), now);
            marks.push(line('ahead', now, end));
            marks.push(mark('stop next', end, `${next.name}, about ${time(next.estimatedArrival)}`));
            left--;
        }
        if (left > 0) {
            const label = mark('later', end, `${left} more ${left === 1 ? 'stop' : 'stops'}`);
            label.textContent = `+${left}`;
            marks.push(label);
        }
    }

    track.replaceChildren(...marks);
}
