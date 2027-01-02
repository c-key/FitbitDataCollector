/*
 * Alle Zeiten sind Sekunden seit 1970 in Ortszeit am Messort. Formatiert wird deshalb immer als UTC,
 * sonst würde der Browser seine eigene Zeitzone noch einmal draufrechnen.
 */
export const DAY = 86400;

const format = options => {
  const formatter = new Intl.DateTimeFormat('de-DE', { timeZone: 'UTC', ...options });
  return seconds => formatter.format(new Date(seconds * 1000));
};

export const date = format({ weekday: 'short', day: '2-digit', month: '2-digit', year: 'numeric' });
export const shortDate = format({ weekday: 'short', day: '2-digit', month: '2-digit' });
export const dayMonth = format({ day: '2-digit', month: '2-digit' });
export const month = format({ month: 'short', year: '2-digit' });
export const longMonth = format({ month: 'long', year: 'numeric' });
export const time = format({ hour: '2-digit', minute: '2-digit' });
export const dateTime = seconds => `${shortDate(seconds)} ${time(seconds)}`;
export const isoDate = seconds => new Date(seconds * 1000).toISOString().slice(0, 10);

/** Ende des heutigen Tages nach der Uhr des Browsers. */
export function endOfToday() {
  const now = new Date();
  return Date.UTC(now.getFullYear(), now.getMonth(), now.getDate() + 1) / 1000;
}

/** Der Kalenderzeitraum um einen Zeitpunkt. `offset` blättert vor und zurück, Wochen beginnen am Montag. */
export function calendarPeriod(unit, seconds, offset = 0) {
  const at = new Date(seconds * 1000);
  const [year, month, day] = [at.getUTCFullYear(), at.getUTCMonth(), at.getUTCDate()];
  const monday = day - (at.getUTCDay() + 6) % 7;
  const start = {
    day: shift => Date.UTC(year, month, day + shift),
    week: shift => Date.UTC(year, month, monday + 7 * shift),
    month: shift => Date.UTC(year, month + shift, 1),
    year: shift => Date.UTC(year + shift, 0, 1),
  }[unit];
  return { from: start(offset) / 1000, to: start(offset + 1) / 1000 };
}

export const startOfDay = seconds => Math.floor(seconds / DAY) * DAY;

export function duration(minutes) {
  const total = Math.round(minutes);
  return total < 60 ? `${total} min` : `${Math.floor(total / 60)} h ${String(total % 60).padStart(2, '0')} min`;
}

/** Minuten als Dauer, alles andere mit seiner Einheit. */
export function valueWithUnit(value, unit) {
  return unit === 'min' ? duration(value) : `${number(value)} ${unit}`;
}

export function number(value) {
  const digits = Math.abs(value) >= 100 ? 0 : Math.abs(value) >= 10 ? 1 : 2;
  return value.toLocaleString('de-DE', { maximumFractionDigits: digits });
}
