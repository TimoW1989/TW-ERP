import { expect, mitDatenbank, OHNE_DB, test } from './fixtures'

// Eine Regel für alle Zahlenfelder: Der Punkt trennt nur Tausender. Alles andere wird am Feld gemeldet und nicht umgedeutet.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test('Dezimalpunkt: Meldung am Feld, Eingabe bleibt stehen, gesichert wird nichts', async ({ page }) => {
  await page.goto('/#/werkstoff-anlegen')
  await page.getByRole('textbox', { name: 'Dichte' }).fill('0.016')
  let gesendet = 0
  page.on('request', (r) => { if (r.method() === 'POST' && r.url().includes('/werkstoffe')) gesendet++ })
  await page.keyboard.press('Control+s')
  await expect(page.locator('.tw-field-error').filter({ hasText: 'Dichte' })).toContainText('Bitte Komma verwenden: 0,016.')
  await expect(page.getByRole('textbox', { name: 'Dichte' })).toHaveValue('0.016')
  expect(gesendet).toBe(0)
})

test('Tausender: 1500 und 1.500 stehen nach dem Verlassen als 1.500 da', async ({ page }) => {
  await page.goto('/#/kalkulation')
  const los = page.locator('#losgroesse')
  for (const text of ['1500', '1.500']) {
    await los.fill(text)
    await los.press('Tab')
    await expect(los).toHaveValue('1.500')
  }
  await los.fill('0.125')
  await los.press('Tab')
  await expect(los).toHaveValue('0.125')
  await page.keyboard.press('Control+s')
  await expect(page.getByText('Losgröße: Bitte Komma verwenden: 0,125.').first()).toBeVisible()
})
