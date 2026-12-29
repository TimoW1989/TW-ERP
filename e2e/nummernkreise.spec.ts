import { expect, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, funktion } from './fixtures'

// Nummernkreise (SNRO, Paket N1) gegen den Host mit Datenbank, Demomandant 900. Geändert wird nur der Kreis der Baugruppen;
// der Test stellt die Vorgabe wieder her.
const KREIS = '/api/system/nummernkreise'
const BAUGRUPPE = 'material.artikel.baugruppe'
interface Kreis { kreis: string; version: number; letzteNummer: string | null }

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('Nummernkreise', () => {
  test.use({ expectedConsoleErrors: [/status of (400|409)/] })

  test('Bereich verkleinern und erweitern, Warnung, Grenzen, Konflikt, Protokoll', async ({ page, request }) => {
    const lies = async () => ((await (await request.get(KREIS)).json()) as Kreis[]).find((k) => k.kreis === BAUGRUPPE) as Kreis
    const zurueck = async () => { await request.put(`${KREIS}/${BAUGRUPPE}`, { data: { von: 60000001, bis: 69999999, warnschwelleProzent: 90, version: (await lies()).version } }) }
    await zurueck()
    try {
      const letzte = Number((await lies()).letzteNummer)
      await openLaunchpad(page)
      await tcodeFeld(page).fill('/nSNRO')
      await tcodeFeld(page).press('Enter')
      const liste = page.getByRole('table', { name: 'Nummernkreisliste' })
      const zeile = liste.getByRole('row', { name: /^Artikel Baugruppe / })
      await expect(zeile).toContainText('60000001')
      await expect(liste.getByRole('row', { name: /^Chargen/ })).toContainText('unbegrenzt')

      await page.getByRole('button', { name: 'Artikel Baugruppe ändern' }).click()
      await expect(page.locator('#nr-von')).toHaveAttribute('readonly', '')
      await page.locator('#nr-bis').fill('60000000')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#nr-bis')).toHaveAttribute('aria-invalid', 'true')
      await page.locator('#nr-bis').fill('70000001')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#nr-bis-msg')).toContainText('überschneidet sich mit Artikel Handelsware')

      // Eine Nummer frei: Warnung, der Kreis steht oben.
      await page.locator('#nr-bis').fill(String(letzte + 1))
      await page.locator('#nr-warnschwelle').fill('50')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Ein Nummernkreis ist fast voll.')).toBeVisible()
      await expect(liste.locator('tbody tr').first()).toContainText('Artikel Baugruppe')
      await expect(zeile).toContainText('Mandant')
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Warnschwelle')

      // Jemand anderes ändert dazwischen: Meldung mit „Neu laden“ statt Überschreiben.
      await zurueck()
      await page.locator('#nr-bis').fill('60000500')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/inzwischen von jemand anderem geändert/)).toBeVisible()
      await page.getByRole('button', { name: 'Neu laden' }).click()
      await expect(zeile).toContainText('69999999')
      await expect(page.getByText('Ein Nummernkreis ist fast voll.')).toHaveCount(0)
    } finally {
      await zurueck()
    }
  })
})

test.describe('Nummernkreise ohne Recht', () => {
  test.use({ rolle: 'av' })

  test('AV: nicht auf der Startseite, Direktaufruf zeigt den fehlenden Schlüssel', async ({ page }) => {
    await openLaunchpad(page)
    await expect(funktion(page, 'SNRO')).toHaveCount(0)
    await page.goto('/#/nummernkreise')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
    await expect(page.getByRole('main').getByRole('alert')).toContainText('system.nummernkreis.sehen')
  })
})
