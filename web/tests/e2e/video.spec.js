import { test, expect } from '@playwright/test';
import { startFakePc, playing } from './fake-pc.js';
import { fakeYouTube } from './fake-youtube.js';

let pc;
test.beforeEach(async () => { pc = await startFakePc(); });
test.afterEach(async () => { await pc.close(); });

const TITLE = 'Ciência e Café: uma conversa comprida com Ana Exemplo sobre o mar';
const episode = (extra = {}) => playing({ title: TITLE, artist: 'Programa Fictício', positionMs: 600_000, durationMs: 3_600_000, rate: 1, ...extra });
const video = (extra = {}) => ({ type: 'video', title: TITLE, id: 'aaaaaaaaaaa', offsetMs: 0, ...extra });
const goTo = (page, id) => page.getByTestId(id).evaluate((el) => el.parentElement.scrollTo({ left: el.offsetLeft, behavior: 'instant' }));

async function open(page, { yt = {}, media = episode(), extra = '', music = true } = {}) {
  await fakeYouTube(page, yt);
  pc.state = media;
  pc.video = video();
  await page.goto(`/?temp=20&sw=0&ws=${encodeURIComponent(pc.url)}${extra}`);
  await expect(page.locator('body')).toHaveClass(/has-media/);
  if (music) await goTo(page, 'page-music');
}

const frame = (page) => page.locator('.video iframe');
const player = (page) => page.evaluate(() => {
  const p = window.__yt?.players.at(-1);
  return p && !p.dead ? { id: p.videoId, state: p.state, at: p.getCurrentTime(), rate: p.rate, muted: p.muted, count: window.__yt.players.length } : null;
});
// Distância do vídeo até o som, com o PC de mentira tocando desde `base`.
const settles = (page, at) => expect.poll(async () => { const p = await player(page); return p?.state === 1 ? Math.abs(p.at - at()) : 99; }, { timeout: 12_000 }).toBeLessThanOrEqual(0.45);
const since = (seconds, rate = 1) => { const t = Date.now(); return () => seconds + ((Date.now() - t) / 1000) * rate; };

for (const size of [{ width: 832, height: 384 }, { width: 753, height: 339 }]) {
  test(`o vídeo cabe inteiro com os botões ao lado (${size.width}x${size.height})`, async ({ page }) => {
    await page.setViewportSize(size);
    await open(page);
    await expect(frame(page)).toBeVisible();
    await expect(page.getByTestId('cover')).toBeHidden();
    await expect(page.locator('.dots')).toBeHidden();
    const f = await frame(page).boundingBox();
    expect(f.width / f.height).toBeCloseTo(16 / 9, 1);
    expect(f.height).toBeLessThanOrEqual(size.height + 0.5);
    expect(f.width).toBeGreaterThan(size.width * 0.75);
    const check = async (ids) => {
      const g = await frame(page).boundingBox();
      for (const id of ids) {
        const b = await page.getByTestId(id).boundingBox();
        expect(b.x, id).toBeGreaterThanOrEqual(g.x + g.width);
        expect(b.x + b.width, id).toBeLessThanOrEqual(size.width);
        expect(b.y, id).toBeGreaterThanOrEqual(0);
        expect(b.y + b.height, id).toBeLessThanOrEqual(size.height);
        if (/^(btn|offset)/.test(id)) expect(Math.min(b.width, b.height), id).toBeGreaterThanOrEqual(44);
      }
    };
    await check(['btn-back15', 'btn-toggle', 'btn-forward15']);
    await expect(page.getByTestId('btn-next')).toBeHidden();
    await expect(page.getByTestId('track-title')).toBeHidden();
    if (process.env.FOTOS) await page.screenshot({ path: `${process.env.FOTOS}/video-${size.width}.png` });

    await page.getByTestId('video').click();
    const detail = ['track-title', 'track-artist', 'btn-prev', 'btn-back15', 'btn-toggle', 'btn-forward15', 'btn-next', 'elapsed', 'remaining', 'offset-minus10', 'offset-minus', 'video-offset', 'offset-plus', 'offset-plus10'];
    pc.sendVideo(video({ offsetMs: 1_234_500 }));
    await expect(page.getByTestId('video-offset')).toHaveText('+20:34,5');
    for (const id of detail) await expect(page.getByTestId(id)).toBeVisible();
    const row = await Promise.all((await page.locator('.video-sync > *').all()).map((e) => e.boundingBox()));
    for (let i = 1; i < row.length; i += 1) expect(row[i].x).toBeGreaterThanOrEqual(row[i - 1].x + row[i - 1].width);
    await check(detail);
    // Nada em cima de nada, de cima para baixo.
    const boxes = await Promise.all(['.track', '.controls', '.progress', '.video-sync'].map((s) => page.locator(s).boundingBox()));
    for (let i = 1; i < boxes.length; i += 1) expect(boxes[i].y).toBeGreaterThanOrEqual(boxes[i - 1].y + boxes[i - 1].height - 0.5);
    if (process.env.FOTOS) await page.screenshot({ path: `${process.env.FOTOS}/detalhe-${size.width}.png` });
  });
}

test('mudo, no ponto certo, e só existe com a página Música à vista', async ({ page }) => {
  await open(page, { music: false });
  await page.waitForTimeout(600);
  expect(await page.evaluate(() => window.__yt)).toBeUndefined();
  pc.send(episode());
  const at = since(600);
  await goTo(page, 'page-music');
  await settles(page, at);
  expect(await player(page)).toMatchObject({ id: 'aaaaaaaaaaa', muted: true, count: 1 });
  await goTo(page, 'page-clock');
  await expect.poll(async () => (await player(page)).state).toBe(2);
  await expect(page.locator('.dots')).toBeVisible();
  await goTo(page, 'page-music');
  await settles(page, at);
  expect((await player(page)).count).toBe(1);
});

test('depois de acertar pela velocidade o vídeo volta a 1x e continua na tela', async ({ page }) => {
  await open(page);
  await settles(page, since(600));
  await expect.poll(async () => (await player(page)).rate).toBe(1);
  pc.send(episode({ positionMs: 640_000 }));
  await settles(page, since(640));
  pc.sendVideo(video({ offsetMs: 2_000 }));
  await expect.poll(async () => (await player(page)).rate).toBeGreaterThan(1);
  await goTo(page, 'page-clock');
  await page.waitForTimeout(2_500);
  await goTo(page, 'page-music');
  await expect.poll(async () => { const p = await player(page); return p.state === 1 && p.rate; }, { timeout: 12_000 }).toBe(1);
  await page.waitForTimeout(3_000);
  expect((await player(page)).rate).toBe(1);
  await expect(frame(page)).toBeVisible();
});

test('player que ignora o primeiro pedido de velocidade recebe outro', async ({ page }) => {
  await open(page);
  await settles(page, since(600));
  await expect.poll(async () => (await player(page)).rate).toBe(1);
  await page.evaluate(() => { const p = window.__yt.players.at(-1); const real = p.setPlaybackRate.bind(p); let n = 0; p.setPlaybackRate = (r) => { if (n++ > 0) real(r); }; });
  pc.send(episode({ positionMs: 605_000, rate: 1.5 }));
  await expect.poll(async () => (await player(page)).rate).toBeGreaterThanOrEqual(1.5);
  await expect(frame(page)).toBeVisible();
});

test('pausa, pulo e velocidade do PC chegam ao vídeo', async ({ page }) => {
  await open(page);
  await settles(page, since(600));
  pc.send(episode({ state: 'paused', positionMs: 605_000 }));
  await expect.poll(async () => { const p = await player(page); return p.state === 2 && Math.abs(p.at - 605) <= 0.4; }).toBe(true);
  pc.send(episode({ positionMs: 620_000 }));
  await settles(page, since(620));
  pc.send(episode({ positionMs: 700_000, rate: 1.5 }));
  await settles(page, since(700, 1.5));
  expect((await player(page)).rate).toBe(1.5);
});

test('velocidade que o YouTube não tem volta para a capa', async ({ page }) => {
  await open(page, { media: episode({ rate: 1.2 }) });
  await expect.poll(async () => (await player(page))?.count).toBe(1);
  await expect.poll(async () => (await player(page)).state, { timeout: 6_000 }).toBe(2);
  await expect(page.getByTestId('cover')).toBeVisible();
  const seeks = await page.evaluate(() => window.__yt.seeks.length);
  await page.waitForTimeout(3_000);
  expect(await page.evaluate(() => window.__yt.seeks.length)).toBe(seeks);
  expect((await player(page)).state).toBe(2);
  pc.send(episode());
  await expect(frame(page)).toBeVisible();
});

test('os detalhes somem sozinhos e o ajuste vai para o PC', async ({ page }) => {
  await open(page);
  const at = since(600);
  await settles(page, at);
  await page.getByTestId('video').click();
  await expect(page.getByTestId('video-offset')).toHaveText('No tempo');
  await page.getByTestId('offset-plus').click();
  await page.getByTestId('offset-plus').click();
  await expect(page.getByTestId('video-offset')).toHaveText('+1,0 s');
  await expect.poll(() => pc.received.filter((m) => m.type === 'videoOffset')).toEqual([
    { type: 'videoOffset', id: 'aaaaaaaaaaa', ms: 500 }, { type: 'videoOffset', id: 'aaaaaaaaaaa', ms: 1000 }]);
  await settles(page, () => at() + 1);
  await expect(page.locator('body')).not.toHaveClass(/is-video-detail/, { timeout: 10_000 });
  await page.getByTestId('video').click();
  await page.getByTestId('video').click();
  await expect(page.locator('body')).not.toHaveClass(/is-video-detail/);
});

test('duração diferente abre o ajuste sozinho, com a legenda, até a pessoa acertar', async ({ page }) => {
  pc.video = null;
  await open(page, { music: false });
  pc.sendVideo(video({ offsetMs: 785_000, rough: true }));
  pc.send(episode());
  const at = since(600);
  await goTo(page, 'page-music');
  await expect(page.locator('body')).toHaveClass(/is-video-detail/);
  await expect(page.getByTestId('video-hint')).toBeVisible();
  await expect(page.getByTestId('track-artist')).toBeHidden();
  await expect(page.getByTestId('video-offset')).toHaveText('+13:05,0');
  expect(await page.evaluate(() => window.__yt.players[0].playerVars.cc_load_policy)).toBe(1);
  if (process.env.FOTOS) await page.screenshot({ path: `${process.env.FOTOS}/ajuste.png` });
  await page.getByTestId('offset-minus10').click();
  await page.getByTestId('offset-minus10').click();
  await expect(page.getByTestId('video-offset')).toHaveText('+12:45,0');
  await expect(page.getByTestId('video-hint')).toBeHidden();
  await expect.poll(() => pc.received.filter((m) => m.type === 'videoOffset').at(-1)?.ms).toBe(765_000);
  await settles(page, () => at() + 765);
});

test('ao trocar de episódio a capa volta na hora', async ({ page }) => {
  await open(page);
  await expect(frame(page)).toBeVisible();
  pc.send(episode({ title: 'Outro episódio' }));
  await expect(page.getByTestId('cover')).toBeVisible();
  await expect(frame(page)).toHaveCount(0);
  pc.sendVideo(video({ title: 'Outro episódio', id: 'bbbbbbbbbbb' }));
  await expect.poll(async () => (await player(page))?.id).toBe('bbbbbbbbbbb');
  pc.sendVideo({ type: 'video', id: null });
  await expect(page.getByTestId('cover')).toBeVisible();
});

const made = (page) => page.evaluate(() => window.__yt?.players.length ?? 0);

for (const error of [100, 101, 150, 153]) {
  test(`erro ${error} do YouTube deixa a capa por 10 min`, async ({ page }) => {
    await page.clock.install();
    await open(page, { yt: { error }, media: episode({ state: 'paused' }) });
    await expect.poll(async () => { await page.clock.runFor(300); return page.evaluate(() => window.__yt?.players[0]?.dead); }).toBe(true);
    await expect(page.getByTestId('cover')).toBeVisible();
    await page.clock.runFor(9 * 60_000);
    expect(await made(page)).toBe(1);
    await page.clock.runFor(70_000);
    expect(await made(page)).toBe(2);
  });
}

for (const [name, answer] of [
  ['sem internet', (route) => route.abort()],
  ['com o YouTube pela metade', (route) => route.fulfill({ contentType: 'text/javascript', body: 'if (!window.YT) var YT = { loading: 1 };' })],
]) {
  test(`${name} fica a capa e o vídeo volta depois`, async ({ page }) => {
    await page.clock.install();
    await open(page, { music: false, media: episode({ state: 'paused' }) });
    await page.unroute('https://www.youtube.com/**');
    let asked = 0;
    await page.route('https://www.youtube.com/**', (route) => { asked += 1; return answer(route); });
    await goTo(page, 'page-music');
    await expect.poll(async () => { await page.clock.runFor(300); return asked; }).toBe(1);
    await page.clock.runFor(25_000);
    await expect(page.getByTestId('cover')).toBeVisible();
    await expect(page.locator('script[src*="youtube"]')).toHaveCount(0);
    expect(asked).toBe(1);
    await page.unroute('https://www.youtube.com/**');
    await fakeYouTube(page);
    await page.clock.runFor(62_000);
    await expect.poll(async () => { await page.clock.runFor(300); return frame(page).isVisible(); }).toBe(true);
  });
}

test('player que nunca começa volta para a capa', async ({ page }) => {
  await page.clock.install();
  await open(page, { yt: { never: true }, media: episode({ durationMs: 0 }) });
  await page.clock.runFor(1_000);
  await expect(frame(page)).toBeVisible();
  await page.clock.runFor(31_000);
  await expect(page.getByTestId('cover')).toBeVisible();
  await page.clock.runFor(62_000);
  expect(await made(page)).toBe(2);
  await page.clock.runFor(5 * 60_000);
  expect(await made(page)).toBe(2);
});

test('depois do fim do vídeo volta a capa, e o vídeo volta se o PC recuar', async ({ page }) => {
  await open(page, { yt: { duration: 1000 } });
  await expect(frame(page)).toBeVisible();
  pc.send(episode({ positionMs: 1_200_000 }));
  await expect(page.getByTestId('cover')).toBeVisible();
  pc.send(episode({ positionMs: 300_000 }));
  await expect(frame(page)).toBeVisible();
  await settles(page, since(300));
});

test('a tela só apaga com o vídeo parado', async ({ page }) => {
  await open(page, { extra: '&dim=1' });
  await expect(frame(page)).toBeVisible();
  const dimmed = () => page.evaluate(() => document.body.classList.contains('is-dimmed'));
  await expect.poll(dimmed).toBe(false);
  await page.waitForTimeout(1800);
  expect(await dimmed()).toBe(false);
  pc.send(episode({ state: 'paused' }));
  await expect.poll(dimmed).toBe(true);
  pc.send(episode());
  await expect.poll(dimmed).toBe(false);
});

test('se o PC cai, o player some e fica o relógio', async ({ page }) => {
  await open(page);
  await expect(frame(page)).toBeVisible();
  await pc.close();
  await expect(frame(page)).toHaveCount(0);
  await expect(page.getByTestId('clock')).toBeVisible();
  pc = await startFakePc();
});
