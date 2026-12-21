import { demoKalkulation, expect, KA, kalkulationLoeschen, mitDatenbank, OHNE_DB, test, testnummer, verkaufspreis } from './fixtures'

// Kalkulationsschema als Daten (KS01–KS03, Konzept Kalkulation-Ausbau Paket 2), Demomandant 900 mit STANDARD 1 und
// FGK-PROVISION 1. Tests legen nur Entwürfe an und löschen sie wieder; aktivierte Versionen prüfen die Datenbanktests.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const KS = `${KA}/schemata`

test.describe('Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('KS01: Entwurf aus dem Vorgabeschema, Probe rechnet live, Zyklus wird am Feld gemeldet', async ({ page, request }, info) => {
    const kennung = `E2E-${testnummer(info)}`
    await page.goto('/#/t/KS01')
    await expect(page.getByRole('heading', { level: 1, name: 'Schema anlegen' })).toBeVisible()
    await expect(page.getByText('Schema ist gültig.')).toBeVisible()
    await expect(page.getByText(/Konsole 3 mm.*25,03\s€ je Stück/).first()).toBeVisible()

    await page.getByLabel('Kennung').fill(kennung.toLowerCase())
    await expect(page.getByLabel('Kennung')).toHaveValue(kennung)
    await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill('E2E höherer Vertrieb')
    await page.getByRole('textbox', { name: 'Satz % Zeile 100' }).fill('9')
    await expect(page.getByText(/Konsole 3 mm.*25,[67]\d\s€ je Stück · mit STANDARD 1 25,03\s€/).first()).toBeVisible()

    // Zyklus: Zeile 20 auf die spätere Zeile 30 bezogen.
    await page.getByRole('textbox', { name: 'Basis Zeile 20' }).fill('30')
    await expect(page.getByRole('textbox', { name: 'Basis Zeile 20' })).toHaveAttribute('aria-invalid', 'true')
    await expect(page.getByRole('note').filter({ hasText: 'Zeile 20: Basis 30 ist keine frühere Zeile (Vorwärtsbezug oder Zyklus).' })).toBeVisible()
    await page.getByRole('textbox', { name: 'Basis Zeile 20' }).fill('10')
    await expect(page.getByText('Schema ist gültig.')).toBeVisible()

    await page.getByRole('button', { name: 'Entwurf anlegen' }).click()
    await expect(page).toHaveURL(/#\/schemata\/[0-9a-f-]{36}$/)
    await expect(page.getByRole('heading', { level: 1, name: `${kennung} 1 E2E höherer Vertrieb` })).toBeVisible()
    await expect(page.getByText('Entwurf', { exact: true }).first()).toBeVisible()
    await expect(page.getByRole('heading', { name: 'Änderungen' })).toBeVisible()

    // In der Kalkulation ist ein Entwurf nicht wählbar.
    const auswahl = (await (await request.get(`${KS}/auswahl`)).json()) as { kennung: string }[]
    expect(auswahl.map((s) => s.kennung)).not.toContain(kennung)

    await page.getByRole('button', { name: 'Löschen' }).click()
    await page.getByRole('button', { name: 'Endgültig löschen' }).click()
    await expect(page).toHaveURL(/#\/schemata$/)
    await expect(page.getByRole('link', { name: kennung })).toHaveCount(0)
  })

  test('KA01 mit Schema FGK-PROVISION: Rechenweg je Schemazeile, Satz übersteuern, Liste zeigt das Schema', async ({ page, request }) => {
    const vorlage = await demoKalkulation(request)
    await page.goto(`/#/kalkulation/vorlage/${vorlage}`)
    await expect(verkaufspreis(page)).toContainText('25,03')
    await page.getByRole('combobox', { name: 'Kalkulationsschema' }).selectOption({ label: 'FGK-PROVISION 1' })
    await expect(verkaufspreis(page)).toContainText('29,62')
    const schema = page.getByRole('table', { name: 'Kalkulationsschema' })
    await expect(page.getByText('Schema FGK-PROVISION 1 · Fertigungsgemeinkosten auf Lohn, Provision')).toBeVisible()
    await expect(schema.getByRole('row', { name: /^42 Fertigungsgemeinkosten/ })).toContainText('60 % von Zeile 41')
    await expect(schema.getByRole('row', { name: /^130 Vertreterprovision/ })).toContainText('5 % im Hundert')

    await page.getByRole('textbox', { name: '130 Vertreterprovision' }).fill('3')
    await expect(page.getByText('übersteuert; Schema 5 %')).toBeVisible()
    await expect(schema.getByRole('row', { name: /^130 Vertreterprovision/ })).toContainText('übersteuert')
    await page.getByRole('button', { name: 'Schemasatz übernehmen' }).click()
    await expect(verkaufspreis(page)).toContainText('29,62')

    await page.getByRole('button', { name: /^Sichern/ }).click()
    await expect(page).toHaveURL(/#\/kalkulationen\/\d+$/)
    const nummer = Number(/#\/kalkulationen\/(\d+)$/.exec(page.url())?.[1])
    try {
      await expect(page.getByLabel('Gesicherter Stand')).toContainText(/mit Schema FGK-PROVISION 1: 29,62\s€ je Stück/)
      await expect(page.getByLabel('Gesicherter Stand')).toContainText('von demo.kalkulator')
      await page.goto('/#/kalkulationen')
      await expect(page.getByRole('row', { name: new RegExp(`^${nummer} `) }).getByRole('cell').nth(2)).toHaveText('FGK-PROVISION 1')
    } finally {
      await kalkulationLoeschen(request, nummer)
    }
  })
})

test.describe('Nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('KS03 zeigt Schemata ohne Anlegen; Entwurf-Aktionen fehlen', async ({ page }) => {
    await page.goto('/#/t/KS03')
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulationsschemata' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Schema anlegen' })).toHaveCount(0)
    await page.getByRole('link', { name: 'STANDARD', exact: true }).click()
    await expect(page.getByRole('heading', { level: 1, name: /^STANDARD 1 / })).toBeVisible()
    await expect(page.getByRole('textbox', { name: 'Bezeichnung Zeile 20' })).toBeDisabled()
    await expect(page.getByRole('button', { name: /^(Sichern|Aktivieren|Neue Version|Löschen)$/ })).toHaveCount(0)
  })
})

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('KS02 ohne Recht: Seite nennt den fehlenden Schlüssel', async ({ page }) => {
    await page.goto('/#/t/KS02')
    await expect(page.getByRole('main').getByRole('alert')).toContainText('kalkulation.schema.sehen')
  })
})
