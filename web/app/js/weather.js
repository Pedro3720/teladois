// Temperatura atual pela Open-Meteo (grátis, sem chave). Sem localização ou sem rede, fica escondida.
const REFRESH_MS = 30 * 60 * 1000;

export function startWeather($, { fixedTemp }) {
  const show = (celsius) => {
    const el = $('temp');
    el.textContent = `${Math.round(celsius)}°C`;
    el.hidden = false;
  };
  if (fixedTemp !== null && !Number.isNaN(fixedTemp)) { show(fixedTemp); return; }
  if (!('geolocation' in navigator)) return;
  const update = () => navigator.geolocation.getCurrentPosition(
    async ({ coords }) => {
      try {
        const url = `https://api.open-meteo.com/v1/forecast?latitude=${coords.latitude.toFixed(3)}&longitude=${coords.longitude.toFixed(3)}&current=temperature_2m`;
        const res = await fetch(url);
        if (!res.ok) return;
        show((await res.json()).current.temperature_2m);
      } catch { /* sem rede: continua como estava */ }
    },
    () => { /* localização negada: temperatura escondida */ },
    { maximumAge: REFRESH_MS, timeout: 15000 },
  );
  update();
  setInterval(update, REFRESH_MS);
}
