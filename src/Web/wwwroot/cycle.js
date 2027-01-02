import { byId, element } from './dom.js';
import { svg } from './svg.js';
import { DAY, calendarPeriod, date, endOfToday, longMonth } from './time.js';

const WIDTH = 640;
const HEIGHT = 220;
const MARGIN = { left: 48, right: 10, top: 24, bottom: 26 };
/** Liegen zwei Messungen weiter auseinander, verbindet die Kurve sie nicht. */
const LONGEST_GAP = 3;

const shown = { outlook: null, history: null, month: 0 };

const day = text => new Date(text).toLocaleDateString('de-DE', { timeZone: 'UTC', dateStyle: 'medium' });
const decimal = value => value.toLocaleString('de-DE', { maximumFractionDigits: 1 });
const degrees = value => `${value.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 2 })} °C`;
const seconds = text => Date.parse(text) / 1000;
const span = (first, last) => (last ? `${day(first)} bis ${day(last)}` : `ab ${day(first)}`);

/** Statistik und Vorhersage gelten für alle Zyklen und hängen nicht vom gewählten Zeitraum ab. */
export function renderCycle({ outlook, history }) {
  byId('cycle-panel').hidden = !outlook;
  if (!outlook) {
    return;
  }

  Object.assign(shown, { outlook, history, month: shown.month || calendarPeriod('month', endOfToday() - DAY).from });
  renderStatistics(outlook);
  renderExpected(outlook);
  renderMonth();
  renderTemperatures(history.temperatures);
}

function renderStatistics({ statistics, averageBleeding, averageLutealDays, averageOvulationDay }) {
  const days = value => `${decimal(value)} Tage`;
  const facts = [
    ['Abgeschlossene Zyklen', String(statistics.cycles)],
    ['Länge im Mittel', days(statistics.averageLength)],
    ['Kürzester und längster', `${statistics.shortest} und ${statistics.longest} Tage`],
    ['Streuung', statistics.deviation != null && days(statistics.deviation)],
    ['Blutung im Mittel', averageBleeding != null && days(averageBleeding)],
    ['Eisprung im Mittel', averageOvulationDay != null && `Zyklustag ${decimal(averageOvulationDay)}`],
    ['Eisprung bis Periode', averageLutealDays != null && days(averageLutealDays)],
  ].filter(([, value]) => value);
  byId('cycle-statistics').replaceChildren(...facts.map(([name, value]) =>
    element('div', {}, element('dt', { textContent: name }), element('dd', { textContent: value }))));
}

function renderExpected({ margin, expected }) {
  byId('cycle-table').hidden = expected.length === 0;
  byId('cycle-expected').replaceChildren(...expected.map(cycle => element('tr', {}, ...[
    day(cycle.start),
    cycle.fertileFrom ? span(cycle.fertileFrom, cycle.fertileUntil) : 'kein Ergebnis',
    cycle.ovulation ? day(cycle.ovulation) : 'kein Ergebnis',
    day(cycle.nextPeriod) + (margin ? `, ± ${margin} ${margin === 1 ? 'Tag' : 'Tage'}` : ''),
  ].map(textContent => element('td', { textContent })))));
  byId('cycle-hint').textContent = expected.length === 0
    ? 'Keine Vorhersage: Entweder liegt der letzte bekannte Beginn über 99 Tage zurück, oder der gewählten Formel fehlen eingetragene Eisprünge.'
    : 'Eine Schätzung aus den bisherigen Zyklen, zur Verhütung nicht geeignet. Die Formeln wählst du in den Einstellungen.';
}

/** Je Tag, was eingetragen oder berechnet ist. Eingetragenes geht vor. */
function markedDays({ expected, averageBleeding }, { bleeding, ovulations }) {
  const marks = new Map();
  const mark = (at, className, text) => marks.set(at, { className, text });
  for (const { fertileFrom, fertileUntil, ovulation, nextPeriod } of expected) {
    if (fertileFrom) {
      const last = seconds(fertileUntil ?? ovulation ?? fertileFrom);
      for (let at = seconds(fertileFrom); at <= last; at += DAY) {
        mark(at, 'fertile', 'voraussichtlich fruchtbar');
      }
    }

    if (ovulation) {
      mark(seconds(ovulation), 'ovulation', 'Eisprung, berechnet');
    }

    for (let i = 0; i < Math.round(averageBleeding ?? 1); i++) {
      mark(seconds(nextPeriod) + i * DAY, 'expected', 'Periode, erwartet');
    }
  }

  ovulations.forEach(o => mark(seconds(o.day), o.isConfirmed ? 'ovulation confirmed' : 'ovulation', o.isConfirmed ? 'Eisprung, eingetragen' : 'Eisprung, berechnet'));
  bleeding.forEach(text => mark(seconds(text), 'bleeding', 'Blutung'));
  return marks;
}

function renderMonth() {
  const { from, to } = calendarPeriod('month', shown.month);
  const marks = markedDays(shown.outlook, shown.history);
  const today = endOfToday() - DAY;
  const cell = at => {
    if (at < from || at >= to) {
      return element('td');
    }

    const mark = marks.get(at);
    const text = String(new Date(at * 1000).getUTCDate());
    return element('td', {}, element('span', {
      className: [mark?.className, at === today && 'today'].filter(Boolean).join(' '),
      textContent: text,
      title: `${date(at)}${mark ? `: ${mark.text}` : ''}`,
    }, ...(mark ? [element('span', { className: 'visually-hidden', textContent: `, ${mark.text}` })] : [])));
  };

  const weeks = [];
  for (let monday = calendarPeriod('week', from).from; monday < to; monday += 7 * DAY) {
    weeks.push(element('tr', {}, ...Array.from({ length: 7 }, (_, i) => cell(monday + i * DAY))));
  }

  byId('cycle-month').textContent = longMonth(from);
  byId('cycle-days').replaceChildren(...weeks);
}

function renderTemperatures(curves) {
  byId('temperature').hidden = curves.length === 0;
  if (curves.length === 0) {
    return;
  }

  const select = byId('temperature-cycle');
  const before = select.value;
  select.replaceChildren(...curves.map(({ start, length }) => element('option', {
    value: start,
    textContent: `ab ${day(start)}, ${length ? `${length} Tage` : 'läuft'}`,
  })));
  select.value = curves.some(c => c.start === before) ? before : curves[0].start;
  drawTemperature(curves.find(c => c.start === select.value));
}

function drawTemperature({ start, length, ovulationDay, values }) {
  const temperatures = values.map(v => v.value);
  const low = Math.floor(Math.min(...temperatures) * 5) / 5;
  const high = Math.max(Math.ceil(Math.max(...temperatures) * 5) / 5, low + 0.4);
  const days = Math.max(length ?? 0, values.at(-1).cycleDay, 28);
  const x = cycleDay => MARGIN.left + (cycleDay - 1) / (days - 1) * (WIDTH - MARGIN.left - MARGIN.right);
  const y = value => HEIGHT - MARGIN.bottom - (value - low) / (high - low) * (HEIGHT - MARGIN.top - MARGIN.bottom);

  const image = svg('svg', { viewBox: `0 0 ${WIDTH} ${HEIGHT}`, role: 'img', 'aria-label': `Temperatur im Zyklus ab ${day(start)}` });
  const step = high - low > 1.2 ? 0.4 : 0.2;
  for (let value = low; value <= high + 0.01; value += step) {
    image.append(
      svg('line', { class: 'grid', x1: MARGIN.left, x2: WIDTH - MARGIN.right, y1: y(value), y2: y(value) }),
      svg('text', { class: 'axis', x: MARGIN.left - 8, y: y(value) + 4, 'text-anchor': 'end' }, value.toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 })));
  }

  for (let cycleDay = 1; cycleDay <= days; cycleDay += 7) {
    image.append(svg('text', { class: 'axis', x: x(cycleDay), y: HEIGHT - 8, 'text-anchor': 'middle' }, cycleDay));
  }

  if (ovulationDay) {
    image.append(
      svg('line', { class: 'ovulation-day', x1: x(ovulationDay), x2: x(ovulationDay), y1: MARGIN.top - 6, y2: HEIGHT - MARGIN.bottom }),
      svg('text', { class: 'axis', x: x(ovulationDay), y: 12, 'text-anchor': 'middle' }, 'Eisprung'));
  }

  const path = values.map((v, i) => `${i > 0 && v.cycleDay - values[i - 1].cycleDay <= LONGEST_GAP ? 'L' : 'M'}${x(v.cycleDay).toFixed(1)} ${y(v.value).toFixed(1)}`);
  image.append(svg('path', { class: 'curve', d: path.join('') }));
  for (const { cycleDay, value } of values) {
    const point = svg('circle', { class: 'point', cx: x(cycleDay), cy: y(value), r: 4 });
    point.append(svg('title', {}, `Zyklustag ${cycleDay}: ${degrees(value)}`));
    image.append(point);
  }

  byId('temperature-curve').replaceChildren(image);
}

/** Nach dem Wechsel des Kontos beginnt der Kalender wieder beim laufenden Monat. */
export function resetCycle() {
  shown.month = 0;
}

function turn(offset) {
  shown.month = calendarPeriod('month', shown.month, offset).from;
  renderMonth();
}

byId('cycle-earlier').addEventListener('click', () => turn(-1));
byId('cycle-later').addEventListener('click', () => turn(1));
byId('temperature-cycle').addEventListener('change', event =>
  drawTemperature(shown.history.temperatures.find(c => c.start === event.target.value)));
