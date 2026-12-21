import { expect, KA, mitDatenbank, OHNE_DB, tcodeFeld, test, verkaufspreis } from './fixtures'

// Oberfläche nach Berechtigung (Paket B): Kacheln, T-Code, Direktaufruf, Feldfilter, nur lesen, Änderungsprotokoll.
// Demobenutzer im Mandanten 900; ohne Datenbank (Gast mit allen Rechten) übersprungen.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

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
    await expect(liste.getByRole('columnheader')).toHaveText(['Nummer', 'Bezeichnung', 'Schema', 'Losgröße Stk', 'Preis', 'PE Stk', 'Positionswert', 'Geändert am'])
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

test.describe('Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('Satz übersteuern und im Abschnitt „Änderungen“ wiederfinden', async ({ page, request }) => {
    const res = await request.post(KA, {
      data: {
        bezeichnung: 'E2E Protokoll', losgroesse: 100, materialeinzelkostenJeStueck: 2, materialHinweis: null, einmalkosten: [],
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
      const zeile = protokoll.getByRole('row').filter({ hasText: 'Sätze' })
      await expect(zeile).toContainText('aus dem Schema')
      await expect(zeile).toContainText('Zeile 120: 13,5')
      await expect(protokoll.getByRole('row').filter({ hasText: 'demo.kalkulator' }).first()).toBeVisible()
    } finally {
      const aktuell = (await (await request.get(`${KA}/${k.id}`)).json()) as { version: number }
      await request.delete(`${KA}/${k.id}?version=${aktuell.version}`)
    }
  })
})
