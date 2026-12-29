import type { Page } from '@playwright/test'
import { demoWelle, expect, KA, kalkulationLoeschen, mitDatenbank, OHNE_DB, tcodeFeld, test, bestaetige, bisAngaben } from './fixtures'

// Rückfrage bei ungesicherten Änderungen (lib/ungesichert, lib/useRoute) auf den Pflegeseiten: Transaktionscode, F3,
// „Zur Liste“, Zurück im Browser, Schließen des Tabs, Abmelden. Ohne Änderung keine Rückfrage. Nichts wird gesichert.

const frage = (page: Page) => page.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' })
const bleiben = (page: Page) => frage(page).getByRole('button', { name: 'Weiter bearbeiten' })
const verlassen = (page: Page) => frage(page).getByRole('button', { name: 'Verlassen ohne Sichern' })

async function transaktion(page: Page, code: string) {
  await tcodeFeld(page).fill(code)
  await tcodeFeld(page).press('Enter')
}

/** Seite, Feld zum Ändern (sichtbar und änderbar, sobald geladen) und der geladene Wert, falls es einen gibt. */
const SEITEN: { name: string; hash: string; feld: (p: Page) => ReturnType<Page['locator']>; geladen?: RegExp; vorher?: (p: Page) => Promise<void> }[] = [
  { name: 'Kalkulation anlegen (KA01)', hash: '/#/kalkulation', feld: (p) => p.locator('#ka-bezeichnung') },
  { name: 'Arbeitsplatz (CR02)', hash: '/#/arbeitsplaetze/2101', feld: (p) => p.getByRole('textbox', { name: 'Bezeichnung', exact: true }), geladen: /Drehen CNC/ },
  { name: 'Arbeitsplatz anlegen (CR01)', hash: '/#/arbeitsplatz-anlegen', feld: (p) => p.getByRole('textbox', { name: 'Bezeichnung', exact: true }) },
  { name: 'Werkstoff (MW02)', hash: '/#/werkstoffe/1.0503', feld: (p) => p.getByLabel('Kurzname'), geladen: /Vergütungsstahl/ },
  { name: 'Artikel (MM02)', hash: '/#/artikel/20000001', feld: (p) => p.locator('#mm-bezeichnung'), geladen: /Rundstahl/ },
  { name: 'Artikel anlegen (MM01)', hash: '/#/artikel-anlegen', feld: (p) => p.locator('#mm-bezeichnung'), vorher: (p) => bisAngaben(p, 'Handelsware', 'handelsware', '') },
  { name: 'Vorartikel erfassen (MM05)', hash: '/#/vorartikel', feld: (p) => p.locator('#ve-bezeichnung'), vorher: (p) => p.getByRole('button', { name: /^Vorartikel erfassen/ }).click() },
  { name: 'Nummernkreise (SNRO)', hash: '/#/nummernkreise', feld: (p) => p.locator('#nr-bis'), geladen: /^79999999$/, vorher: (p) => p.getByRole('button', { name: 'Artikel Handelsware ändern' }).click() },
  { name: 'Charge (MSC2)', hash: '/#/chargen/26-000013', feld: (p) => p.locator('#msc-herkunftsbeleg'), geladen: /WE-26-0190/ },
  { name: 'Folgecharge (MSC1)', hash: '/#/charge-anlegen/26-000013', feld: (p) => p.locator('#msc-menge'), vorher: (p) => expect(p.getByLabel('Eltern-Charge 1', { exact: true })).toHaveValue('26-000013') },
  { name: 'Betriebsmittel (CF02)', hash: '/#/betriebsmittel/BM-00001', feld: (p) => p.locator('#cf-bezeichnung'), geladen: /./ },
  { name: 'Werkzeugkomponente (WZ02)', hash: '/#/werkzeugbestand/WK-000001', feld: (p) => p.locator('#wz-bezeichnung'), geladen: /./ },
  { name: 'Prüfmittel (PM02)', hash: '/#/pruefmittel/PM-00001', feld: (p) => p.locator('#pm-bezeichnung'), geladen: /./ },
  { name: 'Energiepreise (OP4E)', hash: '/#/energiepreise', feld: (p) => p.locator('#op4e-energiepreisEuro') },
  { name: 'Presszeiten (OP4P)', hash: '/#/presszeiten', feld: (p) => p.locator('#op4p-heizenMin') },
  { name: 'Mengeneinheiten (CUNI)', hash: '/#/einheiten', feld: (p) => p.getByRole('textbox', { name: 'Kennung' }) },
  { name: 'Schichtmodelle (OP4A)', hash: '/#/schichtmodelle', feld: (p) => p.locator('#e-name'), geladen: /1-Schicht/, vorher: (p) => p.getByRole('button', { name: 'Schichtmodell 1-Schicht bearbeiten' }).click() },
  { name: 'Betriebskalender (SCAL)', hash: '/#/betriebskalender', feld: (p) => p.locator('#kal-bezeichnung'), geladen: /Betriebsurlaub/ },
  { name: 'Schnittwerte (KA11)', hash: '/#/schnittwerte', feld: (p) => p.getByRole('textbox', { name: /vc/ }).first(), geladen: /\d/, vorher: (p) => p.getByRole('button', { name: /ändern|bearbeiten/i }).first().click() },
  { name: 'Schema anlegen (KS01)', hash: '/#/schema-anlegen', feld: (p) => p.getByRole('textbox', { name: 'Bezeichnung Zeile 150' }), geladen: /./ },
  { name: 'Benutzer (SU01)', hash: '/#/benutzer/neu', feld: (p) => p.getByLabel('Anmeldename'), vorher: (p) => expect(p.getByRole('checkbox', { name: /Mandant 900/ })).toBeChecked() },
  { name: 'Rolle anlegen (PFCG)', hash: '/#/rollen/neu', feld: (p) => p.getByRole('textbox', { name: 'Name', exact: true }) },
  { name: 'Eigenes Passwort (SU3)', hash: '/#/passwort', feld: (p) => p.getByLabel('Bisheriges Passwort') },
]

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

for (const s of SEITEN) {
  test(`${s.name}: ohne Änderung keine Rückfrage, mit Änderung bleiben oder verlassen`, async ({ page }) => {
    await page.goto(s.hash)
    await s.vorher?.(page)
    const feld = s.feld(page)
    await expect(feld).toBeEditable()
    if (s.geladen) await expect(feld).toHaveValue(s.geladen)
    // Unverändert: der Transaktionscode wechselt sofort.
    await transaktion(page, '/n')
    await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
    await expect(frage(page)).toHaveCount(0)

    await page.goto(s.hash)
    await s.vorher?.(page)
    await expect(feld).toBeEditable()
    if (s.geladen) await expect(feld).toHaveValue(s.geladen)
    await feld.fill('77')
    await transaktion(page, '/n')
    await expect(frage(page)).toBeVisible()
    await expect(bleiben(page)).toBeFocused()
    // Esc bleibt auf der Seite und verwirft nichts (die Seiten darunter hören selbst auf Esc).
    await page.keyboard.press('Escape')
    await expect(frage(page)).toHaveCount(0)
    await expect(feld).toHaveValue('77')
    await transaktion(page, '/n')
    await verlassen(page).click()
    await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
    await expect(page).toHaveURL(/#\/$/)
  })
}

test('Artikel: F3, „Zur Liste“, Link, Zurück und Vorwärts im Browser, Schließen des Tabs', async ({ page }) => {
  await page.goto('/#/artikel')
  await page.getByRole('link', { name: '20000002', exact: true }).click()
  const feld = page.locator('#mm-bezeichnung')
  await expect(feld).toHaveValue(/Flachstahl/)
  await feld.fill('Flachstahl geändert')

  await page.keyboard.press('F3')
  await bleiben(page).click()
  await page.getByRole('button', { name: /^Zur Liste/ }).click()
  await bleiben(page).click()
  await expect(page).toHaveURL(/#\/artikel\/20000002$/)

  // Zurück im Browser: Adresse und Eingaben bleiben, bis „Verlassen“ gewählt ist; danach genau ein Schritt zurück.
  await page.evaluate(() => window.history.back())
  await expect(frage(page)).toBeVisible()
  await expect(page).toHaveURL(/#\/artikel\/20000002$/)
  await bleiben(page).click()
  await expect(feld).toHaveValue('Flachstahl geändert')
  await page.evaluate(() => window.history.back())
  await verlassen(page).click()
  await expect(page).toHaveURL(/#\/artikel$/)
  await expect(page.getByRole('link', { name: '20000002', exact: true })).toBeVisible()
  // Vorwärts geht ohne Rückfrage und lädt den gesicherten Stand.
  await page.evaluate(() => window.history.forward())
  await expect(feld).toHaveValue('Flachstahl 50 × 10 S235JR')

  // Zurückgeänderter Text ist keine Änderung.
  await feld.fill('x')
  await feld.fill('Flachstahl 50 × 10 S235JR')
  await page.keyboard.press('F3')
  await expect(page).toHaveURL(/#\/artikel$/)

  // Adresse von Hand bzw. Lesezeichen: Rückfrage, „Verlassen“ öffnet das Ziel.
  await page.goto('/#/artikel/20000002')
  await expect(feld).toHaveValue(/Flachstahl/)
  await feld.fill('y')
  await page.evaluate(() => { window.location.hash = '#/werkstoffe' })
  await verlassen(page).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Werkstoffe' })).toBeVisible()

  // Tab schließen: Rückfrage des Browsers, aber nur mit Änderung.
  await page.goto('/#/artikel/20000002')
  await expect(feld).toHaveValue(/Flachstahl/)
  await feld.fill('z')
  const dialog = page.waitForEvent('dialog')
  await page.close({ runBeforeUnload: true })
  const d = await dialog
  expect(d.type()).toBe('beforeunload')
  await d.accept()
})

test('Kalkulation: Sichern, Anlegen und Löschen fragen nicht; Abmelden mit Änderung fragt', async ({ page, request }) => {
  await page.goto('/#/kalkulation/beispiel')
  const bezeichnung = page.locator('#ka-bezeichnung')
  await expect(bezeichnung).toHaveValue(/Konsole/)
  await bezeichnung.fill('E2E ungesichert')
  let nummer = 0
  try {
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/Kalkulation \d+ angelegt\./)).toBeVisible()
    nummer = Number(/kalkulationen\/(\d+)/.exec(page.url())?.[1])
    await expect(frage(page)).toHaveCount(0)

    // Zeile hinzufügen ist eine Änderung; /nEX fragt, bevor abgemeldet wird.
    await page.getByRole('button', { name: 'Einmalkosten hinzufügen' }).click()
    await transaktion(page, '/nEX')
    await bleiben(page).click()
    expect((await request.get(`${KA}?nummer=${nummer}`)).status()).toBe(200)
    await expect(tcodeFeld(page)).toBeVisible()

    // Löschen trotz ungesicherter Zeile: nichts mehr zu sichern, keine Rückfrage.
    await page.getByRole('button', { name: 'Löschen' }).click()
    await bestaetige(page, `Kalkulation ${nummer} löschen?`)
    await expect(page).toHaveURL(/#\/kalkulationen$/)
    await expect(frage(page)).toHaveCount(0)
    nummer = 0
  } finally {
    if (nummer) await kalkulationLoeschen(request, nummer)
  }
})

test('Adresswechsel, während die Anwendung noch lädt: Zurück im Browser fragt trotzdem und bleibt in der Anwendung', async ({ page }) => {
  // Texte und Themen laden vor dem ersten Rendern nach; sie kommen hier spät, der Wechsel davor traf den Verlauf ohne Nummer.
  await page.route(/\/assets\/.*\.js$/, async (route) => {
    if (!/index-/.test(route.request().url())) await new Promise((r) => setTimeout(r, 1500))
    await route.continue()
  })
  await page.goto('/#/')
  await expect(page.locator('#root')).toBeEmpty()
  await page.goto('/#/kalkulation')
  const bezeichnung = page.locator('#ka-bezeichnung')
  await bezeichnung.fill('noch nicht gesichert')
  await page.evaluate(() => window.history.back())
  await bleiben(page).click()
  await expect(bezeichnung).toHaveValue('noch nicht gesichert')
  await page.evaluate(() => window.history.back())
  await verlassen(page).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
})

test('Detaildialog: Zurück im Browser fragt, wenn das Detail geändert ist', async ({ page, request }) => {
  await page.goto('/#/')
  await page.goto(`/#/kalkulationen/${await demoWelle(request)}`)
  await page.getByRole('button', { name: /^Detail\s*Arbeitsgang 0010$/ }).click()
  const detail = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0010/ })
  await expect(detail.getByRole('textbox', { name: 'Ausgangs-Ø' })).toHaveValue('40')
  await detail.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('42')
  await page.evaluate(() => window.history.back())
  await bleiben(page).click()
  await expect(detail.getByRole('textbox', { name: 'Ausgangs-Ø' })).toHaveValue('42')
  await page.evaluate(() => window.history.back())
  await verlassen(page).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
})
