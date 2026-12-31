import { bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test } from './fixtures'

// Belegvorlagen (OVT1) und Firmendaten (OX02) auf den Demodaten des Mandanten 900: Jeder Test stellt den Stand danach wieder her.
// Beide in einer Datei und nacheinander, weil jede Änderung hier auch den Muster-Beleg der anderen ändert.
test.describe.configure({ mode: 'default' })
const D = '/api/druck'
type Firma = { daten: Record<string, unknown> & { sitz: string }; version: number }
type Bank = { id: string; iban: string; bank: string; standard: boolean; version: number }

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('mit abgelehnten Eingaben', () => {
  test.use({ expectedConsoleErrors: [/status of 400/] })

  test('OVT1: Briefkopf sichern, Muster zeigt ihn; falsche Logodatei wird mit Grund abgelehnt', async ({ page, request }) => {
    type Kopf = { kopfzeilen: string; version: number }
    const muster = async () => (await request.get(`${D}/muster`)).body()
    const vorher = (await (await request.get(`${D}/briefkopf`)).json()) as Kopf
    const altes = await muster()
    expect(altes.subarray(0, 5).toString()).toBe('%PDF-')
    try {
      await page.goto('/#/')
      await tcodeFeld(page).fill('/nOVT1')
      await tcodeFeld(page).press('Enter')
      const zeilen = page.locator('#bv-kopfzeilen')
      await expect(zeilen).toHaveValue(vorher.kopfzeilen)
      await zeilen.fill('Prüfwerk Süd (erfunden)')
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
      await page.locator('#bv-zusatz').fill('1\n2\n3\n4\n5\n6\n7')
      await page.getByRole('button', { name: /^Briefkopf sichern/ }).click()
      await expect(page.locator('#bv-zusatz-msg')).toContainText('Höchstens 6 Zeilen')
      await expect(page.locator('#bv-zusatz')).toBeFocused()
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
    await expect(page.locator('#bv-zusatz')).toHaveCount(0)
  })
})

test.describe('Firmendaten mit abgelehnten Eingaben', () => {
  test.use({ expectedConsoleErrors: [/status of 400/] })

  test('OX02: fehlende Pflichtangabe steht in der Prüfliste, führt zum Feld und ist nach dem Sichern erledigt', async ({ page, request }) => {
    const vorher = (await (await request.get(`${D}/firma`)).json()) as Firma
    try {
      expect((await request.put(`${D}/firma`, { data: { daten: { ...vorher.daten, sitz: null }, version: vorher.version } })).status()).toBe(200)
      await page.goto('/#/')
      await tcodeFeld(page).fill('/nOX02')
      await tcodeFeld(page).press('Enter')
      await expect(page.getByText(/^1 Pflichtangabe fehlt/)).toBeVisible()
      await page.getByRole('button', { name: 'Zum Feld: Sitz' }).click()
      await expect(page.locator('#fd-sitz')).toBeFocused()
      await page.keyboard.type(vorher.daten.sitz)

      // Zahlendreher in der USt-IdNr.: Meldung am Feld, nichts gesichert.
      const ust = page.locator('#fd-ustIdNr')
      const richtig = await ust.inputValue()
      await ust.fill('DE000000030')
      await page.keyboard.press('Control+s')
      // Der ganze Satz: „Prüfziffer“ steht schon im Hinweis am Feld. Mit der Meldung ist das Sichern beendet, vorher zählt Strg+S nicht.
      await expect(page.locator('#fd-ustIdNr-msg')).toContainText('Die Prüfziffer der USt-IdNr. stimmt nicht.')
      await expect(page.getByText('Nicht gesichert.')).toBeVisible()
      await expect(ust).toBeFocused()
      await ust.fill(richtig)
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Firmendaten gesichert.')).toBeVisible()
      await expect(page.getByText('Alle Pflichtangaben der Firma sind da.')).toBeVisible()
    } finally {
      const jetzt = (await (await request.get(`${D}/firma`)).json()) as Firma
      expect((await request.put(`${D}/firma`, { data: { daten: vorher.daten, version: jetzt.version } })).status()).toBe(200)
    }
  })

  test('OX02: Bankverbindung anlegen, falsche Prüfziffer fällt auf, Ändern zeigt alt und neu', async ({ page, request }) => {
    const bank = `E2E-Bank ${Date.now().toString(36)}`
    try {
      await page.goto('/#/firmendaten')
      await page.getByRole('button', { name: 'Bankverbindung hinzufügen' }).click()
      const dialog = page.getByRole('dialog', { name: 'Bankverbindung hinzufügen' })
      await expect(dialog.getByLabel('IBAN')).toBeFocused()
      await page.keyboard.type('DE78 0000 0000 0000 0000 02')
      await page.locator('#bk-bank').fill(bank)
      await dialog.getByRole('button', { name: 'Sichern' }).click()
      await expect(page.locator('#bk-iban-msg')).toContainText('Die Prüfziffer der IBAN stimmt nicht.')
      await page.locator('#bk-iban').fill('DE79 0000 0000 0000 0000 02')
      await dialog.getByRole('button', { name: 'Sichern' }).click()
      await expect(page.getByText(`Bankverbindung ${bank} gesichert.`)).toBeVisible()

      const zeile = page.getByRole('row', { name: new RegExp(bank) }).first()
      await zeile.getByRole('button', { name: 'ändern' }).click()
      await page.locator('#bk-iban').fill('DE52000000000000000003')
      await page.getByRole('dialog', { name: `Bankverbindung ${bank} ändern` }).getByRole('button', { name: 'Sichern' }).click()
      await expect(page.getByText('IBAN: DE79 0000 0000 0000 0000 02 → DE52 0000 0000 0000 0000 03')).toBeVisible()
      await bestaetige(page, `Bankverbindung ${bank} ändern?`, 'Ändern')
      // Bleibt auf der Seite stehen, auch nach dem Neuladen.
      await page.reload()
      await expect(page.getByText(new RegExp(`Bankverbindung geändert: ${bank}`))).toBeVisible()
      await zeile.getByRole('button', { name: 'löschen' }).click()
      await bestaetige(page, `Bankverbindung ${bank} löschen?`)
      await expect(page.getByText(`Bankverbindung ${bank} gelöscht.`)).toBeVisible()
    } finally {
      for (const b of (await (await request.get(`${D}/bankverbindungen`)).json()) as Bank[]) {
        if (b.bank === bank) await request.delete(`${D}/bankverbindungen/${b.id}?version=${b.version}`)
      }
    }
  })
})

test('Belege des Demomandanten sind Demobelege, das Sprungziel einer Fehlermeldung setzt den Fokus', async ({ page, request }) => {
  const antwort = await request.get(`${D}/muster?belegart=Rechnung`)
  expect(antwort.headers()['content-disposition']).toContain('DEMOBELEG_Rechnung_')
  await page.goto('/#/t/OX02?feld=registergericht')
  await expect(page.locator('#fd-registergericht')).toBeFocused()
})

test.describe('Firmendaten als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })
  test('OX02 fehlt ohne das Recht', async ({ page, request }) => {
    expect((await request.get(`${D}/bankverbindungen`)).status()).toBe(403)
    await page.goto('/#/firmendaten')
    await expect(page.getByText(/Keine Berechtigung/).first()).toBeVisible()
    await expect(page.locator('#fd-firma')).toHaveCount(0)
  })
})
