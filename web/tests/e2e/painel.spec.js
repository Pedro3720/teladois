import { test, expect } from '@playwright/test';
import { startFakePc } from './fake-pc.js';

// Quarta-feira, 14/10/2026, 10:51 em São Paulo.
const START = new Date('2026-10-14T10:51:30-03:00');

async function fakeBattery(page, level, charging) {
  await page.addInitScript(([lvl, chg]) => {
    const battery = new EventTarget();
    battery.level = lvl;
    battery.charging = chg;
    window.__battery = battery;
    navigator.getBattery = async () => battery;
  }, [level, charging]);
}

async function open(page, query = 'temp=23&sw=0&ws=ws://127.0.0.1:9/ws') {
  await page.clock.install({ time: new Date(START.getTime() - 60_000) });
  await page.clock.pauseAt(START);
  await page.goto(`/?${query}`);
  await page.evaluate(() => document.fonts.ready);
}

test('relógio mostra hora, data e temperatura', async ({ page }) => {
  await open(page);
  await expect(page.getByTestId('clock-hh')).toHaveText('10');
  await expect(page.getByTestId('clock-mm')).toHaveText('51');
  await expect(page.getByTestId('date')).toHaveText('Quarta, 14 de outubro');
  await expect(page.getByTestId('temp')).toHaveText('23°C');
  await page.clock.runFor(31_000);
  await expect(page.getByTestId('clock-mm')).toHaveText('52');
});

for (const [name, viewport] of [['A54', { width: 832, height: 384 }], ['A12', { width: 753, height: 339 }]]) {
  test(`relógio inteiro na tela do ${name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await fakeBattery(page, 1, true);
    await open(page);
    const box = (id) => page.getByTestId(id).boundingBox();
    const [clock, date, battery] = [await box('clock'), await box('date'), await box('battery')];
    for (const b of [clock, date, battery]) {
      expect(b.x).toBeGreaterThanOrEqual(0);
      expect(b.y).toBeGreaterThanOrEqual(0);
      expect(b.x + b.width).toBeLessThanOrEqual(viewport.width);
      expect(b.y + b.height).toBeLessThanOrEqual(viewport.height);
    }
    expect(date.y + date.height).toBeLessThanOrEqual(clock.y);
    expect(date.x + date.width).toBeLessThan(battery.x);
    expect(clock.width).toBeGreaterThan(viewport.width * 0.5);
    expect(await page.getByTestId('clock').evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  });
}

test('bateria mostra o nível real e o raio quando carrega', async ({ page }) => {
  await fakeBattery(page, 0.57, false);
  await open(page);
  await expect(page.getByTestId('battery-pct')).toHaveText('57%');
  await expect(page.getByTestId('battery-bolt')).toBeHidden();
  await page.evaluate(() => { window.__battery.charging = true; window.__battery.dispatchEvent(new Event('chargingchange')); });
  await expect(page.getByTestId('battery-bolt')).toBeVisible();
  const ring = await page.getByTestId('battery-ring').boundingBox();
  const bolt = await page.getByTestId('battery-bolt').boundingBox();
  expect(bolt.width).toBeLessThan(ring.width / 2);
  await page.evaluate(() => { window.__battery.level = 0.6; window.__battery.dispatchEvent(new Event('levelchange')); });
  await expect(page.getByTestId('battery-pct')).toHaveText('60%');
});

test('sem a API de bateria o anel fica escondido', async ({ page }) => {
  await page.addInitScript(() => { delete Navigator.prototype.getBattery; });
  await open(page);
  await expect(page.getByTestId('battery')).toBeHidden();
});

test('escurece depois do tempo e um toque acorda', async ({ page }) => {
  await open(page, 'temp=23&sw=0&dim=5&ws=ws://127.0.0.1:9/ws');
  const dimmed = () => page.evaluate(() => document.body.classList.contains('is-dimmed'));
  await page.clock.runFor(4_000);
  expect(await dimmed()).toBe(false);
  await page.clock.runFor(1_500);
  expect(await dimmed()).toBe(true);
  await page.getByTestId('dim').click();
  expect(await dimmed()).toBe(false);
});

test('sem o PC só o relógio aparece', async ({ page }) => {
  await open(page);
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await expect(page.getByTestId('page-music')).toBeHidden();
});

test('página parada fora do lugar volta sozinha, mas não com o dedo na tela', async ({ page }) => {
  await page.addInitScript(() => window.addEventListener('scrollend', (e) => e.stopImmediatePropagation(), true));
  const pc = await startFakePc();
  await page.goto(`/?temp=20&sw=0&ws=${encodeURIComponent(pc.url)}`);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  await page.addStyleTag({ content: '.pages { scroll-snap-type: none !important; }' });
  const left = () => page.getByTestId('pages').evaluate((el) => el.scrollLeft);
  const right = await page.getByTestId('page-clock').evaluate((el) => el.offsetLeft);
  const touch = (type, touches) => page.evaluate(([t, n]) => document.dispatchEvent(Object.assign(new Event(t), { touches: Array(n) })), [type, touches]);
  await touch('touchstart', 1);
  await page.getByTestId('pages').evaluate((el) => { el.scrollLeft -= 97; });
  await page.waitForTimeout(2500);
  expect(Math.abs((await left()) - (right - 97))).toBeLessThanOrEqual(1);
  await touch('touchend', 0);
  await expect.poll(left).toBe(right);
  await pc.close();
});
