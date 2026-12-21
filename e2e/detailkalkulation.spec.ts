import { demoWelle, expect, kalkulationLoeschen, mitDatenbank, OHNE_DB, openDetail, openKalkulation, openKalkulationBearbeiten, test } from './fixtures'

// Detailkalkulation im Arbeitsgang (KA02, F6): öffnen, Element hinzufügen, te ändert sich live, übernehmen, sichern, wieder öffnen.

const te = (dialog: import('@playwright/test').Locator) => dialog.getByRole('group', { name: 'te je Stück' })

test.describe('ohne Datenbank', () => {
  // Die Bausteinbibliothek braucht die Datenbank; ohne antwortet sie 503 (der Dialog zeigt einen Hinweis).
  test.use({ expectedConsoleErrors: [/503/] })

  test('Detail an einem neuen Arbeitsgang: Pflicht Werkstückwechsel, Absatz live, Übernehmen setzt tr/te', async ({ page }) => {
    await openKalkulation(page)
    const dialog = await openDetail(page, '0010')
    // Neue Detailkalkulation: Werkstückwechsel fehlt → Fehler, Übernehmen gesperrt
    await expect(dialog.getByText(/Werkstückwechsel je Stück fehlt/).first()).toBeVisible()
    await expect(dialog.getByRole('button', { name: /tr\/te übernehmen/ })).toBeDisabled()
    await dialog.getByRole('textbox', { name: 'Werkstückwechsel je Stück' }).fill('20')
    await dialog.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('40')
    await dialog.getByLabel('Element hinzufügen').selectOption('laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('30')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    // th 0,3488 + tn 0,1 + 20 s → te (0,7821) · 1,1 = 0,86 min; tr = 30 + 5 = 35
    await expect(te(dialog)).toContainText('0,86')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('100')
    await expect(te(dialog)).not.toContainText('0,86')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    await expect(te(dialog)).toContainText('0,86')
    await page.keyboard.press('Control+Enter')
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('0,86')
    await expect(page.getByRole('textbox', { name: 'Rüstzeit 0010' })).toHaveValue('35')
    await expect(page.getByText('aus Detail')).toBeVisible()
    await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('1')
    await expect(page.getByText('übersteuert', { exact: true }).first()).toBeVisible()
  })

  test('Tastatur: F6 öffnet, Einfg wählt den Elementtyp, Esc bricht ohne Änderung ab', async ({ page }) => {
    await openKalkulation(page)
    await page.getByRole('textbox', { name: 'Stückzeit 0020' }).focus()
    await page.keyboard.press('F6')
    const dialog = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0020/ })
    await expect(dialog).toBeVisible()
    await page.keyboard.press('Insert')
    await expect(dialog.getByLabel('Element hinzufügen')).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
    await expect(page.getByText('aus Detail')).toHaveCount(0)
  })
})

test('Demo-Welle: Detail öffnen, Absatz ergänzen, sichern, wieder öffnen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  // Eigene Kopie der Welle, damit parallele Tests und die Demo unberührt bleiben
  const nummerDemo = await demoWelle(request)
  const demo = (await (await request.get(`/api/kalkulation?nummer=${nummerDemo}`)).json()) as { id: string }[]
  const auftrag = ((await (await request.get(`/api/kalkulation/${demo[0]?.id}`)).json()) as { auftrag: Record<string, unknown> }).auftrag
  const kopie = await request.post('/api/kalkulation', { data: { ...auftrag, bezeichnung: `Welle E2E ${Date.now()}` } })
  expect(kopie.status()).toBe(201)
  const nummer = ((await kopie.json()) as { nummer: number }).nummer
  try {
    await openKalkulationBearbeiten(page, nummer)
    await expect(page.getByText('aus Detail')).toBeVisible()
    const dialog = await openDetail(page, '0010')
    await expect(te(dialog)).toContainText('2,53')
    await expect(dialog.getByRole('button', { name: /^LD Absatz Ø35/ })).toBeVisible()
    await dialog.getByRole('button', { name: /^LD Absatz Ø35/ }).click()
    await dialog.getByLabel('Element hinzufügen').selectOption('laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Bezeichnung' }).fill('Absatz Ø32')
    await dialog.getByRole('textbox', { name: 'Ø von' }).fill('35')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('32')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('30')
    await expect(te(dialog)).not.toContainText('2,53')
    const neu = (await te(dialog).textContent())?.replace(/[^\d,]/g, '') ?? ''
    await dialog.getByRole('button', { name: /tr\/te übernehmen/ }).click()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue(neu)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/gesichert/i).first()).toBeVisible()
    await page.reload()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue(neu)
    const wieder = await openDetail(page, '0010')
    await expect(wieder.getByRole('button', { name: /^LD Absatz Ø32/ })).toBeVisible()
    await expect(te(wieder)).toContainText(neu)
  } finally {
    await kalkulationLoeschen(request, nummer)
  }
})

test('Schnittwerte (KA11): Richtwerte gekennzeichnet, Filter nach Kunststoff', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/t/KA11')
  await expect(page.getByRole('heading', { level: 1, name: 'Schnittwerte' })).toBeVisible()
  await expect(page.getByText('Richtwerte sind Startwerte.')).toBeVisible()
  await page.getByLabel('Werkstoffgruppe').selectOption('KW')
  await expect(page.getByRole('row', { name: /KW HM Drehen Schruppen 300 0,24 3/ })).toBeVisible()
})
