// Records docs/demo.webm. Start the backend and frontend first, with a real model in .env.
//   npx playwright-core install ffmpeg   (once)
//   npm run record-demo
// Uses your installed Chrome. Set CHROME_PATH if it is somewhere unusual.
import { rm } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

const docs = new URL('../../docs/', import.meta.url);
const size = { width: 1280, height: 800 };

const browser = await chromium.launch(
  process.env.CHROME_PATH ? { executablePath: process.env.CHROME_PATH } : { channel: 'chrome' },
);
const context = await browser.newContext({
  viewport: size,
  recordVideo: { dir: 'test-results', size },
  permissions: ['clipboard-read', 'clipboard-write'],
});
const page = await context.newPage();
const pause = (ms) => page.waitForTimeout(ms);
const button = (name) => page.getByRole('button', { name, exact: true });
const answerEnds = () => button('Stop').waitFor({ state: 'detached', timeout: 180_000 });

await page.goto('http://localhost:4200');
await pause(1200);
await button('Use the sample briefing').click();
await pause(1200);
await button('Analyze briefing').click();
await page.getByRole('heading', { name: '2. Priorities' }).waitFor();
await pause(2500);

// Adjust the priorities
await page.getByLabel('Priority 2', { exact: true }).fill('Keep routes R7 and R12 open through the wet season');
await pause(800);
await button('Move priority 2 up').click();
await pause(1500);

// Generate, stop partway, then try again
await button('Approve and write recommendations').click();
await page.waitForFunction(() => document.querySelector('.answer')?.textContent.length > 120, null, { timeout: 120_000 });
await button('Stop').click();
await pause(2000);
await button('Try again').click();
await pause(500);
await answerEnds();
await pause(1500);

// Open a source from its citation
const citation = page.locator('a.citation').first();
if (await citation.count()) {
  await citation.click();
  await pause(2500);
}
await button('Copy answer').first().click();
await pause(1500);

await page.getByLabel('Ask a follow-up question').pressSequentially('How much did the apprenticeship pilot cost per placement?', { delay: 25 });
await button('Ask').click();
await pause(500);
await answerEnds();
await pause(3000);

// The same conversation on a phone
await page.setViewportSize({ width: 390, height: 800 });
await page.getByRole('heading', { name: '3. Recommendations' }).scrollIntoViewIfNeeded();
await pause(2500);

await context.close();
await page.video().saveAs(fileURLToPath(new URL('demo.webm', docs)));
await browser.close();
await rm('test-results', { recursive: true, force: true });
console.log('Wrote docs/demo.webm');
