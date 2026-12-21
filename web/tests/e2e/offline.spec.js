import { test, expect } from '@playwright/test';

test('com o PC desligado o painel abre do cache', async ({ page, context }) => {
  await page.goto('/?temp=21&ws=ws://127.0.0.1:9/ws');
  await page.evaluate(async () => { await navigator.serviceWorker.ready; });
  await page.reload();
  await expect.poll(() => page.evaluate(() => Boolean(navigator.serviceWorker.controller))).toBe(true);
  await context.setOffline(true);
  await page.reload();
  await expect(page.getByTestId('clock-hh')).toHaveText(/^\d\d$/);
  await expect(page.getByTestId('temp')).toHaveText('21°C');
  const fontOk = await page.evaluate(async () => { await document.fonts.ready; return document.fonts.check('800 40px "Sofia Sans Extra Condensed"'); });
  expect(fontOk).toBe(true);
});
