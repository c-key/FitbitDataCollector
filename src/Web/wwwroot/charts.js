import uPlot from './vendor/uplot-1.6.32/uPlot.esm.js';
import { DAY, date, dateTime, dayMonth, month, time, valueWithUnit } from './time.js';

const HEIGHT = 180;
const SYNC_KEY = 'zeit';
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

/** Unterbricht die Linie, wo die Uhr nicht getragen wurde. */
function insertGaps(series) {
  const columns = [series.time, series.value, series.min, series.max];
  if (series.bucketSeconds >= DAY || series.aggregation === 'Sum') {
    return columns;
  }

  const limit = Math.max(series.bucketSeconds * 3, 900);
  const result = [[], [], [], []];
  series.time.forEach((seconds, index) => {
    if (index > 0 && seconds - series.time[index - 1] > limit) {
      result[0].push(series.time[index - 1] + series.bucketSeconds);
      result.slice(1).forEach(column => column.push(null));
    }

    columns.forEach((column, i) => result[i].push(column[index]));
  });
  return result;
}

function describe(series, index, data) {
  const value = index == null ? null : data[1][index];
  if (value == null) {
    return '';
  }

  const daily = series.bucketSeconds >= DAY;
  const when = daily ? date(data[0][index]) : dateTime(data[0][index]);
  const spread = series.aggregation === 'Average' && data[2][index] !== data[3][index]
    ? ` (${valueWithUnit(data[2][index], series.unit)} bis ${valueWithUnit(data[3][index], series.unit)})`
    : '';
  return `${when}: ${valueWithUnit(value, series.unit)}${spread}`;
}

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
 * @param onZoom erhält Anfang und Ende des gewählten Bereichs
 * @param onPreview dasselbe laufend während einer Geste
 * @param onBack Doppelklick
 */
export function createChart(container, readout, series, range, { onZoom, onPreview, onBack }) {
  let visible = range;
  const data = insertGaps(series);
  const isSum = series.aggregation === 'Sum';
  const line = color('--line');
  const grid = { stroke: color('--grid'), width: 1 };
  const axis = { stroke: color('--muted'), grid, ticks: grid, font: '12px system-ui, sans-serif' };

  const value = isSum
    ? {
      stroke: line,
      fill: line,
      width: 0,
      points: { show: false },
      paths: (plot, seriesIndex, from, to) => drawBars(plot, seriesIndex, from, to, series.bucketSeconds),
    }
    : { stroke: line, width: 1.5, points: { show: data[0].length < 60, size: 5, fill: line } };
  const hidden = { width: 0, points: { show: false }, show: !isSum };

  const plot = new uPlot({
    width: Math.max(container.clientWidth, 200),
    height: HEIGHT,
    tzDate: seconds => uPlot.tzDate(new Date(seconds * 1000), 'Etc/UTC'),
    legend: { show: false },
    cursor: {
      y: false,
      sync: { key: SYNC_KEY, filters: { pub: type => type === 'mousemove' || type === 'mouseleave' } },
      drag: { x: true, y: false, setScale: false },
      bind: { dblclick: () => () => onBack() },
    },
    scales: {
      x: { range: () => [visible.from, visible.to] },
      y: { range: (u, min, max) => (min == null ? [0, 1] : isSum ? [0, max * 1.08 || 1] : padded(min, max)) },
    },
    axes: [
      { ...axis, size: 32, values: axisLabels },
      {
        ...axis,
        size: 58,
        ...(series.unit === 'min' ? { incrs: MINUTE_STEPS } : {}),
        values: (u, splits) => splits.map(v => (v == null ? '' : axisValue(v, series.unit))),
      },
    ],
    series: [{}, value, hidden, hidden],
    bands: isSum ? [] : [{ series: [3, 2], fill: color('--band') }],
    hooks: {
      setCursor: [u => { readout.textContent = describe(series, u.cursor.left < 0 ? null : u.cursor.idx, data); }],
      setSelect: [u => {
        const { left, width } = u.select;
        if (width > 4) {
          onZoom(Math.floor(u.posToVal(left, 'x')), Math.ceil(u.posToVal(left + width, 'x')));
        }
      }],
    },
  }, data, container);
  addTouchZoom(plot.over, () => visible, { onPreview, onZoom });

  return {
    show: next => {
      visible = next;
      plot.setScale('x', { min: next.from, max: next.to });
    },
    resize: () => plot.setSize({ width: Math.max(container.clientWidth, 200), height: HEIGHT }),
    destroy: () => plot.destroy(),
  };
}

function padded(min, max) {
  const margin = (max - min) * 0.08 || Math.abs(max) * 0.05 || 1;
  return [min - margin, max + margin];
}

/** Ein Balken reicht über seinen ganzen Abschnitt. So bleibt die Breite auch bei Lücken richtig. */
function drawBars(plot, seriesIndex, from, to, seconds) {
  const path = new Path2D();
  const zero = plot.valToPos(0, 'y', true);
  for (let i = from; i <= to; i++) {
    const value = plot.data[seriesIndex][i];
    if (value == null) {
      continue;
    }

    const left = plot.valToPos(plot.data[0][i], 'x', true);
    const right = plot.valToPos(plot.data[0][i] + seconds, 'x', true);
    const gap = Math.min((right - left) * 0.15, 6);
    const top = plot.valToPos(value, 'y', true);
    path.rect(left + gap / 2, top, Math.max(right - left - gap, 1), zero - top);
  }

  return { stroke: null, fill: path, clip: null, flags: 1 };
}
