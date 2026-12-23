import { anfrageLoeschen } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg } from './angebot-ansichten'
import { oeffneBelegangaben } from './belegangaben-ansichten'
import { bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle } from './fixtures'

// Belegangaben: was ein Beleg zu einem Artikel nennt (OMB1) und was das Ausgeben anhält (VA22).
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test('OMB1: Stufe ändern, Muster rechnet mit, sichern und auf die Vorgabe zurücksetzen', async ({ page }) => {
  await page.goto('/#/belegvorlagen')
  await page.getByRole('link', { name: 'Belegangaben' }).click()
  await expect(page.locator('.tw-ob-muster')).toContainText('Zuschnitt')
  await page.goto('/#/')
  await tcodeFeld(page).fill('/nOMB1')
  await tcodeFeld(page).press('Enter')
  await expect(page).toHaveURL(/#\/belegangaben$/)
  // Eine Vorlage, die kein anderer Test braucht.
  await waehle(page.locator('#ob-vorlage'), 'blech')
  const muster = page.locator('.tw-ob-muster')
  await expect(page.getByRole('heading', { name: 'Blech', exact: true })).toBeVisible()
  await expect(muster).toContainText('kg')
  try {
    await waehle(page.getByRole('combobox', { name: 'Gewicht, Angebot', exact: true }), 'Entfaellt')
    await expect(muster).not.toContainText('kg')
    await page.keyboard.press('Control+s')
    await expect(page.getByText('Belegangaben „Blech“ gesichert.')).toBeVisible()
    await page.reload()
    await waehle(page.locator('#ob-vorlage'), 'blech')
    await expect(page.getByRole('combobox', { name: 'Gewicht, Angebot', exact: true })).toContainText('nein')
  } finally {
    await page.getByRole('button', { name: 'Auf Vorgabe zurücksetzen' }).click()
    await bestaetige(page, /auf die Vorgabe zurücksetzen/, 'Zurücksetzen')
  }
  await expect(page.getByRole('button', { name: 'Auf Vorgabe zurücksetzen' })).toBeDisabled()
  await expect(muster).toContainText('kg')
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })
  test('OMB1: sieht die Regeln und ändert nichts', async ({ page }) => {
    await oeffneBelegangaben(page)
    await expect(page.getByRole('button', { name: /Sichern|zurücksetzen/ })).toHaveCount(0)
    await expect(page.getByRole('combobox', { name: /, Angebot$/ })).toHaveCount(0)
  })
})

test('VA22: Fehlender Werkstoff hält das Ausgeben an, die Liste nennt ihn; nachgetragen geht das Angebot hinaus', async ({ page, request }) => {
  const m = await anfrageZumAnbieten(request, `BA${Date.now().toString(36).toUpperCase()}`, 1)
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await page.getByRole('button', { name: 'Angebot anlegen' }).click()
    await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
    await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    await expect(page.getByText(/^Im Beleg: C45/)).toBeVisible()

    await page.getByLabel('Bezeichnung, Position 20').focus()
    await page.keyboard.press('Insert')
    await page.keyboard.type('Bolzen')
    await page.getByLabel('Menge, neue Position 3').fill('5')
    await page.getByLabel('Preis, neue Position 3').fill('2')
    await page.getByLabel('Preis kommt aus (nur intern), neue Position 3').fill('Schätzung')
    await page.getByLabel('Zeichnung, neue Position 3', { exact: true }).fill('FREI-1')
    await page.getByLabel('Index, neue Position 3', { exact: true }).fill('A')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Entwurf .* gesichert\.$/)).toBeVisible()
    await expect(page.getByText(/Werkstoff in Position 30/).first()).toBeVisible()

    await page.getByRole('button', { name: /^Ausgeben/ }).click()
    await expect(page.getByText('Angebot noch nicht vollständig.')).toBeVisible()
    const mehr = page.getByRole('button', { name: 'Mehr Angaben, Position 30' })
    if (await mehr.count()) await mehr.click()
    await page.getByLabel('Werkstoff, Position 30', { exact: true }).fill('S355')
    await page.keyboard.press('Control+Enter')
    await bestaetige(page, /^Angebot \d+\/1 ausgeben\?$/, 'Ausgeben')
    await expect(page.getByText(/^Angebot \d+\/1 ausgegeben\.$/)).toBeVisible()
    if (await mehr.count()) await mehr.click()
    await expect(page.getByText(/^Im Beleg: (Werkstoff laut Zeichnung: )?S355/)).toBeVisible()
  } finally {
    await raeumeAngeboteWeg(request, m.nummer)
    await anfrageLoeschen(request, m.nummer)
  }
})
