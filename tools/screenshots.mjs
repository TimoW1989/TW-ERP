// Screenshots für docs/screenshots (Launchpad und Kalkulation, hell, 1707×960). Host muss laufen (localhost:5080).
//   node tools/screenshots.mjs [light|dark]
import { chromium } from '@playwright/test'
const theme = process.argv[2] === 'dark' ? 'dark' : 'light'
const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1707, height: 960 }, locale: 'de-DE' })
await page.addInitScript((t) => localStorage.setItem('tw-erp.theme', t), theme)
await page.goto('http://localhost:5080/#/')
await page.getByRole('cell', { name: 'Kalkulation', exact: true }).waitFor()
await page.screenshot({ path: `docs/screenshots/launchpad-${theme}.png` })
await page.goto('http://localhost:5080/#/kalkulation')
await page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row').nth(5).waitFor()
await page.waitForTimeout(300)
await page.screenshot({ path: `docs/screenshots/kalkulation-${theme}.png` })
await browser.close()
console.log(`Screenshots (${theme}) in docs/screenshots/`)
