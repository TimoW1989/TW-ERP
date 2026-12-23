import type { APIRequestContext } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, tcodeFeld, test, testnummer, waehle, bestaetige, listenzeilen } from './fixtures'

// Chargen (Kern-Datenmodell Paket B1): MSC1–MSC3 und MB56 auf der Demokette des Mandanten 900
// (Neuware + Mahlgut → Pressung 20 % → Platten → Zuschnitte; Rundstahl C45 mit 3.1 → Fertigungslos).
const C = '/api/material/chargen'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function chargeLoeschen(request: APIRequestContext, nummer: string) {
  const [c] = await listenzeilen<{ id: string }>(request, `${C}?nummer=${encodeURIComponent(nummer)}`)
  if (c) await request.delete(`${C}/${c.id}`)
}

test.describe('Chargen', () => {
  test('MSC3 Zuschnitt: Masse aus Maß, 20 % Regenerat mit Rechenweg, Sperre für Abnehmer ohne Regenerat', async ({ page }) => {
    await page.goto('/#/')
    await tcodeFeld(page).fill('/nMSC3 26-000006')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/charge-anzeigen\/26-000006$/)
    await expect(page.getByRole('heading', { level: 1, name: 'Charge 26-000006' })).toBeVisible()
    await expect(page.getByLabel('Rechenweg Masse')).toContainText('500 × 300 × 20 mm × 0,93 g/cm³')
    await expect(page.getByLabel('Rechenweg Regeneratanteil')).toContainText('= 20 %')
    await expect(page.getByRole('button', { name: /^Sichern/ })).toHaveCount(0)
    await page.getByRole('button', { name: 'Für Abnehmer ohne Regenerat prüfen' }).click()
    await expect(page.getByText('Gesperrt für Abnehmer ohne Regenerat.')).toBeVisible()
    await expect(page.getByText(/enthält 20\s%\sRegenerat aus 26-000002/)).toBeVisible()
    // Geerbtes 2.2-Werkszeugnis des Granulats.
    await expect(page.getByRole('list', { name: 'Zeugnisse der Vorfahren' })).toContainText('WZ-G-4711')
  })

  test('MB56: rückwärts bis Granulat und Mahlgut, vorwärts bis zur zweiten Pressung über das Reststück', async ({ page }) => {
    await page.goto('/#/verwendung/26-000006')
    const rueck = page.getByRole('table', { name: 'Rückwärts: woraus?' })
    for (const nr of ['26-000004', '26-000003', '26-000001', '26-000002']) await expect(rueck.getByRole('link', { name: nr, exact: true })).toBeVisible()
    await expect(page.getByText('Regeneratquellen:')).toContainText('26-000002')
    await page.getByLabel('Charge', { exact: true }).fill('26-000001')
    await page.getByRole('button', { name: 'Verfolgen' }).click()
    await expect(page).toHaveURL(/#\/verwendung\/26-000001$/)
    const vor = page.getByRole('table', { name: 'Vorwärts: wohin?' })
    await expect(vor.getByRole('link', { name: '26-000010', exact: true }).first()).toBeVisible()
    await expect(vor.getByRole('row', { name: /26-000005/ }).first()).toContainText('Gesperrt')
  })

  test('Fertigungslos zeigt das 3.1-Zeugnis der Rundstahl-Charge', async ({ page }) => {
    await page.goto('/#/charge-anzeigen/26-000014')
    const geerbt = page.getByRole('list', { name: 'Zeugnisse der Vorfahren' })
    await expect(geerbt).toContainText('3.1 Abnahmeprüfzeugnis')
    await expect(geerbt).toContainText('26-000013')
    await expect(page.getByRole('table', { name: 'Eltern-Chargen mit verwendeter Teilmenge' })).toBeVisible()
  })
})

test.describe('Chargen als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('MSC1 aus dem Granulat: reine Pressung 0 %, dann löschen', async ({ page, request }, info) => {
    const nr = testnummer(info)
    await chargeLoeschen(request, nr)
    await page.goto('/#/charge-anlegen/26-000001')
    await expect(page.getByLabel('Eltern-Charge 1', { exact: true })).toHaveValue('26-000001')
    await page.getByLabel('Chargennummer').fill(nr)
    await page.locator('#msc-artikel').fill('30000001')
    await waehle(page.locator('#msc-stufe'), 'Pressung')
    await page.locator('#msc-menge').fill('1')
    await waehle(page.locator('#msc-einheit'), 'STK')
    await page.getByLabel('Menge 1', { exact: true }).fill('70,9125')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('heading', { level: 1, name: `Charge ${nr}` })).toBeVisible()
    await expect(page.getByLabel('Rechenweg Regeneratanteil')).toContainText('= 0 %')
    // MSC1 meldet den Erfolg, obwohl die Adresse auf die neue Charge wechselt.
    await expect(page.getByRole('status').filter({ hasText: `Charge ${nr} angelegt.` })).toBeVisible()
    await page.getByRole('button', { name: 'Löschen' }).click()
    await bestaetige(page, `Charge ${nr} löschen?`)
    await expect(page).toHaveURL(/#\/chargen$/)
  })

  test.describe('abgewiesen', () => {
    test.use({ expectedConsoleErrors: [/status of 400/] })

    test('Neuware (Sorte REIN) nimmt keine Charge mit Regenerat an: Klartext am Bezug', async ({ page, request }, info) => {
      const nr = testnummer(info)
      await chargeLoeschen(request, nr)
      await page.goto('/#/charge-anlegen/26-000009')
      // Erst nach dem Übernehmen aus der Eltern-Charge tippen, sonst überschreibt das Laden die Eingaben.
      await expect(page.getByText('Aus Charge 26-000009.')).toBeVisible()
      await page.getByLabel('Chargennummer').fill(nr)
      await page.locator('#msc-artikel').fill('30000001')
      await page.locator('#msc-menge').fill('1')
      await waehle(page.locator('#msc-einheit'), 'KG')
      await page.getByLabel('Menge 1', { exact: true }).fill('1')
      await waehle(page.getByLabel('Einheit 1', { exact: true }), 'KG')
      await page.getByRole('button', { name: /^Sichern/ }).click()
      await expect(page.getByRole('alert').filter({ hasText: 'ist Neuware' }).first()).toBeVisible()
      await chargeLoeschen(request, nr)
    })
  })
})

test.describe('Rest und Überverbrauch', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('Folgecharge schlägt den Rest vor, Überverbrauch nur mit Grund, Hinweis bei schwererer Charge', async ({ page, request }, info) => {
    const quelle = testnummer(info)
    const kind = `${quelle}K`
    await chargeLoeschen(request, kind)
    const neu = await request.post(C, { data: { nummer: quelle, artikel: '20000001', stufe: 'Zukauf', menge: 12, einheit: 'M', schmelze: 'E2E' } })
    expect(neu.status()).toBe(201)
    try {
      const erste = await request.post(C, { data: { nummer: `${quelle}V`, artikel: '50000002', stufe: 'Fertigungslos', menge: 20, einheit: 'STK', eltern: [{ charge: quelle, art: 'Einsatz', menge: 4.5, einheit: 'M' }] } })
      expect(erste.status()).toBe(201)
      await page.goto('/#/chargen')
      await expect(page.getByRole('row', { name: new RegExp(`^${quelle} `) })).toContainText('7,5 m (73,985 kg)')
      await page.goto(`/#/chargen/${quelle}`)
      await expect(page.getByRole('group', { name: 'Nicht verwendet' })).toContainText('7,5')
      await expect(page.getByText(/Nicht verwendet: 7,5\sm .*kein Lagerbestand/)).toBeVisible()
      await page.getByRole('button', { name: 'Folgecharge anlegen' }).click()
      await expect(page.getByLabel('Menge 1', { exact: true })).toHaveValue('7,5')
      await expect(page.getByText(/Noch nicht verwendet: 7,5\sm/)).toBeVisible()

      await page.getByLabel('Chargennummer').fill(kind)
      await page.locator('#msc-artikel').fill('50000002')
      await waehle(page.locator('#msc-stufe'), 'Fertigungslos')
      await page.locator('#msc-menge').fill('100')
      await waehle(page.locator('#msc-einheit'), 'STK')
      // 100 × 1,05 kg = 105 kg aus 73,98 kg: Hinweis schon vor dem Sichern, kein Verbot.
      await expect(page.getByText(/mit 105 kg schwerer als die eingesetzte Menge/)).toBeVisible()
      await expect(page.getByLabel('Grund für den Überverbrauch 1')).toHaveCount(0)

      await page.getByLabel('Menge 1', { exact: true }).fill('8')
      const grund = page.getByLabel('Grund für den Überverbrauch 1')
      await expect(grund).toBeVisible()
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('alert').filter({ hasText: /noch nicht verwendet; 78,917 kg sind 4,932 kg zu viel/ }).first()).toBeVisible()
      await grund.fill('Stange länger als berechnet')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('heading', { level: 1, name: `Charge ${kind}` })).toBeVisible()
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Stange länger als berechnet')
      await expect(page.getByText(/schwerer als die eingesetzte Menge/)).toBeVisible()

      await page.goto(`/#/chargen/${quelle}`)
      await expect(page.getByText('Charge überbucht.')).toBeVisible()
      await expect(page.getByRole('table', { name: 'Kind-Chargen' })).toContainText('Überverbrauch: Stange länger als berechnet')
    } finally {
      for (const nr of [kind, `${quelle}V`, quelle]) await chargeLoeschen(request, nr)
    }
  })
})

test.describe('Chargen nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('Liste und Anzeige ja, anlegen nein', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('region', { name: 'Material' }).getByRole('button', { name: /Chargen.*MSC3/ })).toBeVisible()
    await page.goto('/#/charge-anzeigen')
    await expect(page.getByRole('button', { name: 'Charge anlegen' })).toHaveCount(0)
    await page.getByRole('link', { name: '26-000010', exact: true }).click()
    await expect(page.getByLabel('Rechenweg Regeneratanteil')).toContainText('= 30 %')
    await expect(page.getByLabel('Chargennummer')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Zeugnis hinzufügen' })).toHaveCount(0)
    await page.goto('/#/charge-anlegen')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
  })
})
