import uPlot from './vendor/uplot-1.6.32/uPlot.esm.js';
import { DAY, calendarPeriod, date, dateTime, dayMonth, longMonth, month, time, valueWithUnit } from './time.js';

const HEIGHT = 180;
// Teilungen der Achse, die bei Minuten auf ganze und halbe Stunden fallen.
const MINUTE_STEPS = [1, 2, 5, 10, 15, 30, 60, 120, 180, 240, 360, 720, 1440, 2880, 7200, 14400, 28800, 72000];
const color = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();

const axisLabels = (plot, splits, axis, space, increment) => splits.map(seconds => {
  if (increment >= 28 * DAY) {
    return month(seconds);
  }

  if (increment >= DAY || seconds % DAY === 0) {
    return dayMonth(seconds);
  }

  return time(seconds);
});

/** Kurz, damit die Beschriftung bei allen Diagrammen gleich breit bleibt: „45“, „8 h“, „1:30 h“. */
function axisValue(value, unit) {
  if (unit !== 'min' || value < 60) {
    return value.toLocaleString('de-DE');
  }

  const minutes = Math.round(value) % 60;
  return `${Math.floor(Math.round(value) / 60)}${minutes === 0 ? '' : `:${String(minutes).padStart(2, '0')}`} h`;
}

/** Unterbricht die Linie, wo die Uhr nicht getragen wurde oder länger kein Wert dazukam. */
function insertGaps(times, columns, longestGap, bucketSeconds) {
  const result = [[], ...columns.map(() => [])];
  times.forEach((seconds, index) => {
    if (index > 0 && seconds - times[index - 1] > longestGap) {
      result[0].push(times[index - 1] + bucketSeconds);
      result.slice(1).forEach(column => column.push(null));
    }

    result[0].push(seconds);
    columns.forEach((column, i) => result[i + 1].push(column[index]));
  });
  return result;
}

/** Ein Wert zwischen zwei Lücken hat keine Linie und wäre ohne Punkt unsichtbar. */
function isolatedPoints(plot, seriesIndex, allShown) {
  const values = plot.data[seriesIndex];
  return allShown ? null : values.flatMap((v, i) => (v != null && values[i - 1] == null && values[i + 1] == null ? [i] : []));
}

const barEnd = ({ period, bucketSeconds }, start) => (period === 'Week' ? start + 7 * DAY
  : period === 'Month' ? calendarPeriod('month', start).to
    : start + bucketSeconds);

const whenText = ({ period }, seconds) => (period === 'Week' ? `Woche ab ${date(seconds)}`
  : period === 'Month' ? longMonth(seconds)
    : period === 'Day' ? date(seconds) : dateTime(seconds));

/** Der Wert in Worten, denn Farben allein sieht nicht jeder. */
function describeLimit({ limits: { low, lowWarning, highWarning, high }, zones }, value) {
  if (high != null && value >= high) {
    return ', an oder über der oberen Grenze';
  }

  if (low != null && value < low) {
    return ', unter der unteren Grenze';
  }

  if ((highWarning != null && value >= highWarning) || (lowWarning != null && value < lowWarning)) {
    return ', im Warnbereich';
  }

  const zone = zones.findLastIndex(start => value >= start) + 1;
  return zone > 0 ? `, Zone ${zone}` : '';
}

/** Eine Tagesgrenze passt nicht zur Summe einer Stunde oder eines Monats. */
const hasLimits = series => series.aggregation !== 'Sum' || (series.period !== null && !series.isTotal);

/** Farbige Flächen hinter den Werten: Pulszonen, Warnbereiche und was jenseits der Grenzen liegt. */
function drawLimits(plot, { limits: { low, lowWarning, highWarning, high }, zones }) {
  const { ctx, bbox } = plot;
  const { min, max } = plot.scales.y;
  const y = value => plot.valToPos(Math.min(Math.max(value, min), max), 'y', true);
  const fill = (from, to, name) => {
    if (from < to && from < max && to > min) {
      ctx.fillStyle = color(name);
      ctx.fillRect(bbox.left, y(to), bbox.width, y(from) - y(to));
    }
  };

  ctx.save();
  ctx.globalAlpha = 0.14;
  zones.forEach((start, index) => fill(start, zones[index + 1] ?? Infinity, `--zone-${index + 1}`));
  fill(high ?? Infinity, Infinity, '--limit-high');
  fill(highWarning ?? Infinity, high ?? Infinity, '--warning');
  fill(low ?? -Infinity, lowWarning ?? -Infinity, '--warning');
  fill(-Infinity, low ?? -Infinity, '--limit-low');
  ctx.restore();
}

function drawLimitLines(plot, { low, lowWarning, highWarning, high }) {
  const { ctx, bbox } = plot;
  const { min, max } = plot.scales.y;
  const line = (value, name) => {
    if (value != null && value >= min && value <= max) {
      ctx.fillStyle = color(name);
      ctx.fillRect(bbox.left, plot.valToPos(value, 'y', true), bbox.width, Math.max(devicePixelRatio, 1));
    }
  };

  ctx.save();
  ctx.globalAlpha = 0.8;
  line(high, '--limit-high');
  line(low, '--limit-low');
  ctx.globalAlpha = 0.5;
  line(highWarning, '--warning');
  line(lowWarning, '--warning');
  ctx.restore();
}

/** Zeiträume mit Hinweis auf unregelmäßigen Herzrhythmus. In langen Ansichten wären sie ohne Mindestbreite unsichtbar. */
function drawRhythm(plot, notifications) {
  const { ctx, bbox } = plot;
  ctx.save();
  ctx.beginPath();
  ctx.rect(bbox.left, bbox.top, bbox.width, bbox.height);
  ctx.clip();
  ctx.globalAlpha = 0.35;
  ctx.fillStyle = color('--irregular-rhythm');
  notifications.forEach(({ start, end }) => {
    const left = plot.valToPos(start, 'x', true);
    ctx.fillRect(left, bbox.top, Math.max(plot.valToPos(end, 'x', true) - left, 3 * devicePixelRatio), bbox.height);
  });
  ctx.restore();
}

/** Nimmt nahe Grenzen in die Achse auf. Ferne würden die Werte zu einer flachen Linie zusammendrücken. */
function includeLimits(min, max, { low, lowWarning, highWarning, high }) {
  const reach = Math.max(max - min, Math.abs(max) * 0.05);
  const near = [low, lowWarning, highWarning, high].filter(v => v != null && v >= min - reach && v <= max + reach);
  return [Math.min(min, ...near), Math.max(max, ...near)];
}

function describe(series, index, [times, values, lows, highs, sources, trend], rhythm) {
  const value = index == null ? null : values[index];
  if (value == null) {
    return '';
  }

  const start = times[index];
  const isCondensed = series.period === 'Week' || series.period === 'Month';
  const spread = lows[index] !== highs[index] && (series.aggregation === 'Average' || (isCondensed && !series.isTotal))
    ? ` (${valueWithUnit(lows[index], series.unit)} bis ${valueWithUnit(highs[index], series.unit)})`
    : '';
  return [
    `${whenText(series, start)}: ${isCondensed && !series.isTotal ? 'je Tag ' : ''}${valueWithUnit(value, series.unit)}${spread}${hasLimits(series) ? describeLimit(series, value) : ''}`,
    trend?.[index] != null && `Verlauf ${valueWithUnit(trend[index], series.unit)}`,
    series.sources.length > 1 && !isCondensed && series.sources[sources[index]],
    rhythm.some(r => r.start < start + series.bucketSeconds && r.end >= start) && 'Hinweis auf unregelmäßigen Herzrhythmus',
  ].filter(Boolean).join(', ');
}

/*
 * Eine Ansicht beschreibt, was createChart zeichnet: Spalten für uPlot, Linien, Achse, Hintergrund und den Text unter dem Zeiger.
 * Balken nennen dazu ihr Ende, damit der Zeiger den Balken trifft, über dem er steht.
 */

/** @param rhythm Hinweise auf unregelmäßigen Herzrhythmus, die das Diagramm hinterlegt */
export function seriesView(series, rhythm = []) {
  return series.aggregation === 'Sum' ? sumView(series) : lineView(series, rhythm);
}

function sumView(series) {
  const columns = [series.time, series.value, series.min, series.max, series.sourceIndex];
  return {
    unit: series.unit,
    data: columns.slice(0, 2),
    lines: [bars(series, '--line')],
    yRange: () => fromZero(series.value),
    barEnd: start => barEnd(series, start),
    drawBackground: plot => {
      if (hasLimits(series)) {
        drawLimits(plot, series);
        drawLimitLines(plot, series.limits);
      }
    },
    describe: index => describe(series, index, columns, []),
  };
}

function lineView(series, rhythm) {
  const hasTrend = series.trend.length > 0;
  const columns = insertGaps(
    series.time,
    [series.value, series.min, series.max, series.sourceIndex, ...(hasTrend ? [series.trend] : [])],
    series.longestGap,
    series.bucketSeconds);
  const hidden = { width: 0, points: { show: false } };
  return {
    unit: series.unit,
    data: [...columns.slice(0, 4), ...(hasTrend ? [columns[5]] : [])],
    // Mit Verlaufslinie treten die einzelnen Tage zurück.
    lines: [
      { ...line('--line', columns[0].length), ...(hasTrend ? { width: 1, alpha: 0.55 } : {}) },
      hidden,
      hidden,
      ...(hasTrend ? [{ ...line('--second-line', Infinity), width: 2.5 }] : []),
    ],
    bands: [{ series: [3, 2], fill: color('--band') }],
    yRange: (min, max) => padded(...includeLimits(min, max, series.limits)),
    drawBackground: plot => {
      drawLimits(plot, series);
      drawLimitLines(plot, series.limits);
      drawRhythm(plot, rhythm);
    },
    describe: index => describe(series, index, columns, rhythm),
  };
}

/** Zwei Messreihen mit gleicher Einheit, die zusammen gelesen werden, zum Beispiel oberer und unterer Blutdruck. */
export function pairView(upper, lower) {
  const data = uPlot.join([upper, lower].map(s => insertGaps(s.time, [s.value], s.longestGap, s.bucketSeconds)));
  const judge = (name, series, value) => {
    const text = describeLimit(series, value);
    return text && `, ${name}${text.slice(1)}`;
  };
  return {
    unit: upper.unit,
    data,
    lines: [line('--line', data[0].length), line('--second-line', data[0].length)],
    yRange: (min, max) => {
      const [low, high] = includeLimits(min, max, upper.limits);
      return padded(...includeLimits(low, high, lower.limits));
    },
    drawBackground: plot => [upper, lower].forEach(s => drawLimitLines(plot, s.limits)),
    describe: index => {
      const [high, low] = index == null ? [] : [data[1][index], data[2][index]];
      if (high == null || low == null) {
        return '';
      }

      return `${whenText(upper, data[0][index])}: ${Math.round(high)} zu ${Math.round(low)} ${upper.unit}${judge('oberer Wert', upper, high)}${judge('unterer Wert', lower, low)}`;
    },
  };
}

/** @param parts je Teil eines Balkens Beschriftung und Farbe, von unten nach oben */
export function stackView(stack, parts) {
  const { time: times, values } = stack;
  const day = { ...stack, bucketSeconds: DAY };
  // Jeder Teil reicht bis null hinunter und wird von den unteren übermalt, deshalb der höchste zuerst.
  const heights = values.map((_, part) => times.map((__, i) => values.slice(0, part + 1).reduce((sum, v) => sum + v[i], 0))).reverse();
  const perDay = stack.period !== 'Day' && !stack.isTotal ? 'je Tag ' : '';
  return {
    unit: stack.unit,
    data: [times, ...heights],
    lines: parts.map(part => bars(day, part.color)).reverse(),
    yRange: () => fromZero(heights[0]),
    barEnd: start => barEnd(day, start),
    describe: index => (index == null ? ''
      : `${whenText(stack, times[index])}: ${perDay}${parts.map((part, i) => `${part.label} ${valueWithUnit(values[i][index], stack.unit)}`).join(', ')}`),
  };
}

const LANES = [['Deep', 'Tief'], ['Light', 'Leicht'], ['Rem', 'REM'], ['Awake', 'Wach']];

/** Schlafphasen einer Nacht, je Phase eine Zeile. */
export function stagesView(stages) {
  const laneOf = kind => LANES.findIndex(([name]) => name === kind);
  const shown = stages.filter(s => laneOf(s.kind) >= 0);
  return {
    unit: '',
    height: 130,
    data: [shown.map(s => s.start), shown.map(s => laneOf(s.kind) + 0.5)],
    lines: [{ width: 0, points: { show: false }, paths: () => null }],
    yRange: () => [0, LANES.length],
    yAxis: { splits: () => LANES.map((_, i) => i + 0.5), values: () => LANES.map(([, label]) => label), grid: { show: false }, ticks: { show: false } },
    barEnd: start => shown.findLast(s => s.start === start).end,
    drawBackground: plot => {
      const { ctx } = plot;
      ctx.save();
      for (const { start, end, kind } of shown) {
        const left = plot.valToPos(start, 'x', true);
        const top = plot.valToPos(laneOf(kind) + 0.9, 'y', true);
        ctx.fillStyle = sleepColor(kind);
        ctx.fillRect(left, top, Math.max(plot.valToPos(end, 'x', true) - left, 1), plot.valToPos(laneOf(kind) + 0.1, 'y', true) - top);
      }

      ctx.restore();
    },
    describe: index => (index == null ? '' : `${LANES[laneOf(shown[index].kind)][1]}, ${time(shown[index].start)} bis ${time(shown[index].end)}`),
  };
}

/** Die Schlaffarben nutzen light-dark(), das nur der Browser selbst auflöst. */
function sleepColor(kind) {
  const probe = document.querySelector(`.key.${kind.toLowerCase()}`);
  return getComputedStyle(probe).backgroundColor;
}

const fromZero = values => [0, values.reduce((max, v) => Math.max(max, v), 0) * 1.08 || 1];

const line = (name, pointCount) => ({
  stroke: color(name),
  width: 1.5,
  points: { show: pointCount < 60, size: 5, fill: color(name), filter: isolatedPoints },
});

const bars = (series, name) => ({
  stroke: color(name),
  fill: color(name),
  width: 0,
  points: { show: false },
  paths: (plot, seriesIndex, from, to) => drawBars(plot, seriesIndex, from, to, start => barEnd(series, start)),
});

/**
 * Zwei Finger zoomen und verschieben zugleich: Der Zeitpunkt unter jedem Finger bleibt unter dem Finger.
 * Mit einem Finger scrollt der Browser die Seite wie gewohnt.
 */
function addTouchZoom(target, getRange, { onPreview, onZoom }) {
  let gesture = null;
  const positions = event => {
    const { left, width } = target.getBoundingClientRect();
    return [...event.targetTouches].slice(0, 2).map(t => (t.clientX - left) / width).sort((a, b) => a - b);
  };

  target.addEventListener('touchstart', event => {
    if (event.targetTouches.length !== 2) {
      return;
    }

    event.preventDefault();
    const range = getRange();
    gesture = { times: positions(event).map(p => range.from + p * (range.to - range.from)), range: null };
  }, { passive: false });

  target.addEventListener('touchmove', event => {
    if (!gesture || event.targetTouches.length < 2) {
      return;
    }

    event.preventDefault();
    const [left, right] = positions(event);
    const [start, end] = gesture.times;
    const span = Math.max(end - start, 1) / Math.max(right - left, 0.02);
    const from = start - left * span;
    gesture.range = [from, from + span];
    onPreview(...gesture.range);
  }, { passive: false });

  const finish = event => {
    if (gesture && event.targetTouches.length < 2) {
      const { range } = gesture;
      gesture = null;
      if (range) {
        onZoom(...range);
      }
    }
  };
  target.addEventListener('touchend', finish);
  target.addEventListener('touchcancel', finish);
}

/**
 * @param view aus seriesView, pairView, stackView oder stagesView
 * @param onZoom erhält Anfang und Ende des gewählten Bereichs
 * @param onPreview dasselbe laufend während einer Geste
 * @param onBack Doppelklick
 * @param group Diagramme derselben Gruppe zeigen eine gemeinsame Zeitmarke
 */
export function createChart(container, readout, view, range, { onZoom, onPreview, onBack }, group = 'zeit') {
  let visible = range;
  const grid = { stroke: color('--grid'), width: 1 };
  const axis = { stroke: color('--muted'), grid, ticks: grid, font: '12px system-ui, sans-serif' };
  const size = () => ({ width: Math.max(container.clientWidth, 200), height: view.height ?? HEIGHT });
  const barAt = seconds => {
    const index = view.data[0].findLastIndex(start => start <= seconds);
    return index >= 0 && seconds < view.barEnd(view.data[0][index]) ? index : null;
  };

  const plot = new uPlot({
    ...size(),
    tzDate: seconds => uPlot.tzDate(new Date(seconds * 1000), 'Etc/UTC'),
    legend: { show: false },
    cursor: {
      y: false,
      sync: { key: group, filters: { pub: type => type === 'mousemove' || type === 'mouseleave' } },
      drag: { x: true, y: false, setScale: false },
      bind: { dblclick: () => () => onBack() },
      ...(view.barEnd ? { points: { show: false }, dataIdx: (u, seriesIndex, index, seconds) => barAt(seconds) } : {}),
    },
    scales: {
      x: { range: () => [visible.from, visible.to] },
      y: { range: (u, min, max) => (min == null ? [0, 1] : view.yRange(min, max)) },
    },
    axes: [
      { ...axis, size: 32, values: axisLabels },
      {
        ...axis,
        size: 58,
        ...(view.unit === 'min' ? { incrs: MINUTE_STEPS } : {}),
        values: (u, splits) => splits.map(v => (v == null ? '' : axisValue(v, view.unit))),
        ...view.yAxis,
      },
    ],
    series: [{}, ...view.lines],
    bands: view.bands ?? [],
    hooks: {
      drawClear: [u => view.drawBackground?.(u)],
      setCursor: [u => { readout.textContent = view.describe(u.cursor.left < 0 ? null : view.barEnd ? u.cursor.idxs[1] : u.cursor.idx); }],
      setSelect: [u => {
        const { left, width } = u.select;
        if (width > 4) {
          onZoom(Math.floor(u.posToVal(left, 'x')), Math.ceil(u.posToVal(left + width, 'x')));
        }
      }],
    },
  }, view.data, container);
  addTouchZoom(plot.over, () => visible, { onPreview, onZoom });

  return {
    show: next => {
      visible = next;
      plot.setScale('x', { min: next.from, max: next.to });
    },
    resize: () => plot.setSize(size()),
    destroy: () => plot.destroy(),
  };
}

function padded(min, max) {
  const margin = (max - min) * 0.08 || Math.abs(max) * 0.05 || 1;
  return [min - margin, max + margin];
}

/** Ein Balken reicht über seinen ganzen Abschnitt. So bleibt die Breite auch bei Lücken richtig. */
function drawBars(plot, seriesIndex, from, to, endOf) {
  const path = new Path2D();
  const zero = plot.valToPos(0, 'y', true);
  for (let i = from; i <= to; i++) {
    const value = plot.data[seriesIndex][i];
    if (!value) {
      continue;
    }

    const left = plot.valToPos(plot.data[0][i], 'x', true);
    const right = plot.valToPos(endOf(plot.data[0][i]), 'x', true);
    const gap = Math.min((right - left) * 0.15, 6);
    const top = plot.valToPos(value, 'y', true);
    path.rect(left + gap / 2, top, Math.max(right - left - gap, 1), zero - top);
  }

  return { stroke: null, fill: path, clip: null, flags: 1 };
}
