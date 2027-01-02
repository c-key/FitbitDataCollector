import { request } from './api.js';
import { svg } from './svg.js';
import { duration, number } from './time.js';

const WIDTH = 640;
const SHAPE_HEIGHT = 360;
const CURVE_HEIGHT = 110;
const MARGIN = 12;

const byId = id => document.getElementById(id);
const plain = value => value.toLocaleString('de-DE', { maximumFractionDigits: 0 });

/** Zeichnet die Form der Strecke. Ohne Karte verlässt keine Koordinate den Collector. */
function drawShape(points) {
  const placed = points.filter(p => p.x !== null);
  const xs = placed.map(p => p.x);
  const ys = placed.map(p => p.y);
  const [left, right, bottom, top] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
  // Ohne Mindestgröße teilt eine Runde auf der Stelle durch null.
  const scale = Math.min((WIDTH - 2 * MARGIN) / Math.max(right - left, 50), (SHAPE_HEIGHT - 2 * MARGIN - 20) / Math.max(top - bottom, 50));
  const x = p => WIDTH / 2 + (p.x - (left + right) / 2) * scale;
  const y = p => (SHAPE_HEIGHT - 20) / 2 - (p.y - (bottom + top) / 2) * scale;

  const image = svg('svg', { viewBox: `0 0 ${WIDTH} ${SHAPE_HEIGHT}`, role: 'img', 'aria-label': 'Form der Strecke, Norden ist oben' });
  const marker = svg('circle', { r: 7, class: 'marker', visibility: 'hidden' });
  const [start, end] = [placed[0], placed.at(-1)];
  const bar = [10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000].findLast(m => m * scale <= WIDTH / 4) ?? 10;
  const baseline = SHAPE_HEIGHT - 8;
  image.append(
    svg('polyline', { points: placed.map(p => `${x(p).toFixed(1)},${y(p).toFixed(1)}`).join(' '), class: 'route' }),
    svg('circle', { cx: x(end), cy: y(end), r: 6, class: 'end' }),
    svg('circle', { cx: x(start), cy: y(start), r: 4, class: 'start' }),
    svg('path', { d: `M${MARGIN} ${baseline - 6}v6h${bar * scale}v-6`, class: 'scale' }),
    svg('text', { x: MARGIN + bar * scale + 8, y: baseline }, bar < 1000 ? `${bar} m` : `${plain(bar / 1000)} km`),
    marker);

  return {
    image,
    mark(point) {
      marker.setAttribute('visibility', point.x === null ? 'hidden' : 'visible');
      if (point.x !== null) {
        marker.setAttribute('cx', x(point));
        marker.setAttribute('cy', y(point));
      }
    },
  };
}

/** Zeichnet einen Wert über der Distanz. */
function drawCurve(points, { key, label, unit }, onPoint) {
  const total = Math.max(points.at(-1).meters, 1);
  const measured = points.filter(p => p[key] !== null);
  const values = measured.map(p => p[key]);
  const [low, high] = [Math.min(...values), Math.max(...values)];
  const x = p => p.meters / total * WIDTH;
  const y = p => CURVE_HEIGHT - MARGIN - (p[key] - low) / Math.max(high - low, 1) * (CURVE_HEIGHT - 2 * MARGIN);

  const image = svg('svg', { viewBox: `0 0 ${WIDTH} ${CURVE_HEIGHT}`, role: 'img', 'aria-label': `${label} über der Distanz` });
  const marker = svg('line', { y1: 0, y2: CURVE_HEIGHT, class: 'marker', visibility: 'hidden' });
  image.append(
    svg('line', { x1: 0, x2: WIDTH, y1: CURVE_HEIGHT - 1, y2: CURVE_HEIGHT - 1, class: 'grid' }),
    svg('polyline', { points: measured.map(p => `${x(p).toFixed(1)},${y(p).toFixed(1)}`).join(' '), class: 'route' }),
    marker);
  image.addEventListener('pointermove', event => {
    const box = image.getBoundingClientRect();
    const meters = (event.clientX - box.left) / box.width * total;
    onPoint(points.reduce((best, p) => (Math.abs(p.meters - meters) < Math.abs(best.meters - meters) ? p : best)));
  });

  const title = document.createElement('p');
  title.textContent = `${label} von ${plain(low)} bis ${plain(high)} ${unit}`;
  return {
    elements: [title, image],
    mark(point) {
      marker.setAttribute('visibility', 'visible');
      marker.setAttribute('x1', x(point));
      marker.setAttribute('x2', x(point));
    },
  };
}

const describe = ({ meters, minutes, altitude, heartRate }) => [
  `${number(meters / 1000)} km`,
  duration(minutes),
  altitude !== null && `${plain(altitude)} m Höhe`,
  heartRate !== null && `${plain(heartRate)} bpm`,
].filter(Boolean).join(' · ');

/** @param path Adresse der Strecken in der API. */
export async function showTrack(path, name, title) {
  const query = `name=${encodeURIComponent(name)}`;
  const points = await request(`${path}/shape?${query}`);
  if (!points.some(p => p.x !== null)) {
    throw new Error('Diese Aufzeichnung enthält keine Positionen.');
  }

  const shape = drawShape(points);
  const mark = point => {
    [shape, ...curves].forEach(part => part.mark(point));
    byId('track-readout').textContent = describe(point);
  };
  const curves = [
    { key: 'altitude', label: 'Höhe', unit: 'm' },
    { key: 'heartRate', label: 'Puls', unit: 'bpm' },
  ].filter(({ key }) => points.some(p => p[key] !== null)).map(curve => drawCurve(points, curve, mark));

  byId('track-title').textContent = title;
  byId('track-readout').textContent = describe(points.at(-1));
  byId('track-download').href = `${path}?${query}`;
  byId('track-shape').replaceChildren(shape.image);
  byId('track-curves').replaceChildren(...curves.flatMap(c => c.elements));
  byId('track-dialog').showModal();
}

byId('track-close').addEventListener('click', () => byId('track-dialog').close());
