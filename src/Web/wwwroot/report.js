import { request } from './api.js';
import { loadRhythm } from './rhythm.js';
import { svg } from './svg.js';
import { DAY, date, dateTime, dayMonth, duration, endOfToday, isoDate, number } from './time.js';

const byId = id => document.getElementById(id);
const account = new URLSearchParams(location.search).get('account') ?? '';
const path = name => `/api/accounts/${encodeURIComponent(account)}${name}`;
const seconds = day => Date.parse(day) / 1000;

const WEEKDAYS = {
  Monday: 'Montag', Tuesday: 'Dienstag', Wednesday: 'Mittwoch', Thursday: 'Donnerstag', Friday: 'Freitag', Saturday: 'Samstag', Sunday: 'Sonntag',
};

/** Montag der angezeigten und der letzten abrufbaren Woche. */
let week = null;
let lastWeek = null;

function element(name, text, className = '') {
  const created = document.createElement(name);
  created.textContent = text;
  created.className = className;
  return created;
}

function showMessage(error) {
  byId('message').textContent = error ? `Das hat nicht geklappt: ${error.message}` : '';
  byId('message').hidden = !error;
}

/** Minuten bringen ihre Einheit selbst mit, und „Schritte“ steht schon im Namen. */
const unitOf = ({ unit, label }) => unit === 'min' || unit === label ? '' : unit;
const plain = (value, { unit }) => unit === 'min' ? duration(value) : number(value);
const withUnit = (value, metric) => `${plain(value, metric)} ${unitOf(metric)}`.trim();

function compareWithUsual({ metric, value, usualLow, usualHigh }) {
  if (usualLow === null) {
    return '';
  }

  // Sonst stünde neben „14,1 bis 14,5“ bei 14,1 „unter üblich“.
  if ([usualLow, usualHigh].some(limit => plain(limit, metric) === plain(value, metric))) {
    return 'wie üblich';
  }

  return value > usualHigh ? 'über üblich' : value < usualLow ? 'unter üblich' : 'wie üblich';
}

function weekRow(entry) {
  const { metric, usualLow, usualHigh } = entry;
  const value = number => number === null ? '' : plain(number, metric);
  const usual = [...new Set([value(usualLow), value(usualHigh)])].join(' bis ');
  const name = element('td', metric.label);
  name.append(' ', element('small', unitOf(metric)));

  const row = document.createElement('tr');
  row.append(
    name,
    element('td', value(entry.value), 'number'),
    element('td', compareWithUsual(entry)),
    element('td', value(entry.previous), 'number'),
    element('td', usual, 'number'),
    element('td', value(entry.yearAgo), 'number'),
    element('td', entry.measuredDays, 'number'));
  return row;
}

const clock = text => text.slice(0, 5);

function describeSleep(sleep, usual) {
  if (!sleep) {
    return 'Für diese Woche gibt es zu wenige Nächte.';
  }

  const now = `Im Schnitt von ${clock(sleep.asleep)} bis ${clock(sleep.awake)} Uhr, der Beginn schwankt um ${duration(sleep.spread)}.`;
  return usual
    ? `${now} In den acht Wochen davor von ${clock(usual.asleep)} bis ${clock(usual.awake)} Uhr, mit ${duration(usual.spread)} Schwankung.`
    : now;
}

const describeUnusual = ([day, entries]) => `${date(seconds(day))}: `
  + entries.map(({ metric, value, usual }) => `${metric.label} ${withUnit(value, metric)} statt ${withUnit(usual, metric)}`).join(', ');

const describeRhythm = ({ start, end, lowestHeartRate, highestHeartRate }) => `${dateTime(start)} bis ${dateTime(end)}`
  + (lowestHeartRate === null ? '' : `, Puls ${number(lowestHeartRate)} bis ${number(highestHeartRate)} bpm`);

async function loadWeek(day) {
  const buttons = [byId('earlier'), byId('later')];
  buttons.forEach(button => { button.disabled = true; });
  try {
    const answer = await request(path(`/report/week${day ? `?day=${day}` : ''}`));
    week = answer.week.start;
    lastWeek = answer.lastWeek;
    const { metrics, unusualDays, sleep, usualSleep, days } = answer.week;
    const start = seconds(week);
    const rhythm = await loadRhythm(account, start, start + 7 * DAY);
    const running = days < 7 ? `, ${days === 1 ? 'erst 1 Tag' : `erst ${days} Tage`}, verglichen mit denselben Wochentagen` : '';
    byId('week').textContent = `${dayMonth(start)} bis ${date(start + 6 * DAY)}${running}`;
    const field = byId('week-day');
    // Berichte gibt es bis gestern.
    field.max = isoDate(endOfToday() - 2 * DAY);
    if (!(seconds(field.value) >= start && seconds(field.value) < start + 7 * DAY)) {
      field.value = [isoDate(start + 6 * DAY), field.max].toSorted()[0];
    }

    byId('week-table').replaceChildren(...metrics.map(weekRow));
    if (metrics.length === 0) {
      const empty = element('td', 'In dieser Woche gibt es keine Daten.');
      empty.colSpan = 7;
      const row = document.createElement('tr');
      row.append(empty);
      byId('week-table').append(row);
    }

    byId('sleep-rhythm').textContent = describeSleep(sleep, usualSleep);
    byId('unusual').replaceChildren(...(unusualDays.length > 0 ? [...Map.groupBy(unusualDays, entry => entry.day)].map(describeUnusual) : ['Kein Tag fällt auf.']).map(text => element('li', text)));
    byId('rhythm-panel').hidden = rhythm.length === 0;
    byId('rhythm').replaceChildren(...rhythm.toReversed().map(found => element('li', describeRhythm(found))));
    showMessage(null);
  } finally {
    byId('earlier').disabled = week === null;
    byId('later').disabled = week === null || week >= lastWeek;
  }
}

function describeStrength(strength) {
  const size = Math.abs(strength);
  const word = size >= 0.6 ? 'stark' : size >= 0.4 ? 'mittel' : size >= 0.2 ? 'schwach' : 'kaum vorhanden';
  return `${word} (${number(strength)})`;
}

const describeDeviation = (value, metric) => `${withUnit(Math.abs(value), metric)} ${value < 0 ? 'unter' : 'über'} dem Durchschnitt`;

const titleOf = ({ influence, outcome, nextDay }) => `${influence.label} und ${outcome.label}${nextDay ? ' am nächsten Tag' : ''}`;

const describeRelation = ({ influence, outcome, nextDay, pairs, strength, afterLow, afterHigh }) =>
  `Ist „${influence.label}“ hoch, liegt „${outcome.label}“ ${nextDay ? 'am nächsten Tag ' : ''}${describeDeviation(afterHigh, outcome)}. `
  + `Ist der Wert niedrig, sind es ${describeDeviation(afterLow, outcome)}. Der Zusammenhang ist ${describeStrength(strength)}, aus ${pairs} Tagen.`;

async function loadRelations() {
  byId('tested').textContent = 'Die Suche läuft …';
  byId('relations').replaceChildren();
  const { tested, relations } = await request(path(`/report/relations?days=${byId('days').value}`));
  byId('tested').textContent = tested === 0
    ? 'Dafür braucht es mindestens 30 Tage, an denen zwei passende Messreihen Werte haben.'
    : `${tested} Paare geprüft, ${relations.length} mit Zusammenhang. Von den Treffern sind im Schnitt etwa 5 % Zufall.`;
  byId('relations').replaceChildren(...relations.map(relation => {
    const item = document.createElement('li');
    const show = element('button', 'Diagramm');
    show.type = 'button';
    show.addEventListener('click', () => guard(async () => {
      byId('influence').value = relation.influence.key;
      byId('outcome').value = relation.outcome.key;
      byId('next-day').value = String(relation.nextDay);
      await loadComparison();
      byId('points').scrollIntoView({ block: 'center' });
    }));
    item.append(element('strong', titleOf(relation)), describeRelation(relation), ' ', show);
    return item;
  }));
}

const HEIGHT = 340;
const MARGIN = 26;

/** In echter Breite gezeichnet, denn beim Verkleinern wäre die Schrift am Handy unlesbar. */
const widthOf = id => Math.min(byId(id).clientWidth, 720);

/** Ein Punkt je Tag. Die Linien in der Mitte stehen für den Durchschnitt. */
function drawPoints(points, influence, outcome) {
  const full = widthOf('points');
  const reach = values => Math.max(...values.map(Math.abs)) || 1;
  const [width, height] = [reach(points.map(p => p.influence)), reach(points.map(p => p.outcome))];
  const x = value => full / 2 + value / width * (full / 2 - MARGIN);
  const y = value => HEIGHT / 2 - value / height * (HEIGHT / 2 - MARGIN);
  const signed = (value, metric) => `${value < 0 ? '−' : '+'}${withUnit(Math.abs(value), metric)}`;
  const chart = svg('svg', { viewBox: `0 0 ${full} ${HEIGHT}`, role: 'img', 'aria-label': `Punktdiagramm, ${influence.label} gegen ${outcome.label}` });
  chart.append(
    svg('line', { x1: 0, x2: full, y1: HEIGHT / 2, y2: HEIGHT / 2 }),
    svg('line', { x1: full / 2, x2: full / 2, y1: 0, y2: HEIGHT }),
    ...points.map(point => {
      const dot = svg('circle', { cx: x(point.influence), cy: y(point.outcome), r: 4 });
      dot.append(svg('title', {}, `${date(seconds(point.day))}: ${influence.label} ${signed(point.influence, influence)}, ${outcome.label} ${signed(point.outcome, outcome)}`));
      return dot;
    }),
    svg('text', { x: full / 2 + 6, y: 14 }, `${outcome.label} ${signed(height, outcome)}`),
    svg('text', { x: full / 2 + 6, y: HEIGHT - 4 }, signed(-height, outcome)),
    svg('text', { x: full, y: HEIGHT / 2 - 6, 'text-anchor': 'end' }, `${influence.label} ${signed(width, influence)}`),
    svg('text', { x: 0, y: HEIGHT / 2 - 6 }, signed(-width, influence)));
  return chart;
}

let metrics = [];
const metricOf = id => metrics.find(metric => metric.key === byId(id).value);

async function loadComparison() {
  const [influence, outcome] = [metricOf('influence'), metricOf('outcome')];
  const query = new URLSearchParams({ influence: influence.key, outcome: outcome.key, nextDay: byId('next-day').value, days: byId('days').value });
  const { relation, points } = await request(path(`/report/relation?${query}`));
  byId('relation').textContent = relation
    ? describeRelation(relation)
    : `Für einen Vergleich reicht es nicht: ${points.length} gemeinsame Tage, nötig sind 30 mit wechselnden Werten.`;
  byId('points').replaceChildren(...(points.length > 0 ? [drawPoints(points, influence, outcome)] : []));
}

async function loadWeekdays() {
  const { metric, days } = await request(path(`/report/weekdays?${new URLSearchParams({ metric: byId('weekday-metric').value, days: byId('days').value })}`));
  if (days.length === 0) {
    byId('weekdays').replaceChildren(element('p', 'In diesem Zeitraum gibt es keine Daten.'));
    return;
  }

  const mean = days.reduce((sum, day) => sum + day.value, 0) / days.length;
  const reach = Math.max(...days.map(day => Math.abs(day.value - mean))) || 1;
  const full = widthOf('weekdays');
  const row = 28;
  const [middle, half] = [full * 0.76, full * 0.23];
  const chart = svg('svg', { viewBox: `0 0 ${full} ${days.length * row}`, role: 'img', 'aria-label': `${metric.label} je Wochentag` });
  days.forEach(({ day, value, count }, index) => {
    const size = (value - mean) / reach * half;
    const bar = svg('rect', { x: middle + Math.min(size, 0), y: index * row + 5, width: Math.abs(size), height: row - 10, rx: 2 });
    bar.append(svg('title', {}, `Durchschnitt aus ${count} Tagen`));
    chart.append(
      svg('text', { x: 0, y: index * row + 19 }, WEEKDAYS[day]),
      svg('text', { x: full * 0.5, y: index * row + 19, 'text-anchor': 'end' }, withUnit(value, metric)),
      bar);
  });
  chart.append(svg('line', { x1: middle, x2: middle, y1: 0, y2: days.length * row }));
  byId('weekdays').replaceChildren(chart);
}

function fillSelect(id, preferred) {
  const groups = Map.groupBy(metrics, metric => metric.group);
  byId(id).replaceChildren(...[...groups].map(([label, entries]) => {
    const group = document.createElement('optgroup');
    group.label = label;
    group.append(...entries.map(metric => new Option(metric.label, metric.key)));
    return group;
  }));
  const found = preferred.find(key => metrics.some(metric => metric.key === key));
  if (found) {
    byId(id).value = found;
  }
}

async function guard(action) {
  try {
    await action();
  } catch (error) {
    if (error.name !== 'AbortError') {
      showMessage(error);
    }
  }
}

const moveWeek = days => guard(() => loadWeek(isoDate(seconds(week) + days * DAY)));
byId('earlier').addEventListener('click', () => moveWeek(-7));
byId('later').addEventListener('click', () => moveWeek(7));
byId('week-day').addEventListener('change', () => {
  const { value, validity } = byId('week-day');
  // Beim Tippen meldet der Browser auch halbe Jahreszahlen wie 0020.
  if (value && validity.valid) {
    guard(() => loadWeek(value));
  }
});
byId('days').addEventListener('change', () => guard(() => Promise.all([loadRelations(), loadComparison(), loadWeekdays()])));
['influence', 'outcome', 'next-day'].forEach(id => byId(id).addEventListener('change', () => guard(loadComparison)));
byId('weekday-metric').addEventListener('change', () => guard(loadWeekdays));

await guard(async () => {
  const { accounts } = await request('/api/accounts');
  const current = accounts.find(a => a.id === account);
  if (!current) {
    throw new Error('Dieses Konto gibt es nicht.');
  }

  byId('title').textContent = `Auswertung von ${current.name}`;
  byId('back').href = `/?account=${encodeURIComponent(account)}`;
  metrics = await request(path('/metrics'));
  await loadWeek();
  if (metrics.length === 0) {
    byId('tested').textContent = 'Noch keine Daten.';
    return;
  }

  fillSelect('influence', ['sleep_asleep', 'steps']);
  fillSelect('outcome', ['resting_heart_rate', 'weight']);
  fillSelect('weekday-metric', ['steps', 'sleep_asleep']);
  await Promise.all([loadRelations(), loadComparison(), loadWeekdays()]);
});
