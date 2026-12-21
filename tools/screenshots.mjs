// Screenshots für docs/screenshots (Anmeldung, Launchpad, Kalkulation, Arbeitsplätze, Kapazitätsübersicht, Benutzer SU01,
// Änderungsprotokoll KA02, Material CUNI/MW02/MM02 mit Zeichnungsindex, Keine Berechtigung als demo.vertrieb; 1707×960).
// Mit Datenbank meldet es sich als Demo-Administrator (demo.admin) an. Host muss laufen
// (localhost:5080, anderer Port über TW_E2E_PORT). Arbeitsplatz-Bilder nur mit Datenbank; der Demomandant
// wird dafür zurückgesetzt, die Uhr steht auf Mi, 24.03.2027 (Osterwochen in der Kapazitätsvorschau).
//   node tools/screenshots.mjs [light|dark]
import { chromium } from '@playwright/test'
const theme = process.argv[2] === 'dark' ? 'dark' : 'light'
const B = `http://localhost:${process.env.TW_E2E_PORT || '5080'}`
const suffix = theme === 'light' ? '' : '-dark'
const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1707, height: 960 }, locale: 'de-DE' })
await page.addInitScript((t) => localStorage.setItem('tw-erp.theme', t), theme)
await page.goto(`${B}/#/`)
const system = await (await page.request.get(`${B}/api/system`)).json()
if (system.anmeldung === 'normal') {
  await page.getByRole('heading', { name: 'Anmelden' }).waitFor()
  await page.screenshot({ path: `docs/screenshots/anmeldung${suffix}.png` })
  await page.getByLabel('Anmeldename').fill('demo.admin')
  await page.getByRole('textbox', { name: 'Passwort', exact: true }).fill('Demo-Admin-900!')
  await page.getByRole('button', { name: /^Anmelden/ }).click()
}
await page.getByRole('cell', { name: 'Kalkulation', exact: true }).waitFor()
await page.screenshot({ path: `docs/screenshots/launchpad-${theme}.png` })
await page.goto(`${B}/#/kalkulation/beispiel`)
await page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row').nth(5).waitFor()
await page.waitForTimeout(300)
await page.screenshot({ path: `docs/screenshots/kalkulation-${theme}.png` })

if ((await page.request.get(`${B}/api/fertigungsplanung/gruppen`)).status() === 200) {
  await page.request.post(`${B}/api/system/demo/zuruecksetzen`, { headers: { 'X-TW-Anfrage': '1' } })
  await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
  await page.goto(`${B}/#/arbeitsplaetze`)
  await page.getByRole('link', { name: '4101' }).waitFor()
  await page.screenshot({ path: `docs/screenshots/arbeitsplaetze-liste${suffix}.png` })
  await page.goto(`${B}/#/arbeitsplaetze/3101`)
  await page.getByRole('table', { name: 'Kapazitätsvorschau' }).locator('tbody tr').nth(3).waitFor()
  await page.waitForTimeout(300)
  await page.screenshot({ path: `docs/screenshots/arbeitsplatz-detail${suffix}.png` })
  await page.goto(`${B}/#/kapazitaet`)
  await page.getByRole('button', { name: 'Alle aufklappen' }).click()
  await page.getByRole('link', { name: '4101' }).waitFor()
  await page.screenshot({ path: `docs/screenshots/kapazitaetsuebersicht${suffix}.png` })
  await page.goto(`${B}/#/benutzer`)
  await page.getByRole('link', { name: 'demo.werker' }).waitFor()
  await page.screenshot({ path: `docs/screenshots/benutzer-su01${suffix}.png` })

  // Material: CUNI, Werkstoffe (MW02), Artikel (MM03), Platte mit Umrechnung (MM02), Zeichnungsteil mit Indizes.
  await page.goto(`${B}/#/einheiten`)
  await page.getByRole('cell', { name: 'SACK', exact: true }).waitFor()
  await page.screenshot({ path: `docs/screenshots/material-einheiten${suffix}.png` })
  await page.goto(`${B}/#/werkstoffe`)
  await page.getByRole('link', { name: '1.0503', exact: true }).waitFor()
  await page.screenshot({ path: `docs/screenshots/material-werkstoffe${suffix}.png` })
  await page.goto(`${B}/#/artikel`)
  await page.getByRole('link', { name: '100011', exact: true }).waitFor()
  await page.screenshot({ path: `docs/screenshots/material-artikelliste${suffix}.png` })
  await page.goto(`${B}/#/artikel/100005`)
  await page.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ }).waitFor()
  const rechner = page.getByRole('form', { name: 'Proberechner' })
  await rechner.getByRole('textbox', { name: 'Menge', exact: true }).fill('2')
  await rechner.getByRole('textbox', { name: /^Preis/ }).fill('3,20')
  await rechner.getByRole('button', { name: 'Rechnen' }).click()
  await page.getByTestId('pr-ergebnis').waitFor()
  await page.screenshot({ path: `docs/screenshots/material-artikel${suffix}.png` })
  await page.goto(`${B}/#/artikel/100011`)
  const indizes = page.getByRole('table', { name: 'Zeichnungsindizes' })
  await indizes.getByRole('row', { name: /^B aktuell/ }).waitFor()
  await indizes.scrollIntoViewIfNeeded()
  await page.waitForTimeout(300)
  await page.screenshot({ path: `docs/screenshots/material-zeichnungsindex${suffix}.png` })

  // Änderungen (KA02): Gewinnzuschlag der Demo-Kalkulation ändern und zurücksetzen, dann den Abschnitt zeigen.
  const H = { headers: { 'X-TW-Anfrage': '1' } }
  const liste = await (await page.request.get(`${B}/api/kalkulation`)).json()
  const demo = liste.find((k) => k.bezeichnung.startsWith('Konsole'))
  let k = await (await page.request.get(`${B}/api/kalkulation/${demo.id}`)).json()
  const gewinn = k.auftrag.zuschlaege.gewinnProzent
  for (const g of [gewinn + 2, gewinn]) {
    const r = await page.request.put(`${B}/api/kalkulation/${demo.id}`, { ...H, data: { version: k.version, auftrag: { ...k.auftrag, zuschlaege: { ...k.auftrag.zuschlaege, gewinnProzent: g } } } })
    k = await r.json()
  }
  await page.goto(`${B}/#/kalkulationen/${demo.nummer}`)
  const aenderungen = page.getByRole('table', { name: 'Änderungen' })
  await aenderungen.getByRole('row').nth(2).waitFor()
  await aenderungen.scrollIntoViewIfNeeded()
  await page.waitForTimeout(300)
  await page.screenshot({ path: `docs/screenshots/aenderungen${suffix}.png` })

  // Keine Berechtigung: demo.vertrieb ruft KA01 direkt auf.
  const vertrieb = await browser.newPage({ viewport: { width: 1707, height: 960 }, locale: 'de-DE' })
  await vertrieb.addInitScript((t) => localStorage.setItem('tw-erp.theme', t), theme)
  await vertrieb.request.post(`${B}/api/system/anmeldung`, { ...H, data: { anmeldename: 'demo.vertrieb', passwort: 'Demo-Vertrieb-900!' } })
  await vertrieb.goto(`${B}/#/kalkulation`)
  await vertrieb.getByRole('heading', { name: 'Keine Berechtigung' }).waitFor()
  await vertrieb.screenshot({ path: `docs/screenshots/keine-berechtigung${suffix}.png` })
  await vertrieb.close()
} else {
  console.log('Ohne Datenbank: keine Arbeitsplatz-Screenshots')
}
await browser.close()
console.log(`Screenshots (${theme}) in docs/screenshots/`)
