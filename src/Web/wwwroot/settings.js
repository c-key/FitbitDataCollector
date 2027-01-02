import { post, put, request } from './api.js';

const byId = id => document.getElementById(id);
const account = new URLSearchParams(location.search).get('account') ?? '';
const accountPath = `/api/accounts/${encodeURIComponent(account)}`;
const path = `${accountPath}/settings`;
const LIMITS = [['low', 'Untere Grenze'], ['lowWarning', 'Untere Warnung'], ['highWarning', 'Obere Warnung'], ['high', 'Obere Grenze']];
const ZONE_SHARES = [0.5, 0.6, 0.7, 0.8, 0.9];

let metrics = new Map();
let defaults = {};
let bmiLimits = {};
let ageScales = [];
let birthYear = null;
let source = '';

const numberIn = input => (input.value === '' ? null : input.valueAsNumber);
const text = value => value.toLocaleString('de-DE');

function showMessage(error) {
  byId('message').textContent = error ? `Das hat nicht geklappt: ${error.message}` : '';
  byId('message').hidden = !error;
}

function element(name, properties, ...children) {
  const created = Object.assign(document.createElement(name), properties);
  created.append(...children);
  return created;
}

function limitRow(key, limits) {
  const { label, unit } = metrics.get(key);
  const inputs = LIMITS.map(([name, title]) => element('input', {
    type: 'number', step: 'any', name, value: limits?.[name] ?? '', ariaLabel: `${title} für ${label}`,
  }));
  const reset = element('button', {
    type: 'button',
    textContent: 'Vorgabe',
    title: 'Setzt die Zeile auf die Vorgabe zurück',
    onclick: () => {
      inputs.forEach(input => { input.value = defaults[key]?.[input.name] ?? ''; });
      markChanged();
    },
  });
  const row = element('tr', {},
    element('td', { textContent: label }),
    ...inputs.map(input => element('td', {}, input)),
    element('td', { textContent: unit }),
    element('td', {}, reset));
  row.dataset.key = key;
  return row;
}

function describeBmiLimits() {
  const scale = byId('bmi-scale').value;
  if (scale === 'Custom') {
    byId('bmi-limits').textContent = 'Es gelten die Werte aus der Zeile „BMI“ in der Tabelle unten.';
    return;
  }

  if (ageScales.includes(scale) && numberIn(byId('birth-year')) !== birthYear) {
    byId('bmi-limits').textContent = 'Den Bereich für dein Alter siehst du nach dem Speichern.';
    return;
  }

  const { low, lowWarning, highWarning, high } = bmiLimits[scale];
  const parts = [
    low != null && `Grenze unter ${text(low)}`,
    lowWarning != null && `Warnung unter ${text(lowWarning)}`,
    highWarning != null && `Warnung ab ${text(highWarning)}`,
    high != null && `Grenze ab ${text(high)}`,
  ].filter(Boolean);
  byId('bmi-limits').textContent = parts.length > 0 ? `${parts.join(', ')}.` : 'Diese Skala braucht ein Geburtsjahr und nennt für dieses Alter keinen Bereich.';
}

const limitRowOf = key => [...byId('limits').rows].find(row => row.dataset.key === key);

/** Felder, die zur Auswahl nichts beitragen, sind gesperrt oder ausgeblendet. */
function update() {
  byId('luteal-days').disabled = byId('ovulation-method').value !== 'FixedDays';
  byId('height').required = byId('bmi-formula').value === 'Trefethen';
  byId('birth-year').required = ageScales.includes(byId('bmi-scale').value);
  limitRowOf('bmi').hidden = byId('bmi-scale').value !== 'Custom';
  describeBmiLimits();
}

function markChanged() {
  byId('saved').textContent = 'Noch nicht gespeichert';
}

async function load() {
  const data = await request(path);
  const { settings } = data;
  metrics = new Map(data.metrics.map(m => [m.key, m]));
  defaults = data.defaults;
  bmiLimits = data.bmiLimits;
  ageScales = data.ageScales;
  birthYear = settings.birthYear;
  byId('height').value = settings.heightCm ?? '';
  byId('birth-year').value = settings.birthYear ?? '';
  byId('bmi-formula').value = settings.bmiFormula;
  byId('bmi-scale').value = settings.bmiScale;
  byId('weight-from-bmi').checked = settings.weightFromBmi;
  byId('period-method').value = settings.periodMethod;
  byId('fertile-method').value = settings.fertileMethod;
  byId('ovulation-method').value = settings.ovulationMethod;
  byId('luteal-days').value = settings.lutealDays;
  const keys = new Set([...Object.keys(defaults), 'bmi', ...Object.keys(settings.limits)]);
  byId('limits').replaceChildren(...[...keys].map(key => limitRow(key, settings.limits[key] ?? defaults[key])));
  byId('metric-names').replaceChildren(...[...metrics.values()].map(({ label }) => new Option(label, label)));
  byId('zones').replaceChildren(...ZONE_SHARES.map((_, index) => element('label', {}, `Zone ${index + 1} ab`, element('input', {
    type: 'number', min: 30, max: 250, value: settings.heartRateZones[index] ?? '',
  }))));
  update();
}

const zoneInputs = () => [...byId('zones').querySelectorAll('input')];

function suggestZones() {
  const year = numberIn(byId('birth-year'));
  const maximum = numberIn(byId('max-heart-rate')) ?? (year && Math.round(208 - 0.7 * (new Date().getFullYear() - year)));
  if (!maximum) {
    showMessage(new Error('Trage den maximalen Puls oder oben das Geburtsjahr ein.'));
    return;
  }

  showMessage(null);
  byId('max-heart-rate').value = maximum;
  zoneInputs().forEach((input, index) => { input.value = Math.round(maximum * ZONE_SHARES[index]); });
  markChanged();
}

function addMetric() {
  const found = [...metrics.values()].find(m => m.label === byId('add-metric').value);
  if (!found) {
    return;
  }

  byId('add-metric').value = '';
  const row = limitRowOf(found.key) ?? limitRow(found.key, null);
  byId('limits').append(row);
  if (found.key === 'bmi') {
    byId('bmi-scale').value = 'Custom';
    update();
  }

  row.querySelector('input').focus();
}

async function save(event) {
  event.preventDefault();
  byId('save').disabled = true;
  showMessage(null);
  try {
    await put(path, {
      heightCm: numberIn(byId('height')),
      birthYear: numberIn(byId('birth-year')),
      bmiFormula: byId('bmi-formula').value,
      bmiScale: byId('bmi-scale').value,
      weightFromBmi: byId('weight-from-bmi').checked,
      periodMethod: byId('period-method').value,
      fertileMethod: byId('fertile-method').value,
      ovulationMethod: byId('ovulation-method').value,
      lutealDays: numberIn(byId('luteal-days')),
      heartRateZones: zoneInputs().map(numberIn).filter(value => value != null),
      limits: Object.fromEntries([...byId('limits').rows].map(row =>
        [row.dataset.key, Object.fromEntries([...row.querySelectorAll('input')].map(input => [input.name, numberIn(input)]))])),
    });
    await load();
    byId('saved').textContent = 'Gespeichert';
  } catch (error) {
    byId('saved').textContent = '';
    showMessage(error);
  } finally {
    byId('save').disabled = false;
  }
}

function renderName(name) {
  byId('title').textContent = `Einstellungen von ${name}`;
  byId('name').value = name;
  byId('delete-name').textContent = name;
}

async function rename(event) {
  event.preventDefault();
  byId('renamed').textContent = '';
  showMessage(null);
  try {
    const name = byId('name').value.trim();
    await put(accountPath, { name });
    renderName(name);
    byId('renamed').textContent = 'Umbenannt';
  } catch (error) {
    showMessage(error);
  }
}

async function openDeletion() {
  byId('delete-form').reset();
  byId('delete-error').textContent = '';
  byId('delete-submit').disabled = true;
  byId('delete-dialog').showModal();
  const { copies } = await request(`${accountPath}/storage/backup`).catch(() => ({ copies: [] }));
  byId('delete-backups-label').hidden = copies.length === 0;
  byId('delete-backups-text').textContent = copies.length === 1 ? 'Auch die Sicherung löschen' : `Auch die ${copies.length} Sicherungen löschen`;
}

async function deleteAccount(event) {
  event.preventDefault();
  byId('delete-submit').disabled = true;
  byId('delete-error').textContent = '';
  try {
    const { revoked, filesDeleted, backupsDeleted } = await post(`${accountPath}/delete`, {
      name: byId('delete-confirm').value, withBackups: byId('delete-backups').checked,
    });
    byId('delete-dialog').close();
    byId('form').hidden = true;
    byId('manage').hidden = true;
    byId('title').textContent = 'Konto gelöscht';
    byId('back').href = '/';
    byId('message').hidden = false;
    byId('message').textContent = [
      'Das Konto ist gelöscht.',
      !revoked && (source === 'Garmin'
        ? 'Der Schlüssel gilt bei Garmin weiter, bis du ihn unter connect.garmin.com/app/settings/personalApiToken löschst.'
        : 'Google hat den Widerruf nicht bestätigt, bitte unter myaccount.google.com/connections prüfen.'),
      !filesDeleted && 'Ein Programm hält noch Dateien offen. Der Collector löscht sie beim nächsten Start.',
      !backupsDeleted && 'Die Sicherungen ließen sich nicht löschen, der Grund steht im Protokoll. Bitte von Hand entfernen.',
    ].filter(Boolean).join(' ');
  } catch (error) {
    byId('delete-error').textContent = error.message;
    byId('delete-submit').disabled = false;
  }
}

byId('rename-form').addEventListener('submit', rename);
byId('delete').addEventListener('click', openDeletion);
byId('delete-confirm').addEventListener('input', event => {
  byId('delete-submit').disabled = event.target.value !== byId('delete-name').textContent;
});
byId('delete-form').addEventListener('submit', deleteAccount);
byId('delete-cancel').addEventListener('click', () => byId('delete-dialog').close());
byId('form').addEventListener('input', () => {
  markChanged();
  update();
});
byId('form').addEventListener('submit', save);
byId('suggest-zones').addEventListener('click', suggestZones);
byId('add-metric').addEventListener('change', addMetric);

try {
  const { accounts, isAdmin, demo } = await request('/api/accounts');
  const current = accounts.find(a => a.id === account);
  if (current) {
    source = current.source;
    renderName(current.name);
    byId('back').href = `/?account=${encodeURIComponent(account)}`;
    await load();
    byId('form').hidden = false;
    byId('manage').hidden = demo || !isAdmin;
  } else {
    showMessage(new Error('Dieses Konto gibt es nicht.'));
  }
} catch (error) {
  if (error.name !== 'AbortError') {
    showMessage(error);
  }
}
