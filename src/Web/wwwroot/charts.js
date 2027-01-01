import uPlot from './vendor/uplot-1.6.32/uPlot.esm.js';
import { DAY, date, dateTime, dayMonth, month, number, time } from './time.js';

const HEIGHT = 180;
const SYNC_KEY = 'zeit';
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
    ? ` (${number(data[2][index])} bis ${number(data[3][index])})`
    : '';
  return `${when}: ${number(value)} ${series.unit}${spread}`;
}

/**
 * @param onZoom erhält Anfang und Ende des gezogenen Bereichs
 * @param onBack Doppelklick
 */
export function createChart(container, readout, series, range, { onZoom, onBack }) {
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
      x: { range: () => [range.from, range.to] },
      y: { range: (u, min, max) => (min == null ? [0, 1] : isSum ? [0, max * 1.08 || 1] : padded(min, max)) },
    },
    axes: [
      { ...axis, size: 32, values: axisLabels },
      { ...axis, size: 58, values: (u, splits) => splits.map(v => (v == null ? '' : v.toLocaleString('de-DE'))) },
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

  return {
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
