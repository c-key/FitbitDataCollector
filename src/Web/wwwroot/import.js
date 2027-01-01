import { request } from './api.js';

const byId = id => document.getElementById(id);
const day = text => new Date(text).toLocaleDateString('de-DE', { timeZone: 'UTC', dateStyle: 'medium' });

let path;
let onImported;

/** @param reload lädt die Messreihen neu, wenn Werte dazugekommen sind */
export function openImport(address, reload) {
  path = address;
  onImported = reload;
  byId('import-form').reset();
  reset();
  byId('import-dialog').showModal();
}

function reset() {
  byId('import-error').textContent = '';
  byId('import-result').replaceChildren();
  byId('import-profile-label').hidden = true;
  byId('import-profile').replaceChildren();
}

function askForProfile(profiles) {
  byId('import-profile').replaceChildren(...profiles.map(({ id, name }) => new Option(name, id)));
  byId('import-profile-label').hidden = false;
  byId('import-error').textContent = 'Die Datei enthält mehrere Personen. Wähle eine aus und importiere noch einmal.';
}

function showResult({ source, values, metrics, firstDay, lastDay, skippedRows, notes }) {
  const lines = [
    `${values.toLocaleString('de-DE')} Werte aus ${source} übernommen, ${metrics.length} Messreihen vom ${day(firstDay)} bis ${day(lastDay)}.`,
    ...(skippedRows > 0 ? [`${skippedRows} Zeilen ohne lesbares Datum ausgelassen.`] : []),
    ...notes,
  ];
  byId('import-result').replaceChildren(...lines.map(text => {
    const line = document.createElement('p');
    line.textContent = text;
    return line;
  }));
}

byId('import-form').addEventListener('submit', async event => {
  event.preventDefault();
  const form = new FormData();
  form.append('file', byId('import-file').files[0]);
  form.append('password', byId('import-password').value);
  if (byId('import-profile').value) {
    form.append('profile', byId('import-profile').value);
  }

  const button = byId('import-submit');
  byId('import-error').textContent = '';
  byId('import-result').replaceChildren();
  button.disabled = true;
  button.classList.add('busy');
  try {
    const result = await request(path, { method: 'POST', body: form });
    if (result.profiles) {
      askForProfile(result.profiles);
    } else {
      showResult(result);
      await onImported();
    }
  } catch (error) {
    byId('import-error').textContent = error.message;
  } finally {
    button.disabled = false;
    button.classList.remove('busy');
  }
});
byId('import-file').addEventListener('change', reset);
byId('import-cancel').addEventListener('click', () => byId('import-dialog').close());
