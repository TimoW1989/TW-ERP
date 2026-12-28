import { ANONYM, DEV_MIT_PARTNER, euro, expect, losgroesse, mitDatenbank, OHNE_DB, openAnmeldung, openKalkulation, openLaunchpad, tcodeFeld, test, verkaufspreis, waehle } from './fixtures'

test.describe('Launchpad', () => {
  test('lädt mit Mandant und DEMO-Kennzeichen', async ({ page }) => {
    await openLaunchpad(page)
    await expect(page.getByText('DEMO', { exact: true })).toBeVisible()
    await expect(page.locator('.tw-shellbar').getByText(/900 · Demo Lohnfertigung GmbH/)).toBeVisible()
    await expect(page.getByRole('button', { name: /Kalkulation anlegen/ })).toBeVisible()
  })

  for (const width of [1707, 1280]) test(`Mandanten (SCC4): „Lagerplatten anlegen“ liegt frei und läuft bei ${width} px`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width, height: 960 })
    // Systemverwalter nur für die Anzeige; das Paket mit seinem langen Text kommt vom Host. Angelegt wird nichts, andere Tests zählen Artikel.
    await page.route('**/api/system/ich', async (r) => {
      const ich = (await (await r.fetch()).json()) as { benutzer: object }
      await r.fulfill({ json: { ...ich, benutzer: { ...ich.benutzer, systemverwalter: true } } })
    })
    await page.route('**/api/system/mandantenverwaltung', (r) => r.fulfill({ json: [{ nummer: '900', name: 'Demo', istDemo: true, gesperrt: false }] }))
    let angelegt = 375
    await page.route('**/api/system/demo/zusatz/lagerplatten', (r) => { const a = angelegt; angelegt = 0; return r.fulfill({ json: { angelegt: a, vorhanden: 377 - a, hinweise: [] } }) })
    await page.goto('/#/mandanten')
    // Der lange Text schob den Knopf unter die Karte daneben, dort war er nicht zu treffen.
    const karte = page.locator('section, .tw-card').filter({ has: page.getByRole('heading', { name: 'Testdaten ergänzen' }) }).last()
    const knopf = page.getByRole('button', { name: 'Lagerplatten anlegen' })
    await knopf.click()
    await expect(page.getByText('Lagerplatten: 375 angelegt, 2 schon vorhanden.')).toBeVisible()
    await knopf.click()
    await expect(page.getByText('Lagerplatten: Alle 377 waren schon vorhanden.')).toBeVisible()
    // Alle Pakete stehen untereinander, jeder Knopf ist zu treffen.
    for (const [name, kennung] of [['Säge und Hobel', 'saege-hobel'], ['Pressen', 'pressen']] as const) {
      await page.route(`**/api/system/demo/zusatz/${kennung}`, (r) => r.fulfill({ json: { angelegt: 2, vorhanden: 0, hinweise: [] } }))
      await page.getByRole('button', { name: `${name} anlegen` }).click()
      await expect(page.getByText(`${name}: 2 angelegt, 0 schon vorhanden.`)).toBeVisible()
    }
    expect(await karte.evaluate((el) => el.scrollWidth - el.clientWidth)).toBe(0)
  })

  test('Module (SM01): installierte Module und geplante auf eigener Seite unter System', async ({ page }) => {
    await openLaunchpad(page)
    await page.getByRole('button', { name: /^Module/ }).click()
    await expect(page.getByRole('navigation', { name: 'Pfad' })).toHaveText('StartseiteSystemModule SM01')
    for (const modul of ['Kalkulation', 'Auftrag']) await expect(page.getByRole('table', { name: 'Installierte Module' }).getByRole('cell', { name: modul, exact: true })).toBeVisible()
    await expect(page.getByRole('list', { name: 'Geplante Module' }).getByRole('listitem')).toContainText(['Arbeitspläne pflegen', 'Schachtelplan erstellen', 'Werker-Terminal'])
  })

  test('Kachel öffnet die Kalkulation', async ({ page }) => {
    await openLaunchpad(page)
    await page.getByRole('button', { name: /Kalkulation anlegen/ }).click()
    await expect(page).toHaveURL(/#\/kalkulation$/)
    // KA01 legt neu an: leeres Formular mit den Sätzen des Vorgabeschemas, noch nichts gerechnet.
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulation anlegen' })).toBeVisible()
    await expect(page.getByText('Neu, nicht gesichert', { exact: true })).toBeVisible()
    await expect(page.getByRole('textbox', { name: 'Gewinn' })).toHaveValue('12')
    await expect(verkaufspreis(page)).toContainText('–')
  })

  test('kein Seitenscrollen bei 1707×960', async ({ page }) => {
    await openLaunchpad(page)
    const m = await page.evaluate(() => ({
      sh: document.documentElement.scrollHeight, ch: document.documentElement.clientHeight,
      sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth,
      main: (() => { const el = document.querySelector('main'); return el ? el.scrollHeight - el.clientHeight : -1 })(),
    }))
    expect(m.sh).toBeLessThanOrEqual(m.ch)
    expect(m.sw).toBeLessThanOrEqual(m.cw)
    expect(m.main).toBe(0)
  })
})

test.describe('Kalkulation', () => {
  test('Losgröße 50 ergibt 25,03 € je Stück', async ({ page }) => {
    await openKalkulation(page)
    await expect(losgroesse(page)).toHaveValue('50')
    await expect(page.getByRole('group', { name: 'Herstellkosten je Stück' })).toContainText('19,05 €')
    await expect(page.getByRole('group', { name: 'Positionswert' })).toContainText('1.251,50 €')
    // Rechenkern: Schema je Staffelmenge und je Preiseinheit, gerundet erst im Ergebnis.
    const schema = page.getByRole('table', { name: 'Kalkulationsschema' })
    await expect(schema.getByRole('columnheader')).toHaveText(['Zeile', 'Position', 'Basis', 'Satz', 'Betrag', 'je Stück'])
    await expect(schema.getByRole('row', { name: /Verkaufspreis Staffelmenge/ }).getByRole('cell').nth(4)).toHaveText('1.251,65 €')
    await expect(schema.getByRole('row', { name: /Verkaufspreis Staffelmenge/ }).getByRole('cell').nth(5)).toHaveText('25,03 €')
    await expect(schema.getByRole('row', { name: /Materialgemeinkosten/ }).getByRole('cell')).toHaveText(['20', /^Materialgemeinkosten/, '232,00 €', '8,0 %', '18,56 €', '0,37 €'])
    await page.getByRole('checkbox', { name: 'genau (ungerundet)' }).check()
    await expect(schema.getByRole('row', { name: /Verkaufspreis Staffelmenge/ }).getByRole('cell').nth(4)).toHaveText('1.251,6512 €')
    // Vier eigene Arbeitsgänge einzeilig, der Fremdarbeitsgang mit Lieferzeit (abweichender Nebenwert) aufgeklappt; Kopf und zwei Summen.
    const ag = page.getByRole('table', { name: 'Arbeitsgänge' })
    await expect(ag.getByRole('row')).toHaveCount(9)
    await expect(ag.getByRole('textbox', { name: 'Maschinensatz 0010' })).toHaveValue('110')
    await expect(ag.getByRole('textbox', { name: 'Lohnsatz 0010', exact: true })).toHaveValue('35')
    await expect(ag.getByRole('textbox', { name: 'Preis 0050 je Stk' })).toHaveValue('3,99')
    await expect(ag.getByRole('row', { name: /Fertigungskosten/ })).toContainText('437,33')
    await expect(page.getByRole('table', { name: 'Einmalkosten' }).getByRole('textbox', { name: 'Betrag Einmalkosten Zeile 1' })).toHaveValue('45')
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).locator('[aria-current="true"]')).toContainText('25,03 €')
  })

  test('Preiseinheit 100: Preis je 100 Stück, Positionswert aus dem gerundeten Preis', async ({ page }) => {
    await openKalkulation(page)
    await waehle(page.getByRole('combobox', { name: 'Preiseinheit' }), '100')
    await expect(page.getByRole('group', { name: 'Verkaufspreis je 100 Stk' })).toContainText('2.503,30 €')
    await expect(page.getByRole('group', { name: 'Positionswert' })).toContainText('1.251,65 €')
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('columnheader', { name: 'Preis je 100 Stk' })).toBeVisible()
  })

  test('Fremdarbeitsgang je kg mit Mindestpreis und separates Werkzeug', async ({ page }) => {
    await openKalkulation(page)
    await page.getByText('Weitere Angaben').click()
    await page.getByRole('textbox', { name: 'Fertiggewicht je Stück' }).fill('0,59')
    await waehle(page.getByRole('combobox', { name: 'Abrechnung 0050' }), 'JeKg')
    await page.getByRole('textbox', { name: 'Preis 0050 je kg' }).fill('0,95')
    await page.getByRole('textbox', { name: 'Mindestpreis 0050' }).fill('85')
    await page.getByRole('textbox', { name: 'Transport 0050' }).fill('25')
    // 50 × 0,59 kg × 0,95 € = 28,03 € < 85 € Mindestpreis; + 25 € Transport.
    await expect(page.getByRole('table', { name: 'Arbeitsgänge' }).getByText('Mindestpreis greift')).toBeVisible()
    await expect(page.getByRole('table', { name: 'Kalkulationsschema' }).getByRole('row', { name: /^60 Fremdleistungen/ })).toContainText('110,00 €')
    await page.getByRole('button', { name: 'Einmalkosten hinzufügen' }).click()
    await expect(page.getByRole('combobox', { name: 'Verrechnung Einmalkosten Zeile 2' })).toHaveText('separat ausweisen')
    await page.getByRole('textbox', { name: 'Bezeichnung Einmalkosten Zeile 2' }).fill('Biegewerkzeug Sonderradius')
    await page.getByRole('textbox', { name: 'Betrag Einmalkosten Zeile 2' }).fill('300')
    const separat = page.getByRole('table', { name: 'Einmalkosten separat ausgewiesen' })
    await expect(separat).toContainText('330,00 €')
    await expect(page.getByRole('group', { name: 'Einmalkosten separat' })).toContainText('330,00 €')
  })

  test('Einheit steht im Feld rechts mit Trennlinie', async ({ page }) => {
    await openKalkulation(page)
    const control = losgroesse(page).locator('xpath=..')
    await expect(control).toHaveClass('tw-control')
    const unit = control.locator('.tw-unit')
    await expect(unit).toHaveText('Stk')
    await expect(unit).toHaveCSS('border-left-style', 'solid')
    const feld = await losgroesse(page).boundingBox()
    const einheit = await unit.boundingBox()
    expect(einheit && feld && einheit.x >= feld.x + feld.width - 1).toBe(true)
    await expect(losgroesse(page)).toHaveCSS('text-align', 'right')
  })

  test('Losgröße 1 ergibt einen höheren Preis', async ({ page }) => {
    await openKalkulation(page)
    const vorher = euro((await verkaufspreis(page).textContent()) ?? '')
    await losgroesse(page).fill('1')
    await expect(page.getByRole('group', { name: 'Losgröße' })).toContainText('1 Stk')
    const nachher = euro((await verkaufspreis(page).textContent()) ?? '')
    expect(nachher).toBeGreaterThan(vorher)
    // Regelwerk 2 rundet erst im Ergebnis: 202,35 € (Regelwerk 1: 202,36 €).
    await expect(verkaufspreis(page)).toContainText('202,35 €')
  })

  test('Transaktionscode /nKA01 öffnet die Kalkulation', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('/nKA01')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/kalkulation$/)
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulation anlegen' })).toBeVisible()
    await expect(tcodeFeld(page)).toHaveValue('')
  })

  test('unbekannter Transaktionscode nennt den Code', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('/nXY99')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('#tcode-error')).toContainText('„/nXY99“ gibt es nicht, weder als Transaktion noch als Nummer.')
    await expect(page).toHaveURL(/#\/$/)
  })
})

test('Theme-Umschalter wechselt Hell/Dunkel und merkt sich die Wahl', async ({ page }) => {
  await openLaunchpad(page)
  const html = page.locator('html')
  await expect(html).toHaveAttribute('data-theme', 'light')
  const bgHell = await page.evaluate(() => getComputedStyle(document.body).backgroundColor)
  await page.getByRole('button', { name: 'Dunkle Darstellung' }).click()
  await expect(html).toHaveAttribute('data-theme', 'dark')
  await expect.poll(() => page.evaluate(() => getComputedStyle(document.body).backgroundColor)).not.toBe(bgHell)
  expect(await page.evaluate(() => localStorage.getItem('tw-erp.theme'))).toBe('dark')
  await page.reload()
  await expect(html).toHaveAttribute('data-theme', 'dark')
})

test.describe('Kalkulation mit ungültiger Eingabe', () => {
  // Der Server antwortet absichtlich mit 400 (ProblemDetails); der Browser protokolliert das als Konsolenfehler.
  test.use({ expectedConsoleErrors: [/status of 400 \(Bad Request\)/] })

  test('Losgröße 0 zeigt die Meldung des Servers', async ({ page }) => {
      await openKalkulation(page)
      await losgroesse(page).fill('0')
      await expect(page.getByRole('alert').filter({ hasText: 'Losgröße' })).toHaveText('Losgröße muss größer 0 sein.')
      await losgroesse(page).fill('10')
      await expect(page.getByRole('alert').filter({ hasText: 'Losgröße' })).toHaveCount(0)
      await expect(verkaufspreis(page)).toContainText('39,51 €')
    })
})

// Betriebsumgebung (docs/konzepte/installation-betrieb.md 2): /api/system wird vorgetäuscht, der Rest kommt vom echten Host.
test.describe('Umgebungskennung', () => {
  const system = (umgebung: 'dev' | 'prod') => ({ produkt: 'TW-ERP', version: '2026.12.1', umgebung, umgebungName: umgebung.toUpperCase(), anmeldung: 'normal', einrichtungNoetig: false })

  test('Dev zeigt einen kleinen Hinweis in der Kopfleiste, Titel [DEV] und eigenes Favicon', async ({ page }) => {
    await page.route('**/api/system', (r) => r.fulfill({ json: system('dev') }))
    await openLaunchpad(page)
    const hinweis = page.locator('.tw-shellbar').getByRole('note')
    await expect(hinweis).toHaveText('Entwicklung · Version 2026.12.1')
    await expect(hinweis).toBeVisible()
    // Dezent: nicht höher als die Kopfleiste, kein Band über die ganze Breite.
    const kasten = await hinweis.boundingBox()
    expect(kasten!.width).toBeLessThan(400)
    await expect(page.locator('.tw-umgebung-band')).toHaveCount(0)
    await expect(page).toHaveTitle('[DEV] TW-ERP')
    await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', /^data:image\/svg\+xml/)
    await expect(page.getByText('PROD', { exact: true })).toHaveCount(0)
  })

  test('Prod zeigt nur den Chip PROD', async ({ page }) => {
    await page.route('**/api/system', (r) => r.fulfill({ json: system('prod') }))
    await openLaunchpad(page)
    await expect(page.locator('.tw-shell-umgebung')).toHaveText('PROD')
    await expect(page.locator('.tw-shell-umgebung')).toBeVisible()
    await expect(page.locator('.tw-shell-umgebung-dev')).toHaveCount(0)
    await expect(page).toHaveTitle('TW-ERP')
  })
})

// Umgebungswahl der Anmeldeseite (Backlog 2f): /api/system vorgetäuscht, die Partnerumgebung als feste Seite.
test.describe('Umgebungswahl bei der Anmeldung', () => {
  test.use({ storageState: ANONYM, expectedConsoleErrors: [/status of 401/] })
  const PARTNER = 'http://twerp.localhost:5100/'

  test('Dev bietet Produktiv | Entwicklung, Entwicklung ist ausgewählt', async ({ page }) => {
    await openAnmeldung(page, 'light', DEV_MIT_PARTNER)
    const wahl = page.getByRole('navigation', { name: 'Umgebung' })
    await expect(wahl.getByRole('listitem')).toHaveText(['Produktiv', 'Entwicklung'])
    await expect(wahl.getByText('Entwicklung', { exact: true })).toHaveAttribute('aria-current', 'page')
    const produktiv = wahl.getByRole('link', { name: 'Produktiv' })
    await expect(produktiv).toHaveAttribute('href', PARTNER)
    await expect(produktiv).toHaveAccessibleDescription(/eigene Benutzer, Passwörter und Daten/)
    await expect(page.locator('.tw-shellbar').getByRole('note')).toHaveText('Entwicklung · Version 2026.12.1')
  })

  test('Wahl der anderen Umgebung öffnet deren Anmeldeseite, ohne Eingaben mitzunehmen', async ({ page }) => {
    await page.route(`${PARTNER}**`, (r) => r.fulfill({ contentType: 'text/html', body: '<!doctype html><html lang="de"><title>Partner</title><h1>Prod</h1></html>' }))
    await openAnmeldung(page, 'light', DEV_MIT_PARTNER)
    await page.getByLabel('Anmeldename').fill('demo.admin')
    await page.getByRole('textbox', { name: 'Passwort', exact: true }).fill('geheim-geheim')
    // Tastatur: Fokus auf den Link, Enter folgt ihm.
    await page.getByRole('link', { name: 'Produktiv' }).focus()
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(PARTNER)
    await expect(page.getByRole('heading', { name: 'Prod' })).toBeVisible()
  })

  test('ohne Partnerumgebung gibt es keine Umgebungswahl', async ({ page }) => {
    await openAnmeldung(page, 'light', { umgebung: 'prod', umgebungName: 'PROD', partner: null })
    await expect(page.locator('.tw-shell-umgebung')).toHaveText('PROD')
    await expect(page.getByRole('navigation', { name: 'Umgebung' })).toHaveCount(0)
    await expect(page.getByRole('link', { name: 'Entwicklung' })).toHaveCount(0)
  })
})
