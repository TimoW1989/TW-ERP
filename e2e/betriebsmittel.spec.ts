import type { APIRequestContext } from '@playwright/test'
import { expect, FP, mitDatenbank, OHNE_DB, openArbeitsplatz, tcodeFeld, test, testnummer, waehle, bestaetige } from './fixtures'

// Betriebsmittel und Energie (Kern-Datenmodell Paket B2): CF01–CF03, OP4E und der Energiebedarf in CR02 auf den
// Demodaten des Mandanten 900 (Kundenform BM-00006 „Demokunde 10001“, Messschieber BM-00007 überfällig, Laser 3101).
const B = `${FP}/betriebsmittel`

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function betriebsmittelLoeschen(request: APIRequestContext, nummer: string) {
  const [b] = (await (await request.get(`${B}?nummer=${encodeURIComponent(nummer)}`)).json()) as { id: string }[]
  if (b) await request.delete(`${B}/${b.id}`)
}

test.describe('Betriebsmittel', () => {
  test('CF03 Liste: Kundenform und überfälliges Prüfmittel, CF02 mit Nummer öffnet die Form', async ({ page }) => {
    await page.goto('/#/')
    await tcodeFeld(page).fill('/nCF03')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/betriebsmittel-anzeigen$/)
    const form = page.getByRole('row', { name: /BM-00006/ })
    await expect(form).toContainText('Demokunde 10001')
    await expect(form).toContainText('Fällig')
    await expect(page.getByRole('row', { name: /BM-00007/ })).toContainText('Überfällig')
    await expect(page.getByRole('row', { name: /BM-00007/ })).toContainText('Nicht einsetzbar')
    await page.getByLabel('Suche').fill('WZ-4711')
    await expect(page.getByText('1 von')).toBeVisible()

    await tcodeFeld(page).fill('/nCF02 BM-00006')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/betriebsmittel\/BM-00006$/)
    await expect(page.getByRole('heading', { level: 1, name: /BM-00006 Spritzgießform/ })).toBeVisible()
    await expect(page.locator('#cf-kunde')).toHaveValue('Demokunde 10001')
    await expect(page.getByLabel('Kennzeichnung des Kunden')).toHaveValue('WZ-4711')
    await expect(page.getByRole('group', { name: 'Standmenge' })).toContainText('250.000')
  })

  test('CF01: Werkzeug mit Nummer aus dem Kreis am Arbeitsplatz, Kundeneigentum umstellen, löschen', async ({ page }) => {
    await page.goto('/#/t/CF01')
    await expect(page.getByRole('heading', { level: 1, name: 'Betriebsmittel anlegen' })).toBeVisible()
    await expect(page.getByLabel('Nummer')).toHaveAttribute('placeholder', /^BM-\d{5}$/)
    await page.getByLabel('Bezeichnung').fill('Biegestempel E2E')
    await waehle(page.getByLabel('Arbeitsplatz'), '3201')
    await waehle(page.getByLabel('Eigentümer'), 'Kunde')
    await page.locator('#cf-kunde').fill('Demokunde 10002')
    await page.getByLabel('Standmenge', { exact: true }).fill('50.000')
    await waehle(page.getByLabel('Einheit der Standmenge'), 'STK')
    await page.keyboard.press('Control+s')
    await expect(page).toHaveURL(/#\/betriebsmittel\/BM-\d{5}$/)
    await expect(page.getByText(/^Betriebsmittel BM-\d{5} angelegt\.$/)).toBeVisible()
    await expect(page.getByText('Kundeneigentum').first()).toBeVisible()

    await waehle(page.getByLabel('Eigentümer'), 'Eigen')
    await expect(page.locator('#cf-kunde')).toHaveCount(0)
    await page.getByRole('button', { name: /^Sichern/ }).click()
    await expect(page.getByText(/gesichert\.$/)).toBeVisible()
    await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Demokunde 10002')

    await page.getByRole('button', { name: 'Löschen' }).click()
    await bestaetige(page, /^Betriebsmittel .* löschen\?$/)
    await expect(page).toHaveURL(/#\/betriebsmittel$/)
    await expect(page.getByRole('status').filter({ hasText: /^✓Betriebsmittel .* gelöscht\./ })).toBeVisible()
  })

  test.describe('abgewiesen', () => {
    test.use({ expectedConsoleErrors: [/status of 400/] })

    test('doppelte Nummer: Klartext am Feld', async ({ page, request }, info) => {
      const nr = testnummer(info)
      await betriebsmittelLoeschen(request, nr)
      await request.post(B, { data: { nummer: nr, bezeichnung: 'Erstes', art: 'Sonstiges', status: 'Verfuegbar', eigentum: 'Eigen' } })
      await page.goto(`/#/betriebsmittel-anlegen/${nr}`)
      await expect(page.getByText(`Vorlage ${nr}.`)).toBeVisible()
      await page.getByLabel('Nummer').fill(nr)
      await page.getByRole('button', { name: /^Sichern/ }).click()
      await expect(page.getByRole('alert').filter({ hasText: 'gibt es schon' }).first()).toBeVisible()
      await betriebsmittelLoeschen(request, nr)
    })
  })
})

test.describe('Energie', () => {
  test('CR02 Laser: Energiebedarf und Energiekosten mit Rechenweg, Link zu OP4E', async ({ page }) => {
    await openArbeitsplatz(page, '3101')
    await expect(page.getByLabel('Zeile 1 Anschlussleistung')).toHaveValue('40')
    const weg = page.getByLabel('Rechenweg Energiekosten')
    await expect(weg).toContainText(/Strom \(Preisstand vom 01\.01\.202\d/)
    await expect(weg).toContainText('Betrieb 24 kW × 1 h = 24 kWh')
    await expect(weg).toContainText('sonst steckt die Energie im Maschinenstundensatz')
    await page.getByRole('link', { name: 'Energiepreise (OP4E)' }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'Energiepreise' })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Strom' })).toContainText('0,24\u00A0€ je 1 kWh')
  })

  test('OP4E: künftigen Gaspreis anlegen und wieder löschen', async ({ page }) => {
    await page.goto('/#/t/OP4E')
    await waehle(page.getByLabel('Energieart'), 'Gas')
    await page.getByLabel('Gültig ab').fill('2031-01-01')
    await page.locator('#op4e-energiepreisEuro').fill('0,1')
    await page.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText('Gas ab 01.01.2031 gesichert.')).toBeVisible()
    const zeile = page.getByRole('region', { name: 'Gas' }).getByRole('row', { name: /01\.01\.2031/ })
    await expect(zeile).toContainText('Künftig')
    await page.getByRole('button', { name: 'Gas ab 01.01.2031 löschen' }).click()
    await bestaetige(page, 'Gas ab 01.01.2031 löschen?')
    await expect(zeile).toHaveCount(0)
  })
})

test.describe('Betriebsmittel und Energie nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('Liste und Anzeige ja, Preise und Pflege nein', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('region', { name: 'Ressourcen' }).getByRole('button', { name: /Betriebsmittel.*CF03/ })).toBeVisible()
    await page.goto('/#/betriebsmittel-anzeigen')
    await expect(page.getByRole('button', { name: 'Betriebsmittel anlegen' })).toHaveCount(0)
    await page.getByRole('link', { name: 'BM-00002', exact: true }).click()
    await expect(page).toHaveURL(/#\/betriebsmittel-anzeigen\/BM-00002$/)
    await expect(page.getByLabel('Bezeichnung')).toBeDisabled()
    await expect(page.getByLabel('Anschaffungswert')).toHaveCount(0)
    await page.goto('/#/energiepreise')
    await expect(page.getByText('Preise ausgeblendet.')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Sichern' })).toHaveCount(0)
    await page.goto('/#/betriebsmittel-anlegen')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
  })
})
