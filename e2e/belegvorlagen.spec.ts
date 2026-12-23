import { bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test } from './fixtures'

// Belegvorlagen (OVT1) auf den Demodaten des Mandanten 900: Jeder Test stellt den Briefkopf danach wieder her.
const D = '/api/druck'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('mit abgelehnten Eingaben', () => {
  test.use({ expectedConsoleErrors: [/status of 400/] })

  test('OVT1: Briefkopf sichern, Muster zeigt ihn; falsche Logodatei wird mit Grund abgelehnt', async ({ page, request }) => {
    type Kopf = { firma: string; version: number }
    const muster = async () => (await request.get(`${D}/muster`)).body()
    const vorher = (await (await request.get(`${D}/briefkopf`)).json()) as Kopf
    const altes = await muster()
    expect(altes.subarray(0, 5).toString()).toBe('%PDF-')
    try {
      await page.goto('/#/')
      await tcodeFeld(page).fill('/nOVT1')
      await tcodeFeld(page).press('Enter')
      const firma = page.locator('#bv-firma')
      await expect(firma).toHaveValue(vorher.firma)
      await firma.fill('Prüfwerk Süd (erfunden)')
      await expect(page.getByText('Zeigt den gesicherten Stand, nicht die Eingaben links.')).toBeVisible()
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Briefkopf gesichert.')).toBeVisible()
      expect((await muster()).equals(altes)).toBe(false)

      // Ein Text mit der Endung .png: Der Server sieht auf den Inhalt. Das vorhandene Logo bleibt.
      await page.getByTestId('bv-logo').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"/>') })
      await expect(page.getByText('Logo nicht gesichert.')).toBeVisible()
      await expect(page.getByRole('group', { name: 'Logo' }).getByRole('alert')).toContainText(/PNG|JPEG/)
      await expect(page.getByRole('img', { name: 'Logo Demologo.png' })).toBeVisible()

      // Mehr Zeilen, als auf die Seite passen: Meldung am Feld.
      await page.getByLabel('Spalte 1', { exact: true }).first().fill('1\n2\n3\n4\n5\n6\n7')
      await page.getByRole('button', { name: /^Briefkopf sichern/ }).click()
      await expect(page.locator('#bv-fuss1-msg')).toContainText('Höchstens 6 Zeilen')
      await expect(page.locator('#bv-fuss1')).toBeFocused()
    } finally {
      const jetzt = (await (await request.get(`${D}/briefkopf`)).json()) as Kopf
      expect((await request.put(`${D}/briefkopf`, { data: { ...vorher, version: jetzt.version } })).status()).toBe(200)
    }
    // Gleicher Stand, gleiches PDF: Byte für Byte.
    expect((await muster()).equals(altes)).toBe(true)
  })

  test('OVT1: Textbaustein nur für einen Kunden anlegen, unbekannter Platzhalter fällt auf, löschen', async ({ page }) => {
    const kennung = `E2E-${Date.now().toString(36).toUpperCase()}`
    await page.goto('/#/belegvorlagen')
    await page.getByRole('button', { name: 'Textbaustein hinzufügen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Textbaustein hinzufügen' })
    await expect(dialog.getByLabel('Kennung')).toBeFocused()
    await page.keyboard.type(kennung.toLowerCase())
    await dialog.getByLabel('Bezeichnung').fill('Gruß für einen Kunden')
    await dialog.getByLabel('Text', { exact: false }).last().fill('Gültig bis {Preis}')
    await dialog.getByLabel('Nur für Kunde').fill('100001')
    await page.getByRole('option', { name: /100001/ }).click()
    await dialog.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.locator('#tb-text-msg')).toContainText('{Preis}')
    await page.locator('#tb-text').fill('Gültig bis {GueltigBis}')
    await dialog.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText(`Textbaustein ${kennung} gesichert.`)).toBeVisible()
    const zeile = page.getByRole('row', { name: new RegExp(kennung) })
    await expect(zeile).toContainText('100001')
    await zeile.getByRole('button', { name: 'Löschen' }).click()
    await bestaetige(page, `Textbaustein ${kennung} löschen?`)
    await expect(zeile).toHaveCount(0)
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })
  test('OVT1 fehlt ohne das Recht', async ({ page, request }) => {
    expect((await request.get(`${D}/muster`)).status()).toBe(403)
    await page.goto('/#/belegvorlagen')
    await expect(page.getByText(/Keine Berechtigung/).first()).toBeVisible()
    await expect(page.locator('#bv-firma')).toHaveCount(0)
  })
})
