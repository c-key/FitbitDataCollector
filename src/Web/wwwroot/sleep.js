import { svg } from './svg.js';
import { DAY, duration, shortDate, startOfDay, time } from './time.js';

const MAX_NIGHTS = 31;
const WIDTH = 1000;
const ROW = 26;
const BAR = ROW - 7;
const LABELS = { Deep: 'Tief', Light: 'Leicht', Rem: 'REM', Awake: 'Wach', Asleep: 'Schlaf' };

/**
 * Garmin nennt nur die Dauer je Phase und nicht, wann sie war. Oben steht deshalb die Schlafzeit,
 * darunter füllen die Anteile dieselbe Breite.
 */
function bars(session) {
  if (session.stages.length > 0) {
    return session.stages.map(s => ({ ...s, top: 0, height: BAR, text: `${LABELS[s.kind]}, ${time(s.start)} bis ${time(s.end)}` }));
  }

  const whole = { start: session.start, end: session.end, kind: 'Asleep', top: 0, text: `Schlaf, ${time(session.start)} bis ${time(session.end)}` };
  const sum = session.totals.reduce((total, s) => total + s.minutes, 0);
  if (sum === 0) {
    return [{ ...whole, height: BAR }];
  }

  let start = session.start;
  const shares = session.totals.map(({ kind, minutes }) => {
    const end = start + ((session.end - session.start) * minutes) / sum;
    const bar = { start, end, kind, top: 5, height: BAR - 5, text: `${LABELS[kind]}, zusammen ${duration(minutes)}` };
    start = end;
    return bar;
  });
  return [{ ...whole, height: 4 }, ...shares];
}

function hint(text) {
  const note = document.createElement('p');
  note.className = 'hint';
  note.textContent = text;
  return note;
}

/**
 * Eine Zeile je Nacht auf gemeinsamer Uhrzeitachse, damit Einschlafzeiten vergleichbar sind.
 * @param onNight erhält alle Nächte, die älteste zuerst, und die Stelle der gewählten
 */
export function renderSleep(container, sessions, onNight) {
  const nights = new Map();
  for (const session of sessions) {
    // Mittag bis Mittag, damit eine Nacht nicht um 0 Uhr zerfällt.
    const noon = startOfDay(session.end - DAY / 2) + DAY / 2;
    nights.set(noon, [...(nights.get(noon) ?? []), session]);
  }

  const all = [...nights].sort((a, b) => a[0] - b[0]);
  const rows = all.toReversed().slice(0, MAX_NIGHTS);
  if (rows.length === 0) {
    container.replaceChildren();
    return;
  }

  const offsets = rows.flatMap(([noon, list]) => list.flatMap(s => [s.start - noon, s.end - noon]));
  const first = Math.floor(Math.min(...offsets) / 3600) * 3600;
  const last = Math.ceil(Math.max(...offsets) / 3600) * 3600;
  const left = 110;
  const right = WIDTH - 90;
  const x = offset => left + ((offset - first) / (last - first)) * (right - left);

  const height = rows.length * ROW + 24;
  const chart = svg('svg', { viewBox: `0 0 ${WIDTH} ${height}`, role: 'group', 'aria-label': 'Schlafphasen je Nacht' });
  const step = last - first > 14 * 3600 ? 3 * 3600 : 3600;
  for (let offset = first; offset <= last; offset += step) {
    chart.append(
      svg('line', { class: 'grid', x1: x(offset), x2: x(offset), y1: 18, y2: height }),
      svg('text', { class: 'axis', x: x(offset), y: 12, 'text-anchor': 'middle' }, time(rows[0][0] + offset)));
  }

  rows.forEach(([noon, list], index) => {
    const y = 22 + index * ROW;
    const row = svg('g', { class: 'night', role: 'button', tabindex: 0, 'aria-label': `Nacht auf ${shortDate(noon + DAY / 2)} ansehen` });
    const open = () => onNight(all.map(([, night]) => night), all.length - 1 - index);
    row.addEventListener('click', open);
    row.addEventListener('keydown', event => {
      if (event.key === 'Enter' || event.key === ' ') {
        event.preventDefault();
        open();
      }
    });
    row.append(svg('rect', { class: 'hit', x: 0, y: y - 3, width: WIDTH, height: ROW }), svg('text', { x: 4, y: y + 14 }, shortDate(noon + DAY / 2)));
    for (const session of list) {
      for (const { start, end, kind, top, height: barHeight, text } of bars(session)) {
        const bar = svg('rect', {
          class: kind.toLowerCase(),
          x: x(start - noon),
          y: y + top,
          width: Math.max(x(end - noon) - x(start - noon), 0.5),
          height: barHeight,
        });
        bar.append(svg('title', {}, text));
        row.append(bar);
      }
    }

    const asleep = list.reduce((sum, s) => sum + (s.minutesAsleep ?? (s.end - s.start) / 60), 0);
    row.append(svg('text', { x: WIDTH - 4, y: y + 14, 'text-anchor': 'end' }, duration(asleep)));
    chart.append(row);
  });

  container.replaceChildren(chart);
  if (rows.some(([, list]) => list.some(s => s.stages.length === 0 && s.totals.length > 0))) {
    container.append(hint('Garmin nennt nur die Dauer je Phase und nicht ihre Uhrzeit. Die Farben zeigen Anteile, keine Reihenfolge.'));
  }

  if (nights.size > MAX_NIGHTS) {
    container.append(hint(`Die letzten ${MAX_NIGHTS} von ${nights.size} Nächten.`));
  }
}
