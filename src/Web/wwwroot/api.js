/** Ruft die lokale API auf. Ohne gültige Anmeldung geht es zur Anmeldeseite. */
export async function request(path, options) {
  const response = await fetch(path, options).catch(error => {
    // Die Browser melden hier nur „Failed to fetch“ oder Ähnliches.
    throw error instanceof TypeError ? new Error('Der Collector antwortet nicht. Läuft er noch?', { cause: error }) : error;
  });
  if (response.status === 401) {
    location.href = '/login.html';
    throw new DOMException('Anmeldung nötig', 'AbortError');
  }

  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw new Error(body.error ?? `HTTP ${response.status}`);
  }

  return response.headers.get('Content-Type')?.includes('json') ? response.json() : null;
}

export const remove = path => request(path, { method: 'DELETE' });

const send = method => (path, body) => request(path, {
  method,
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify(body ?? {}),
});

export const post = send('POST');
export const put = send('PUT');
