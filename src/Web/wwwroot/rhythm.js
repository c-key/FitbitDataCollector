import { request } from './api.js';
import { DAY } from './time.js';

/**
 * Hinweise auf unregelmäßigen Herzrhythmus, die in den Zeitraum hineinreichen, neuester zuerst.
 * Der Server ordnet jeden Hinweis einem Tag zu, deshalb wird ein Tag mehr je Seite abgefragt.
 */
export async function loadRhythm(account, from, to) {
  const found = await request(`/api/accounts/${encodeURIComponent(account)}/rhythm?from=${Math.max(from - DAY, 0)}&to=${to + DAY}`);
  return found.filter(({ start, end }) => start < to && end >= from);
}
