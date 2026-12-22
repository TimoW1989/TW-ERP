import type { APIRequestContext, Page } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, testnummer, waehle } from './fixtures'

// Material (Kern-Datenmodell Paket A): CUNI, MW01/MW02, MM01–MM03 gegen den Host mit Datenbank, Demomandant 900.
// Eigene Daten werden vor und nach dem Test gelöscht; die Demodaten bleiben unverändert.
const MAT = '/api/material'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function artikelLoeschen(request: APIRequestContext, nummer: string) {
  const [a] = (await (await request.get(`${MAT}/artikel?nummer=${encodeURIComponent(nummer)}`)).json()) as { id: string }[]
  if (a) await request.delete(`${MAT}/artikel/${a.id}`)
}
async function werkstoffLoeschen(request: APIRequestContext, nummer: string) {
  const [w] = (await (await request.get(`${MAT}/werkstoffe?nummer=${encodeURIComponent(nummer)}`)).json()) as { id: string }[]
  if (w) await request.delete(`${MAT}/werkstoffe/${w.id}`)
}
const zeile = (page: Page, tabelle: string, text: RegExp) => page.getByRole('table', { name: tabelle }).getByRole('row', { name: text })

test.describe('Material', () => {
  test('Kacheln und Transaktionscodes, Einheiten (CUNI) mit festen und eigenen', async ({ page }) => {
    await openLaunchpad(page)
    const gruppe = page.getByRole('region', { name: 'Material' })
    await expect(gruppe.getByRole('button')).toHaveText([/Artikel anlegen.*MM01/, /Artikel.*MM03/, /Chargen.*MSC3/, /Werkstoffe.*MW02/, /Mengeneinheiten.*CUNI/])
    await tcodeFeld(page).fill('/nCUNI')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/einheiten$/)
    await expect(zeile(page, 'Feste Einheiten', /^KG kg 1 kg = 1\.000 g/)).toBeVisible()
    await expect(zeile(page, 'Eigene Zähleinheiten', /SACK Sack/)).toContainText('100007')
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
    await expect(zeilen.filter({ hasText: /^1000(05|06)/ })).toHaveCount(2)
    await expect(zeilen.filter({ hasText: 'Rundstange' })).toHaveCount(0)
    await page.getByRole('searchbox', { name: 'Suche' }).fill('Schwarz-Bunt')
    await expect(zeilen).toHaveCount(1)
    await expect(zeilen).toContainText('100006')
    await waehle(page.getByRole('combobox', { name: 'Form', exact: true }), { text: 'Alle Formen' })
    await page.getByRole('searchbox', { name: 'Suche' }).fill('Z-100011')
    await expect(zeilen).toContainText('Z-100011 · B (+1 freigegeben)')
  })
})

test.describe('Material als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('EN AW-7075 anlegen, Platte 20 mm 1000 × 2000: kg ↔ m² plausibel', async ({ page, request }) => {
    await artikelLoeschen(request, 'E2E-7075-PL20')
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
    await waehle(page.getByRole('combobox', { name: /^Form( \*)?$/ }), { text: 'Platte' })
    await page.getByLabel(/^Werkstoff/).fill('EN AW-7075')
    await page.getByLabel(/^Dicke d/).fill('20')
    await page.getByLabel(/^Formatlänge L/).fill('2000')
    await page.getByLabel(/^Formatbreite B/).fill('1000')
    await waehle(page.getByLabel(/^Lagereinheit/), 'STK')
    await waehle(page.getByLabel(/^Verkaufseinheit/), 'M2')
    // Live-Umrechnung vom Server: 20 · 2,81 = 56,2 kg/m²; 2 · 1 · 0,02 · 2 810 = 112,4 kg je Platte.
    const umrechnung = page.getByRole('table', { name: 'Umrechnungstabelle' })
    await expect(umrechnung.getByRole('row', { name: /^m² · Verkauf/ })).toContainText('56,2')
    await expect(umrechnung.getByRole('row', { name: /^Stk · Lager/ })).toContainText('112,4')
    await expect(umrechnung.getByRole('row', { name: /^m² · Verkauf/ })).toContainText('kg/m² = 20 mm · 2,81')
    await page.getByRole('button', { name: 'Vorschlag übernehmen' }).click()
    await expect(page.getByLabel(/^Bezeichnung/)).toHaveValue('Platte EN AW-7075 20 mm, 2000 × 1000')
    await page.getByLabel(/^Nummer/).fill('E2E-7075-PL20')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('heading', { level: 1, name: /^E2E-7075-PL20 / })).toBeVisible()
    await expect(page.getByRole('group', { name: /1 Stk \(Lager\)/ })).toContainText('112,4')

    const rechner = page.getByRole('form', { name: 'Proberechner' })
    await rechner.getByLabel('Menge', { exact: true }).fill('2')
    await waehle(rechner.getByLabel('Von'), 'M2')
    await waehle(rechner.getByLabel('Nach'), 'KG')
    await rechner.getByRole('textbox', { name: /^Preis \(optional\)/ }).fill('8,50')
    await rechner.getByRole('button', { name: 'Rechnen' }).click()
    await expect(page.getByTestId('pr-ergebnis')).toHaveText('2 m² = 112,4 kg')
    await expect(page.getByText('Betrag: 955,40 €')).toBeVisible()

    await artikelLoeschen(request, 'E2E-7075-PL20')
    await werkstoffLoeschen(request, 'EN AW-7075')
  })

  test('Zeichnungsteil: neuer Index, freigeben, älterer bleibt freigegeben', async ({ page, request }, info) => {
    const nr = `E2E-Z-${testnummer(info)}`
    const res = await request.post(`${MAT}/artikel`, {
      data: { nummer: nr, bezeichnung: 'E2E Buchse', art: 'Teil', form: 'Teil', basiseinheit: 'STK', lagereinheit: 'STK', zeichnungsteil: true, zeichnungsnummer: `Z-${nr}`, zeichnungsindex: 'A', version: 0 },
    })
    expect(res.status()).toBe(201)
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

test.describe('Material nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('MM03 und CUNI ohne Schreibrechte, Proberechner rechnet', async ({ page }) => {
    await page.goto('/#/artikel')
    await page.getByRole('link', { name: '100005', exact: true }).click()
    await expect(page).toHaveURL(/#\/artikel-anzeigen\/100005$/)
    await expect(page.getByRole('heading', { level: 1, name: /^100005 / })).toBeVisible()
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
