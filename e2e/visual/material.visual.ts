import type { Page } from '@playwright/test'
import { DUBLETTENANSICHTEN } from '../dubletten-ansichten'
import { expect, mitDatenbank, OHNE_DB, openAbweichung, test, waehle, waehleVorlage, waehleWerkstoff, weiter, listenzeilen } from '../fixtures'

// Visuelle Regression Material: CUNI, Werkstoffe, Artikelliste, Platte 30000001 (Umrechnung), Zuschnitt, Vorartikel, MM05, SNRO und Zeichnungsteil 50000001
// in Hell und Dunkel. Vorher Demomandant zurücksetzen; Zeitstempel aus der Datenbank werden maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const vorbereiten: Record<string, (p: Page) => Promise<void>> = {
  'vorartikel-erfassen': (p) => p.getByRole('button', { name: /^Vorartikel erfassen/ }).click(),
  'vorartikel-index-offen': async (p) => { await waehle(p.locator('#va-ansicht'), 'IndexOffen'); await expect(p.getByRole('button', { name: 'Index C freigeben, Artikel 50000001' })).toBeVisible() },
  'vorartikel-abweichung': (p) => openAbweichung(p),
  'charge-artikelsuche': async (p) => { await p.locator('#msc-artikel').pressSequentially('pe 1000'); await expect(p.locator('.tw-klappe [role="option"]').first()).toBeVisible() },
  nummernkreise: (p) => p.getByRole('button', { name: 'Artikel Fertigteil ändern' }).click(),
}
const SEITEN: { name: string; hash: string; bereit: (p: Page) => ReturnType<Page['getByRole']>; maske?: string[]; /** Zeilen je Seite, damit der Demobestand mehrere Seiten ergibt. */ groesse?: number }[] = [
  { name: 'einheiten', hash: '/#/einheiten', bereit: (p) => p.getByRole('cell', { name: 'SACK', exact: true }) },
  { name: 'werkstoffe', hash: '/#/werkstoffe', bereit: (p) => p.getByRole('link', { name: '1.0503', exact: true }) },
  { name: 'artikelliste', hash: '/#/artikel', bereit: (p) => p.getByRole('link', { name: '50000001', exact: true }) },
  { name: 'artikelliste-seiten', hash: '/#/artikel?sortierung=-bezeichnung&seite=2', groesse: 5, bereit: (p) => p.getByRole('navigation', { name: 'Seiten' }) },
  { name: 'charge-artikelsuche', hash: '/#/charge-anlegen', bereit: (p) => p.getByRole('heading', { level: 1, name: 'Charge anlegen' }), maske: ['#msc-entstandenAm'] },
  { name: 'artikel-platte', hash: '/#/artikel/30000001', bereit: (p) => p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'werkstoff-sorten', hash: '/#/werkstoffe/PE1000', bereit: (p) => p.getByRole('button', { name: 'Sorte hinzufügen' }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'artikel-zuschnitt', hash: '/#/artikel/40000002', bereit: (p) => p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^kg/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'vorartikel', hash: '/#/artikel/50000004', bereit: (p) => p.getByRole('list', { name: 'Zur Freigabe fehlt' }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'vorartikel-erfassen', hash: '/#/vorartikel', bereit: (p) => p.getByRole('link', { name: '50000004', exact: true }), maske: ['td:nth-child(8)'] },
  { name: 'vorartikel-index-offen', hash: '/#/vorartikel', bereit: (p) => p.getByRole('link', { name: '50000004', exact: true }), maske: ['td:nth-child(8)'] },
  { name: 'vorartikel-abweichung', hash: '/#/vorartikel', bereit: (p) => p.getByRole('link', { name: '50000004', exact: true }), maske: ['td:nth-child(8)'] },
  { name: 'nummernkreise', hash: '/#/nummernkreise', bereit: (p) => p.getByRole('row', { name: /^Artikel Rohstoff/ }), /* Chargen, Kalibrierungen und Rückfragen zählen je Jahr. */ maske: ['tr:has-text("Chargen")', 'tr:has-text("Kalibrierungen")', 'tr:has-text("Rückfragen")'] },
  { name: 'artikel-zeichnungsteil', hash: '/#/artikel/50000001', bereit: (p) => p.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
]

for (const theme of ['light', 'dark'] as const) {
  for (const s of SEITEN) {
    test(`Material ${s.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
      if (s.groesse) await page.route(/\/api\/material\/artikel\?(?!nummer)/, (r) => r.continue({ url: `${r.request().url()}&groesse=${s.groesse}` }))
      await page.goto(s.hash)
      await expect(s.bereit(page)).toBeVisible()
      await vorbereiten[s.name]?.(page)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`material-${s.name}-${theme}.png`, { mask: (s.maske ?? []).map((m) => page.locator(m)) })
    })
  }
  // Unterhalb des sichtbaren Bereichs: Zeichnung und Indizes des Zeichnungsteils als Ausschnitt.
  test(`Material zeichnungsindizes ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/artikel/50000001')
    const karte = page.locator('.tw-card').filter({ has: page.locator('#card-mm-indizes') })
    await expect(page.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(karte).toHaveScreenshot(`material-zeichnungsindizes-${theme}.png`, {
      mask: [karte.locator('td:nth-child(3)')],
    })
  })
}

// Geführte Anlage: jeder Schritt der freigegebenen Vorlage „Pressplatte PE 1000 schwarz 2000 × 1000 × 20“ in Hell und Dunkel, bei 1707 und
// 1280 px; dazu die Ansicht nach dem Anlegen und die Freigabe eines Vorartikels.
for (const theme of ['light', 'dark'] as const) {
  for (const breite of [1707, 1280]) {
    const zusatz = breite === 1707 ? '' : `-${breite}`
    test(`Artikelanlage je Schritt ${breite} px ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await page.setViewportSize({ width: breite, height: breite === 1707 ? 960 : 800 })
      await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
      const bild = async (name: string) => {
        await page.waitForLoadState('networkidle')
        await page.evaluate(() => document.fonts.ready)
        await expect(page).toHaveScreenshot(`anlage-${name}${zusatz}-${theme}.png`)
      }
      await page.goto('/#/artikel-anlegen')
      await waehleVorlage(page, 'Eigenhalbzeug', 'pressplatte')
      await expect(page.getByText('voraussichtlich 30000006')).toBeVisible()
      await bild('1-art')
      await weiter(page, 'Werkstoff')
      await expect(page.getByRole('table', { name: 'Werkstoff' }).locator('tbody tr')).toHaveCount(6)
      await bild('2-werkstoffliste')
      await waehleWerkstoff(page, 'PE 1000')
      await waehle(page.locator('#mm-sorte'), 'Schwarz')
      await expect(page.locator('#aa-rezyklat')).toHaveValue('Regenerat')
      await bild('2-werkstoff')
      await weiter(page, 'Angaben')
      for (const [feld, wert] of [['mass1', '20'], ['laenge', '2000'], ['breite', '1000']] as const) await page.locator(`#mm-${feld}`).fill(wert)
      await expect(page.getByRole('group', { name: '1 Stk (Lager)' })).toContainText('37,2')
      await expect(page.getByRole('button', { name: /^Gleich anlegen/ })).toBeVisible()
      await bild('3-angaben')
      await weiter(page, 'Zusammenfassung')
      await bild('4-zusammenfassung')
    })
  }
  test(`Artikelanlage fertig und Vorartikel ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/artikel-anlegen/fraesteil')
    await waehleWerkstoff(page, 'AlMgSi1')
    await weiter(page, 'Angaben')
    for (const [feld, wert] of [['zeichnungsnummer', 'V-1'], ['zeichnungsindex', 'A'], ['stueckgewichtKg', '0,25'], ['bezeichnung', 'Winkel 40 × 40']] as const) await page.locator(`#mm-${feld}`).fill(wert)
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('button', { name: 'Weiteren Artikel anlegen' })).toBeFocused()
    await page.evaluate(() => document.fonts.ready)
    const nummer = /^\d{8}/.exec(await page.getByRole('heading', { level: 1 }).innerText())?.[0] ?? ''
    try {
      // Die Nummer hängt davon ab, wie oft dieser Test schon lief.
      await expect(page).toHaveScreenshot(`anlage-5-fertig-${theme}.png`, { mask: [page.getByRole('heading', { level: 1 }), page.locator('.tw-message-title'), page.getByRole('row', { name: /^Nummer/ })] })
    } finally {
      const [a] = await listenzeilen<{ id: string }>(request, `/api/material/artikel?nummer=${nummer}`)
      if (a) await request.delete(`/api/material/artikel/${a.id}`)
    }
    await page.goto('/#/vorartikel/50000005')
    await expect(page.getByRole('button', { name: /^Artikel freigeben/ })).toBeFocused()
    await page.waitForLoadState('networkidle')
    await expect(page).toHaveScreenshot(`anlage-vorartikel-${theme}.png`)
  })
}

// Dublettenprüfung: Anlage hält an, vorhandener Artikel mit den Eingaben, Bestandsliste MM07; hell und dunkel, hell auch bei 1280 px.
for (const [theme, breite] of [['light', 1707], ['dark', 1707], ['light', 1280]] as const) {
  for (const a of DUBLETTENANSICHTEN) {
    const datei = `dubletten-${a.name}-${breite === 1707 ? theme : breite}`
    test(`Material ${datei}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      if (breite !== 1707) await page.setViewportSize({ width: breite, height: 800 })
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('.tw-objhead-sub', { hasText: 'geändert' }), page.locator('#card-aenderungen')] })
    })
  }
}
