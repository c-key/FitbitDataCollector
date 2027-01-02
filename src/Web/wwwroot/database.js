import { post, request } from './api.js';
import { DAY } from './time.js';

const byId = id => document.getElementById(id);
const account = new URLSearchParams(location.search).get('account') ?? '';
const path = name => `/api/accounts/${encodeURIComponent(account)}/storage${name}`;

const count = value => value.toLocaleString('de-DE');
const day = text => new Date(text).toLocaleDateString('de-DE', { timeZone: 'UTC', dateStyle: 'medium' });
const daysBetween = (first, last) => Math.round((Date.parse(last) - Date.parse(first)) / 1000 / DAY) + 1;

function size(bytes) {
  const megabytes = bytes / 1024 / 1024;
  return megabytes >= 1024
    ? `${(megabytes / 1024).toLocaleString('de-DE', { maximumFractionDigits: 1 })} GB`
    : `${megabytes.toLocaleString('de-DE', { maximumFractionDigits: megabytes >= 10 ? 0 : 1 })} MB`;
}

const percent = (part, whole) => (whole > 0 ? part / whole : 0).toLocaleString('de-DE', { style: 'percent', maximumFractionDigits: 1 });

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

async function load() {
  const state = await request(path(''));
  const values = state.metrics.reduce((sum, metric) => sum + metric.values, 0);
  const first = state.metrics.map(m => m.firstDay).sort()[0];
  const last = state.metrics.map(m => m.lastDay).sort().at(-1);
  const facts = [
    ['Dateigröße', size(state.bytes)],
    ['Davon leer', `${size(state.unusedBytes)} (${percent(state.unusedBytes, state.bytes)})`],
    ['Werte', count(values)],
    ['Schlaf und Trainings', count(state.sessions)],
    ['Zeitraum', first ? `${day(first)} bis ${day(last)}` : 'noch keine Daten'],
  ];
  // Mit wenigen Tagen wäre die Hochrechnung geraten.
  if (first && daysBetween(first, last) >= 30) {
    facts.push(['Wachstum', `etwa ${size(state.bytes / daysBetween(first, last) * 365)} pro Jahr`]);
  }

  if (state.diskFreeBytes != null) {
    facts.push(['Frei auf dem Laufwerk', size(state.diskFreeBytes)]);
  }

  facts.push(['Version des Collectors', state.version]);
  byId('facts').replaceChildren(...facts.flatMap(([name, value]) => [element('dt', name), element('dd', value)]));
  const hints = state.hints.length > 0 ? state.hints : ['Nichts zu tun.'];
  byId('hints').replaceChildren(...hints.map(hint => element('li', hint)));
  byId('metrics-table').replaceChildren(...state.metrics.map(metric => {
    const row = document.createElement('tr');
    row.append(
      element('td', metric.label),
      element('td', metric.group),
      element('td', metric.source),
      element('td', day(metric.firstDay)),
      element('td', day(metric.lastDay)),
      element('td', `${count(metric.days)} von ${count(daysBetween(metric.firstDay, metric.lastDay))}`, 'number'),
      element('td', count(metric.values), 'number'),
      element('td', percent(metric.values, values), 'number'));
    return row;
  }));
  return state;
}

async function loadBackup() {
  const { enabled, intervalDays, keep, directory, lastError, copies } = await request(path('/backup'));
  byId('backup').hidden = !enabled;
  byId('backup-state').textContent = [
    enabled
      ? `Der Collector sichert ${intervalDays === 1 ? 'jeden Tag' : `alle ${intervalDays} Tage`} und behält ${keep === 1 ? 'eine Sicherung' : `${keep} Sicherungen`}. Die Dateien sind nicht verschlüsselt.`
      : 'Es gibt keine automatische Sicherung. Der Verwalter stellt mit Collector:Backup:Directory einen Ordner dafür ein, am besten auf einem anderen Laufwerk.',
    directory && `Ordner: ${directory}`,
    enabled && copies.length === 0 && 'Bisher liegt dort keine Sicherung.',
    lastError && `Die letzte Sicherung ist gescheitert: ${lastError}`,
  ].filter(Boolean).join(' ');
  byId('backup-copies').replaceChildren(...copies.map(copy => element('li', `${day(copy.day)}, ${size(copy.bytes)}`)));
}

function describeCheck({ problem, bytes, compactBytes, worthwhile }) {
  if (problem) {
    return `Die Datei ist beschädigt (${problem}). Räume nicht auf, sondern stelle eine Sicherung wieder her.`;
  }

  const freed = Math.max(bytes - compactBytes, 0);
  return `Die Datei ist in Ordnung. Aufräumen gäbe ${size(freed)} frei (${percent(freed, bytes)}). ${worthwhile ? 'Das lohnt sich.' : 'Das lohnt sich nicht.'}`;
}

/** Sperrt die Knöpfe, denn die Vorgänge dauern bei großen Dateien mehrere Sekunden. */
async function run(progress, action, result = byId('result')) {
  const buttons = [byId('check'), byId('compact'), byId('backup')];
  buttons.forEach(button => { button.disabled = true; });
  result.textContent = progress;
  showMessage(null);
  try {
    result.textContent = await action();
  } catch (error) {
    result.textContent = '';
    showMessage(error);
  } finally {
    buttons.forEach(button => { button.disabled = false; });
  }
}

byId('check').addEventListener('click', () => run('Die Prüfung läuft …', async () => describeCheck(await post(path('/check')))));
byId('compact').addEventListener('click', () => run('Das Aufräumen läuft …', async () => {
  const before = await load();
  await post(path('/compact'));
  const after = await load();
  return `Fertig. Vorher ${size(before.bytes)}, jetzt ${size(after.bytes)}.`;
}));

byId('backup').addEventListener('click', () => run('Die Sicherung läuft …', async () => {
  try {
    await post(path('/backup'));
    return 'Fertig.';
  } finally {
    await loadBackup();
  }
}, byId('backup-result')));

function describeFields(types) {
  return types.map(({ id, state, fields }) => {
    if (state !== 'Checked') {
      return `${id}: ${state === 'Empty' ? 'keine Daten' : 'nicht abrufbar'}`;
    }

    return [`${id}: ${fields.length === 0 ? 'nichts Unbekanntes' : ''}`.trim(), ...fields.map(f => `  ${f.path} (${f.kind})`)].join('\n');
  }).join('\n');
}

byId('inspect').addEventListener('click', async () => {
  byId('inspect').disabled = true;
  byId('inspect').classList.add('busy');
  byId('fields-result').hidden = true;
  byId('fields-status').textContent = 'Die Prüfung läuft, das dauert bis zu einer Minute …';
  showMessage(null);
  try {
    const { types } = await post(`/api/accounts/${encodeURIComponent(account)}/fields`);
    const count = types.reduce((sum, type) => sum + type.fields.length, 0);
    byId('fields-status').textContent = `Fertig, ${count} Felder ohne Beschreibung. Ein Klick auf den Text markiert alles zum Kopieren.`;
    byId('fields-result').textContent = describeFields(types);
    byId('fields-result').hidden = false;
  } catch (error) {
    byId('fields-status').textContent = '';
    showMessage(error);
  } finally {
    byId('inspect').disabled = false;
    byId('inspect').classList.remove('busy');
  }
});

try {
  const { accounts } = await request('/api/accounts');
  const current = accounts.find(a => a.id === account);
  if (current) {
    byId('title').textContent = `Datenbank von ${current.name}`;
    byId('back').href = `/?account=${encodeURIComponent(account)}`;
    await load();
    byId('check').disabled = false;
    byId('compact').disabled = false;
    await loadBackup();
    byId('fields').hidden = current.source !== 'Garmin';
  } else {
    showMessage(new Error('Dieses Konto gibt es nicht.'));
  }
} catch (error) {
  if (error.name !== 'AbortError') {
    showMessage(error);
  }
}
