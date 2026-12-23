// Páginas lado a lado; o painel abre no relógio. `current` é a escolha da pessoa e sobrevive à queda do PC;
// `shown` é a que está na tela (só o relógio, sem o PC). O encaixe do navegador às vezes deixa a página fora do
// lugar (visto no Galaxy A12): ao terminar a rolagem ou mudar o tamanho, ela é alinhada de novo.
export function startPages($, { onChange = () => {} } = {}) {
  const pages = $('pages');
  const clock = $('page-clock');
  let current = clock;
  let shown = clock;
  let width = pages.clientWidth;
  const visible = () => [...pages.children].filter((p) => p.offsetWidth > 0);
  const paint = () => document.querySelectorAll('.dot').forEach((d) => d.classList.toggle('is-active', shown.dataset.testid === `page-${d.dataset.dot}`));
  const align = () => {
    const left = visible().indexOf(shown) * pages.clientWidth;
    if (Math.abs(pages.scrollLeft - left) > 1) pages.scrollTo({ left, behavior: 'instant' });
  };
  const refresh = () => {
    shown = visible().includes(current) ? current : clock;
    align();
    paint();
    onChange();
  };
  pages.addEventListener('scroll', () => {
    if (pages.clientWidth !== width) return; // rolagem causada pela mudança de tamanho: a página é a mesma
    const page = visible()[Math.round(pages.scrollLeft / Math.max(1, width))];
    if (!page || page === shown) return;
    current = shown = page;
    paint();
    onChange();
  }, { passive: true });
  pages.addEventListener('scrollend', align);
  // No A12 a página já ficou parada no meio do caminho sem nenhum aviso: confere de tempos em tempos.
  let touching = false;
  let lastLeft = pages.scrollLeft;
  for (const type of ['touchstart', 'touchend', 'touchcancel']) {
    document.addEventListener(type, (e) => { touching = e.touches.length > 0; }, { passive: true, capture: true });
  }
  setInterval(() => {
    if (!touching && pages.scrollLeft === lastLeft) align();
    lastLeft = pages.scrollLeft;
  }, 1000);
  new ResizeObserver(() => { refresh(); width = pages.clientWidth; }).observe(pages);
  refresh();
  return { refresh, isShown: (id) => shown.dataset.testid === id };
}
