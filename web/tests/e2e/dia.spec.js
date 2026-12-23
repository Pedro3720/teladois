import { test, expect } from '@playwright/test';
import { playing, startFakePc } from './fake-pc.js';

// Terça-feira, 22/12/2026, 16:51 em São Paulo. Dados inventados.
const at = (time, day = 22) => new Date(`2026-12-${day}T${time}:00-03:00`).getTime();
const ev = (title, start, end = null) => ({ title, start, end, allDay: false });
const day = (extra = {}) => ({
  type: 'day', state: 'ok', date: '2026-12-22', fetchedAt: at('16:40'),
  events: [ev('Dentista', at('18:00'), at('19:00')), ev('Treino de costas', at('20:30'))],
  tasks: [{ title: 'Enviar cardápio novo' }, { title: 'Pagar internet' }, { title: 'Revisar contrato' }], taskCount: 3, ...extra,
});

let pc;
test.beforeEach(async () => { pc = await startFakePc(); pc.state = playing(); });
test.afterEach(async () => { await pc.close(); });

async function open(page, time = '16:51') {
  await page.clock.install({ time: new Date(at(time) - 60_000) });
  await page.clock.pauseAt(new Date(at(time)));
  await page.goto(`/?sw=0&ws=${encodeURIComponent(pc.url)}`);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
}

const go = (page, name) => page.getByTestId(`page-${name}`).evaluate((el) => el.parentElement.scrollTo({ left: el.offsetLeft, behavior: 'instant' }));
const inView = (page, name) => expect(page.getByTestId(`page-${name}`)).toBeInViewport({ ratio: 0.99 });

test('abre no relógio, com Meu dia de um lado e Música do outro', async ({ page }) => {
  pc.day = day();
  await open(page);
  await inView(page, 'clock');
  const order = await page.locator('.page').evaluateAll((all) => all.map((p) => p.dataset.testid));
  expect(order).toEqual(['page-day', 'page-clock', 'page-music']);
  await expect(page.locator('.dot.is-active')).toHaveAttribute('data-dot', 'clock');
  await expect(page.getByTestId('next-event')).toHaveText('Próximo: 18:00 Dentista');
  await go(page, 'day');
  await expect(page.locator('.dot.is-active')).toHaveAttribute('data-dot', 'day');
});

for (const [name, viewport] of [['A54', { width: 832, height: 384 }], ['A12', { width: 753, height: 339 }]]) {
  test(`Meu dia e relógio cabem na tela do ${name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const long = 'x'.repeat(200);
    pc.day = day({
      state: 'stale', events: [ev(`Reunião ${long}`, at('18:00')), ev(long, at('19:00'))],
      tasks: [1, 2, 3, 4].map((n) => ({ title: `${n} ${long}` })), taskCount: 7,
    });
    await open(page);
    const box = (id) => page.getByTestId(id).boundingBox();
    const [clock, next] = [await box('clock'), await box('next-event')];
    expect(clock.y + clock.height).toBeLessThanOrEqual(next.y + 1);
    expect(next.y + next.height).toBeLessThanOrEqual(viewport.height);
    expect(next.x + next.width).toBeLessThanOrEqual(viewport.width);
    await go(page, 'day');
    await inView(page, 'day');
    const [title] = [await box('day-title')];
    expect(title.y + title.height).toBeLessThan((await box('day-hour')).y);
    const [hour, after, tasks, more, notice] = [await box('day-hour'), await box('day-after'), await box('day-tasks'), await box('day-more'), await box('day-notice')];
    expect(hour.y + hour.height).toBeLessThanOrEqual(after.y);
    expect(after.x + after.width).toBeLessThanOrEqual(tasks.x);
    expect(tasks.x + tasks.width).toBeLessThanOrEqual(viewport.width);
    expect(more.y + more.height).toBeLessThanOrEqual(notice.y);
    expect(after.y + after.height).toBeLessThanOrEqual(notice.y);
    expect(notice.y + notice.height).toBeLessThanOrEqual(viewport.height);
  });
}

test('mostra o próximo, o seguinte e as tarefas', async ({ page }) => {
  pc.day = day({ taskCount: 6 });
  await open(page);
  await expect(page.getByTestId('day-meta')).toHaveText('Em 1 h 9 min');
  await expect(page.getByTestId('day-title')).toHaveText('Dentista');
  await expect(page.getByTestId('day-hour')).toHaveText('18:00');
  await expect(page.getByTestId('day-after')).toHaveText('Depois: 20:30 Treino de costas');
  await expect(page.getByTestId('day-tasks').locator('li')).toHaveText(['Enviar cardápio novo', 'Pagar internet', 'Revisar contrato']);
  await expect(page.getByTestId('day-more')).toHaveText('mais 3');
  await expect(page.getByTestId('day-notice')).toBeHidden();
  await page.clock.runFor(60_000);
  await expect(page.getByTestId('day-meta')).toHaveText('Em 1 h 8 min');
});

test('dia vazio', async ({ page }) => {
  pc.day = day({ events: [], tasks: [], taskCount: 0 });
  await open(page);
  await expect(page.getByTestId('day-title')).toHaveText('Nada marcado para hoje');
  // A letra do Android: a padrão do Linux é bem mais larga e o título passaria de duas linhas só lá.
  await page.evaluate(() => document.documentElement.style.setProperty('--font-ui', 'Roboto, system-ui, sans-serif'));
  for (const size of [{ width: 832, height: 384 }, { width: 753, height: 339 }]) {
    await page.setViewportSize(size);
    expect(await page.getByTestId('day-title').evaluate((el) => el.scrollHeight - el.clientHeight)).toBeLessThanOrEqual(0);
  }
  await expect(page.getByTestId('day-no-tasks')).toHaveText('Nenhuma tarefa pendente');
  await expect(page.getByTestId('next-event')).toBeHidden();
});

test('sem conta, carregando e sem conexão', async ({ page }) => {
  pc.day = { type: 'day', state: 'none' };
  await open(page);
  const notice = page.getByTestId('day-notice');
  await expect(notice).toHaveText('Conecte o Zênite no PC');
  pc.sendDay({ type: 'day', state: 'loading' });
  await expect(notice).toBeHidden();
  pc.sendDay({ type: 'day', state: 'stale' });
  await expect(notice).toHaveText('Sem conexão com o Zênite');
  pc.sendDay(day({ state: 'stale' }));
  await expect(notice).toHaveText('Sem conexão com o Zênite, dados de 16:40');
  await expect(page.getByTestId('day-title')).toHaveText('Dentista');
});

test('os dados somem na virada do dia', async ({ page }) => {
  pc.day = day({ events: [ev('Tarde da noite', at('23:59'))] });
  await open(page, '23:58');
  await expect(page.getByTestId('day-title')).toHaveText('Tarde da noite');
  await page.clock.runFor(3 * 60_000);
  await expect(page.getByTestId('day-title')).toBeHidden();
  await expect(page.getByTestId('day-tasks').locator('li')).toHaveCount(0);
  await expect(page.getByTestId('next-event')).toBeHidden();
});

test('o PC cai e volta: a pessoa continua na página em que estava', async ({ page }) => {
  pc.day = day();
  await open(page);
  await go(page, 'music');
  await expect(page.locator('.dot.is-active')).toHaveAttribute('data-dot', 'music');
  pc.dropAll();
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await inView(page, 'clock');
  await expect(page.getByTestId('next-event')).toBeHidden();
  await page.clock.runFor(1_500);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  await inView(page, 'music');
});

test('título com HTML aparece como texto', async ({ page }) => {
  pc.day = day({ events: [ev('<b>Dentista</b>', at('18:00'))], tasks: [{ title: '<img src=x>' }], taskCount: 1 });
  await open(page);
  await expect(page.getByTestId('day-title')).toHaveText('<b>Dentista</b>');
  await expect(page.getByTestId('day-tasks').locator('img')).toHaveCount(0);
});
