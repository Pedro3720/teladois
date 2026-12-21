import { formatClock, formatWeekday } from './format.js';

export function startClock($) {
  const render = () => {
    const now = new Date();
    const { hh, mm } = formatClock(now);
    $('clock-hh').textContent = hh;
    $('clock-mm').textContent = mm;
    $('weekday').textContent = formatWeekday(now);
    $('day').textContent = String(now.getDate());
  };
  render();
  setTimeout(() => { render(); setInterval(render, 1000); }, 1000 - (Date.now() % 1000));
}
