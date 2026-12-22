import { startClock } from './clock.js';
import { startWeather } from './weather.js';
import { startBattery } from './battery.js';
import { startDim } from './dim.js';
import { startDay } from './day.js';
import { startLink } from './link.js';
import { startMusic } from './music.js';
import { startPages } from './pages.js';

// Parâmetros para testes: ?dim=<s> ?temp=<°C> ?ws=<url> ?sw=0 (sem service worker)
const params = new URLSearchParams(location.search);
const $ = (id) => document.querySelector(`[data-testid="${id}"]`);

startClock($);
startWeather($, { fixedTemp: params.has('temp') ? Number(params.get('temp')) : null });
startBattery($);
startDim($, { seconds: Math.max(1, Number(params.get('dim')) || 60) });

const pages = startPages($);
const day = startDay($);
let link = null;
const music = startMusic($, { send: (msg) => link?.send(msg) });
link = startLink({
  url: params.get('ws') || `ws://${location.host}/ws`,
  onOnline: (online) => {
    document.body.classList.toggle('is-offline', !online);
    music.onOnline(online);
    day.onOnline(online);
    pages.refresh();
  },
  onMessage: (msg) => { music.onMessage(msg); day.onMessage(msg); },
});

if ('serviceWorker' in navigator && params.get('sw') !== '0') {
  navigator.serviceWorker.register('sw.js').catch(() => { /* sem cache offline nesta abertura */ });
}
