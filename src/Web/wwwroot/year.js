import { request } from './api.js';
import { byId, element } from './dom.js';
import { svg } from './svg.js';
import { DAY, calendarPeriod, date, endOfToday, month, startOfDay, valueWithUnit } from './time.js';

const CELL = 16;
const LEFT = 30;
const TOP = 18;
const PREFERRED = ['steps', 'exercise_minutes'];

const shown = { path: null, metrics: [], year: 0, load: 0 };
const yearOf = seconds => new Date(seconds * 1000).getUTCFullYear();

function wantedMetric() {
  const keys = [localStorage.getItem('yearMetric'), ...PREFERRED];
  return keys.map(key => shown.metrics.find(m => m.key === key)).find(Boolean) ?? shown.metrics[0];
}

/**
 * Färbt jeden Tag eines Jahres nach seinem Wert ein.
 * @param path Adresse der Jahreswerte in der API
 * @param metrics Messreihen des Kontos
 */
export async function renderYear(path, metrics) {
  // Im Januar wäre das laufende Jahr noch fast leer.
  Object.assign(shown, { path, metrics, year: shown.year || yearOf(endOfToday() - 31 * DAY) });
  byId('year-panel').hidden = metrics.length === 0;
  if (metrics.length === 0) {
    return;
  }

  const wanted = wantedMetric().key;
  byId('year-metric').replaceChildren(...[...Map.groupBy(metrics, m => m.group)].map(([label, group]) =>
    element('optgroup', { label }, ...group.map(m => element('option', { value: m.key, textContent: m.label, selected: m.key === wanted })))));
  await load();
}

async function load() {
  const current = ++shown.load;
  const metric = wantedMetric();
  const { days, steps } = await request(`${shown.path}?metric=${encodeURIComponent(metric.key)}&year=${shown.year}`);
  if (current !== shown.load) {
    return;
  }

  byId('year').textContent = shown.year;
  byId('year-later').disabled = shown.year >= yearOf(endOfToday() - 1);
  byId('year-days').replaceChildren(draw(metric, days, steps));
  byId('year-legend').replaceChildren(...(days.length === 0
    ? ['Keine Daten in diesem Jahr.']
    : [...steps.map(step => `bis ${valueWithUnit(step, metric.unit)}`), 'darüber'].flatMap((text, i) =>
      // Bei wenigen Tagen fallen Viertel zusammen, dann bleibt eine Farbe ungenutzt.
      (i > 0 && steps[i] === steps[i - 1] ? [] : [element('span', {}, element('span', { className: `key level-${i + 1}` }), text)]))));
}

function draw(metric, days, steps) {
  const values = new Map(days.map(d => [Date.parse(d.day) / 1000, d.value]));
  const { from, to } = calendarPeriod('year', Date.UTC(shown.year, 0, 1) / 1000);
  const monday = calendarPeriod('week', from).from;
  const weekOf = at => Math.floor((at - monday) / (7 * DAY));
  const width = LEFT + (weekOf(to - DAY) + 1) * CELL;
  const image = svg('svg', { viewBox: `0 0 ${width} ${TOP + 7 * CELL}`, role: 'img', 'aria-label': `${metric.label} je Tag im Jahr ${shown.year}` });
  ['Mo', '', 'Mi', '', 'Fr', '', 'So'].forEach((text, i) => image.append(svg('text', { x: 0, y: TOP + i * CELL + 12 }, text)));

  for (let at = from; at < to; at += DAY) {
    if (new Date(at * 1000).getUTCDate() === 1) {
      image.append(svg('text', { x: LEFT + weekOf(at + 6 * DAY) * CELL, y: 11 }, month(at).split(' ')[0]));
    }

    const value = values.get(at);
    const level = value == null ? 'none' : value === 0 ? '0' : steps.filter(step => value > step).length + 1;
    const cell = svg('rect', {
      class: `level-${level}`,
      x: LEFT + weekOf(at) * CELL,
      y: TOP + (at - monday) / DAY % 7 * CELL,
      width: CELL - 3,
      height: CELL - 3,
      rx: 2,
      'data-day': at,
    });
    cell.append(svg('title', {}, `${date(at)}: ${value == null ? 'keine Daten' : valueWithUnit(value, metric.unit)}`));
    image.append(cell);
  }

  return image;
}

/** Nach dem Wechsel des Kontos beginnt der Kalender wieder beim laufenden Jahr. */
export function resetYear() {
  shown.year = 0;
}

/** @param onDay erhält den angeklickten Tag */
export function connectYear(guarded, onDay) {
  const turn = offset => guarded(() => {
    shown.year += offset;
    return load();
  });
  byId('year-earlier').addEventListener('click', turn(-1));
  byId('year-later').addEventListener('click', turn(1));
  byId('year-metric').addEventListener('change', guarded(event => {
    localStorage.setItem('yearMetric', event.target.value);
    return load();
  }));
  byId('year-days').addEventListener('click', guarded(event => {
    const at = event.target.closest('[data-day]')?.dataset.day;
    return at && onDay(startOfDay(Number(at)));
  }));
}
