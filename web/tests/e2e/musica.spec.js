import { test, expect } from '@playwright/test';
import { startFakePc, playing } from './fake-pc.js';

let pc;
test.beforeEach(async () => { pc = await startFakePc(); });
test.afterEach(async () => { await pc.close(); });

const open = (page, extra = '') => page.goto(`/?temp=20&sw=0&ws=${encodeURIComponent(pc.url)}${extra}`);
const showMusic = (page) => page.getByTestId('pages').evaluate((el) => { el.style.scrollBehavior = 'auto'; el.scrollLeft = el.clientWidth; });

test('conecta ao PC e mostra "Nada tocando no PC"', async ({ page }) => {
  await open(page);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  await showMusic(page);
  await expect(page.getByTestId('music-empty')).toBeVisible();
  await expect(page.getByTestId('mini-player')).toBeHidden();
});

test('música tocando aparece no mini player e na página de música', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('mini-artist')).toHaveText('Trio Litoral');
  await page.getByTestId('mini-player').click();
  await expect.poll(() => page.getByTestId('pages').evaluate((el) => el.scrollLeft)).toBeGreaterThan(100);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('elapsed')).toHaveText(/1:3[7-9]/);
  await expect(page.getByTestId('remaining')).toHaveText(/-1:5\d|-2:0\d/);
  await expect(page.getByTestId('music-empty')).toBeHidden();
});

test('pausado esconde o mini player e mostra o botão de tocar', async ({ page }) => {
  pc.state = playing({ state: 'paused' });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('mini-player')).toBeHidden();
  await expect(page.getByTestId('btn-toggle')).toHaveAttribute('aria-label', 'Tocar');
});

test('sem duração a barra de progresso some', async ({ page }) => {
  pc.state = playing({ positionMs: 0, durationMs: 0 });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('progress')).toBeHidden();
});

test('botões mandam comandos ao PC', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await showMusic(page);
  await page.getByTestId('btn-next').click();
  await page.getByTestId('btn-toggle').click();
  await page.getByTestId('btn-prev').click();
  await expect.poll(() => pc.received.map((m) => m.action)).toEqual(['next', 'toggle', 'prev']);
  expect(pc.received.every((m) => m.type === 'cmd')).toBe(true);
});

test('mudança no PC atualiza o painel', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  pc.send(playing({ title: 'Café Coado', artist: 'Lúcia Dantas' }));
  await expect(page.getByTestId('mini-title')).toHaveText('Café Coado');
  pc.send({ type: 'media', state: 'none' });
  await expect(page.getByTestId('mini-player')).toBeHidden();
});

test('queda da conexão esconde a música e reconecta sozinho', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  pc.dropAll();
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await expect(page.getByTestId('mini-player')).toBeHidden();
  await expect(page.locator('body')).not.toHaveClass(/is-offline/, { timeout: 4000 });
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
});

test('toque com a tela preta não aciona o mini player', async ({ page }) => {
  pc.state = playing();
  await open(page, '&dim=1');
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  await expect.poll(() => page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(true);
  const box = await page.getByTestId('mini-player').boundingBox();
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  expect(await page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(false);
  expect(await page.getByTestId('pages').evaluate((el) => el.scrollLeft)).toBe(0);
});
