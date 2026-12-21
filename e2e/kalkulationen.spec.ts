import type { APIRequestContext, Page } from '@playwright/test'
import {
  arbeitsplatzLoeschen,
  arbeitsplatzPerApi,
  demoKalkulation,
  expect,
  FP,
  KA,
  kalkulationLoeschen,
  mitDatenbank,
  OHNE_DB,
  openKalkulationBearbeiten,
  openLaunchpad,
  tcodeFeld,
  test,
  testnummer,
  verkaufspreis,
} from './fixtures'

// Gespeicherte Kalkulationen (KA01/KA02/KA03) mit Arbeitsplätzen aus dem Stamm, Demomandant 900.
// Tests legen eigene Kalkulationen (und Arbeitsplätze) an und löschen sie wieder.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const nummerAusUrl = (page: Page) => Number(/#\/kalkulationen\/(\d+)$/.exec(page.url())?.[1])
const agTabelle = (page: Page) => page.getByRole('table', { name: 'Arbeitsgänge' })

async function kalkulationPerApi(request: APIRequestContext, bezeichnung: string, arbeitsplatz: string, satz: number) {
  const res = await request.post(KA, {
    data: {
      bezeichnung, losgroesse: 100, materialeinzelkostenJeStueck: 2, materialHinweis: null, sondereinzelkostenFertigungJeLos: 0, fremdleistungen: [],
      arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Kanten', ruestzeitMin: 20, stueckzeitMin: 0.5, stundensatzEuro: satz, arbeitsplatz, satzUebersteuert: false }],
      zuschlaege: { materialgemeinkostenProzent: 8, fremdleistungszuschlagProzent: 10, verwaltungsgemeinkostenProzent: 9, vertriebsgemeinkostenProzent: 6, gewinnProzent: 12, skontoProzent: 2 },
    },
  })
  expect(res.status()).toBe(201)
  return (await res.json()) as { id: string; nummer: number; version: number; auftrag: Record<string, unknown> }
}

test.describe('Kalkulationen', () => {
  test('Kachel KA03 zeigt die Liste; Zeile öffnet die Demo-Kalkulation mit Arbeitsplätzen', async ({ page }) => {
    await openLaunchpad(page)
    await page.getByRole('button', { name: /Kalkulationen anzeigen/ }).click()
    await expect(page).toHaveURL(/#\/kalkulationen$/)
    const liste = page.getByRole('table', { name: 'Kalkulationsliste' })
    await expect(liste.getByRole('columnheader')).toHaveText(['Nummer', 'Bezeichnung', 'Losgröße Stk', 'HK je Stk', 'VK je Stk', 'Geändert am'])
    const demo = liste.getByRole('row', { name: /Konsole 3 mm/ })
    await expect(demo).toContainText('25,03 €')
    await page.getByRole('searchbox', { name: 'Suche' }).fill('konsole')
    await expect(liste.locator('tbody tr')).toHaveCount(1)
    await demo.click()
    await expect(page).toHaveURL(/#\/kalkulationen\/\d+$/)
    await expect(verkaufspreis(page)).toContainText('25,03 €')
    for (const [ag, ap] of [['0010', '3101'], ['0020', '3301'], ['0030', '3201'], ['0040', '4101']]) {
      await expect(page.getByRole('combobox', { name: `Arbeitsplatz ${ag}` })).toHaveValue(ap ?? '')
    }
    await expect(page.getByText('Stammsatz geändert.')).toHaveCount(0)
  })

  test('anlegen mit Arbeitsplatz-Auswahl: Satz vorbelegt, übersteuern, sichern, Liste, öffnen, kopieren', async ({ page, request }, info) => {
    const bezeichnung = `E2E Halter ${testnummer(info)}`
    const angelegt: number[] = []
    try {
      await page.goto('/#/kalkulation')
      await expect(page.getByRole('heading', { level: 1, name: 'Kalkulation anlegen' })).toBeVisible()
      await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill(bezeichnung)
      await page.getByRole('textbox', { name: 'Losgröße' }).fill('200')
      await page.getByRole('textbox', { name: /Materialeinzelkosten/ }).fill('2,10')

      await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('3101')
      await expect(page.getByRole('textbox', { name: 'Satz 0010' })).toHaveValue('145')
      await expect(page.getByRole('textbox', { name: 'Bezeichnung 0010' })).toHaveValue('Laser TruLaser 3030')
      await page.getByRole('textbox', { name: 'Rüstzeit 0010' }).fill('10')
      await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('0,5')

      await page.getByRole('button', { name: 'Arbeitsgang hinzufügen' }).click()
      await page.getByRole('combobox', { name: 'Arbeitsplatz 0020' }).fill('3201')
      await expect(page.getByRole('textbox', { name: 'Satz 0020' })).toHaveValue('95')
      await page.getByRole('textbox', { name: 'Stückzeit 0020' }).fill('0,8')
      await page.getByRole('textbox', { name: 'Satz 0020' }).fill('90')
      await expect(agTabelle(page).getByText(/übersteuert, Stamm 95,00/)).toBeVisible()
      await expect(verkaufspreis(page)).not.toContainText('–')

      await page.keyboard.press('Control+s')
      await expect(page.getByRole('status').filter({ hasText: /Kalkulation \d+ angelegt/ })).toBeVisible()
      await expect(page).toHaveURL(/#\/kalkulationen\/\d+$/)
      const nr = nummerAusUrl(page)
      angelegt.push(nr)
      await expect(page.getByRole('heading', { level: 1, name: `${nr} ${bezeichnung}`, exact: true })).toBeVisible()

      await page.keyboard.press('F3')
      await expect(page).toHaveURL(/#\/kalkulationen$/)
      const zeile = page.getByRole('table', { name: 'Kalkulationsliste' }).getByRole('row', { name: new RegExp(bezeichnung) })
      await expect(zeile).toContainText('200')
      await zeile.click()
      await expect(page.getByRole('textbox', { name: 'Satz 0020' })).toHaveValue('90')
      await expect(page.getByRole('textbox', { name: 'Satz 0010' })).toHaveValue('145')
      await expect(agTabelle(page).getByText(/übersteuert/)).toHaveCount(1)

      await page.getByRole('button', { name: 'Als Vorlage kopieren' }).click()
      await expect(page).toHaveURL(new RegExp(`#/kalkulation/vorlage/${nr}$`))
      await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toHaveValue(`${bezeichnung} (Kopie)`)
      await page.getByRole('button', { name: /^Sichern/ }).click()
      await expect(page).toHaveURL(/#\/kalkulationen\/\d+$/)
      const kopie = nummerAusUrl(page)
      angelegt.push(kopie)
      expect(kopie).toBeGreaterThan(nr)
      await expect(page.getByRole('textbox', { name: 'Satz 0020' })).toHaveValue('90')
    } finally {
      for (const n of angelegt) await kalkulationLoeschen(request, n)
    }
  })

  test('Stammsatz geändert: Hinweis und Übernahme per Knopf; gesperrt warnt', async ({ page, request }, info) => {
    const ap = testnummer(info)
    const platz = await arbeitsplatzPerApi(request, ap)
    const k = await kalkulationPerApi(request, `E2E Abweichung ${ap}`, ap, 0)
    try {
      expect((k.auftrag.arbeitsgaenge as { stundensatzEuro: number }[])[0]?.stundensatzEuro).toBe(95)
      const geaendert = await request.put(`${FP}/arbeitsplaetze/${platz.id}`, { data: { ...platz, lohnstundensatzEuro: 47, gesperrt: true } })
      expect(geaendert.status()).toBe(200)

      await openKalkulationBearbeiten(page, k.nummer)
      await expect(page.getByRole('status').filter({ hasText: 'Stammsatz geändert.' })).toHaveCount(0)
      await expect(page.getByRole('status').filter({ hasText: 'Arbeitsplatz gesperrt.' })).toContainText(`0010 (${ap})`)

      // Freigeben: jetzt zählt die Abweichung 95 → 105.
      const frei = await request.put(`${FP}/arbeitsplaetze/${platz.id}`, { data: { ...platz, lohnstundensatzEuro: 47, gesperrt: false, version: 2 } })
      expect(frei.status()).toBe(200)
      await page.reload()
      const hinweis = page.getByRole('status').filter({ hasText: 'Stammsatz geändert.' })
      await expect(hinweis).toContainText('Arbeitsgang 0010')
      await expect(page.getByRole('textbox', { name: 'Satz 0010' })).toHaveValue('95')
      await hinweis.getByRole('button', { name: 'Stammsätze übernehmen' }).click()
      await expect(page.getByRole('textbox', { name: 'Satz 0010' })).toHaveValue('105')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('status').filter({ hasText: /gesichert/ })).toBeVisible()
      await page.reload()
      await expect(page.getByRole('textbox', { name: 'Satz 0010' })).toHaveValue('105')
      await expect(page.getByRole('status').filter({ hasText: 'Stammsatz geändert.' })).toHaveCount(0)
    } finally {
      await kalkulationLoeschen(request, k.nummer)
      await arbeitsplatzLoeschen(request, ap)
    }
  })

  test('Transaktionscodes und Links: /nKA02 n, #/t/KA03, ?t=KA03', async ({ page, request }) => {
    const nr = await demoKalkulation(request)
    await openLaunchpad(page)
    await tcodeFeld(page).fill(`/nKA02 ${nr}`)
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(new RegExp(`#/kalkulationen/${nr}$`))
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^${nr} Konsole`) })).toBeVisible()

    await page.goto('/#/t/KA03')
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulationen' })).toBeVisible()
    await page.goto('/?t=KA03')
    await expect(page).toHaveURL(/\/#\/kalkulationen$/)
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulationen' })).toBeVisible()
    await page.goto(`/?t=KA02%20${nr}`)
    await expect(page).toHaveURL(new RegExp(`/#/kalkulationen/${nr}$`))
  })
})

test.describe('Kalkulation: Konflikt und Löschen', () => {
  test.use({ expectedConsoleErrors: [/status of 409 \(Conflict\)/] })

  test('gleichzeitige Änderung meldet 409 verständlich; Löschen fragt nach', async ({ page, request }, info) => {
    const k = await kalkulationPerApi(request, `E2E Konflikt ${testnummer(info)}`, '3201', 95)
    try {
      await openKalkulationBearbeiten(page, k.nummer)
      const anderer = await request.put(`${KA}/${k.id}`, { data: { version: k.version, auftrag: { ...k.auftrag, losgroesse: 300 } } })
      expect(anderer.status()).toBe(200)

      await page.getByRole('textbox', { name: 'Losgröße' }).fill('150')
      await page.keyboard.press('Control+s')
      const konflikt = page.getByRole('alert').filter({ hasText: 'Kalkulation wurde inzwischen geändert' })
      await expect(konflikt).toBeVisible()
      await konflikt.getByRole('button', { name: 'Neu laden' }).click()
      await expect(page.getByRole('textbox', { name: 'Losgröße' })).toHaveValue('300')

      await page.getByRole('button', { name: 'Löschen', exact: true }).click()
      const frage = page.getByRole('status').filter({ hasText: `Kalkulation ${k.nummer} löschen?` })
      await frage.getByRole('button', { name: 'Abbrechen' }).click()
      await expect(frage).toHaveCount(0)
      await page.getByRole('button', { name: 'Löschen', exact: true }).click()
      await page.getByRole('button', { name: 'Endgültig löschen' }).click()
      await expect(page).toHaveURL(/#\/kalkulationen$/)
      expect((await (await request.get(`${KA}?nummer=${k.nummer}`)).json()) as unknown[]).toHaveLength(0)
    } finally {
      await kalkulationLoeschen(request, k.nummer)
    }
  })
})
