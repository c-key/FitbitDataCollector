import { request } from './api.js';
import { ECG_RESULTS } from './ecg-result.js';
import { loadRhythm } from './rhythm.js';
import { svg } from './svg.js';
import { DAY, date, number, time } from './time.js';

const byId = id => document.getElementById(id);
const query = new URLSearchParams(location.search);
const account = query.get('account') ?? '';
const name = query.get('name') ?? '';
const path = resource => `/api/accounts/${encodeURIComponent(account)}/${resource}?name=${encodeURIComponent(name)}`;

/** Maße wie auf EKG-Papier. */
const MM_PER_SECOND = 25;
const MM_PER_MILLIVOLT = 10;
const SECONDS_PER_ROW = 10;
const WIDTH = SECONDS_PER_ROW * MM_PER_SECOND;

/** So viele Tage vor dem EKG zählen Hinweise auf unregelmäßigen Herzrhythmus. */
const RHYTHM_DAYS = 7;

/** Ohne Hinweis entfällt die Zeile, denn „keine“ klänge nach einer Entwarnung. */
function describeRhythm(notifications) {
  const [{ start }] = notifications;
  const latest = `${date(start)}, ${time(start)} Uhr`;
  return notifications.length === 1 ? latest : `${notifications.length}, zuletzt ${latest}`;
}

/** Linien im Abstand von `step` Millimetern. */
function grid(height, step, className) {
  const lines = (length, line) => Array.from({ length: length / step + 1 }, (_, i) => line(i * step)).join('');
  return svg('path', { class: className, d: lines(WIDTH, x => `M${x} 0V${height}`) + lines(height, y => `M0 ${y}H${WIDTH}`) });
}

/** Zeichnet je 10 Sekunden eine Zeile. Alle Zeilen haben dieselbe Mitte und Höhe, damit sie vergleichbar bleiben. */
function drawStrips({ hertz, millivolts }) {
  const middle = millivolts.toSorted((a, b) => a - b)[Math.floor(millivolts.length / 2)];
  const reach = millivolts.reduce((most, v) => Math.max(most, Math.abs(v - middle)), 0) * MM_PER_MILLIVOLT;
  // Ganze Kästchen mit etwas Rand. Ein Aussetzer darf die Zeile nicht beliebig hoch machen.
  const half = Math.min(Math.max(Math.ceil((reach + 2) / 5) * 5, 15), 30);
  const perRow = SECONDS_PER_ROW * hertz;

  return Array.from({ length: Math.ceil(millivolts.length / perRow) }, (_, row) => {
    const start = row * perRow;
    // Der erste Punkt der nächsten Zeile schließt die Linie bis zum Rand.
    const points = millivolts.slice(start, start + perRow + 1)
      .map((v, i) => `${(i / hertz * MM_PER_SECOND).toFixed(2)},${(half - (v - middle) * MM_PER_MILLIVOLT).toFixed(2)}`);
    const image = svg('svg', {
      viewBox: `0 0 ${WIDTH} ${2 * half}`,
      role: 'img',
      'aria-label': `EKG von Sekunde ${row * SECONDS_PER_ROW} bis ${Math.round(Math.min(start + perRow, millivolts.length) / hertz)}`,
    });
    image.append(
      grid(2 * half, 1, 'fine'),
      grid(2 * half, 5, 'coarse'),
      svg('polyline', { points: points.join(' '), class: 'curve' }),
      svg('text', { x: 1, y: 4 }, `${row * SECONDS_PER_ROW} s`));
    return image;
  });
}

function fact(label, value) {
  const entry = document.createElement('div');
  const term = document.createElement('dt');
  const text = document.createElement('dd');
  term.textContent = label;
  text.textContent = value;
  entry.append(term, text);
  return entry;
}

byId('print').addEventListener('click', () => window.print());

try {
  const [{ accounts }, ecg] = await Promise.all([
    request('/api/accounts'),
    request(path('ecg')).catch(error => {
      throw error.message === 'HTTP 404' ? new Error('Dieses EKG ist nicht gespeichert.') : error;
    }),
  ]);
  const rhythm = await loadRhythm(account, ecg.start - RHYTHM_DAYS * DAY, ecg.start);
  const hasCurve = ecg.hertz > 0 && ecg.millivolts.length > 0;
  const owner = accounts.find(a => a.id === account)?.name ?? '';
  byId('title').textContent = `EKG von ${owner}`;
  // Der Browser schlägt den Titel als Namen der PDF-Datei vor.
  document.title = `EKG ${owner} ${new Date(ecg.start * 1000).toISOString().slice(0, 10)}`;
  byId('back').href = `/?account=${encodeURIComponent(account)}`;
  byId('facts').replaceChildren(...[
    fact('Aufgenommen', `${date(ecg.start)}, ${time(ecg.start)} Uhr`),
    fact('Einordnung der Uhr', ECG_RESULTS[ecg.result]),
    ecg.averageHeartRate !== null && fact('Ø Puls', `${number(ecg.averageHeartRate)} bpm`),
    hasCurve && fact('Dauer', `${number(ecg.millivolts.length / ecg.hertz)} s`),
    ecg.device && fact('Gerät', ecg.device),
    rhythm.length > 0 && fact(`Hinweise auf unregelmäßigen Herzrhythmus in den ${RHYTHM_DAYS} Tagen davor`, describeRhythm(rhythm)),
  ].filter(Boolean));
  byId('no-curve').hidden = hasCurve;
  byId('scale').hidden = !hasCurve;
  byId('download').hidden = !hasCurve;
  byId('download').href = path('ecg.csv');
  byId('print').hidden = false;
  byId('strips').replaceChildren(...(hasCurve ? drawStrips(ecg) : []));
  byId('report').hidden = false;
} catch (error) {
  if (error.name !== 'AbortError') {
    byId('message').textContent = `Das hat nicht geklappt: ${error.message}`;
    byId('message').hidden = false;
  }
}
