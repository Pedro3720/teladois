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

export const formatHour = (ms) => { const { hh, mm } = formatClock(new Date(ms)); return `${hh}:${mm}`; };

export function formatUntil(ms) {
  const total = Math.max(1, Math.ceil(ms / 60_000));
  const h = Math.floor(total / 60);
  const m = total % 60;
  return `Em ${[h && `${h} h`, m && `${m} min`].filter(Boolean).join(' ')}`;
}

const localDate = (ms) => { const d = new Date(ms); return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`; };

// O que a página Meu dia e o relógio mostram agora; null quando os dados são de outro dia.
export function planDay(day, now) {
  if (day.date !== localDate(now)) return null;
  const timed = day.events.filter((e) => !e.allDay);
  const [next, after] = timed.filter((e) => e.start > now);
  if (next) {
    return {
      meta: formatUntil(next.start - now), title: next.title, hour: formatHour(next.start),
      after: after ? `Depois: ${formatHour(after.start)} ${after.title}` : '',
      clockLine: `${formatHour(next.start)} ${next.title}`,
    };
  }
  const none = { after: '', clockLine: '' };
  const ongoing = timed.find((e) => e.start <= now && e.end > now);
  if (ongoing) return { meta: 'Agora', title: ongoing.title, hour: `até ${formatHour(ongoing.end)}`, ...none };
  const allDay = day.events.find((e) => e.allDay);
  if (allDay) return { meta: 'Dia inteiro', title: allDay.title, hour: '', ...none };
  return { meta: '', title: day.events.length ? 'Nada mais para hoje' : 'Nada marcado para hoje', hour: '', ...none };
}
