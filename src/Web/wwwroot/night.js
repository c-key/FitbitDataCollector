import { request } from './api.js';
import { createChart, seriesView, stagesView } from './charts.js';
import { byId, element } from './dom.js';
import { DAY, date, duration, time, valueWithUnit } from './time.js';

const METRICS = ['heart_rate', 'hrv', 'spo2'];
const LABELS = { Deep: 'Tief', Light: 'Leicht', Rem: 'REM', Awake: 'Wach', Asleep: 'ohne Phase' };

const shown = { path: null, metrics: [], nights: [], index: 0, charts: [], load: 0 };

/** Ein Mittagsschlaf gehört zum selben Tag, würde die Nacht aber auf einen halben Tag strecken. */
function mainSessions(sessions) {
  const withoutNaps = sessions.filter(s => !s.isNap);
  return withoutNaps.length > 0 ? withoutNaps : sessions;
}

function minutesPerStage(sessions) {
  const minutes = new Map();
  const add = (kind, value) => minutes.set(kind, (minutes.get(kind) ?? 0) + value);
  for (const { stages, totals } of sessions) {
    stages.forEach(s => add(s.kind, (s.end - s.start) / 60));
    if (stages.length === 0) {
      totals.forEach(t => add(t.kind, t.minutes));
    }
  }

  return Object.keys(LABELS).filter(kind => minutes.has(kind)).map(kind => `${LABELS[kind]} ${duration(minutes.get(kind))}`);
}

function removeCharts() {
  shown.charts.forEach(chart => chart.destroy());
  shown.charts = [];
}

async function load() {
  const current = ++shown.load;
  const sessions = mainSessions(shown.nights[shown.index]);
  const range = { from: Math.min(...sessions.map(s => s.start)), to: Math.max(...sessions.map(s => s.end)) };
  byId('night-earlier').disabled = shown.index === 0;
  byId('night-later').disabled = shown.index === shown.nights.length - 1;
  byId('night-title').textContent = `Nacht auf ${date(range.to)}`;
  byId('night-summary').textContent = [`${time(range.from)} bis ${time(range.to)}`, ...minutesPerStage(sessions)].join(', ');

  const allSeries = await Promise.all(METRICS.filter(key => shown.metrics.some(m => m.key === key)).map(key =>
    request(`${shown.path}?metric=${key}&from=${range.from}&to=${range.to}&points=600`)));
  // Inzwischen wurde weitergeblättert oder geschlossen.
  if (current !== shown.load) {
    return;
  }

  // Ein einziger Wert je Nacht ergibt keinen Verlauf.
  const series = allSeries.filter(s => s.time.length > 1 && s.bucketSeconds < DAY);
  const stages = sessions.flatMap(s => s.stages).sort((a, b) => a.start - b.start);
  const parts = [
    ...(stages.length > 0 ? [{ title: 'Schlafphasen', detail: '', view: stagesView(stages) }] : []),
    ...series.map(s => ({
      title: s.label,
      detail: `im Mittel ${valueWithUnit(s.summary.average, s.unit)}, ${valueWithUnit(s.summary.min, s.unit)} bis ${valueWithUnit(s.summary.max, s.unit)}`,
      view: seriesView(s),
    })),
  ].map(part => ({
    ...part,
    readout: element('span', { className: 'readout' }),
    plot: element('div', { className: 'plot' }),
  }));

  removeCharts();
  byId('night-charts').replaceChildren(...parts.flatMap(({ title, detail, readout, plot }) => [
    element('div', { className: 'chart-head' }, element('h3', { textContent: title }), element('span', { className: 'unit', textContent: detail }), readout),
    plot,
  ]));
  if (parts.length === 0) {
    byId('night-charts').append(element('p', { className: 'hint', textContent: 'Für diese Nacht gibt es keinen Verlauf.' }));
  }

  const show = visible => shown.charts.forEach(chart => chart.show(visible));
  shown.charts = parts.map(({ plot, readout, view }) => createChart(plot, readout, view, range, {
    onZoom: (from, to) => show({ from, to }),
    onPreview: (from, to) => show({ from, to }),
    onBack: () => show(range),
  }, 'nacht'));
}

/**
 * Zeigt eine Nacht mit allem, was die Uhr dabei gemessen hat.
 * @param path Adresse der Messreihen in der API
 * @param metrics vorhandene Messreihen des Kontos
 * @param nights Schlafzeiten je Nacht, die älteste zuerst
 */
export async function showNight(path, metrics, nights, index) {
  Object.assign(shown, { path, metrics, nights, index });
  byId('night-charts').replaceChildren();
  byId('night-error').textContent = '';
  byId('night-dialog').showModal();
  await load();
}

async function turn(step) {
  shown.index += step;
  byId('night-error').textContent = '';
  try {
    await load();
  } catch (error) {
    byId('night-error').textContent = error.message;
  }
}

byId('night-earlier').addEventListener('click', () => turn(-1));
byId('night-later').addEventListener('click', () => turn(1));
byId('night-close').addEventListener('click', () => byId('night-dialog').close());
byId('night-dialog').addEventListener('close', () => {
  shown.load++;
  removeCharts();
});
addEventListener('resize', () => shown.charts.forEach(chart => chart.resize()));
