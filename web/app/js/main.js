import { startClock } from './clock.js';
import { startWeather } from './weather.js';
import { startBattery } from './battery.js';
import { startDim } from './dim.js';
import { startMusic } from './music.js';

// Parâmetros para testes: ?dim=<s> ?temp=<°C> ?ws=<url> ?sw=0 (sem service worker)
const params = new URLSearchParams(location.search);
const $ = (id) => document.querySelector(`[data-testid="${id}"]`);

startClock($);
startWeather($, { fixedTemp: params.has('temp') ? Number(params.get('temp')) : null });
startBattery($);
startDim($, { seconds: Math.max(1, Number(params.get('dim')) || 60) });
startMusic($, { url: params.get('ws') || `ws://${location.host}/ws` });

// Páginas: pontos acompanham a rolagem; o mini player leva à música.
const pages = $('pages');
pages.addEventListener('scroll', () => {
  const i = Math.round(pages.scrollLeft / Math.max(1, pages.clientWidth));
  document.querySelectorAll('.dot').forEach((d) => d.classList.toggle('is-active', Number(d.dataset.dot) === i));
}, { passive: true });
document.addEventListener('click', (e) => {
  if (e.target.closest('[data-action="go-music"]')) pages.scrollTo({ left: pages.clientWidth, behavior: 'smooth' });
});

if ('serviceWorker' in navigator && params.get('sw') !== '0') {
  navigator.serviceWorker.register('sw.js').catch(() => { /* sem cache offline nesta abertura */ });
}
