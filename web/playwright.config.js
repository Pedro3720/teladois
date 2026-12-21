import { defineConfig, devices } from '@playwright/test';

const PORT = 5181;

export default defineConfig({
  testDir: './tests/e2e',
  fullyParallel: true,
  reporter: [['list']],
  use: {
    baseURL: `http://127.0.0.1:${PORT}`,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
  },
  // Galaxy A54 em paisagem: 1080x2340 com densidade 450 = 832x384 em CSS.
  projects: [{
    name: 'Galaxy A54 (paisagem)',
    use: {
      browserName: 'chromium',
      viewport: { width: 832, height: 384 },
      deviceScaleFactor: 2.8125,
      isMobile: true,
      hasTouch: true,
      userAgent: devices['Galaxy S9+'].userAgent,
    },
  }],
  webServer: {
    command: `node serve.mjs ${PORT}`,
    url: `http://127.0.0.1:${PORT}`,
    reuseExistingServer: true,
  },
});
