import {
  arbeitsplatzLoeschen,
  arbeitsplatzPerApi,
  expect,
  FP,
  mitDatenbank,
  OHNE_DB,
  openArbeitsplaetze,
  openArbeitsplatz,
  openLaunchpad,
  tcodeFeld,
  test,
  testnummer,
  waehle,
  bestaetige,
} from './fixtures'

// Arbeitsplatzstamm (Ressourcen) gegen den echten Host mit Datenbank, Demomandant 900.
// Tests legen eigene Arbeitsplätze mit eindeutiger Nummer an und löschen sie wieder; Demodaten bleiben unverändert.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test.describe('Arbeitsplätze', () => {
  test('Kachel öffnet die Liste mit den Demo-Arbeitsplätzen', async ({ page }) => {
    await openLaunchpad(page)
    await page.getByRole('button', { name: /Arbeitsplätze/ }).click()
    await expect(page).toHaveURL(/#\/arbeitsplaetze$/)
    const liste = page.getByRole('table', { name: 'Arbeitsplatzliste' })
    await expect(liste.getByRole('columnheader')).toHaveText(['Arbeitsplatz', 'Bezeichnung', 'Gruppe', 'Technologie', 'Satz €/h', 'Plätze', 'Nutzungsgrad %', 'Kapazität h/Woche', 'Status'])
    for (const nr of ['2101', '2201', '3101', '3201', '3301', '4101']) await expect(liste.getByRole('link', { name: nr, exact: true })).toBeVisible()
    await expect(liste.getByRole('row', { name: /3101 Laser TruLaser 3030/ })).toHaveText(/BlechLasern145,00185,063,75Freigegeben/)
    await expect(liste.getByRole('row', { name: /4101/ })).toContainText('SchweißenSchweißen72,002')
  })

  test('Technologie an der Gruppe (OP4A): Arbeitsplätze erben sie, ohne steht „Technologie fehlt“ in CR01', async ({ page, request }, info) => {
    const nr = testnummer(info)
    let gruppe = ''
    try {
      await page.goto('/#/schichtmodelle')
      await page.locator('#g-nummer').fill(nr)
      await page.locator('#g-bezeichnung').fill(`E2E ${nr}`)
      await page.getByRole('button', { name: 'Gruppe anlegen' }).click()
      await expect(page.getByText(`Gruppe ${nr} angelegt.`)).toBeVisible()
      gruppe = ((await (await request.get(`${FP}/gruppen`)).json()) as { id: string; nummer: string }[]).find((g) => g.nummer === nr)?.id ?? ''
      const platz = await arbeitsplatzPerApi(request, nr)
      expect((await request.put(`${FP}/arbeitsplaetze/${platz.id}`, { data: { ...platz, gruppeId: gruppe, technologien: [] } })).status()).toBe(200)

      await openArbeitsplaetze(page)
      const zeile = page.getByRole('table', { name: 'Arbeitsplatzliste' }).getByRole('row', { name: new RegExp(`^${nr}`) })
      await expect(zeile).toContainText('Technologie fehlt')

      await page.goto('/#/schichtmodelle')
      await waehle(page.getByRole('combobox', { name: `Technologie der Gruppe ${nr}` }), 'kanten')
      await expect(page.getByText(`Gruppe ${nr} gesichert.`)).toBeVisible()
      await openArbeitsplaetze(page)
      await expect(zeile).toContainText('Kanten')
      await openArbeitsplatz(page, nr)
      await expect(page.getByRole('combobox', { name: 'Haupttechnologie' })).toHaveText('Kanten (Vorgabe der Gruppe)')
    } finally {
      await arbeitsplatzLoeschen(request, nr)
      if (gruppe) await request.delete(`${FP}/gruppen/${gruppe}`)
    }
  })

  test('Suche und Gruppenfilter', async ({ page }) => {
    await openArbeitsplaetze(page)
    await waehle(page.getByLabel('Arbeitsplatzgruppe'), { text: 'ZER · Zerspanung' })
    const zeilen = page.getByRole('table', { name: 'Arbeitsplatzliste' }).locator('tbody tr')
    await expect(zeilen).toHaveCount(2)
    await page.getByRole('searchbox', { name: 'Suche' }).fill('fräs')
    await expect(zeilen).toHaveCount(1)
    await expect(zeilen).toContainText('Fräsen 5-Achs')
    await waehle(page.getByLabel('Arbeitsplatzgruppe'), { text: 'Alle Gruppen' })
    await page.getByRole('searchbox', { name: 'Suche' }).fill('laser')
    await expect(zeilen).toHaveCount(1)
  })

  test('/nCR01 öffnet die Liste, /nCR02 3101 den Arbeitsplatz, /nCR02 den Einstieg', async ({ page }) => {
    await openLaunchpad(page)
    await tcodeFeld(page).fill('/nCR01')
    await tcodeFeld(page).press('Enter')
    await expect(page).toHaveURL(/#\/arbeitsplaetze$/)
    await tcodeFeld(page).fill('/nCR02 3101')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('h1.tw-objhead-title')).toHaveText('3101 Laser TruLaser 3030')
    await tcodeFeld(page).fill('/nCR02')
    await tcodeFeld(page).press('Enter')
    await page.getByLabel('Nummer').fill('3201')
    await page.getByLabel('Nummer').press('Enter')
    await expect(page.locator('h1.tw-objhead-title')).toHaveText('3201 Kantpresse TruBend 5130')
  })

  test('Arbeitsplatz anlegen und sichern, Änderung bleibt nach dem Neuladen', async ({ page, request }, info) => {
    const nr = testnummer(info)
    try {
      await openArbeitsplaetze(page)
      await page.getByRole('button', { name: 'Arbeitsplatz anlegen' }).click()
      await expect(page.locator('h1.tw-objhead-title')).toHaveText('Arbeitsplatz anlegen')
      await page.getByLabel('Nummer').fill(nr)
      await page.getByLabel('Bezeichnung').fill('Kantpresse TruBend 5130 (2)')
      await waehle(page.getByLabel('Arbeitsplatzgruppe'), { text: 'BLE · Blech' })
      await page.getByLabel('Kostenstelle').fill('3200')
      await page.getByLabel('Maschinenstundensatz').fill('58')
      await page.getByLabel('Lohnstundensatz').fill('37,00')
      await expect(page.getByLabel('Stundensatz gesamt')).toHaveValue('95,00')
      await page.getByLabel('Nutzungsgrad').fill('80')
      await waehle(page.getByLabel('Schichtmodell'), { text: '2-Schicht Mo–Fr' })
      await page.keyboard.press('Control+s')

      await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} angelegt.` })).toBeVisible()
      await expect(page).toHaveURL(new RegExp(`#/arbeitsplaetze/${nr}$`))
      await expect(page.getByRole('group', { name: 'Kapazität je Woche' })).toContainText('60,00 h')
      await expect(page.getByLabel('Nummer')).toHaveAttribute('readonly', '')

      await page.getByLabel('Nutzungsgrad').fill('50')
      await page.getByRole('button', { name: /Sichern/ }).click()
      await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} gesichert.` })).toBeVisible()
      await expect(page.getByRole('group', { name: 'Kapazität je Woche' })).toContainText('37,50 h')

      await page.reload()
      await expect(page.getByLabel('Nutzungsgrad')).toHaveValue('50')
      await expect(page.getByText('Version 2')).toBeVisible()
    } finally {
      await arbeitsplatzLoeschen(request, nr)
    }
  })

  test.describe('Validierung', () => {
    test.use({ expectedConsoleErrors: [/status of 400/] })
    test('Nutzungsgrad 150 und fehlende Pflichtfelder: Meldungen des Servers am Feld, nichts gesichert', async ({ page, request }, info) => {
      const nr = testnummer(info)
      await page.goto('/#/arbeitsplatz-anlegen')
      await page.getByLabel('Nummer').fill(nr)
      await page.getByLabel('Nutzungsgrad').fill('150')
      await page.getByLabel('Maschinenstundensatz').fill('zwölf')
      await page.getByRole('button', { name: /Sichern/ }).click()
      await expect(page.getByText('Der Maschinenstundensatz muss eine Zahl sein, z. B. 1.234,56.').first()).toBeVisible()

      await page.getByLabel('Maschinenstundensatz').fill('12')
      await page.getByRole('button', { name: /Sichern/ }).click()
      const strip = page.getByRole('alert').filter({ hasText: 'Nicht gesichert.' })
      await expect(strip).toContainText('Der Nutzungsgrad muss zwischen 1 und 100 % liegen')
      await expect(page.locator('#ap-nutzungsgradProzent-msg')).toHaveText('Der Nutzungsgrad muss zwischen 1 und 100 % liegen (höchstens eine Nachkommastelle).')
      await expect(page.getByLabel('Nutzungsgrad')).toHaveAttribute('aria-invalid', 'true')
      await expect(page.locator('#ap-bezeichnung-msg')).toHaveText('Die Bezeichnung fehlt.')
      await expect(page.locator('#ap-gruppeId-msg')).toHaveText('Die Arbeitsplatzgruppe fehlt.')
      expect(await (await request.get(`${FP}/arbeitsplaetze?nummer=${nr}`)).json()).toEqual([])
    })
  })

  test('Kapazitätsvorschau: vier Wochen ab Montag, Osterfeiertage 2027 ohne Kapazität', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
    await openArbeitsplatz(page, '3101')
    const vorschau = page.getByRole('table', { name: 'Kapazitätsvorschau' })
    await expect(vorschau.locator('tbody tr')).toHaveText([
      /^1222\.03\.–28\.03\.2027451,0026\.03\. Karfreitag$/,
      /^1329\.03\.–04\.04\.2027451,0029\.03\. Ostermontag$/,
      /^1405\.04\.–11\.04\.2027563,75–$/,
      /^1512\.04\.–18\.04\.2027563,75–$/,
    ])
    await expect(vorschau.locator('tfoot')).toContainText('229,50')
  })

  test.describe('Konflikt', () => {
    test.use({ expectedConsoleErrors: [/status of 409/] })
    test('gleichzeitige Änderung: 409 verständlich gemeldet, Neu laden holt den aktuellen Stand', async ({ page, request }, info) => {
      const nr = testnummer(info)
      try {
        const ap = await arbeitsplatzPerApi(request, nr)
        await openArbeitsplatz(page, nr)
        const fremd = await request.put(`${FP}/arbeitsplaetze/${ap.id}`, { data: { ...ap, bezeichnung: 'Von Kollegin geändert', version: 1 } })
        expect(fremd.status()).toBe(200)

        await page.getByLabel('Bezeichnung').fill('Meine Änderung')
        await page.keyboard.press('Control+s')
        const strip = page.getByRole('alert').filter({ hasText: 'Konflikt' })
        await expect(strip).toContainText('inzwischen von jemand anderem geändert (aktuelle Version 2)')
        await strip.getByRole('button', { name: 'Neu laden' }).click()
        await expect(page.getByLabel('Bezeichnung')).toHaveValue('Von Kollegin geändert')
        await expect(page.getByText(/Version 2/)).toBeVisible()
      } finally {
        await arbeitsplatzLoeschen(request, nr)
      }
    })
  })

  test('Sperren und Freigeben', async ({ page, request }, info) => {
    const nr = testnummer(info)
    try {
      await arbeitsplatzPerApi(request, nr)
      await openArbeitsplatz(page, nr)
      await page.getByRole('button', { name: 'Sperren' }).click()
      await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} gesperrt.` })).toBeVisible()
      await expect(page.locator('.tw-objhead').getByText('Gesperrt', { exact: true })).toBeVisible()
      await page.getByRole('button', { name: /Zur Liste/ }).click()
      await page.getByRole('switch', { name: /Gesperrte anzeigen/ }).check()
      await expect(page.getByRole('row', { name: new RegExp(nr) })).toContainText('Gesperrt')
      await page.getByRole('link', { name: nr }).click()
      await page.getByRole('button', { name: 'Freigeben' }).click()
      await expect(page.locator('.tw-objhead').getByText('Freigegeben', { exact: true })).toBeVisible()
    } finally {
      await arbeitsplatzLoeschen(request, nr)
    }
  })

  test('Als Vorlage kopieren übernimmt alles außer der Nummer', async ({ page, request }, info) => {
    const nr = testnummer(info)
    try {
      await openArbeitsplatz(page, '3201')
      await page.getByRole('button', { name: 'Als Vorlage kopieren' }).click()
      await expect(page.getByRole('status').filter({ hasText: 'Vorlage 3201.' })).toBeVisible()
      await expect(page.getByLabel('Nummer')).toHaveValue('')
      await expect(page.getByLabel('Maschinenstundensatz')).toHaveValue('58,00')
      await page.getByLabel('Nummer').fill(nr)
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} angelegt.` })).toBeVisible()
      await expect(page.getByRole('group', { name: 'Stundensatz' })).toContainText('95,00 €/h')
    } finally {
      await arbeitsplatzLoeschen(request, nr)
    }
  })
})

test.describe('Betriebskalender', () => {
  test('Betriebsurlaub von–bis eintragen und wieder löschen', async ({ page }) => {
    await page.clock.setFixedTime(new Date('2031-01-15T10:00:00'))
    await page.goto('/#/betriebskalender')
    await expect(page.locator('h1.tw-objhead-title')).toHaveText('Betriebskalender 2031')
    await page.getByLabel('Von').fill('2031-08-04')
    await page.getByLabel('Bis').fill('2031-08-15')
    await page.getByLabel('Bezeichnung').fill('Betriebsurlaub E2E')
    await page.getByRole('button', { name: 'Eintragen' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Betriebsurlaub E2E eingetragen.' })).toContainText('12 Tage ohne Kapazität')
    const zeile = page.getByRole('row', { name: /Betriebsurlaub E2E/ })
    await expect(zeile).toContainText('04.08.–15.08.2031Mo–Fr12')
    await zeile.getByRole('button', { name: /löschen/ }).click()
    await bestaetige(page, 'Betriebsurlaub E2E 04.08.–15.08.2031 löschen?')
    await expect(page.getByRole('row', { name: /Betriebsurlaub E2E/ })).toHaveCount(0)
  })
})
