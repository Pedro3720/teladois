// Guarda o painel no celular: com o PC desligado ou o cabo fora, abre do cache.
const VERSION = 'teladois-web-4';
const FILES = [
  './', 'index.html', 'styles.css', 'manifest.webmanifest',
  'js/main.js', 'js/format.js', 'js/clock.js', 'js/weather.js', 'js/battery.js', 'js/dim.js', 'js/music.js',
  'js/link.js', 'js/pages.js', 'js/day.js', 'js/sync.js', 'js/video.js',
  'icons/icon-192.png', 'icons/icon-512.png',
];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(VERSION).then((cache) => cache.addAll(FILES)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== VERSION).map((k) => caches.delete(k))))
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('fetch', (event) => {
  const url = new URL(event.request.url);
  const passThrough = event.request.method !== 'GET'
    || url.origin !== self.location.origin
    || url.pathname === '/ws'
    || url.pathname.startsWith('/media/');
  if (passThrough) return;
  // Rede primeiro (o PC entrega a versão nova); sem o PC, o cache.
  event.respondWith(
    fetch(event.request)
      .then((response) => {
        if (response.ok) {
          const copy = response.clone();
          caches.open(VERSION).then((cache) => cache.put(event.request, copy));
        }
        return response;
      })
      .catch(() => caches.match(event.request, { ignoreSearch: true })),
  );
});
