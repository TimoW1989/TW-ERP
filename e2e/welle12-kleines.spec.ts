import { expect, mitDatenbank, OHNE_DB, test } from './fixtures'

// Kleine Punkte aus der Nutzung: gesperrter Kunde in KA21, sechs Nachkommastellen in KA01, Demo-Systemverwalter.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/status of 400/] })
  test('KA21: Die Nummer eines gesperrten Kunden nennt den Grund und legt nichts an', async ({ page, request }) => {
    const anzahl = async () => ((await (await request.get('/api/kalkulation/anfragen?suche=100008')).json()) as { treffer: number }).treffer
    const vorher = await anzahl()
    await page.goto('/#/anfrage-anlegen')
    const feld = page.locator('#an-kunde')
    await feld.fill('100008')
    await page.keyboard.press('Tab')
    await expect(page.getByText(/^100008 Demokunde 10001 alt ist gesperrt/)).toBeVisible()
    await expect(feld).toHaveAttribute('aria-invalid', 'true')
    await expect(page.getByText('Nur Text, keinem Partner zugeordnet')).toHaveCount(0)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/durch 100001 .* ersetzt; diesen wählen/).first()).toBeVisible()
    expect(await anzahl()).toBe(vorher)
    await feld.fill('E2E Freitext')
    await expect(feld).not.toHaveAttribute('aria-invalid', 'true')
  })
})

for (const breite of [1280, 1707]) {
  test(`KA01: umgerechneter Materialpreis mit sechs Nachkommastellen ist bei ${breite} px ganz zu lesen`, async ({ page }) => {
    await page.setViewportSize({ width: breite, height: 900 })
    await page.goto('/#/kalkulation')
    await page.getByRole('button', { name: 'Material hinzufügen' }).click()
    await page.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' }).fill('30000001')
    await page.keyboard.press('Tab')
    const preis = page.getByRole('textbox', { name: 'Preis, Material 1' })
    await preis.fill('12,600037')
    await expect(preis).toHaveValue('12,600037')
    expect(await preis.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0)
    await page.getByRole('region', { name: 'Material', exact: true }).screenshot({ path: `test-results/ka01-preis-${breite}.png` })
  })
}

test.describe('als Demo-Systemverwalter', () => {
  test.use({ rolle: 'system' })
  test('SCC4 zeigt nur den Demomandanten und bietet keine Änderung an', async ({ page }) => {
    await page.goto('/#/mandanten')
    await expect(page.getByText('Nur ansehen.')).toBeVisible()
    await expect(page.getByRole('row', { name: /^900 / })).toBeVisible()
    await expect(page.getByRole('button', { name: /Umbenennen|Sperren|Mandant anlegen/ })).toHaveCount(0)
  })
})
