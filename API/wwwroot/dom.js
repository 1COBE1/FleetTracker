// Small helpers that the other modules share.

export const $ = id => document.getElementById(id);

/** Creates an element. Text goes in as text, so names from the API can't inject HTML. */
export function element(tag, className = '', text = '') {
    const node = document.createElement(tag);
    node.className = className;
    node.textContent = text;
    return node;
}

/** One of the icons at the top of index.html. */
export function icon(name) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class', 'icon');
    svg.setAttribute('aria-hidden', 'true');
    svg.innerHTML = `<use href="#icon-${name}"/>`;
    return svg;
}

const clock = new Intl.DateTimeFormat([], { hour: '2-digit', minute: '2-digit' });
export const time = value => value ? clock.format(new Date(value)) : '';

export const isCompleted = stop => stop.status === 'Completed';
export const nextStop = trip => trip.stops.find(stop => !isCompleted(stop));

/** What identifies a vehicle everywhere on the page. */
export const plate = vehicle => vehicle.licensePlate || vehicle.vehicleName;

const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
export const canMove = () => !reducedMotion.matches;
