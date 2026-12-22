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

// Páginas: os pontos acompanham a rolagem. O encaixe do navegador às vezes deixa a página fora do lugar (visto no
// Galaxy A12): ao terminar a rolagem ou mudar o tamanho da tela, ela é alinhada de novo.
const pages = $('pages');
let current = 0;
const align = () => {
  const left = current * pages.clientWidth;
  if (Math.abs(pages.scrollLeft - left) > 1) pages.scrollTo({ left, behavior: 'instant' });
};
let width = pages.clientWidth;
pages.addEventListener('scroll', () => {
  if (pages.clientWidth !== width) return; // rolagem causada pela mudança de tamanho: a página é a mesma
  current = Math.round(pages.scrollLeft / Math.max(1, width));
  document.querySelectorAll('.dot').forEach((d) => d.classList.toggle('is-active', Number(d.dataset.dot) === current));
}, { passive: true });
pages.addEventListener('scrollend', align);
new ResizeObserver(() => { align(); width = pages.clientWidth; }).observe(pages);

if ('serviceWorker' in navigator && params.get('sw') !== '0') {
  navigator.serviceWorker.register('sw.js').catch(() => { /* sem cache offline nesta abertura */ });
}
