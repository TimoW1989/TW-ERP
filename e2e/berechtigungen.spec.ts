import { request as playwrightRequest, type APIRequestContext } from '@playwright/test'
import { authDatei } from './anmeldung-zustand'
import { demoWelle, drehkopf, expect, KA, kalkulationLoeschen, mitDatenbank, ohneArtikel, OHNE_DB, openDetail, tcodeFeld, test, verkaufspreis, waehleMenue, KA_ALTE_ZUERST, listenzeilen } from './fixtures'
import { BASE_URL } from '../playwright.shared'

// Oberfläche nach Berechtigung (Paket B): Kacheln, T-Code, Direktaufruf, Feldfilter, nur lesen, Änderungsprotokoll.
// Demobenutzer im Mandanten 900; ohne Datenbank (Gast mit allen Rechten) übersprungen.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

/** Vorbereiten und Aufräumen mit der Administrator-Sitzung, wenn die Rolle des Tests das nicht darf. */
async function alsAdmin<T>(f: (admin: APIRequestContext) => Promise<T>): Promise<T> {
  const admin = await playwrightRequest.newContext({ baseURL: BASE_URL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  try {
    return await f(admin)
  } finally {
    await admin.dispose()
  }
}
const loescheAlsAdmin = (nummer: number) => alsAdmin((admin) => kalkulationLoeschen(admin, nummer))

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('Kacheln, T-Code KA01 und Direktaufruf ohne Recht', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('button', { name: /Kalkulationen anzeigen/ })).toBeVisible()
    await expect(page.getByRole('button', { name: /Kalkulation anlegen/ })).toHaveCount(0)
    await expect(page.getByRole('button', { name: /Rollen\s+Berechtigungen/ })).toHaveCount(0)

    await tcodeFeld(page).fill('KA01')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('#tcode-error')).toContainText('Keine Berechtigung für KA01')
    await expect(page).toHaveURL(/#\/$/)

    await page.goto('/#/kalkulation')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
    await expect(page.getByRole('main').getByRole('alert')).toContainText('kalkulation.kalkulation.anlegen')
  })

  test('Kalkulation: VK sichtbar, keine Sätze und Zuschläge, kein Sichern', async ({ page }) => {
    await page.goto('/#/kalkulationen')
    const liste = page.getByRole('table', { name: 'Kalkulationsliste' })
    await expect(liste.getByRole('columnheader')).toHaveText(['Nummer', 'Bezeichnung', 'Artikel, Index', 'Kunde', 'Status', 'Schema', 'Losgröße Stk', 'Preis', 'PE Stk', 'Positionswert', 'Geändert am'])
    await liste.getByRole('row', { name: /Konsole 3 mm/ }).click()
    await expect(verkaufspreis(page)).toContainText('25,03 €')
    await expect(page.getByText('Nur Anzeige.')).toBeVisible()
    await expect(page.getByRole('button', { name: /^Sichern/ })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: /^\d+ .*(gemeinkosten|Gewinn)/ })).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: 'Kalkulationsschema' })).toHaveValue('STANDARD 1 – Standardschema Zuschlagskalkulation')
    await expect(page.getByRole('heading', { name: 'Kalkulationsschema' })).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: /^(Maschinensatz|Lohnsatz|Rüstlohnsatz|Energie|Verbrauch|Betrag|Preis|Mindestpreis|Transport) / })).toHaveCount(0)
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0010' })).toHaveValue('3101')
    await expect(page.getByText('nicht im Stamm')).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toBeDisabled()
    // Staffel rechnet der Server, ohne Herstellkosten.
    const staffel = page.getByRole('table', { name: 'Staffelpreise' })
    await expect(staffel.getByRole('columnheader')).toHaveText(['Menge Stk', 'Preis je Stk', 'Positionswert'])
    await expect(staffel.locator('tbody tr')).toHaveCount(5)
    await expect(page.getByRole('heading', { name: 'Änderungen' })).toBeVisible()
  })
})

test.describe('Nur lesen', () => {
  test.use({ rolle: 'lesen' })

  test('Arbeitsplatz CR02 schreibgeschützt, ohne Sätze', async ({ page }) => {
    await page.goto('/#/arbeitsplaetze/3101')
    await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toBeDisabled()
    await expect(page.getByRole('button', { name: /^Sichern/ })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Sperren' })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Stundensätze' })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Änderungen' })).toBeVisible()
  })
})

test.describe('Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('Kalkulation mit Detail anlegen: Kosten sichtbar, Zuschläge und Schema gesperrt, kein Löschen', async ({ page, request }) => {
    await page.goto('/#/')
    await page.getByRole('button', { name: /Kalkulation anlegen/ }).click()
    await ohneArtikel(page)
    await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill('E2E AV Drehteil')
    await page.getByRole('textbox', { name: 'Losgröße' }).fill('200')
    await page.getByLabel('Material (Rechenweg)').fill('C45 Ø 40, 1,2 kg × 1,35 €/kg')
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('2101')
    await expect(page.getByRole('textbox', { name: 'Maschinensatz 0010' })).toHaveValue('50')
    await page.getByRole('button', { name: /^Detail\s*Arbeitsgang 0010$/ }).click()
    const detail = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0010/ })
    await drehkopf(detail)
    await detail.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('40')
    await waehleMenue(detail, 'Element hinzufügen', 'laengsdrehen')
    await detail.getByRole('textbox', { name: 'Ø bis' }).fill('38')
    await detail.getByRole('textbox', { name: 'Länge' }).fill('120')
    await detail.getByRole('button', { name: /tr\/te übernehmen/ }).click()
    await expect(detail).toBeHidden()
    await expect(page.getByRole('textbox', { name: '120 Gewinn' })).toBeDisabled()
    await expect(page.getByRole('textbox', { name: '120 Gewinn' })).toHaveValue('12')
    await expect(page.getByRole('table', { name: 'Kalkulationsschema' })).toContainText('Selbstkosten')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/Kalkulation \d+ angelegt\./)).toBeVisible()
    const nummer = Number(/kalkulationen\/(\d+)/.exec(page.url())?.[1])
    try {
      await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
      await expect(page.locator('#ka-schema')).toBeDisabled()
      await page.getByRole('textbox', { name: 'Rüstzeit 0010' }).fill('60')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()
    } finally {
      expect((await request.get(`${KA}?nummer=${nummer}`)).status()).toBe(200)
      await loescheAlsAdmin(nummer)
    }
  })

  test('Vorlage mit übersteuerten Zuschlägen: Meldung statt stillem Wegfall', async ({ page }) => {
    const nummer = await alsAdmin(async (admin) => {
      const demo = (await listenzeilen<{ id: string; bezeichnung: string }>(admin, KA_ALTE_ZUERST)).find((k) => k.bezeichnung.startsWith('Konsole 3 mm'))
      const { auftrag } = (await (await admin.get(`${KA}/${demo?.id}`)).json()) as { auftrag: Record<string, unknown> }
      const res = await admin.post(KA, { data: { ...auftrag, bezeichnung: 'E2E Gewinn 9', saetze: [{ zeile: '120', wert: 9 }] } })
      expect(res.status()).toBe(201)
      return ((await res.json()) as { nummer: number }).nummer
    })
    try {
      await page.goto(`/#/kalkulationen/${nummer}`)
      await expect(page.getByRole('textbox', { name: '120 Gewinn' })).toHaveValue('9')
      await page.getByRole('button', { name: 'Als Vorlage kopieren' }).click()
      await expect(page.getByText(/übersteuerten Zuschläge \(Zeile 120\) sind nicht übernommen/)).toBeVisible()
      await expect(page.getByRole('textbox', { name: '120 Gewinn' })).toHaveValue('12')
    } finally {
      await loescheAlsAdmin(nummer)
    }
  })
})

for (const rolle of ['vertrieb', 'lesen'] as const) {
  test.describe(`Detail nur lesen (${rolle})`, () => {
    test.use({ rolle })

    test('Detailkalkulation öffnet lesend mit Rechenweg, ohne Eingaben und ohne Übernehmen', async ({ page, request }) => {
      await page.goto(`/#/kalkulationen/${await demoWelle(request)}`)
      await expect(page.getByLabel('Material (Rechenweg)')).toHaveCount(0)
      const detail = await openDetail(page, '0010')
      await expect(detail.getByRole('group', { name: 'te je Stück' })).toContainText('2,53')
      await expect(detail.getByText('Nur Anzeige: für Änderungen fehlt die Berechtigung.')).toBeVisible()
      await expect(detail.getByRole('textbox', { name: 'Ausgangs-Ø' })).toBeDisabled()
      await expect(detail.getByRole('button', { name: /übernehmen|Entfernen|Kopieren/ })).toHaveCount(0)
      await detail.getByRole('list').getByRole('button').nth(2).click()
      await expect(detail.getByText(/^Rechenweg: th/)).toBeVisible()
      await page.keyboard.press('Delete')
      await expect(detail.getByRole('group', { name: 'te je Stück' })).toContainText('2,53')
      await page.keyboard.press('Escape')
      await expect(detail).toBeHidden()
      await page.keyboard.press('F6')
      await expect(detail).toBeVisible()
    })
  })
}

test.describe('Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('Satz übersteuern und im Abschnitt „Änderungen“ wiederfinden', async ({ page, request }) => {
    const res = await request.post(KA, {
      data: {
        teil: { ohneArtikel: true }, bezeichnung: 'E2E Protokoll', losgroesse: 100, materialeinzelkostenJeStueck: 2, materialHinweis: null, einmalkosten: [],
        arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Kanten', ruestzeitMin: 20, stueckzeitMin: 0.5, maschinensatzEuro: 60, lohnsatzEuro: 30, arbeitsplatz: null, satzUebersteuert: true }],
        saetze: [],
      },
    })
    expect(res.status()).toBe(201)
    const k = (await res.json()) as { id: string; nummer: number }
    try {
      await page.goto(`/#/kalkulationen/${k.nummer}`)
      await expect(page.getByRole('heading', { name: `${k.nummer} E2E Protokoll` })).toBeVisible()
      const gewinn = page.getByRole('textbox', { name: '120 Gewinn' })
      await expect(gewinn).toHaveValue('12')
      await gewinn.fill('13,5')
      await expect(page.getByText('übersteuert; Schema 12 %')).toBeVisible()
      await page.getByRole('button', { name: /^Sichern/ }).click()
      await expect(page.getByText(`Kalkulation ${k.nummer} gesichert.`)).toBeVisible()
      const protokoll = page.getByRole('table', { name: 'Änderungen' })
      await expect(protokoll.getByRole('row').filter({ hasText: 'Zeile 120 Gewinn' })).toContainText(/aus dem Schema\s*13,5\s%$/)
      await expect(protokoll).not.toContainText(/Saetze|Prozent|Euro/)
      await expect(protokoll.getByRole('row').filter({ hasText: 'demo.kalkulator' }).first()).toBeVisible()
    } finally {
      const aktuell = (await (await request.get(`${KA}/${k.id}`)).json()) as { version: number }
      await request.delete(`${KA}/${k.id}?version=${aktuell.version}`)
    }
  })
})
