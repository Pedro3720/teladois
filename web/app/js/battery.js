// Bateria real do celular (Battery Status API do Chrome). Sem a API, o anel fica escondido.
export async function startBattery($) {
  if (!navigator.getBattery) return;
  let battery;
  try { battery = await navigator.getBattery(); } catch { return; }
  const render = () => {
    const pct = Math.round(battery.level * 100);
    const el = $('battery');
    $('battery-level').style.strokeDasharray = `${pct} 100`;
    $('battery-pct').textContent = String(pct);
    el.classList.toggle('is-charging', battery.charging);
    el.setAttribute('aria-label', `Bateria ${pct}%${battery.charging ? ', carregando' : ''}`);
    el.hidden = false;
  };
  render();
  battery.addEventListener('levelchange', render);
  battery.addEventListener('chargingchange', render);
}
