import { test, expect } from '@playwright/test';
import { startFakePc, playing } from './fake-pc.js';

let pc;
test.beforeEach(async () => { pc = await startFakePc(); });
test.afterEach(async () => { await pc.close(); });

const open = (page, extra = '') => page.goto(`/?temp=20&sw=0&ws=${encodeURIComponent(pc.url)}${extra}`);
const showMusic = (page) => page.getByTestId('page-music').evaluate((el) => el.parentElement.scrollTo({ left: el.offsetLeft, behavior: 'instant' }));

test('conecta ao PC e mostra "Nada tocando no PC"', async ({ page }) => {
  await open(page);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  await showMusic(page);
  await expect(page.getByTestId('music-empty')).toBeVisible();
});

test('música tocando aparece na página de música', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('track-artist')).toHaveText('Trio Litoral');
  await expect(page.getByTestId('elapsed')).toHaveText(/1:3[7-9]/);
  await expect(page.getByTestId('remaining')).toHaveText(/-1:5\d|-2:0\d/);
  await expect(page.getByTestId('music-empty')).toBeHidden();
});

test('pausado mostra o botão de tocar', async ({ page }) => {
  pc.state = playing({ state: 'paused' });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('btn-toggle')).toHaveAttribute('aria-label', 'Tocar');
});

test('sem duração a barra de progresso some', async ({ page }) => {
  pc.state = playing({ positionMs: 0, durationMs: 0 });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('progress')).toBeHidden();
});

test('a capa de verdade esconde a nota musical', async ({ page }) => {
  const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"/>';
  await page.route('**/media/capa*', (route) => route.fulfill({ body: svg, contentType: 'image/svg+xml' }));
  pc.state = playing();
  await open(page);
  await showMusic(page);
  await expect(page.locator('.cover-mark')).toBeVisible();
  pc.send(playing({ coverId: 'abc' }));
  await expect(page.locator('.cover-mark')).toBeHidden();
});

test('os cinco botões mandam a ação certa', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await showMusic(page);
  for (const id of ['btn-prev', 'btn-back15', 'btn-toggle', 'btn-forward15', 'btn-next']) await page.getByTestId(id).click();
  await expect.poll(() => pc.received.map((m) => m.action)).toEqual(['prev', 'back15', 'toggle', 'forward15', 'next']);
});

test('sem poder mudar a posição os botões de 15 s somem', async ({ page }) => {
  pc.state = playing({ canSeek: false });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('btn-next')).toBeVisible();
  await expect(page.getByTestId('btn-back15')).toBeHidden();
  await expect(page.getByTestId('btn-forward15')).toBeHidden();
});

test('título longo de podcast não empurra os botões para fora', async ({ page }) => {
  pc.state = playing({ title: 'Um episódio de exemplo com um título muito comprido que não cabe em duas linhas de jeito nenhum', artist: '' });
  await open(page);
  await showMusic(page);
  const vp = page.viewportSize();
  const cover = await page.getByTestId('cover').boundingBox();
  expect(Math.round(cover.height)).toBe(vp.height);
  for (const id of ['track-title', 'btn-prev', 'btn-back15', 'btn-toggle', 'btn-forward15', 'btn-next', 'progress']) {
    const b = await page.getByTestId(id).boundingBox();
    expect(b.x).toBeGreaterThanOrEqual(cover.x + cover.width);
    expect(b.x + b.width).toBeLessThanOrEqual(vp.width);
    expect(b.y).toBeGreaterThanOrEqual(0);
    expect(b.y + b.height).toBeLessThanOrEqual(vp.height);
  }
  const back = await page.getByTestId('btn-back15').boundingBox();
  expect(Math.min(back.width, back.height)).toBeGreaterThanOrEqual(48);
});

test('mudança no PC atualiza o painel', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  pc.send(playing({ title: 'Café Coado', artist: 'Lúcia Dantas' }));
  await expect(page.getByTestId('track-title')).toHaveText('Café Coado');
  pc.send({ type: 'media', state: 'none' });
  await expect(page.getByTestId('track-title')).toHaveText('');
});

test('queda da conexão esconde a música e reconecta sozinho', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  pc.dropAll();
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/, { timeout: 4000 });
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
});

test('título sem espaços quebra a linha em vez de ser cortado', async ({ page }) => {
  pc.state = playing({ title: 'episodio_'.repeat(8) });
  await open(page);
  await showMusic(page);
  expect(await page.getByTestId('track-title').evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
});

test('toque com a tela preta só acorda, sem mandar comando', async ({ page }) => {
  pc.state = playing();
  await open(page, '&dim=1');
  await showMusic(page);
  await expect.poll(() => page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(true);
  const box = await page.getByTestId('btn-next').boundingBox();
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  expect(await page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(false);
  expect(pc.received).toEqual([]);
});

test('página parada no meio do caminho volta a se alinhar', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  const pages = page.getByTestId('pages');
  const left = () => pages.evaluate((el) => el.scrollLeft);
  // Sem o encaixe do navegador, que no A12 deixou a página 40 px fora do lugar.
  await pages.evaluate((el) => { el.style.scrollSnapType = 'none'; el.scrollLeft = 41; });
  await expect.poll(left).toBe(0);
  await pages.evaluate((el) => { el.scrollLeft = el.clientWidth; });
  await expect(page.locator('.dot').nth(1)).toHaveClass(/is-active/);
  await page.setViewportSize({ width: 753, height: 339 });
  await expect.poll(left).toBe(753);
});
