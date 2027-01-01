import type { Page } from '@playwright/test'
import { artikelPerApi, bestaetige, demoKalkulation, demoWelle, expect, mitDatenbank, OHNE_DB, openDetail, openLaunchpad, tcodeFeld, test, waehle, waehleVorlage } from './fixtures'

// GUI-Rahmen (Backlog 2e.2): Startseite von überall, Pfadanzeige, eigene Auswahlliste, Rückfragen, Fokus, „Zuletzt bearbeitet“.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const startseite = (page: Page) => page.getByRole('link', { name: 'TW-ERP, Startseite' })
const pfad = (page: Page) => page.getByRole('navigation', { name: 'Pfad' })
const amStart = (page: Page) => expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
/** Listenfläche einer Auswahlliste (sie liegt außerhalb jeder Karte in der obersten Ebene). */
const klappe = (page: Page) => page.locator('.tw-klappe')

/** Alle Seiten mit dem Pfad, den sie zeigen; neue Seiten hier ergänzen. */
const SEITEN: [hash: string, pfad: RegExp][] = [
  ['kalkulation', /^StartseiteKalkulationKalkulation anlegen KA01$/],
  ['kalkulationen', /^StartseiteKalkulationKalkulation anzeigen KA03$/],
  ['kalkulationen/1', /^StartseiteKalkulationKalkulation ändern KA02Nr\. 1$/],
  ['anfragen', /^StartseiteKalkulationAnfrage bearbeiten KA22$/],
  ['anfragen-anzeigen', /^StartseiteKalkulationAnfrage anzeigen KA23$/],
  ['anfrage-anlegen', /^StartseiteKalkulationAnfrage anlegen KA21$/],
  ['schnittwerte', /^StartseiteKalkulationSchnittwerte KA11$/],
  ['schemata', /^StartseiteKalkulationKalkulationsschema ändern KS02$/],
  ['schemata-anzeigen', /^StartseiteKalkulationKalkulationsschema anzeigen KS03$/],
  ['schema-anlegen', /^StartseiteKalkulationKalkulationsschema anlegen KS01$/],
  ['arbeitsplaetze', /^StartseiteRessourcenArbeitsplätze CR01$/],
  ['arbeitsplaetze/3101', /^StartseiteRessourcenArbeitsplatz ändern CR023101$/],
  ['arbeitsplatz-anlegen', /^StartseiteRessourcenArbeitsplätze CR01Anlegen$/],
  ['arbeitsplatz-aendern', /^StartseiteRessourcenArbeitsplatz ändern CR02$/],
  ['betriebskalender', /^StartseiteRessourcenBetriebskalender SCAL$/],
  ['schichtmodelle', /^StartseiteRessourcenGruppen und Schichtmodelle OP4A$/],
  ['kapazitaet', /^StartseiteRessourcenKapazitätsübersicht CM01$/],
  ['betriebsmittel-anzeigen', /^StartseiteRessourcenBetriebsmittel anzeigen CF03$/],
  ['betriebsmittel/BM-00001', /^StartseiteRessourcenBetriebsmittel ändern CF02BM-00001$/],
  ['betriebsmittel-anlegen', /^StartseiteRessourcenBetriebsmittel anlegen CF01$/],
  ['pruefmittel', /^StartseitePrüfmittelPrüfmittel und Fälligkeit PM05$/],
  ['messprotokoll/PM-00002', /^StartseitePrüfmittelPrüfmittel kalibrieren PM11PM-00002$/],
  ['pruefmittel-ausgabe', /^StartseitePrüfmittelPrüfmittel ausgeben PM21$/],
  ['sendungen', /^StartseitePrüfmittelPrüfmittel ans Labor PM31$/],
  ['pruefmittel/PM-00001', /^StartseitePrüfmittelPrüfmittel ändern PM02PM-00001$/],
  ['qualitaet', /^StartseiteQualitätBefunde, Reklamationen, Maßnahmen QM05$/],
  ['reklamationen-anzeigen', /^StartseiteQualitätBefund oder Reklamation anzeigen QM03$/],
  ['befund-melden', /^StartseiteQualitätBefund oder Reklamation erfassen QM01$/],
  ['qualitaet-einstellen', /^StartseiteQualitätQualität einstellen OQM1$/],
  ['werkzeugbestand', /^StartseiteWerkzeugeWerkzeugbestand und Suche WZ05$/],
  ['werkzeugbestand/WK-000001', /^StartseiteWerkzeugeWerkzeugkomponente ändern WZ02WK-000001$/],
  ['werkzeuglisten-anzeigen/WL-00001', /^StartseiteWerkzeugeWerkzeugliste anzeigen WZ23WL-00001$/],
  ['ruesten', /^StartseiteWerkzeugeRüsten WZ25$/],
  ['werkzeugmagazin/2201', /^StartseiteWerkzeugeWerkzeugmagazin WZ272201$/],
  ['werkzeugausgabe/H-00001', /^StartseiteWerkzeugeWerkzeugausgabe WZ31H-00001$/],
  ['werkzeuge-bestellen', /^StartseiteWerkzeugeBestellvorschläge für Werkzeuge WZ51$/],
  ['energiepreise', /^StartseiteRessourcenEnergiepreise OP4E$/],
  ['presszeiten', /^StartseiteRessourcenPresszeiten OP4P$/],
  ['artikel', /^StartseiteMaterialArtikel ändern MM02$/],
  ['artikel-anzeigen/30000001', /^StartseiteMaterialArtikel anzeigen MM0330000001$/],
  ['artikel-anlegen', /^StartseiteMaterialArtikel anlegen MM01$/],
  ['vorartikel', /^StartseiteMaterialVorartikel freigeben MM05$/],
  ['nummernkreise', /^StartseiteSystemNummernkreise SNRO$/],
  ['werkstoffe', /^StartseiteMaterialWerkstoff ändern MW02$/],
  ['werkstoffe/1.0503', /^StartseiteMaterialWerkstoff ändern MW021\.0503$/],
  ['werkstoff-anlegen', /^StartseiteMaterialWerkstoff anlegen MW01$/],
  ['chargen', /^StartseiteMaterialCharge ändern MSC2$/],
  ['charge-anzeigen/26-000006', /^StartseiteMaterialCharge anzeigen MSC326-000006$/],
  ['charge-anlegen', /^StartseiteMaterialCharge anlegen MSC1$/],
  ['verwendung/26-000003', /^StartseiteMaterialVerwendungsnachweis MB5626-000003$/],
  ['belegangaben', /^StartseiteMaterialBelegangaben OMB1$/],
  ['zuschnittvorgaben', /^StartseiteMaterialZuschnittvorgaben OMB2$/],
  ['verschnittplan', /^StartseiteKalkulationVerschnittplan KA31$/],
  ['partner', /^StartseitePartnerPartner ändern BP02$/],
  ['partner-anzeigen/100001', /^StartseitePartnerPartner anzeigen BP03100001$/],
  ['partner-anlegen', /^StartseitePartnerPartner anlegen BP01$/],
  ['partner-einlesen', /^StartseitePartnerPartner einlesen BP08$/],
  ['kunden-zuordnen', /^StartseitePartnerPartner zuordnen BP09$/],
  ['bedingungen', /^StartseitePartnerZahlungs- und Lieferbedingungen OBB8$/],
  ['firmendaten', /^StartseiteBelegdruckFirmendaten OX02$/],
  ['belegvorlagen', /^StartseiteBelegdruckBriefkopf und Textbausteine OVT1$/],
  ['preislisten', /^StartseitePreisePreisliste ändern VK12$/],
  ['preislisten-anzeigen/500000/1', /^StartseitePreisePreisliste anzeigen VK13500000\/1$/],
  ['preisliste-anlegen', /^StartseitePreisePreisliste anlegen VK11$/],
  ['preisauskunft', /^StartseitePreisePreisauskunft VK33$/],
  ['preisregeln', /^StartseitePreisePreisregeln und Zuschläge OVK1$/],
  ['angebote-nachfassen', /^StartseiteAngebotAngebote nachfassen VA25$/],
  ['angebote-einstellen', /^StartseiteAngebotAngebote einstellen OVA2$/],
  ['einheiten', /^StartseiteSystemMengeneinheiten CUNI$/],
  ['benutzer', /^StartseiteSystemBenutzer SU01$/],
  ['benutzer/neu', /^StartseiteSystemBenutzer SU01Anlegen$/],
  ['rollen', /^StartseiteSystemRollen PFCG$/],
  ['passwort', /^StartseiteSystemEigenes Profil SU3$/],
  ['module', /^StartseiteSystemModule SM01$/],
]

test('Startseite von jeder Seite aus erreichbar; Pfadanzeige mit Bereich, Titel und Nummer', async ({ page }) => {
  test.setTimeout(90_000)
  await openLaunchpad(page)
  await expect(pfad(page)).toHaveCount(0)
  for (const [hash, text] of SEITEN) {
    await page.goto(`/#/${hash}`)
    await expect(pfad(page), hash).toHaveText(text)
    await expect(pfad(page).locator('[aria-current="page"]'), hash).toHaveCount(1)
    await startseite(page).click()
    await amStart(page)
    await expect(page).toHaveURL(/#\/$/)
  }
})

test('Kopfleiste per Tastatur: Startseite ist das erste Ziel, Rückfrage bei ungesicherten Änderungen', async ({ page }) => {
  await page.goto('/#/artikel/20000001')
  const feld = page.locator('#mm-bezeichnung')
  await expect(feld).toHaveValue(/Rundstahl/)
  await feld.fill('geändert')
  await startseite(page).focus()
  await page.keyboard.press('Enter')
  const frage = page.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' })
  await frage.getByRole('button', { name: 'Weiter bearbeiten' }).click()
  await expect(feld).toHaveValue('geändert')
  await pfad(page).getByRole('link', { name: 'Startseite' }).click()
  await frage.getByRole('button', { name: 'Verlassen ohne Sichern' }).click()
  await amStart(page)
})

test('Pfadanzeige führt zur Liste und nennt Benutzer statt technischer Id', async ({ page }) => {
  await page.goto('/#/benutzer')
  await page.getByRole('link', { name: 'demo.werker' }).click()
  await expect(pfad(page)).toHaveText('StartseiteSystemBenutzer SU01demo.werker')
  await pfad(page).getByRole('link', { name: /^Benutzer/ }).click()
  await expect(page).toHaveURL(/#\/benutzer$/)
})

test.describe('Auswahlliste', () => {
  for (const thema of ['light', 'dark'] as const) {
    // Der Browser zeichnete die Vorschläge dunkel auf heller Seite: geprüft wird die wirkliche Farbe, nicht nur die Klasse.
    test(`Arbeitsplatz im Arbeitsgang: Farben ${thema === 'light' ? 'hell auf hell' : 'dunkel auf dunkel'}, Spalten, Tastatur`, async ({ page, request }) => {
      await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), thema)
      await page.goto(`/#/kalkulationen/${await demoKalkulation(request)}`)
      await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0010' })).toHaveValue('3101')
      await page.getByRole('button', { name: 'Arbeitsgang hinzufügen', exact: true }).click()
      const feld = page.getByRole('combobox', { name: 'Arbeitsplatz 0060' })
      await feld.focus()
      await expect(klappe(page)).toHaveCount(0)
      await page.keyboard.press('ArrowDown')
      await expect(klappe(page)).toBeVisible()
      const farben = await klappe(page).evaluate((el) => {
        const zahl = (c: string) => (c.match(/[\d.]+/g) ?? []).slice(0, 3).map(Number)
        const helligkeit = (c: string) => zahl(c).reduce((s, x) => s + x, 0) / 3
        const s = getComputedStyle(el)
        const karte = getComputedStyle(document.querySelector('.tw-card') ?? el)
        return { liste: s.backgroundColor, karte: karte.backgroundColor, hell: helligkeit(s.backgroundColor), schrift: helligkeit(s.color), rand: s.borderTopWidth }
      })
      expect(farben.liste).toBe(farben.karte)
      expect(farben.liste).toBe(thema === 'light' ? 'rgb(255, 255, 255)' : 'rgb(26, 37, 48)')
      if (thema === 'light') expect(farben.hell - farben.schrift).toBeGreaterThan(150)
      else expect(farben.schrift - farben.hell).toBeGreaterThan(150)
      expect(farben.rand).toBe('1px')

      await expect(klappe(page).locator('.tw-klappe-kopf')).toHaveText('Nr.BezeichnungTechnologieSatz €/h')
      await expect(klappe(page).getByRole('option', { name: /^2101/ })).toHaveText('2101Drehen CNCDrehen88,00')
      // Tippen filtert über alle Spalten, Enter übernimmt Bezeichnung und Sätze.
      await page.keyboard.type('fräs')
      await expect(klappe(page).getByRole('option')).toHaveCount(1)
      await page.keyboard.press('Enter')
      await expect(feld).toHaveValue('2201')
      await expect(klappe(page)).toHaveCount(0)
      await expect(page.getByRole('textbox', { name: 'Bezeichnung 0060' })).toHaveValue('Fräsen 5-Achs')

      // Pos1/Ende, Esc lässt die Auswahl stehen, Tab übernimmt und geht ins nächste Feld.
      await page.keyboard.press('F4')
      await page.keyboard.press('Home')
      await expect(feld).toHaveAttribute('aria-activedescendant', await klappe(page).getByRole('option').first().getAttribute('id') ?? '')
      await page.keyboard.press('Escape')
      await expect(feld).toHaveValue('2201')
      await page.keyboard.press('ArrowDown')
      await page.keyboard.press('Home')
      await page.keyboard.press('Tab')
      await expect(feld).toHaveValue('2101')
      await expect(page.getByRole('textbox', { name: 'Bezeichnung 0060' })).toBeFocused()
    })
  }

  test('ohne Recht auf Sätze fehlt die Spalte Satz', async ({ browser }) => {
    const { authDatei } = await import('./anmeldung-zustand')
    const ctx = await browser.newContext({ storageState: authDatei('vertrieb') })
    // Der Vertrieb darf keine Kalkulation ändern; geprüft wird, dass die Auswahl des Servers keine Sätze trägt.
    const auswahl = (await (await ctx.request.get('/api/kalkulation/arbeitsplaetze')).json()) as Record<string, unknown>[]
    expect(auswahl.length).toBeGreaterThan(0)
    expect(auswahl.every((a) => !('maschinenstundensatzEuro' in a) && !('lohnstundensatzEuro' in a))).toBe(true)
    await ctx.close()
  })

  test('Maus: Filter der Artikelliste, Klick daneben schließt, Liste bleibt im Fenster', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 500 })
    await page.goto('/#/artikel')
    // Andere Tests legen gleichzeitig Artikel an, die Gesamtzahl steht deshalb nicht fest.
    await expect(page.getByText(/^(\d+) von \1 Artikeln$/)).toBeVisible()
    const form = page.getByRole('combobox', { name: 'Form', exact: true })
    await form.click()
    const kasten = await klappe(page).boundingBox()
    expect(kasten && kasten.y >= 0 && kasten.y + kasten.height <= 500 && kasten.x + kasten.width <= 1280).toBe(true)
    await page.getByRole('heading', { level: 1 }).click()
    await expect(klappe(page)).toHaveCount(0)
    await waehle(form, { text: 'Platte' })
    await expect(form).toHaveText('Platte')
    await expect(page.getByRole('link', { name: '30000001', exact: true })).toBeVisible()
    await expect(page.getByRole('link', { name: '20000001', exact: true })).toHaveCount(0)
    await waehle(page.getByRole('combobox', { name: 'Werkstoff' }), '1.0503')
    await expect(page.getByText(/^0 von \d+ Artikeln$/)).toBeVisible()
    await page.getByRole('button', { name: 'Filter zurücksetzen' }).click()
    await expect(page.getByText(/^(\d+) von \1 Artikeln$/)).toBeVisible()
  })

  test('im Detaildialog: Liste ragt über die Kopfzeile hinaus, Esc schließt nur die Liste', async ({ page, request }) => {
    await page.setViewportSize({ width: 1280, height: 800 })
    await page.goto(`/#/kalkulationen/${await demoWelle(request)}`)
    const dialog = await openDetail(page, '0010')
    const gruppe = dialog.getByRole('combobox', { name: 'Werkstoffgruppe' })
    await gruppe.click()
    const kopf = await dialog.locator('.tw-detail-kopf').boundingBox()
    const letzte = klappe(page).getByRole('option', { name: /^N3/ })
    await expect(letzte).toBeInViewport()
    const unten = await letzte.boundingBox()
    // Der Eintrag liegt unter der Kopfzeile und ist trotzdem anklickbar, also nicht abgeschnitten.
    expect(unten!.y).toBeGreaterThan(kopf!.y + kopf!.height)
    await letzte.click({ trial: true })
    await page.keyboard.press('Escape')
    await expect(klappe(page)).toHaveCount(0)
    await expect(dialog).toBeVisible()
  })
})

test.describe('Touch', () => {
  test.use({ hasTouch: true, isMobile: true, viewport: { width: 820, height: 1100 } })

  test('Auswahl mit dem Finger: Zeilen mindestens 44 px, Tippen übernimmt', async ({ page }) => {
    await page.goto('/#/artikel')
    const form = page.getByRole('combobox', { name: 'Form', exact: true })
    await form.tap()
    const eintrag = klappe(page).getByRole('option', { name: 'Rundstange' })
    expect((await eintrag.boundingBox())!.height).toBeGreaterThanOrEqual(44)
    await eintrag.tap()
    await expect(form).toHaveText('Rundstange')
    // Auf Touch kein Startfokus: sonst klappt die Bildschirmtastatur ungefragt auf.
    await page.goto('/#/werkstoffe')
    await expect(page.getByRole('link', { name: '1.0503', exact: true })).toBeVisible()
    await expect(page.locator('#mw-suche')).not.toBeFocused()
  })
})

test.describe('Fokus und Tasten', () => {
  test('Startfokus: Suchfeld in Listen, erstes freies Feld im Formular; Enter öffnet den einzigen Treffer', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('MM02')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('#mm-suche')).toBeFocused()
    await page.keyboard.type('platte')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/#\/artikel\?suche=platte$/)
    await page.locator('#mm-suche').fill('20000002')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/#\/artikel\/20000002$/)
    await expect(page.locator('#mm-form')).toBeFocused()
  })

  test('Startfokus bleibt, wenn die Vorlagen nach dem Artikel kommen', async ({ page }) => {
    await page.route('**/api/material/artikelvorlagen', async (r) => {
      await expect(page.getByRole('heading', { level: 1, name: /^50000001/ })).toBeVisible()
      await r.continue()
    })
    await page.goto('/#/artikel/50000001')
    await expect(page.locator('#mm-werkstoff')).toBeFocused()
  })

  test('CR02 per Transaktionscode: Fokus im Feld, keine Fehlermeldung', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('/nCR02')
    await tcodeFeld(page).press('Enter')
    const nummer = page.getByLabel('Nummer')
    await expect(nummer).toBeFocused()
    await expect(page.getByRole('main').getByRole('alert')).toHaveCount(0)
    await expect(nummer).not.toHaveAttribute('aria-invalid', 'true')
  })

  test.describe('abgewiesen', () => {
    test.use({ expectedConsoleErrors: [/status of 400/] })

    test('abgelehnte Eingabe: Fokus springt ins erste fehlerhafte Feld', async ({ page }) => {
      await page.goto('/#/artikel-anlegen')
      await waehleVorlage(page, 'Eigenhalbzeug', 'pressplatte')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Noch nicht vollständig.')).toBeVisible()
      await expect(page.locator('main [aria-invalid="true"]').first()).toBeFocused()
    })
  })

  test('Esc in MSC1 fragt, bevor es Eingaben verwirft', async ({ page }) => {
    await page.goto('/#/charge-anlegen')
    const beleg = page.locator('#msc-herkunftsbeleg')
    await beleg.fill('WE 4711')
    await page.keyboard.press('Escape')
    const frage = page.getByRole('alertdialog', { name: 'Eingaben verwerfen?' })
    await expect(frage.getByRole('button', { name: 'Abbrechen' })).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(frage).toBeHidden()
    await expect(beleg).toHaveValue('WE 4711')
    await expect(beleg).toBeFocused()
    await page.keyboard.press('Escape')
    await bestaetige(page, 'Eingaben verwerfen?', 'Verwerfen')
    await expect(beleg).toHaveValue('')
    // Ohne Änderung gibt es nichts zu fragen.
    await page.keyboard.press('Escape')
    await expect(frage).toHaveCount(0)
  })
})

test.describe('nur Anzeige', () => {
  test.use({ rolle: 'lesen' })

  test('Felder sind sichtbar nicht änderbar: Fläche wie der Kopf, Schrift voll lesbar, kein Auswahlpfeil', async ({ page }) => {
    await page.goto('/#/artikel/20000001')
    await expect(page.locator('#mm-bezeichnung')).toHaveValue(/Rundstahl/)
    const stil = await page.locator('#mm-bezeichnung').evaluate((el) => ({ flaeche: getComputedStyle(el.parentElement ?? el).backgroundColor, schrift: getComputedStyle(el).color }))
    expect(stil).toEqual({ flaeche: 'rgb(245, 247, 249)', schrift: 'rgb(27, 39, 51)' })
    await expect(page.locator('#mm-form')).toBeDisabled()
    await expect(page.locator('.tw-auswahl:has(#mm-form) .tw-auswahl-pfeil')).toBeHidden()
    await expect(pfad(page)).toHaveText('StartseiteMaterialArtikel anzeigen MM0320000001')
  })
})

test.describe('Zuletzt bearbeitet', () => {
  const zuletzt = (page: Page) => page.getByRole('navigation', { name: 'Zuletzt bearbeitet' })

  test('neueste zuerst, höchstens sechs, gelöschte fehlen; im Browser stehen keine Bezeichnungen', async ({ page, request }) => {
    // Breit genug für zwei Spalten; darunter zeigt die Karte nur die ersten drei (startseite.spec.ts).
    await page.setViewportSize({ width: 1920, height: 1080 })
    const nr = await artikelPerApi(request, { bezeichnung: 'E2E vergänglich', vorlage: 'handelsware' })
    await openLaunchpad(page)
    await expect(zuletzt(page)).toContainText('Hier steht, was Sie zuletzt geöffnet haben.')
    for (const hash of ['artikel/20000001', 'artikel/20000002', 'artikel/20000003', 'artikel/20000004', 'arbeitsplaetze/2101', 'werkstoffe/1.0503', `artikel/${nr}`]) {
      await page.goto(`/#/${hash}`)
      await expect(page.locator('h1')).toContainText(hash.split('/')[1] ?? '')
    }
    await startseite(page).click()
    await expect(zuletzt(page).getByRole('link')).toHaveText([new RegExp(`^MM02${nr} E2E vergänglich$`), /^MW021\.0503 C45/, /^CR022101 Drehen CNC$/, /^MM0220000004 /, /^MM0220000003 /, /^MM0220000002 /])
    const gespeichert = await page.evaluate(() => JSON.stringify(Object.entries(window.localStorage)))
    expect(gespeichert).toContain('20000004')
    expect(gespeichert).not.toMatch(/Drehen|Rundstahl|vergänglich/)

    // Löschen über die Oberfläche: Erfolgsmeldung über der Liste, danach fehlt der Artikel auf der Startseite.
    await zuletzt(page).getByRole('link', { name: new RegExp(nr) }).click()
    await page.getByRole('button', { name: 'Löschen', exact: true }).click()
    await bestaetige(page, `Artikel ${nr} löschen?`)
    await expect(page).toHaveURL(/#\/artikel$/)
    await expect(page.getByRole('status').filter({ hasText: `Artikel ${nr} gelöscht.` })).toBeVisible()
    await startseite(page).click()
    await expect(zuletzt(page).getByRole('link').first()).toHaveText(/^MW02/)
    await expect(zuletzt(page).getByRole('link')).toHaveText([/^MW02/, /^CR02/, /^MM0220000004 /, /^MM0220000003 /, /^MM0220000002 /, /^MM0220000001 /])
    await page.goto('/#/artikel')
    await expect(page.getByText(`Artikel ${nr} gelöscht.`)).toHaveCount(0)
  })
})
