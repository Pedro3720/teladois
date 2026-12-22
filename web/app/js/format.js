// Funções puras do painel (testadas em Node, sem DOM).
export const pad2 = (n) => String(n).padStart(2, '0');

export function formatClock(date) {
  return { hh: pad2(date.getHours()), mm: pad2(date.getMinutes()) };
}

const weekdayFmt = new Intl.DateTimeFormat('pt-BR', { weekday: 'long' });
const dayFmt = new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'long' });

export function formatDate(date) {
  const weekday = weekdayFmt.format(date).replace('-feira', '');
  return `${weekday[0].toUpperCase()}${weekday.slice(1)}, ${dayFmt.format(date)}`;
}

export function formatTrackTime(ms) {
  const s = Math.max(0, Math.floor(ms / 1000));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  return h > 0 ? `${h}:${pad2(m)}:${pad2(s % 60)}` : `${m}:${pad2(s % 60)}`;
}

export const RECONNECT_DELAYS_MS = [1000, 2000, 5000];

export function reconnectDelay(attempt) {
  return RECONNECT_DELAYS_MS[Math.min(attempt, RECONNECT_DELAYS_MS.length - 1)];
}

// Posição da música agora, a partir da última mensagem do PC.
export function currentPosition(media, receivedAt, now) {
  const limit = media.durationMs > 0 ? media.durationMs : Infinity;
  if (media.state !== 'playing') return Math.min(media.positionMs, limit);
  return Math.min(media.positionMs + (now - receivedAt) * (media.rate || 1), limit);
}
