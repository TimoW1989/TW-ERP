import {
  arbeitsplatzLoeschen,
  arbeitsplatzPerApi,
  expect,
  FP,
  mitDatenbank,
  OHNE_DB,
  openArbeitsplaetze,
  openLaunchpad,
  tcodeFeld,
  test,
  testnummer,
  waehle,
} from './fixtures'

// Arbeitsvorbereitung aus Sicht des Fertigungsleiters: Kapazitätsübersicht (CM01), Schichtmodell ändern (OP4A),
// Feiertage je Bundesland (SCAL), gesperrte Arbeitsplätze ausblenden (CR01). Eigene Testdaten, danach gelöscht.
// Parallele Tests legen Arbeitsplätze in Gruppe BLE an; geprüft werden deshalb Zahlen der Gruppe ZER.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('Kapazitätsübersicht', () => {
  test('8 Kalenderwochen ab Montag, Feiertage im Kopf, Gruppe aufklappen, Belastung leer', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
    await openLaunchpad(page)
    await page.getByRole('button', { name: /Kapazitätsübersicht/ }).click()
    await expect(page).toHaveURL(/#\/kapazitaet$/)
    await expect(page.getByRole('status').filter({ hasText: 'Belastung ab Plantafel.' })).toBeVisible()

    const tabelle = page.getByRole('table', { name: 'Kapazität je Woche' })
    await expect(tabelle.getByRole('columnheader')).toHaveText([
      'Gruppe / Arbeitsplatz',
      'KW 1222.03.–28.03.20271 Tag frei',
      'KW 1329.03.–04.04.20271 Tag frei',
      'KW 1405.04.–11.04.2027',
      'KW 1512.04.–18.04.2027',
      'KW 1619.04.–25.04.2027',
      'KW 1726.04.–02.05.20271 Tag frei',
      'KW 1803.05.–09.05.20271 Tag frei',
      'KW 1910.05.–16.05.2027',
      'Summe h',
      'Belastung h',
    ])
    await expect(tabelle.getByText('1 Tag frei').first()).toHaveAttribute('title', '26.03. Karfreitag')

    const zer = tabelle.getByRole('row', { name: /ZER Zerspanung/ })
    await expect(zer).toHaveText(/ZER Zerspanung \(2\)102,00102,00127,50127,50127,50127,50102,00127,50943,50–$/)
    await expect(tabelle.getByRole('link', { name: '2101' })).toHaveCount(0)
    const knopf = zer.getByRole('button')
    await knopf.click()
    await expect(knopf).toHaveAttribute('aria-expanded', 'true')
    await expect(tabelle.getByRole('row', { name: /2101 Drehen CNC/ })).toHaveText(/^2101 Drehen CNC51,0051,0063,7563,7563,7563,7551,0063,75471,75–$/)
    await expect(tabelle.locator('tfoot tr')).toHaveText(/^Summe.*–$/)

    await page.getByRole('button', { name: 'Alle aufklappen' }).click()
    await expect(tabelle.getByRole('link', { name: '4101' })).toBeVisible()
    await page.getByRole('button', { name: /Spätere Wochen/ }).click()
    await expect(tabelle.getByRole('columnheader').nth(1)).toHaveText(/^KW 20/)
    await page.getByRole('button', { name: 'Aktuelle Woche' }).click()
    await expect(tabelle.getByRole('columnheader').nth(1)).toHaveText(/^KW 12/)

    await tabelle.getByRole('link', { name: '2101' }).click()
    await expect(page.locator('h1.tw-objhead-title')).toHaveText('2101 Drehen CNC')
  })

  test('/nCM01 und Link #/t/CM01', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('/nCM01')
    await tcodeFeld(page).press('Enter')
    await expect(page.getByRole('heading', { level: 1, name: 'Kapazitätsübersicht' })).toBeVisible()
    await page.goto('/?t=CM01')
    await expect(page).toHaveURL(/#\/kapazitaet$/)
  })
})

test.describe('Schichtmodell ändern', () => {
  test.use({ expectedConsoleErrors: [/status of 409/] })
  test('Samstag dazu: Hinweis auf betroffene Arbeitsplätze, neue Stunden, Konflikt mit Neu laden', async ({ page, request }, info) => {
    const nr = testnummer(info)
    const name = `E2E Früh ${nr}`
    const neu = await request.post(`${FP}/schichtmodelle`, { data: { name, schichten: [1, 2, 3, 4, 5].map((t) => ({ wochentag: t, beginn: '06:00', ende: '14:00', pauseMinuten: 30 })) } })
    expect(neu.status()).toBe(201)
    const modell = (await neu.json()) as { id: string }
    try {
      const ap = await arbeitsplatzPerApi(request, nr)
      expect((await request.put(`${FP}/arbeitsplaetze/${ap.id}`, { data: { ...ap, schichtmodellId: modell.id } })).status()).toBe(200)

      await page.goto('/#/schichtmodelle')
      const zeile = page.getByRole('row', { name: new RegExp(name) })
      await expect(zeile).toContainText('37,501')
      await zeile.getByRole('button', { name: `Schichtmodell ${name} bearbeiten` }).click()
      const karte = page.getByRole('region', { name: `Schichtmodell ändern: ${name}` })
      await expect(karte.getByRole('status')).toContainText('Betrifft 1 Arbeitsplatz')
      await expect(karte.getByLabel('Name')).toBeFocused()
      await karte.getByRole('button', { name: 'Schicht hinzufügen' }).click()
      await expect(karte.getByLabel('Zeile 6 Tag')).toHaveText('Sa')
      await expect(karte.getByText(/6 Schichten · 45,00 h je Woche/)).toBeVisible()
      await karte.getByLabel('Zeile 6 Ende').fill('12')
      await karte.getByLabel('Name').fill(`${name} Sa`)
      await karte.getByRole('button', { name: 'Sichern' }).click()
      await expect(page.getByRole('status').filter({ hasText: `Schichtmodell „${name} Sa“ gesichert.` })).toContainText('43,00 h je Woche und Platz. Die Kapazität von 1 Arbeitsplatz rechnet ab sofort damit.')
      await expect(page.getByRole('row', { name: new RegExp(`${name} Sa`) })).toContainText('43,001')
      // Arbeitsplatz: 43 h × 80 % = 34,40 h je Woche
      expect(((await (await request.get(`${FP}/arbeitsplaetze?nummer=${nr}`)).json()) as { kapazitaetStundenJeWoche: number }[])[0]?.kapazitaetStundenJeWoche).toBe(34.4)

      // Kollege ändert gleichzeitig: 409 verständlich, Neu laden holt dessen Stand
      await page.getByRole('button', { name: `Schichtmodell ${name} Sa bearbeiten` }).click()
      const aktuell = (await (await request.get(`${FP}/schichtmodelle/${modell.id}`)).json()) as { schichten: unknown[]; version: number }
      expect((await request.put(`${FP}/schichtmodelle/${modell.id}`, { data: { name: `${name} Kollege`, schichten: aktuell.schichten, version: aktuell.version } })).status()).toBe(200)
      await page.getByRole('region', { name: /Schichtmodell ändern/ }).getByLabel('Zeile 1 Pause in Minuten').fill('45')
      await page.getByRole('button', { name: 'Sichern' }).click()
      const strip = page.getByRole('alert').filter({ hasText: 'Konflikt.' })
      await expect(strip).toContainText('aktuelle Version 3')
      await strip.getByRole('button', { name: 'Neu laden' }).click()
      await expect(page.getByRole('region', { name: /Schichtmodell ändern/ }).getByLabel('Name')).toHaveValue(`${name} Kollege`)
      await page.getByRole('button', { name: 'Abbrechen' }).click()
      await expect(page.getByRole('region', { name: /Schichtmodell ändern/ })).toHaveCount(0)
    } finally {
      await arbeitsplatzLoeschen(request, nr)
      await request.delete(`${FP}/schichtmodelle/${modell.id}`)
    }
  })
})

test.describe('Betriebskalender je Bundesland', () => {
  test('Bayern mit 24./31.12.: Vorschlag ansehen, übernehmen, Auswahl bleibt gemerkt', async ({ page, request }) => {
    await page.clock.setFixedTime(new Date('2032-01-15T10:00:00'))
    try {
      await page.goto('/#/betriebskalender')
      await expect(page.locator('h1.tw-objhead-title')).toHaveText('Betriebskalender 2032')
      const vorschlag = page.getByRole('table', { name: 'Vorschlag Feiertage 2032' })
      await expect(vorschlag.locator('tbody tr')).toHaveCount(9)
      await waehle(page.getByLabel('Bundesland'), { text: 'Bayern' })
      await expect(vorschlag.locator('tbody tr')).toHaveCount(13)
      await expect(vorschlag.getByRole('row', { name: /Mariä Himmelfahrt/ })).toContainText('So 15.08.2032Mariä Himmelfahrtin Bayern nur in Gemeinden mit überwiegend katholischer BevölkerungNeu')
      await page.getByLabel('24.12. und 31.12. ohne Kapazität (betriebsfrei)').check()
      await expect(vorschlag.locator('tbody tr')).toHaveCount(15)

      await page.getByRole('button', { name: '15 Feiertage 2032 übernehmen' }).click()
      await expect(page.getByRole('status').filter({ hasText: 'Feiertage 2032 übernommen (Bayern).' })).toContainText('15 neu eingetragen, 0 waren schon vorhanden.')
      const kalender = page.getByRole('table', { name: 'Tage ohne Kapazität 2032' })
      await expect(kalender.getByRole('row', { name: /Heilige Drei Könige/ })).toContainText('06.01.2032Di1Heilige Drei KönigeFeiertag')
      await expect(kalender.getByRole('row', { name: /Heiligabend/ })).toContainText('Betriebsurlaub')

      await page.reload()
      await expect(page.getByLabel('Bundesland')).toHaveValue('Bayern')
      await expect(page.getByLabel('24.12. und 31.12. ohne Kapazität (betriebsfrei)')).toBeChecked()
      await expect(vorschlag.getByText('Neu', { exact: true })).toHaveCount(0)
      await expect(page.getByRole('button', { name: 'Alle Feiertage 2032 sind eingetragen' })).toBeDisabled()
    } finally {
      for (const t of (await (await request.get(`${FP}/kalender?jahr=2032`)).json()) as { id: string }[]) await request.delete(`${FP}/kalender/${t.id}`)
    }
  })
})

test.describe('Arbeitsplatzliste', () => {
  test('gesperrte standardmäßig ausgeblendet, Schalter zeigt sie mit Zähler', async ({ page, request }, info) => {
    const nr = testnummer(info)
    try {
      const ap = await arbeitsplatzPerApi(request, nr)
      expect((await request.put(`${FP}/arbeitsplaetze/${ap.id}`, { data: { ...ap, gesperrt: true } })).status()).toBe(200)
      await openArbeitsplaetze(page)
      const schalter = page.getByRole('switch', { name: /Gesperrte anzeigen \(\d+\)/ })
      await expect(schalter).not.toBeChecked()
      await expect(page.getByRole('link', { name: nr })).toHaveCount(0)
      await expect(page.getByText(/von \d+ Arbeitsplätzen · \d+ gesperrte ausgeblendet/)).toBeVisible()
      await schalter.check()
      await expect(page.getByRole('row', { name: new RegExp(nr) })).toContainText('Gesperrt')
      await expect(page.getByText(/gesperrte ausgeblendet/)).toHaveCount(0)
    } finally {
      await arbeitsplatzLoeschen(request, nr)
    }
  })
})
