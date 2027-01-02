import { post, put, remove, request } from './api.js';
import { createChart, pairView, seriesView, stackView } from './charts.js';
import { renderCycle, resetCycle } from './cycle.js';
import { byId, element } from './dom.js';
import { loadRhythm } from './rhythm.js';
import { ECG_RESULTS } from './ecg-result.js';
import { openImport } from './import.js';
import { showNight } from './night.js';
import { renderSleep } from './sleep.js';
import { showTrack } from './track.js';
import { DAY, calendarPeriod, date, dateTime, duration, endOfToday, isoDate, number, startOfDay, valueWithUnit } from './time.js';
import { connectYear, renderYear, resetYear } from './year.js';

const DEFAULT_METRICS = ['steps', 'heart_rate', 'resting_heart_rate', 'sleep_asleep', 'hrv_daily', 'weight', 'combined:blood_pressure', 'combined:heart_zones'];

const zones = (prefix, parts) => parts.map(([key, label, number]) => ({ metric: `${prefix}${key}`, label, color: `--zone-${number}`, className: `zone-${number}` }));

/** Diagramme aus mehreren Messreihen. Es gibt sie nur, wenn mindestens zwei davon Daten haben. */
const COMBINED = [
  {
    key: 'combined:blood_pressure',
    label: 'Blutdruck',
    isPair: true,
    parts: [
      { metric: 'blood_pressure_systolic', label: 'Oberer Wert', className: 'line' },
      { metric: 'blood_pressure_diastolic', label: 'Unterer Wert', className: 'second-line' },
    ],
  },
  { key: 'combined:heart_zones', label: 'Zeit in Pulszonen', parts: zones('zone_', [['light', 'Leicht', 2], ['moderate', 'Moderat', 3], ['vigorous', 'Intensiv', 4], ['peak', 'Spitze', 5]]) },
  { key: 'combined:active_zones', label: 'Aktivzonen', parts: zones('active_zone_minutes_', [['fat_burn', 'Fettverbrennung', 3], ['cardio', 'Cardio', 4], ['peak', 'Spitze', 5]]) },
  { key: 'combined:active_minutes', label: 'Aktive Minuten', parts: zones('active_minutes_', [['light', 'Leicht', 2], ['moderate', 'Moderat', 3], ['vigorous', 'Intensiv', 4]]) },
  {
    key: 'combined:exercise_zones',
    label: 'Training in Pulszonen',
    parts: [
      ...zones('exercise_zone_', [['light', 'Leicht', 2], ['moderate', 'Moderat', 3], ['vigorous', 'Intensiv', 4], ['peak', 'Spitze', 5]]),
      ...zones('exercise_zone_', [1, 2, 3, 4, 5].map(n => [n, `Zone ${n}`, n])),
    ],
  },
];
const MIN_SPAN = 300;
const MAX_SPAN = 20 * 365 * DAY;
const START_TIMEOUT = 15_000;

const ERRORS = {
  config: 'Google ist nicht eingerichtet. Trage Google:ClientId und Google:ClientSecret ein, siehe README.',
  state: 'Die Anmeldung war abgelaufen oder ungültig. Bitte noch einmal verbinden.',
  denied: 'Google hat die Freigabe nicht erteilt.',
  token: 'Google hat die Anmeldung nicht bestätigt. Bitte noch einmal versuchen und die Berechtigungen zulassen.',
  mismatch: 'Das ist ein anderes Google-Konto als bisher. Lege dafür ein eigenes Konto an, sonst vermischen sich die Daten.',
  duplicate: 'Dieses Google-Konto ist schon mit einem anderen Konto verbunden.',
};

const OUTCOMES = {
  Completed: 'Abruf fertig',
  AlreadyRunning: 'Abruf läuft schon',
  NotAuthorized: 'Nicht verbunden',
  Failed: 'Abruf abgebrochen, siehe Protokoll',
};

const PHASES = {
  Recent: 'Neueste Tage werden abgerufen',
  Reload: 'Angeforderte Tage werden neu geladen',
  History: 'Ältere Tage werden nachgeladen',
  Tracks: 'GPS-Strecken werden abgerufen',
};

const SOURCES = {
  Google: {
    expired: 'Die Google-Anmeldung ist abgelaufen',
    disconnect: 'Google-Zugriff widerrufen? Die gespeicherten Daten bleiben erhalten.',
    notRevoked: 'Lokal getrennt. Google hat den Widerruf nicht bestätigt, bitte unter myaccount.google.com/connections prüfen.',
  },
  Garmin: {
    expired: 'Der Garmin-Schlüssel ist abgelaufen oder gelöscht',
    disconnect: 'Garmin-Schlüssel hier löschen? Die gespeicherten Daten bleiben erhalten.',
    notRevoked: 'Der Schlüssel ist hier gelöscht. Bei Garmin gilt er weiter, bis du ihn unter connect.garmin.com/app/settings/personalApiToken löschst.',
  },
};

const state = {
  app: null,
  account: null,
  metrics: [],
  range: { from: endOfToday() - 7 * DAY, to: endOfToday() },
  history: [],
  charts: [],
  types: [],
  cadences: new Map(),
  lastRun: null,
  phase: null,
  startingUntil: 0,
  load: 0,
};

const currentAccount = () => state.app.accounts.find(a => a.id === state.account);
const accountPath = path => `/api/accounts/${encodeURIComponent(state.account)}/${path}`;

/** Zeigt Fehler aus Ereignissen an, statt sie in der Konsole zu verstecken. */
const guarded = action => async (...args) => {
  try {
    await action(...args);
  } catch (error) {
    if (error.name !== 'AbortError') {
      showMessage(`Das hat nicht geklappt: ${error.message}`);
    }
  }
};

function showMessage(text) {
  byId('message').textContent = text ?? '';
  byId('message').hidden = !text;
}

/** Sperrt den Knopf und zeigt eine Ladeanzeige, bis die Aktion fertig ist. */
async function withBusy(button, text, action) {
  const label = button.textContent;
  button.disabled = true;
  button.classList.add('busy');
  button.textContent = text;
  try {
    return await action();
  } finally {
    button.disabled = false;
    button.classList.remove('busy');
    button.textContent = label;
  }
}

const betaBadge = () => element('span', {
  className: 'badge',
  textContent: 'Beta',
  title: 'Die Quelle kann Aufbau und Werte dieses Datentyps noch ändern.',
});

// --- Zeitraum

function clampRange(from, to) {
  const span = Math.round(Math.min(Math.max(to - from, MIN_SPAN), MAX_SPAN));
  const start = Math.max(Math.round((from + to - span) / 2), 0);
  return { from: start, to: start + span };
}

function setRange(from, to, remember = true) {
  if (remember) {
    state.history.push(state.range);
  }

  state.range = clampRange(from, to);
  return loadData();
}

/** Zeigt den Zeitraum während der Geste mit den schon geladenen Werten, neue Daten kommen erst beim Loslassen. */
function previewRange(from, to) {
  const range = clampRange(from, to);
  state.charts.forEach(chart => chart.show(range));
}

function showPreset(days) {
  state.history = [];
  const end = endOfToday();
  return setRange(end - days * DAY, end, false);
}

/** Springt zum Tag, zur Woche, zum Monat oder zum Jahr um das gewählte Datum. */
function showDate() {
  // Beim Tippen meldet der Browser auch halbe Jahreszahlen wie 0020.
  if (!byId('day').validity.valid) {
    return undefined;
  }

  state.history = [];
  const day = byId('day').value;
  const { from, to } = calendarPeriod(byId('unit').value, day ? Date.parse(day) / 1000 : lastShownDay());
  return setRange(from, to, false);
}

/** Der letzte angezeigte Tag, der nicht in der Zukunft liegt. Ist alles Zukunft, der erste. */
const lastShownDay = () => startOfDay(Math.max(state.range.from, Math.min(state.range.to, endOfToday()) - 1));

/** Monate und Jahre sind verschieden lang. Ganze Kalenderzeiträume blättern deshalb nach dem Kalender. */
function shift(direction) {
  const { from, to } = state.range;
  const unit = byId('unit').value;
  const shown = calendarPeriod(unit, from);
  if (shown.from === from && shown.to === to) {
    const next = calendarPeriod(unit, from, direction);
    return setRange(next.from, next.to, false);
  }

  return setRange(from + direction * (to - from), to + direction * (to - from), false);
}

function zoom(factor) {
  const middle = (state.range.from + state.range.to) / 2;
  const half = (state.range.to - state.range.from) * factor / 2;
  return setRange(middle - half, middle + half);
}

function zoomBack() {
  const previous = state.history.pop();
  return previous ? setRange(previous.from, previous.to, false) : zoom(2);
}

function renderRange() {
  const { from, to } = state.range;
  const wholeDays = from % DAY === 0 && to % DAY === 0;
  const last = wholeDays ? to - DAY : to;
  const show = wholeDays ? date : dateTime;
  byId('range').textContent = from === last ? show(from) : `${show(from)} bis ${show(last)}`;
  byId('undo').disabled = state.history.length === 0;
  const day = Date.parse(byId('day').value) / 1000;
  if (!(day >= startOfDay(from) && day < to)) {
    byId('day').value = isoDate(lastShownDay());
  }

  // Passt keine der Längen, zeigt die Auswahl ihren Platzhalter. Nur so lässt sich dieselbe Länge erneut wählen.
  const days = String((to - from) / DAY);
  const isPreset = to === endOfToday() && [...byId('presets').options].some(option => option.value === days);
  byId('presets').value = isPreset ? days : '';
}

// --- Messreihen

function selectedMetrics() {
  const wanted = storedKeys('metrics') ?? DEFAULT_METRICS;
  return state.metrics.filter(m => wanted.includes(m.key));
}

/** Die zusammengesetzten Diagramme, für die es genug Daten gibt, mit ihren vorhandenen Teilen. */
const availableCombined = () => COMBINED
  .map(combined => ({ ...combined, parts: combined.parts.filter(p => state.metrics.some(m => m.key === p.metric)) }))
  .filter(({ parts }) => parts.length > 1);

function selectedCombined() {
  const wanted = storedKeys('metrics') ?? DEFAULT_METRICS;
  return availableCombined().filter(c => wanted.includes(c.key));
}

function renderMetricPicker() {
  const selected = new Set([...selectedMetrics(), ...selectedCombined()].map(m => m.key));
  const combined = availableCombined();
  const groups = Map.groupBy(state.metrics, m => m.group);
  const checkbox = ({ key }) => element('input', { type: 'checkbox', value: key, checked: selected.has(key), onchange: guarded(saveSelection) });
  const overview = combined.length === 0 ? [] : [element('fieldset', {},
    element('legend', { textContent: 'Zusammengefasst' }),
    ...combined.map(c => element('label', {}, checkbox(c), element('span', { textContent: c.label }))))];
  byId('metrics').replaceChildren(...overview, ...[...groups].map(([group, metrics]) => element('fieldset', {},
    element('legend', { textContent: group }),
    ...metrics.map(metric => element('label', { title: describeOrigin(metric) },
      checkbox(metric),
      element('span', {}, metric.label, ...(metric.beta ? [' ', betaBadge()] : [])),
      element('small', { textContent: valueWithUnit(metric.lastDayValue, metric.unit) }))))));
}

const describeOrigin = ({ source, firstDay, lastDay }) => `${source}, seit ${day(firstDay)}, zuletzt am ${day(lastDay)}`;

const storedKeys = name => {
  const stored = JSON.parse(localStorage.getItem(name) ?? 'null');
  return Array.isArray(stored) ? stored : null;
};

const isSideBySide = metric => metric.sources.length > 1 && (storedKeys('sideBySide') ?? []).includes(metric.key);

function setSideBySide(key, enabled) {
  const others = (storedKeys('sideBySide') ?? []).filter(k => k !== key);
  localStorage.setItem('sideBySide', JSON.stringify(enabled ? [...others, key] : others));
}

/**
 * Nur bei mehreren Quellen gibt es etwas zu wählen. Je Tag gilt die mit Vorrang, die anderen füllen ihre Lücken.
 * Ohne Quellen hat der Collector die Messreihe selbst berechnet.
 */
function sourceChoice(metric) {
  if (!metric) {
    return [];
  }

  if (metric.sources.length < 2) {
    return metric.sources.length === 0 || metric.sources[0].isImported ? [element('span', { className: 'badge', textContent: metric.source })] : [];
  }

  const sideBySide = isSideBySide(metric);
  const select = element('select', {
    ariaLabel: `Quelle für ${metric.label}`,
    title: 'Je Tag gilt die Quelle mit Vorrang. An Tagen ohne Werte von ihr gilt die nächste.',
    onchange: guarded(async () => {
      setSideBySide(metric.key, select.value === '');
      if (select.value === '') {
        await loadData();
        return;
      }

      await put(accountPath(`metrics/${encodeURIComponent(metric.key)}/source`), { source: select.value });
      await reload();
    }),
  },
  ...metric.sources.map(s => element('option', { value: s.source, textContent: `Vorrang: ${s.source}`, selected: !sideBySide && s.source === metric.source })),
  element('option', { value: '', textContent: 'Alle Quellen einzeln', selected: sideBySide }));
  return [select];
}

async function reload() {
  await loadMetrics();
  await loadData();
  await loadYear();
}

const loadYear = () => renderYear(accountPath('year'), state.metrics);

function saveSelection() {
  const keys = [...byId('metrics').querySelectorAll('input:checked')].map(input => input.value);
  localStorage.setItem('metrics', JSON.stringify(keys));
  return loadData();
}

// --- Daten

async function loadData() {
  const load = ++state.load;
  const { from, to } = state.range;
  renderRange();
  const wanted = selectedMetrics().flatMap(metric => (isSideBySide(metric)
    ? metric.sources.map(({ source }) => ({ metric, source }))
    : [{ metric }]));
  const points = Math.min(Math.max(Math.round(byId('charts').clientWidth / 2), 200), 1200);
  const loadSeries = (key, source) => request(accountPath(`series?metric=${encodeURIComponent(key)}&from=${from}&to=${to}&points=${points}${sourceQuery(source)}`));
  const combined = selectedCombined();
  const [pairsAndStacks, cycle, sleep, exercises, ecgs, rhythm, notes, ...series] = await Promise.all([
    Promise.all(combined.map(({ isPair, parts }) => (isPair
      ? Promise.all(parts.map(p => loadSeries(p.metric)))
      : request(accountPath(`stack?${parts.map(p => `metric=${p.metric}`).join('&')}&from=${from}&to=${to}`))))),
    request(accountPath('cycle')),
    request(accountPath(`sleep?from=${from}&to=${to}`)),
    request(accountPath(`exercises?from=${from}&to=${to}`)),
    request(accountPath(`ecgs?from=${from}&to=${to}`)),
    loadRhythm(state.account, from, to),
    request(accountPath(`notes?from=${from}&to=${to}`)),
    ...wanted.map(async ({ metric, source }) => ({
      ...await loadSeries(metric.key, source),
      source,
    })),
  ]);

  // Eine spätere Auswahl hat diese Antwort überholt.
  if (load !== state.load) {
    return;
  }

  renderCharts([
    ...series.map(s => seriesCard(s, rhythm)),
    ...combined.map((c, i) => (c.isPair ? pairCard(c, pairsAndStacks[i]) : stackCard(c, pairsAndStacks[i]))),
  ]);
  byId('sleep-panel').hidden = sleep.length === 0;
  renderSleep(byId('sleep'), sleep, guarded((nights, index) => showNight(accountPath('series'), state.metrics, nights, index)));
  renderExercises(exercises);
  renderElectrocardiograms(ecgs);
  renderRhythm(rhythm);
  renderNotes(notes);
  renderCycle(cycle);
}

const sourceQuery = source => (source ? `&source=${encodeURIComponent(source)}` : '');

/** @param cards je Diagramm Kopfzeile, Ansicht und Fußzeile */
function renderCharts(cards) {
  state.charts.forEach(chart => chart.destroy());
  state.charts = [];
  const container = byId('charts');
  if (cards.length === 0) {
    container.replaceChildren(element('p', {
      className: 'panel',
      textContent: state.metrics.length === 0 ? 'Für dieses Konto gibt es noch keine Daten.' : 'Keine Messreihe ausgewählt.',
    }));
    return;
  }

  const placed = cards.map(({ title, extras = [], unit, link = [], view, footer }) => {
    const readout = element('span', { className: 'readout' });
    const plot = element('div', { className: 'plot' }, ...(view ? [] : [element('p', { className: 'hint', textContent: 'Keine Daten in diesem Zeitraum.' })]));
    const card = element('article', { className: 'panel chart' },
      element('div', { className: 'chart-head' },
        element('h2', { textContent: title }), ...extras, element('span', { className: 'unit', textContent: unit }), readout, ...link),
      plot,
      ...(view ? footer : []));
    return { card, readout, plot, view };
  });
  container.replaceChildren(...placed.map(p => p.card));
  state.charts = placed.filter(p => p.view).map(p => createChart(p.plot, p.readout, p.view, state.range, {
    onZoom: guarded(setRange),
    onPreview: previewRange,
    onBack: guarded(zoomBack),
  }));
}

function seriesCard(series, rhythm) {
  const { from, to } = state.range;
  const days = `from=${isoDate(from)}&to=${isoDate(startOfDay(to - 1) + DAY)}`;
  const metric = state.metrics.find(m => m.key === series.key);
  const hasData = series.time.length > 0;
  const marked = series.key === 'heart_rate' && hasData ? rhythm : [];
  return {
    title: series.source ? `${series.label}, ${series.source}` : series.label,
    extras: [...(metric?.beta ? [betaBadge()] : []), ...sourceChoice(metric)],
    unit: `${unitText(series)} ${bucketText(series)}`,
    link: [element('a', { href: accountPath(`export.csv?metric=${encodeURIComponent(series.key)}&${days}${sourceQuery(series.source)}`), textContent: 'CSV' })],
    view: hasData ? seriesView(series, marked) : null,
    footer: !hasData ? [] : [
      figures(series),
      ...(series.trend.some(v => v != null) ? [legend([{ className: 'second-line', text: `Verlauf, Durchschnitt über ${series.trendDays} Tage` }])] : []),
      ...(marked.length > 0
        ? [element('p', { className: 'hint' }, element('span', { className: 'rhythm-mark' }), 'Hinweis auf unregelmäßigen Herzrhythmus')]
        : []),
    ],
  };
}

function pairCard({ label, parts }, allSeries) {
  const hasData = allSeries.every(s => s.time.length > 0);
  return {
    title: label,
    unit: `${allSeries[0].unit} ${bucketText(allSeries[0])}`,
    view: hasData ? pairView(...allSeries) : null,
    footer: [legend(parts.map(({ label: name, className }, i) => ({
      className,
      text: hasData ? `${name}: ${averageText(allSeries[i])}` : name,
    })))],
  };
}

function stackCard({ label, parts }, stack) {
  const { unit } = state.metrics.find(m => m.key === parts[0].metric);
  const values = stack.time.map((_, i) => stack.values.reduce((sum, v) => sum + v[i], 0));
  const sum = stack.totals.reduce((total, v) => total + v, 0);
  const share = value => (sum > 0 ? `, ${Math.round(value / sum * 100)} %` : '');
  return {
    title: label,
    unit: `${unitText({ unit, value: values })} ${bucketText({ ...stack, aggregation: 'Sum' })}`,
    view: values.length > 0 ? stackView({ ...stack, unit }, parts) : null,
    footer: [
      legend(parts.map(({ label: name, className }, i) => ({ className, text: `${name} ${valueWithUnit(stack.totals[i], unit)}${share(stack.totals[i])}` }))),
    ],
  };
}

const legend = entries => element('p', { className: 'legend' }, ...entries.map(({ className, text }) =>
  element('span', {}, element('span', { className: `key ${className}` }), text)));

const averageText = ({ summary: { average, min, max }, unit }) =>
  `im Mittel ${valueWithUnit(average, unit)}, ${number(min)} bis ${valueWithUnit(max, unit)}`;

/** Kennzahlen des gewählten Zeitraums. Bei Summen gelten sie je Tag, der laufende Tag zählt nur zur Gesamtsumme. */
function figures({ summary: { average, min, max, total }, aggregation, unit }) {
  const perDay = aggregation === 'Sum' ? ' je Tag' : '';
  const values = [[`Durchschnitt${perDay}`, average], ['Minimum', min], ['Maximum', max], ['Summe', total]].filter(([, value]) => value != null);
  return element('dl', { className: 'figures' }, ...values.map(([name, value]) =>
    element('div', {}, element('dt', { textContent: name }), element('dd', { textContent: valueWithUnit(value, unit) }))));
}

const unitText = ({ unit, value }) => (unit === 'min' && value.some(v => v >= 60) ? 'h und min' : unit);

function bucketText({ bucketSeconds, aggregation, period, isTotal }) {
  const kind = aggregation === 'Sum' ? 'Summe' : 'Mittel';
  if (period) {
    const width = { Day: 'Tag', Week: 'Woche', Month: 'Monat' }[period];
    return period === 'Day' || isTotal ? `${kind} je ${width}` : `Tagesdurchschnitt je ${width}`;
  }

  const width = bucketSeconds >= 3600 ? `${bucketSeconds / 3600} h` : bucketSeconds >= 60 ? `${bucketSeconds / 60} min` : `${bucketSeconds} s`;
  return `${kind} je ${width}`;
}

function renderExercises(exercises) {
  const cell = (text, className = 'number') => element('td', { className, textContent: text ?? '' });
  byId('exercise-panel').hidden = exercises.length === 0;
  byId('exercises').replaceChildren(...exercises.map(exercise => element('tr', {},
    cell(dateTime(exercise.start), ''),
    cell(exercise.isDetected ? `${exercise.title}, automatisch erkannt` : exercise.title, ''),
    cell(exercise.minutes == null ? '' : duration(exercise.minutes)),
    cell(exercise.distanceKm == null ? '' : `${number(exercise.distanceKm)} km`),
    cell(exercise.calories == null ? '' : `${number(exercise.calories)} kcal`),
    cell(exercise.averageHeartRate == null ? '' : `${number(exercise.averageHeartRate)} bpm`),
    element('td', {}, exercise.track
      ? element('button', {
        type: 'button',
        textContent: 'Strecke',
        onclick: guarded(() => showTrack(accountPath('track'), exercise.track, `${exercise.title}, ${dateTime(exercise.start)}`)),
      })
      : ''))));
}

function renderElectrocardiograms(ecgs) {
  const cell = (text, className = '') => element('td', { className, textContent: text });
  byId('ecg-panel').hidden = ecgs.length === 0;
  byId('ecgs').replaceChildren(...ecgs.map(ecg => element('tr', {},
    cell(dateTime(ecg.start)),
    cell(ECG_RESULTS[ecg.result]),
    cell(ecg.averageHeartRate == null ? '' : `${number(ecg.averageHeartRate)} bpm`, 'number'),
    cell(ecg.seconds > 0 ? `${number(ecg.seconds)} s` : '', 'number'),
    element('td', {}, ecg.name
      ? element('a', { href: `/ecg.html?account=${encodeURIComponent(state.account)}&name=${encodeURIComponent(ecg.name)}`, textContent: 'Ansehen' })
      : ''))));
}

function renderRhythm(notifications) {
  const cell = (text, className = '') => element('td', { className, textContent: text });
  byId('rhythm-panel').hidden = notifications.length === 0;
  byId('rhythm').replaceChildren(...notifications.map(found => element('tr', {},
    cell(dateTime(found.start)),
    cell(dateTime(found.end)),
    cell(found.windows || '', 'number'),
    cell(found.lowestHeartRate == null ? '' : `${number(found.lowestHeartRate)} bis ${number(found.highestHeartRate)} bpm`, 'number'),
    cell(found.device ?? ''))));
}

function renderNotes(notes) {
  byId('notes-panel').hidden = notes.length === 0;
  byId('notes').replaceChildren(...notes.map(note => element('tr', {},
    // Mitternacht heißt: Die App kennt nur den Tag.
    element('td', { textContent: note.time % DAY === 0 ? date(note.time) : dateTime(note.time) }),
    element('td', { textContent: note.topic }),
    element('td', { className: 'text', textContent: note.text }),
    element('td', { textContent: note.source }))));
}

// --- Konto und Status

async function loadMetrics() {
  const account = state.account;
  const metrics = await request(accountPath('metrics'));
  if (account === state.account) {
    state.metrics = metrics;
    renderMetricPicker();
  }
}

async function refreshStatus() {
  const account = state.account;
  const status = await request(accountPath('status'));
  if (account !== state.account) {
    return;
  }

  const { demo } = state.app;
  const { source } = currentAccount();
  const needsLogin = !demo && (!status.connected || status.loginExpired);
  byId('connect').hidden = !needsLogin || source !== 'Google';
  byId('enter-key').hidden = !needsLogin || source !== 'Garmin';
  byId('connect').href = `/auth/login?account=${encodeURIComponent(account)}`;
  byId('disconnect').hidden = demo || !status.connected;
  const phase = status.currentStep?.phase ?? null;
  const finishedRecent = ['Recent', 'Reload'].includes(state.phase) && phase !== state.phase;
  state.phase = phase;
  renderProgress(status);
  byId('sync').disabled = !status.connected || isFetching();
  // Ein Zeitraum lässt sich auch anfordern, während die Historie lädt. Er kommt dann zuerst dran.
  byId('reload').disabled = !status.connected;
  byId('status').textContent = describeStatus(status, source);
  renderTypes(status.types);

  // Beim Nachladen der Historie erscheinen nach und nach neue Messreihen.
  const run = status.lastRun?.at ?? null;
  const isNewRun = run !== state.lastRun;
  state.lastRun = run;
  const foundFirstData = state.metrics.length === 0 && status.types.some(t => t.lastSuccess);
  if (isNewRun || foundFirstData || finishedRecent) {
    await reload();
    await loadCadences();
  }
}

const isFetching = () => state.phase != null || Date.now() < state.startingUntil;

/** Bis der angeforderte Abruf den ersten Abschnitt meldet, vergehen ein paar Sekunden. */
function expectRun() {
  state.startingUntil = Date.now() + START_TIMEOUT;
  byId('sync').disabled = true;
  showProgress({ title: 'Abruf startet …' });
  schedulePoll(1000);
}

function renderProgress(status) {
  const step = status.currentStep;
  if (step || (status.lastRun?.at ?? null) !== state.lastRun) {
    state.startingUntil = 0;
  }

  byId('coverage').textContent = describeCoverage(status);
  if (step) {
    const days = step.from ? `, ${day(step.from)} bis ${day(step.until)}` : '';
    const detail = `${step.dataTypeId}${days}. ${describeCoverage(status)}`;
    showProgress({ title: `${PHASES[step.phase]}: ${step.percent} %`, percent: step.percent, detail });
  } else if (Date.now() >= state.startingUntil) {
    byId('progress').hidden = true;
  }
}

/** Ohne Anteil zeigt der Balken nur, dass etwas läuft. */
function showProgress({ title, percent, detail = '' }) {
  byId('progress').hidden = false;
  byId('progress-title').textContent = title;
  byId('progress-detail').textContent = detail;
  if (percent == null) {
    byId('progress-bar').removeAttribute('value');
  } else {
    byId('progress-bar').value = percent;
  }
}

function describeCoverage({ types, historyStart }) {
  const granted = types.filter(t => t.granted);
  if (granted.length === 0) {
    return '';
  }

  const goal = `Ziel: Daten ab ${day(historyStart)}`;
  const waiting = granted.filter(t => !t.from).length;
  if (waiting > 0) {
    return `${goal}, ${granted.length - waiting} von ${granted.length} Datentypen begonnen.`;
  }

  const complete = granted.map(t => t.from).sort().at(-1);
  return complete <= historyStart
    ? `${goal}, erreicht für alle ${granted.length} Datentypen.`
    : `${goal}, bisher für alle Datentypen abgerufen ab ${day(complete)}.`;
}

function describeStatus(status, source) {
  if (source === 'Google' && !state.app.configured) {
    return 'Google ist noch nicht eingerichtet';
  }

  if (status.loginExpired) {
    return SOURCES[source].expired;
  }

  if (status.currentStep) {
    return `Abruf läuft, ${status.currentStep.percent} %`;
  }

  if (!status.connected || !status.lastRun) {
    return status.connected ? 'Noch kein Abruf' : 'Nicht verbunden';
  }

  const minute = text => new Date(text).toLocaleString('de-DE', { dateStyle: 'short', timeStyle: 'short' });
  if (status.lastRun.retryAt) {
    return `${source} begrenzt die Anfragen, Pause bis ${minute(status.lastRun.retryAt)}`;
  }

  const when = minute(status.lastRun.at);
  const errors = status.types.filter(t => t.granted && t.lastError).length;
  const outcome = OUTCOMES[status.lastRun.outcome] ?? `${source} nicht erreichbar`;
  return `${outcome}, ${when}${errors > 0 ? `, ${errors} Datentypen mit Fehler` : ''}`;
}

const day = text => new Date(text).toLocaleDateString('de-DE', { timeZone: 'UTC', dateStyle: 'medium' });
const numberOrEmpty = value => value?.toLocaleString('de-DE') ?? '';

function describeCadence({ seconds }) {
  if (seconds == null) {
    return 'ein Wert';
  }

  return seconds < 120 ? `${seconds} s` : duration(seconds / 60);
}

/** Der Takt braucht eine Auswertung je Datentyp, deshalb nur bei geöffneter Tabelle. */
async function loadCadences() {
  const account = state.account;
  if (!account || !byId('types-panel').open) {
    return;
  }

  const cadences = await request(accountPath('cadences'));
  if (account === state.account) {
    state.cadences = new Map(cadences.map(c => [c.dataTypeId, c]));
    renderTypes(state.types);
  }
}

function renderTypes(types) {
  state.types = types;
  byId('types').replaceChildren(...types.map(type => element('tr', { className: type.granted ? '' : 'inactive' },
    element('td', {}, type.id, ...(type.beta ? [' ', betaBadge()] : [])),
    element('td', { textContent: type.group }),
    element('td', { textContent: type.from ? `${day(type.from)} bis ${day(type.until)}` : '' }),
    element('td', { textContent: state.cadences.has(type.id) ? describeCadence(state.cadences.get(type.id)) : '' }),
    element('td', { className: 'number', textContent: numberOrEmpty(state.cadences.get(type.id)?.valuesPerDay) }),
    element('td', { className: 'number', textContent: numberOrEmpty(state.cadences.get(type.id)?.totalValues) }),
    element('td', { textContent: type.lastSuccess ? new Date(type.lastSuccess).toLocaleString('de-DE') : '' }),
    element('td', { className: type.lastError ? 'error' : '', textContent: type.lastError ?? (type.granted ? '' : 'nicht freigegeben') }))));
}

async function openAccount(id) {
  state.account = id;
  state.metrics = [];
  state.cadences = new Map();
  state.lastRun = null;
  state.phase = null;
  state.startingUntil = 0;
  byId('progress').hidden = true;
  byId('coverage').textContent = '';
  localStorage.setItem('account', id);
  byId('account').value = id;
  byId('report').href = `/report.html?account=${encodeURIComponent(id)}`;
  byId('settings').href = `/settings.html?account=${encodeURIComponent(id)}`;
  byId('database').href = `/database.html?account=${encodeURIComponent(id)}`;
  resetCycle();
  resetYear();
  await reload();
  await refreshStatus();
}

function renderAccounts() {
  const { accounts, demo, hasPassword, isAdmin } = state.app;
  byId('account').replaceChildren(...accounts.map(a => element('option', { value: a.id, textContent: a.name })));
  byId('account').disabled = accounts.length === 0;
  byId('add-account').hidden = demo || !isAdmin;
  byId('access').hidden = !hasPassword || accounts.length === 0;
  byId('access').textContent = isAdmin ? 'Zugang' : 'Passwort ändern';
  byId('import').hidden = accounts.length === 0;
  byId('report').hidden = accounts.length === 0;
  byId('settings').hidden = accounts.length === 0;
  byId('export').hidden = accounts.length === 0;
  byId('database').hidden = accounts.length === 0;
  byId('logout').hidden = !hasPassword;
}

async function addAccount(event) {
  event.preventDefault();
  byId('account-error').textContent = '';
  try {
    const added = await post('/api/accounts', { name: byId('account-name').value, source: byId('account-source').value });
    byId('account-dialog').close();
    state.app = await request('/api/accounts');
    renderAccounts();
    showMessage(null);
    await openAccount(added.id);
  } catch (error) {
    byId('account-error').textContent = error.message;
  }
}

async function connectWithKey(event) {
  event.preventDefault();
  byId('key-error').textContent = '';
  try {
    await withBusy(byId('key-submit'), 'Garmin wird gefragt …', () =>
      post(accountPath('garmin-key'), { key: byId('key').value }));
    byId('key-dialog').close();
    showMessage(null);
    expectRun();
  } catch (error) {
    byId('key-error').textContent = error.message;
  } finally {
    // Der Schlüssel soll nicht länger als nötig in der Seite stehen.
    byId('key').value = '';
  }
}

function openAccess() {
  const { name, hasAccess } = currentAccount();
  const { isAdmin } = state.app;
  byId('access-form').reset();
  byId('access-error').textContent = '';
  byId('access-title').textContent = isAdmin ? `Zugang für ${name}` : 'Passwort ändern';
  byId('access-hint').textContent = isAdmin
    ? `Mit dem Kontonamen „${name}“ und diesem Passwort sieht man nur dieses Konto. ${hasAccess ? 'Der Zugang besteht schon, ein neues Passwort ersetzt das alte.' : 'Bisher gibt es keinen Zugang.'}`
    : 'Andere Geräte müssen sich danach neu anmelden.';
  byId('access-remove').hidden = !isAdmin || !hasAccess;
  byId('access-dialog').showModal();
}

const changeAccess = send => async event => {
  event.preventDefault();
  byId('access-error').textContent = '';
  try {
    await send(accountPath('password'));
    byId('access-dialog').close();
    state.app = await request('/api/accounts');
  } catch (error) {
    byId('access-error').textContent = error.message;
  }
};

/** Schlägt den Zeitraum der Diagramme vor. */
function openReload() {
  const today = isoDate(endOfToday() - DAY);
  const last = isoDate(state.range.to - 1);
  byId('reload-error').textContent = '';
  byId('reload-from').max = today;
  byId('reload-to').max = today;
  byId('reload-from').value = isoDate(state.range.from);
  byId('reload-to').value = last < today ? last : today;
  byId('reload-type').replaceChildren(
    element('option', { value: '', textContent: 'Alle' }),
    ...state.types.filter(t => t.granted).map(t => element('option', { value: t.id, textContent: `${t.group}: ${t.id}` })));
  byId('reload-dialog').showModal();
}

async function reloadDays(event) {
  event.preventDefault();
  byId('reload-error').textContent = '';
  try {
    await post(accountPath('reload'), {
      from: byId('reload-from').value, to: byId('reload-to').value, dataType: byId('reload-type').value || null,
    });
    byId('reload-dialog').close();
    expectRun();
  } catch (error) {
    byId('reload-error').textContent = error.message;
  }
}

let pollTimer;
function schedulePoll(delay) {
  clearTimeout(pollTimer);
  pollTimer = setTimeout(poll, delay);
}

async function poll() {
  if (state.account && !document.hidden) {
    // Ein einzelner Aussetzer ist keine Meldung wert, der nächste Versuch kommt gleich.
    await refreshStatus().catch(() => { byId('status').textContent = 'Der Collector antwortet nicht'; });
  }

  schedulePoll(isFetching() ? 2000 : 10_000);
}

async function start() {
  const query = new URLSearchParams(location.search);
  history.replaceState(null, '', '/');
  state.app = await request('/api/accounts');
  renderAccounts();
  renderRange();
  showMessage(state.app.demo ? 'Demo-Modus: Alle Daten sind erfunden.' : ERRORS[query.get('error')]);

  const { accounts } = state.app;
  const connected = query.has('connected');
  const wanted = [query.get('account'), localStorage.getItem('account')];
  const account = accounts.find(a => wanted.includes(a.id)) ?? accounts[0];
  if (account) {
    await openAccount(account.id);
    if (connected && !isFetching()) {
      expectRun();
    }
  } else {
    byId('sync').disabled = true;
    byId('status').textContent = 'Noch kein Konto angelegt';
    if (state.app.isAdmin) {
      byId('account-dialog').showModal();
    }
  }

  schedulePoll(2000);
}

byId('presets').addEventListener('change', guarded(event => showPreset(Number(event.target.value))));
byId('choose-metrics').addEventListener('click', () => {
  byId('metrics').hidden = !byId('metrics').hidden;
  byId('choose-metrics').ariaExpanded = String(!byId('metrics').hidden);
});
// Den Knopf gibt es nur auf schmalen Bildschirmen, sonst ist die Datumsauswahl immer sichtbar.
byId('choose-date').addEventListener('click', () => {
  byId('choose-date').ariaExpanded = String(byId('calendar').classList.toggle('open'));
});
connectYear(guarded, async at => {
  byId('unit').value = 'day';
  state.history = [];
  await setRange(at, at + DAY, false);
  byId('period').scrollIntoView();
});
byId('unit').addEventListener('change', guarded(showDate));
byId('day').addEventListener('change', guarded(showDate));
byId('back').addEventListener('click', guarded(() => shift(-1)));
byId('forward').addEventListener('click', guarded(() => shift(1)));
byId('zoom-in').addEventListener('click', guarded(() => zoom(0.5)));
byId('zoom-out').addEventListener('click', guarded(() => zoom(2)));
byId('undo').addEventListener('click', guarded(zoomBack));
byId('account').addEventListener('change', guarded(event => openAccount(event.target.value)));
byId('add-account').addEventListener('click', () => {
  byId('account-form').reset();
  byId('account-dialog').showModal();
});
byId('account-form').addEventListener('submit', addAccount);
byId('account-cancel').addEventListener('click', () => byId('account-dialog').close());
byId('connect').addEventListener('click', event => {
  if (!state.app.configured) {
    event.preventDefault();
    byId('redirect-uri').textContent = `${location.origin}/auth/callback`;
    byId('google-dialog').showModal();
    return;
  }

  if (event.ctrlKey || event.metaKey || event.shiftKey) {
    return;
  }

  // Die Antwort von Google kann dauern. Der Link bleibt bis dahin als beschäftigt sichtbar.
  event.target.classList.add('busy');
  event.target.textContent = 'Weiter zu Google …';
});
// Nach „Zurück“ zeigt der Browser die Seite so, wie sie beim Verlassen war.
addEventListener('pageshow', () => {
  byId('connect').classList.remove('busy');
  byId('connect').textContent = 'Mit Google verbinden';
});
byId('enter-key').addEventListener('click', () => {
  byId('key-form').reset();
  byId('key-error').textContent = '';
  byId('key-dialog').showModal();
});
byId('key-form').addEventListener('submit', connectWithKey);
byId('key-cancel').addEventListener('click', () => byId('key-dialog').close());
byId('reload').addEventListener('click', openReload);
byId('reload-form').addEventListener('submit', reloadDays);
byId('reload-cancel').addEventListener('click', () => byId('reload-dialog').close());
byId('access').addEventListener('click', openAccess);
byId('access-form').addEventListener('submit', changeAccess(path => post(path, { password: byId('access-password').value })));
byId('access-remove').addEventListener('click', changeAccess(remove));
byId('access-cancel').addEventListener('click', () => byId('access-dialog').close());
byId('import').addEventListener('click', () => openImport(accountPath('import'), guarded(reload)));
byId('export').addEventListener('click', () => {
  byId('export-form').reset();
  byId('export-form').action = accountPath('database');
  byId('export-dialog').showModal();
});
// Der Browser schickt das Formular selbst ab. Die Antwort ist ein Download, die Seite bleibt stehen.
byId('export-form').addEventListener('submit', () => byId('export-dialog').close());
byId('export-cancel').addEventListener('click', () => byId('export-dialog').close());
byId('types-panel').addEventListener('toggle', guarded(loadCadences));
byId('sync').addEventListener('click', guarded(async () => {
  await post(accountPath('sync'));
  expectRun();
}));
byId('disconnect').addEventListener('click', guarded(async () => {
  const texts = SOURCES[currentAccount().source];
  if (confirm(texts.disconnect)) {
    const { revoked } = await post(accountPath('disconnect'));
    showMessage(revoked ? null : texts.notRevoked);
    await refreshStatus();
  }
}));
byId('logout').addEventListener('click', guarded(async () => {
  await post('/logout');
  location.href = '/login.html';
}));

let resizing;
new ResizeObserver(() => {
  cancelAnimationFrame(resizing);
  resizing = requestAnimationFrame(() => state.charts.forEach(chart => chart.resize()));
}).observe(byId('charts'));
// Die Diagramme malen auf Canvas und übernehmen Farben nur beim Anlegen.
matchMedia('(prefers-color-scheme: dark)').addEventListener('change', guarded(() => state.account && loadData()));

guarded(start)();
