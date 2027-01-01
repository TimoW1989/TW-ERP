import type { APIRequestContext, Page } from '@playwright/test'
import { artikelLoeschen, artikelPerApi, bisAngaben, expect, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, testnummer, waehle, weiter, listenzeilen } from './fixtures'

// Material (Kern-Datenmodell Paket A): CUNI, MW01/MW02, MM01–MM03 gegen den Host mit Datenbank, Demomandant 900.
// Eigene Daten werden vor und nach dem Test gelöscht; die Demodaten bleiben unverändert.
const MAT = '/api/material'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function werkstoffLoeschen(request: APIRequestContext, nummer: string) {
  const [w] = (await (await request.get(`${MAT}/werkstoffe?nummer=${encodeURIComponent(nummer)}`)).json()) as { id: string }[]
  if (w) await request.delete(`${MAT}/werkstoffe/${w.id}`)
}
const zeile = (page: Page, tabelle: string, text: RegExp) => page.getByRole('table', { name: tabelle }).getByRole('row', { name: text })

test.describe('Material', () => {
  test('Startseite und Transaktionscodes, Einheiten (CUNI) mit festen und eigenen', async ({ page }) => {
    await openLaunchpad(page)
    const gruppe = page.getByRole('region', { name: 'Material' })
    await expect(gruppe.locator('.tw-fn-link')).toHaveText([/MM03.*Artikel/, /MM05.*Vorartikel/, /MM07.*Mögliche Dubletten/, /MSC3.*Chargen/, /MB56.*Verwendungsnachweis/, /BP03.*Partner/, /MW02.*Werkstoffe/, /CUNI.*Mengeneinheiten/, /OMB1.*Belegangaben/, /OMB2.*Zuschnittvorgaben/, /OBB8.*Zahlung und Lieferung/, /BP08.*Partner einlesen/, /BP09.*Partner zuordnen/])
    await tcodeFeld(page).fill('/nCUNI')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/einheiten$/)
    await expect(zeile(page, 'Feste Einheiten', /^KG kg 1 kg = 1\.000 g/)).toBeVisible()
    await expect(zeile(page, 'Eigene Zähleinheiten', /SACK Sack/)).toContainText('10000001')
    await tcodeFeld(page).fill('/nMW02 1.0503')
    await tcodeFeld(page).press('Enter')
    await expect(page.getByRole('heading', { level: 1, name: '1.0503 C45' })).toBeVisible()
    await expect(page.getByLabel('Zerspanungsgruppe')).toHaveValue(/^P2 · /)
  })

  test('Liste: Suche, Formfilter, Umrechnung je Artikel', async ({ page }) => {
    await page.goto('/#/artikel')
    const zeilen = page.getByRole('table', { name: 'Artikelliste' }).locator('tbody tr')
    await expect(zeilen.first()).toBeVisible()
    await waehle(page.getByRole('combobox', { name: 'Form', exact: true }), { text: 'Platte' })
    await expect(zeilen.filter({ hasText: /^300000(01|02|03|05)/ })).toHaveCount(4)
    await expect(zeilen.filter({ hasText: 'Rundstahl' })).toHaveCount(0)
    await page.getByRole('searchbox', { name: 'Suche' }).fill('Schwarz-Bunt')
    await expect(zeilen).toHaveCount(1)
    await expect(zeilen).toContainText('30000002')
    await waehle(page.getByRole('combobox', { name: 'Form', exact: true }), { text: 'Alle Formen' })
    await page.getByRole('searchbox', { name: 'Suche' }).fill('Z-2041-07')
    await expect(zeilen).toContainText('Z-2041-07 · B (+1 freigegeben)')
  })
})

test.describe('Material als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('EN AW-7075 anlegen, Platte 20 mm 1000 × 2000: kg ↔ m² plausibel', async ({ page, request }) => {
    // Rest eines abgebrochenen Laufs: der Werkstoff lässt sich nur ohne Artikel löschen.
    for (const a of await listenzeilen<{ nummer: string }>(request, `${MAT}/artikel?werkstoff=EN%20AW-7075&auswahl=Alle`)) await artikelLoeschen(request, a.nummer)
    await werkstoffLoeschen(request, 'EN AW-7075')
    await page.goto('/#/werkstoff-anlegen')
    await page.getByLabel(/^Nummer/).fill('EN AW-7075')
    await page.getByLabel(/^Bezeichnung/).fill('EN AW-AlZn5,5MgCu')
    await waehle(page.getByRole('combobox', { name: /^Art( \*)?$/ }), 'Aluminium')
    await page.getByLabel(/^Dichte ρ/).fill('2,81')
    await waehle(page.getByLabel('Zerspanungsgruppe'), 'N1')
    await page.getByRole('button', { name: /^Sichern/ }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'EN AW-7075 EN AW-AlZn5,5MgCu' })).toBeVisible()

    await tcodeFeld(page).fill('/nMM01')
    await tcodeFeld(page).press('Enter')
    // Keine Nummerneingabe: erst Art und Vorlage, die Nummer kündigt sich nur an.
    await bisAngaben(page, 'Halbzeug', 'platte-zukauf', 'EN AW-7075')
    await expect(page.locator('#mm-nummer')).toHaveCount(0)
    await expect(page.getByRole('table', { name: 'Artikel (Vorschau)' })).toContainText(/voraussichtlich 2\d{7}/)
    await page.getByLabel(/^Dicke d/).fill('20')
    await page.getByLabel(/^Formatlänge L/).fill('2000')
    await page.getByLabel(/^Formatbreite B/).fill('1000')
    await expect(page.getByLabel(/^Lagereinheit/)).toHaveValue(/^Stk/)
    await expect(page.getByLabel(/^Verkaufseinheit/)).toHaveValue(/^m² /)
    // Live-Umrechnung vom Server: 20 · 2,81 = 56,2 kg/m²; 2 · 1 · 0,02 · 2 810 = 112,4 kg je Platte.
    const umrechnung = page.getByRole('table', { name: 'Umrechnungstabelle' })
    await expect(umrechnung.getByRole('row', { name: /^m² · Verkauf/ })).toContainText('56,2')
    await expect(umrechnung.getByRole('row', { name: /^Stk · Lager/ })).toContainText('112,4')
    await expect(umrechnung.getByRole('row', { name: /^m² · Verkauf/ })).toContainText('kg/m² = 20 mm · 2,81')
    await expect(page.locator('#mm-bezeichnung')).toHaveValue('Platte EN AW-7075 20 mm, 2000 × 1000')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('heading', { level: 1, name: /^2\d{7} Platte EN AW-7075/ })).toBeVisible()
    await page.getByRole('button', { name: 'Artikel öffnen' }).click()
    const nr = (await page.locator('#mm-nummer').inputValue())
    await expect(page.locator('#mm-nummer')).toHaveAttribute('readonly', '')
    await expect(page.locator('#mm-art')).toHaveValue('2 Halbzeug')
    await expect(page.locator('#mm-art')).toHaveAttribute('readonly', '')
    await expect(page.getByRole('group', { name: /1 Stk \(Lager\)/ })).toContainText('112,4')

    const rechner = page.getByRole('form', { name: 'Proberechner' })
    await rechner.getByLabel('Menge', { exact: true }).fill('2')
    await waehle(rechner.getByLabel('Von'), 'M2')
    await waehle(rechner.getByLabel('Nach'), 'KG')
    await rechner.getByRole('textbox', { name: /^Preis \(optional\)/ }).fill('8,50')
    await rechner.getByRole('button', { name: 'Rechnen' }).click()
    await expect(page.getByTestId('pr-ergebnis')).toHaveText('2 m² = 112,4 kg')
    await expect(page.getByText('Betrag: 955,40 €')).toBeVisible()

    await artikelLoeschen(request, nr)
    await werkstoffLoeschen(request, 'EN AW-7075')
  })

  test('Zeichnungsteil: neuer Index, freigeben, älterer bleibt freigegeben', async ({ page, request }, info) => {
    const nr = await artikelPerApi(request, { bezeichnung: 'E2E Buchse', vorlage: 'drehteil', werkstoff: 'POM-C', zeichnungsnummer: `Z-${testnummer(info)}`, zeichnungsindex: 'A' })
    expect(nr).toMatch(/^5\d{7}$/)
    await page.goto(`/#/artikel/${nr}`)
    const indizes = page.getByRole('table', { name: 'Zeichnungsindizes' })
    await expect(indizes.getByRole('row', { name: /^A aktuell freigegeben/ })).toContainText('Erstanlage')
    await page.getByRole('textbox', { name: /^Neuer Index/ }).fill('B')
    await page.getByLabel(/^Änderungsgrund/).fill('Fase an der Bohrung')
    await page.getByRole('button', { name: 'Neuer Index' }).click()
    await expect(indizes.getByRole('row', { name: /^B in Arbeit/ })).toBeVisible()
    await page.getByRole('button', { name: 'Index B freigeben' }).click()
    await expect(indizes.getByRole('row', { name: /^B aktuell freigegeben/ })).toBeVisible()
    await expect(indizes.getByRole('row', { name: /^A freigegeben/ })).toBeVisible()
    await expect(page.getByText('Index B (+1 freigegeben)', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Index A sperren' }).click()
    const frage = page.getByRole('alertdialog', { name: 'Index A sperren?' })
    await frage.getByRole('button', { name: 'Sperren' }).click()
    await expect(frage.getByRole('alert')).toHaveText('Sperrgrund fehlt.')
    await frage.getByLabel('Sperrgrund').fill('Kunde bestellt nur noch B')
    await page.keyboard.press('Enter')
    await expect(indizes.getByRole('row', { name: /^A gesperrt/ })).toContainText('Gesperrt: Kunde bestellt nur noch B')
    await artikelLoeschen(request, nr)
  })
})

test.describe('Artikelarten als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('Standardzuschnitt mit Endstärke, Pressplatte pressblank: Prüfung am Feld, danach in MM02 fest', async ({ page, request }) => {
    const angelegt: string[] = []
    const nummer = async () => /^\d{8}/.exec(await page.getByRole('heading', { level: 1 }).innerText())?.[0] ?? ''
    try {
      await page.goto('/#/artikel-anlegen')
      await bisAngaben(page, 'Standardzuschnitt', 'zuschnitt')
      await expect(page.getByRole('navigation', { name: 'Schritte der Anlage' })).toContainText('von der Platte')
      await page.locator('#mm-ausgangsartikel').fill('30000001')
      await expect(page.locator('#mm-ausgangsartikel-msg')).toContainText('Platte PE 1000 natur REIN')
      await page.locator('#mm-laenge').fill('500')
      await page.locator('#mm-breite').fill('300')
      await page.locator('#mm-endstaerke').fill('21')
      await page.locator('#mm-bezeichnung').fill('E2E Zuschnitt 18 mm')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#mm-endstaerke-msg')).toContainText('nicht über der Dicke der Platte liegen (20 mm)')
      await expect(page.locator('#mm-endstaerke')).toBeFocused()
      await page.locator('#mm-endstaerke').fill('18')
      // 500 × 300 × 18 × 0,93 ÷ 10⁶ = 2,511 kg aus der Endstärke, nicht 2,79 kg.
      await expect(page.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^kg/ })).toContainText('2,511')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('heading', { level: 1, name: /^4\d{7} E2E Zuschnitt/ })).toBeVisible()
      angelegt.push(await nummer())

      await page.goto('/#/artikel-anlegen/pressplatte')
      await page.locator('#aa-werkstoffsuche').fill('PE 500')
      await page.keyboard.press('Enter')
      await expect(page.locator('#mm-farbe')).toHaveAttribute('aria-required', 'true')
      await waehle(page.locator('#mm-sorte'), 'Grün')
      await expect(page.locator('#mm-farbe')).toHaveValue('grün')
      await weiter(page, 'Angaben')
      await page.locator('#mm-mass1').fill('30')
      await page.locator('#mm-laenge').fill('2000')
      await page.locator('#mm-breite').fill('1000')
      await waehle(page.locator('#mm-oberflaeche'), 'Pressblank')
      await expect(page.locator('#mm-bezeichnung')).toHaveValue('Platte PE 500 grün (Regenerat) 30 mm pressblank, 2000 × 1000')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('heading', { level: 1, name: /^3\d{7} Platte/ })).toBeVisible()
      angelegt.push(await nummer())
      await page.getByRole('button', { name: 'Artikel öffnen' }).click()
      // Andere Sorte als Neuware ist Rezyklat, Eigenhalbzeug ist chargenpflichtig.
      await expect(page.locator('#mm-rezyklat')).toHaveText('Regenerat')
      await expect(page.locator('#mm-chargenpflichtig')).toHaveText('Ja')
      await expect(page.locator('#mm-vorlage')).toHaveAttribute('readonly', '')
      // Neuware lässt sich an einer Rezyklat-Sorte nicht behaupten.
      await waehle(page.locator('#mm-rezyklat'), 'Neuware')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#mm-rezyklat-msg')).toContainText('Sorte Grün ist Regenerat')

      await page.goto('/#/artikel')
      await page.getByRole('button', { name: 'Verlassen ohne Sichern' }).click()
      await waehle(page.locator('#mm-artfilter'), 'Standardzuschnitt')
      await expect(page.getByRole('table', { name: 'Artikelliste' }).locator('tbody tr').filter({ hasText: /^4\d{7}/ }).filter({ hasText: 'E2E Zuschnitt' })).toContainText('18 mm, 500 × 300 (gehobelt aus 20)')
    } finally {
      for (const nr of angelegt) await artikelLoeschen(request, nr)
    }
  })

  test('Ersetzt durch: Nachfolger am gesperrten Artikel, Hinweis mit Link', async ({ page, request }) => {
    const alt = await artikelPerApi(request, { bezeichnung: 'E2E zugekauft', vorlage: 'handelsware' })
    const neu = await artikelPerApi(request, { bezeichnung: 'E2E gefertigt', vorlage: 'fertigteil-sonstig', werkstoff: 'C45' })
    try {
      await page.goto(`/#/artikel/${alt}`)
      await page.locator('#mm-ersetztDurch').fill(neu)
      await page.getByRole('button', { name: 'Sperren', exact: true }).click()
      const frage = page.getByRole('alertdialog', { name: `Artikel ${alt} sperren?` })
      await frage.getByRole('button', { name: 'Sperren' }).click()
      await expect(frage.getByRole('alert')).toHaveText('Sperrgrund fehlt.')
      await frage.getByLabel('Sperrgrund').fill('Wird jetzt selbst gefertigt')
      await page.keyboard.press('Enter')
      await expect(page.getByText('Grund: Wird jetzt selbst gefertigt')).toBeVisible()
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Wird jetzt selbst gefertigt')
      await expect(page.getByText(`Ersetzt durch Artikel ${neu}.`)).toBeVisible()
      await expect(page.getByRole('button', { name: 'Entsperren' })).toBeVisible()
      await page.getByRole('link', { name: 'Nachfolger öffnen' }).click()
      await expect(page.getByRole('heading', { level: 1, name: `${neu} E2E gefertigt` })).toBeVisible()
    } finally {
      for (const nr of [alt, neu]) await artikelLoeschen(request, nr)
    }
  })
})

test.describe('Material nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('MM03 und CUNI ohne Schreibrechte, Proberechner rechnet', async ({ page }) => {
    await page.goto('/#/artikel')
    await page.getByRole('link', { name: '30000001', exact: true }).click()
    await expect(page).toHaveURL(/#\/artikel-anzeigen\/30000001$/)
    await expect(page.getByRole('heading', { level: 1, name: /^30000001 / })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Sichern/ })).toHaveCount(0)
    await expect(page.getByLabel(/^Bezeichnung/)).toBeDisabled()
    await expect(page.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ })).toContainText('70,9125')
    const rechner = page.getByRole('form', { name: 'Proberechner' })
    await rechner.getByLabel('Menge', { exact: true }).fill('2')
    await rechner.getByRole('button', { name: 'Rechnen' }).click()
    await expect(page.getByTestId('pr-ergebnis')).toHaveText('2 Stk = 7,625 m²')
    await page.goto('/#/einheiten')
    await expect(page.getByRole('heading', { name: 'Zähleinheit anlegen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: /bearbeiten/ })).toHaveCount(0)
  })
})
