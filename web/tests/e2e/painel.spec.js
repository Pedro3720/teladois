import { test, expect } from '@playwright/test';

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

test('relógio mostra hora, dia da semana e temperatura', async ({ page }) => {
  await open(page);
  await expect(page.getByTestId('clock-hh')).toHaveText('10');
  await expect(page.getByTestId('clock-mm')).toHaveText('51');
  await expect(page.getByTestId('weekday')).toHaveText('QUA.');
  await expect(page.getByTestId('day')).toHaveText('14');
  await expect(page.getByTestId('temp')).toHaveText('23°C');
  await page.clock.runFor(31_000);
  await expect(page.getByTestId('clock-mm')).toHaveText('52');
});

test('relógio e coluna da direita cabem na tela sem se sobrepor', async ({ page }) => {
  await fakeBattery(page, 0.8, false);
  await open(page);
  const vp = page.viewportSize();
  const clock = await page.getByTestId('clock').boundingBox();
  const date = await page.getByTestId('weekday').boundingBox();
  const battery = await page.getByTestId('battery').boundingBox();
  for (const b of [clock, date, battery]) {
    expect(b.x).toBeGreaterThanOrEqual(0);
    expect(b.y).toBeGreaterThanOrEqual(0);
    expect(b.x + b.width).toBeLessThanOrEqual(vp.width);
    expect(b.y + b.height).toBeLessThanOrEqual(vp.height);
  }
  expect(clock.x + clock.width).toBeLessThan(date.x);
  expect(clock.height).toBeGreaterThan(vp.height * 0.6);
});

test('bateria mostra o nível real e o raio quando carrega', async ({ page }) => {
  await fakeBattery(page, 0.57, false);
  await open(page);
  await expect(page.getByTestId('battery-pct')).toHaveText('57');
  await expect(page.getByTestId('battery-bolt')).toBeHidden();
  await page.evaluate(() => { window.__battery.charging = true; window.__battery.dispatchEvent(new Event('chargingchange')); });
  await expect(page.getByTestId('battery-bolt')).toBeVisible();
  const ring = await page.getByTestId('battery').boundingBox();
  const bolt = await page.getByTestId('battery-bolt').boundingBox();
  expect(bolt.width).toBeLessThan(ring.width / 3);
  await page.evaluate(() => { window.__battery.level = 0.6; window.__battery.dispatchEvent(new Event('levelchange')); });
  await expect(page.getByTestId('battery-pct')).toHaveText('60');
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
  await expect(page.getByTestId('mini-player')).toBeHidden();
});
