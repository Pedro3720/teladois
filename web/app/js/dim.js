// Tela preta depois de um tempo sem toque; o toque com a tela preta só acorda.
export function startDim($, { seconds }) {
  const body = document.body;
  let timer = null;
  let held = false;
  const isDimmed = () => body.classList.contains('is-dimmed');
  const arm = () => {
    clearTimeout(timer);
    if (held) return;
    timer = setTimeout(() => body.classList.add('is-dimmed'), seconds * 1000);
  };
  const wake = () => {
    body.classList.add('is-waking');
    body.classList.remove('is-dimmed');
    requestAnimationFrame(() => body.classList.remove('is-waking'));
    arm();
  };
  const keepScreenOn = async () => {
    try { await navigator.wakeLock?.request('screen'); } catch { /* sem Wake Lock: a tela segue a configuração do sistema */ }
  };

  document.addEventListener('pointerdown', () => { if (!isDimmed()) arm(); }, true);
  $('dim').addEventListener('click', (e) => { e.stopPropagation(); wake(); });
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') { keepScreenOn(); wake(); }
  });
  keepScreenOn();
  arm();
  return {
    // Com o vídeo tocando a tela fica acesa; depois, o tempo recomeça.
    hold(on) {
      if (on === held) return;
      held = on;
      if (on && isDimmed()) wake(); else arm();
    },
  };
}
