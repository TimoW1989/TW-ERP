import type { Page } from '@playwright/test'
import { alsAdmin, bestaetige, expect, KA, kalkulationLoeschen, materialpreis, mitDatenbank, OHNE_DB, ohneArtikel, tcodeFeld, test, testnummer, waehle } from './fixtures'
import { altwerte } from './preise-ansichten'

// Materialpreise (VK16) und was die Kalkulation daraus macht. Jeder Test hat seinen eigenen Werkstoff.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const TAG = /\d\d\.\d\d\.\d{4}/
const tag = (tage: number) => { const d = new Date(); d.setDate(d.getDate() + tage); return d.toLocaleDateString('sv-SE') }
const liste = (p: Page) => p.getByRole('table', { name: 'Materialpreise', exact: true })

async function werkstoff(kennung: string): Promise<{ nummer: string; weg: () => Promise<void> }> {
  const nummer = `MP${kennung}`.toUpperCase()
  const id = await alsAdmin(async (a) => {
    const r = await a.post('/api/material/werkstoffe', { data: { nummer, bezeichnung: `E2E Kunststoff ${nummer}`, art: 'Kunststoff', dichteGcm3: 0.93 } })
    expect(r.status(), await r.text()).toBe(201)
    return ((await r.json()) as { id: string }).id
  })
  return { nummer, weg: () => alsAdmin(async (a) => { await materialpreis(a, nummer, null); await a.delete(`/api/material/werkstoffe/${id}`) }) }
}

for (const rolle of ['kalkulator', 'admin'] as const) {
  test.describe(rolle, () => {
    test.use({ rolle })

    test('VK16: Preis je m² anlegen, nächsten Preis ab später, berichtigen, Verlauf, löschen', async ({ page }, info) => {
      const w = await werkstoff(testnummer(info))
      try {
        await page.goto('/')
        await tcodeFeld(page).fill('VK16')
        await tcodeFeld(page).press('Enter')
        await expect(page.getByRole('heading', { level: 1, name: 'Materialpreise' })).toBeVisible()
        await page.getByRole('button', { name: 'Materialpreis anlegen' }).click()
        let d = page.getByRole('dialog', { name: 'Neuer Materialpreis' })
        await d.getByRole('button', { name: 'Sichern' }).click()
        await expect(d.getByText('Den Werkstoff wählen.')).toBeVisible()
        await expect(d.getByRole('combobox', { name: /^Werkstoff/ })).toBeFocused()
        await waehle(d.getByRole('combobox', { name: /^Werkstoff/ }), w.nummer)
        await waehle(d.getByRole('combobox', { name: 'Form' }), 'Platte')
        await d.getByLabel('Dicke von mm').fill('15')
        await d.getByLabel('Dicke bis mm').fill('25')
        await waehle(d.getByRole('combobox', { name: 'Einheit' }), 'M2')
        await d.getByLabel('Preis in €').fill('186')
        await d.getByLabel('Bemerkung').fill('Rahmen 2027')
        await page.keyboard.press('Enter')
        await expect(page.getByText('Materialpreis gesichert.')).toBeVisible()
        await page.getByRole('searchbox', { name: 'Suche' }).fill(w.nummer)
        await expect(liste(page).locator('tbody tr')).toHaveCount(1)
        await expect(liste(page).locator('tbody tr')).toContainText(/Platte, 15–25\smm.*186,00\s€ je m².*offen.*gültig.*Rahmen 2027/)

        await page.getByRole('button', { name: /^Neuer Preis/ }).click()
        d = page.getByRole('dialog', { name: 'Neuer Materialpreis' })
        await expect(d.getByLabel('Preis in €')).toBeFocused()
        await d.getByLabel('Preis in €').fill('190,5')
        await d.getByLabel('Gültig ab').fill(tag(5))
        await d.getByRole('button', { name: 'Sichern' }).click()
        await expect(liste(page).locator('tbody tr')).toHaveCount(2)
        await expect(liste(page).getByRole('row', { name: /190,50/ })).toContainText('gilt ab später')

        await liste(page).getByRole('row', { name: /186,00/ }).getByRole('button', { name: /^Berichtigen/ }).click()
        d = page.getByRole('dialog', { name: 'Materialpreis berichtigen' })
        await expect(d.getByLabel('Preis in €')).toHaveValue('186,00')
        await d.getByLabel('Preis in €').fill('187')
        await d.getByRole('button', { name: 'Sichern' }).click()
        const zeile = liste(page).getByRole('row', { name: /187,00/ })
        await zeile.getByRole('button', { name: /^Verlauf/ }).click()
        await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText(/GeändertPreis186187/)

        await zeile.getByRole('button', { name: /^Löschen/ }).click()
        await bestaetige(page, 'Materialpreis löschen?')
        await expect(page.getByText('Materialpreis gelöscht.')).toBeVisible()
        await expect(liste(page).locator('tbody tr')).toHaveCount(1)
      } finally {
        await w.weg()
      }
    })

    test('Kalkulation: Preis kommt mit Einheit und Herkunft, Änderung wird übernommen, Ablauf gemeldet', async ({ page, request }, info) => {
      const w = await werkstoff(testnummer(info))
      let nummer: number | null = null
      try {
        const neu = async (data: object) => { const r = await request.post('/api/preise/einsatz', { data: { werkstoff: w.nummer, form: 'Platte', einheit: 'M2', ...data } }); expect(r.status(), await r.text()).toBe(201) }
        await neu({ preis: 186, gueltigAb: tag(-10) })
        await page.goto('/#/kalkulation')
        await ohneArtikel(page)
        await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill('E2E Materialpreis')
        await page.getByRole('textbox', { name: 'Losgröße' }).fill('50')
        await page.getByRole('button', { name: 'Material hinzufügen' }).click()
        await page.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' }).fill(w.nummer)
        await page.keyboard.press('Tab')
        const preis = page.getByRole('textbox', { name: 'Preis, Material 1' })
        const einheit = page.getByRole('combobox', { name: 'Preis je, Material 1' })
        const bedarf = page.getByLabel('Bedarf, Material 1', { exact: true })
        await expect(preis).toHaveValue('186,00')
        await expect(einheit).toHaveText('€/m²')
        await expect(bedarf).toContainText(new RegExp(`Materialpreis ${w.nummer}, Platte ab ${TAG.source}, Stichtag ${TAG.source}`))
        await page.getByRole('textbox', { name: 'Zuschnitt L, Material 1' }).fill('520')
        await page.getByRole('textbox', { name: 'Zuschnitt B, Material 1' }).fill('180')
        await page.getByRole('textbox', { name: 'Dicke d, Material 1' }).fill('20')
        await page.getByRole('textbox', { name: 'Teile je Zuschnitt, Material 1' }).fill('4')
        await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('3301')
        await page.keyboard.press('Tab')
        await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('2')
        // 13 Zuschnitte × 0,0936 m² × 186 € = 226,32 €; je kg sind das 10,00 €.
        const kosten = page.getByRole('region', { name: 'Material', exact: true }).locator('tbody tr').first()
        await expect(kosten).toContainText('226,32')
        await waehle(einheit, 'KG')
        await expect(preis).toHaveValue('10,00')
        await expect(kosten).toContainText('226,32')
        await page.keyboard.press('Control+s')
        await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
        nummer = Number(/\/(\d+)$/.exec(page.url())?.[1])

        // Seit heute teurer: Der Entwurf rechnet weiter mit dem gesicherten Preis, bis jemand übernimmt.
        await neu({ preis: 204.6, gueltigAb: tag(0) })
        await page.reload()
        const hinweis = page.getByText('Materialpreis hat sich geändert.')
        await expect(hinweis).toBeVisible()
        await expect(preis).toHaveValue('10,00')
        await expect(page.getByText(/10,00 → 11,00 €\/kg/)).toBeVisible()
        await page.getByRole('button', { name: 'Neuen Preis übernehmen' }).click()
        await expect(preis).toHaveValue('11,00')
        await expect(hinweis).toHaveCount(0)
        await page.keyboard.press('Control+s')
        await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()

        // Kein Preis mehr: gemeldet, nicht mit 0 gerechnet.
        await materialpreis(request, w.nummer, null)
        await page.reload()
        await expect(page.getByText('Kein gültiger Materialpreis.')).toBeVisible()
        await expect(page.getByText(/Gerechnet ist mit dem bisherigen Preis/)).toBeVisible()
        await expect(preis).toHaveValue('11,00')
      } finally {
        if (nummer) await kalkulationLoeschen(request, nummer)
        await w.weg()
      }
    })

    test('VK16: bisherige Richtpreise ansehen, übernehmen, zurücknehmen', async ({ page }) => {
      await altwerte(page)
      await page.goto('/#/materialpreise')
      const karte = page.getByRole('region', { name: 'Bisherige Richtpreise übernehmen' })
      await expect(karte.locator('tbody tr')).toHaveCount(3)
      await expect(karte).toContainText('Ein Werkstoff steht nicht mehr im Stamm')
      await expect(page.getByRole('button', { name: 'Materialpreis anlegen' })).toHaveCount(0)
      await karte.getByRole('button', { name: '3 Preise übernehmen' }).click()
      await expect(page.getByText('3 Richtpreise übernommen.')).toBeVisible()
      await expect(page.getByRole('button', { name: 'Materialpreis anlegen' })).toBeVisible()
      await page.getByRole('button', { name: 'Übernahme zurücknehmen' }).click()
      await bestaetige(page, 'Übernahme zurücknehmen?', 'Zurücknehmen')
      await expect(karte).toBeVisible()
    })
  })
}

test.describe('ohne Kostenrecht', () => {
  test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/403/] })
  test('Vertrieb findet keinen Materialpreis: keine Seite, kein Wert in der Schnittstelle', async ({ page, request }) => {
    await page.goto('/#/materialpreise')
    await expect(page.getByText(/Keine Berechtigung/).first()).toBeVisible()
    for (const pfad of ['/api/preise/einsatz', '/api/preise/einsatz/uebernahme', `${KA}/richtpreise`]) expect((await request.get(pfad)).status(), pfad).toBe(403)
    const frage = { positionen: [{ bezeichnung: 'x', werkstoff: 'PE1000', einheit: 'KG' }], eigeneEinheit: false }
    expect((await request.post(`${KA}/materialpreise`, { data: frage })).status()).toBe(403)
  })
})
