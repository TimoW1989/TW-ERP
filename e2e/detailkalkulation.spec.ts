import { arbeitsplatzLoeschen, arbeitsplatzPerApi, demoWelle, drehkopf, expect, FP, KA, kalkulationLoeschen, mitDatenbank, neuesDrehdetail, OHNE_DB, openArbeitsplatz, openDetail, openKalkulation, openKalkulationBearbeiten, test, testnummer, waehle, waehleMenue, listenzeilen } from './fixtures'

// Detailkalkulation im Arbeitsgang (KA02, F6): Technologie vom Arbeitsplatz oder gewählt, öffnen, Element hinzufügen, te ändert sich live, übernehmen, sichern, wieder öffnen.

/** Knopf „Detail“ in der Zeile; sein title nennt die Herkunft der Zeiten. */
const detailknopf = (page: import('@playwright/test').Page, ag: string) => page.getByRole('button', { name: new RegExp(`Detail\\s*Arbeitsgang ${ag}$`) })
const te = (dialog: import('@playwright/test').Locator) => dialog.getByRole('group', { name: 'te je Stück' })

test.describe('ohne Datenbank', () => {
  // Die Bausteinbibliothek braucht die Datenbank; ohne antwortet sie 503 (der Dialog zeigt einen Hinweis).
  test.use({ expectedConsoleErrors: [/503/] })

  test('Ohne Arbeitsplatz: erst Technologie wählen, nichts vorbelegt; ohne Baustein Hinweis und Zeiten von Hand', async ({ page }) => {
    await openKalkulation(page)
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0020' }).fill('')
    const dialog = await openDetail(page, '0020')
    await expect(dialog.getByRole('heading', { name: 'Technologie wählen' })).toBeVisible()
    await expect(dialog.getByRole('textbox')).toHaveCount(0)
    await expect(dialog.getByRole('combobox')).toHaveCount(0)
    await dialog.getByRole('button', { name: 'Sägen' }).click()
    await expect(dialog.getByRole('heading', { name: 'Für Sägen gibt es noch keine Detailkalkulation' })).toBeVisible()
    await expect(dialog.getByRole('textbox')).toHaveCount(0)
    // Andere Technologie, andere Angaben – und keine davon ist vorbelegt.
    await dialog.getByRole('button', { name: 'Drehen' }).click()
    await expect(dialog.getByRole('combobox', { name: 'Werkstoffgruppe' })).toBeFocused()
    await expect(dialog.getByRole('combobox', { name: 'Werkstoffgruppe' })).toHaveValue('')
    await expect(dialog.getByRole('combobox', { name: 'Schneidstoff' })).toHaveText('wählen …')
    await expect(dialog.getByRole('textbox', { name: 'Ausgangs-Ø' })).toHaveValue('')
    await expect(dialog.getByText(/Werkstoffgruppe fehlt\. Schneidstoff fehlt\./)).toBeVisible()
    // Zeiten von Hand: zurück in die Zeile, Fokus auf der Rüstzeit.
    await dialog.getByRole('button', { name: 'Lasern' }).click()
    await dialog.getByRole('button', { name: 'Zeiten von Hand eintragen' }).click()
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('textbox', { name: 'Rüstzeit 0020' })).toBeFocused()
    // Oder den Arbeitsplatz eintragen, dann kommt die Technologie von dort.
    await openDetail(page, '0020')
    await dialog.getByRole('button', { name: 'Arbeitsplatz im Arbeitsgang eintragen' }).click()
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0020' })).toBeFocused()
  })

  test('Detail an einem neuen Arbeitsgang: Pflicht Werkstückwechsel, Absatz live, Übernehmen setzt tr/te', async ({ page }) => {
    await openKalkulation(page)
    const dialog = await neuesDrehdetail(page, '0010')
    // Neue Detailkalkulation: Werkstückwechsel fehlt → Fehler, Übernehmen gesperrt
    await expect(dialog.getByText(/Werkstückwechsel je Stück fehlt/).first()).toBeVisible()
    await expect(dialog.getByRole('button', { name: /tr\/te übernehmen/ })).toBeDisabled()
    await dialog.getByRole('textbox', { name: 'Werkstückwechsel je Stück' }).fill('20')
    await dialog.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('40')
    await waehleMenue(dialog, 'Element hinzufügen', 'laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('30')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    // th 0,3488 + tn 0,1 + 20 s → te (0,7821) · 1,1 = 0,86 min; tr = 30 + 5 = 35
    await expect(te(dialog)).toContainText('0,86')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('100')
    await expect(te(dialog)).not.toContainText('0,86')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    await expect(te(dialog)).toContainText('0,86')
    await page.keyboard.press('Control+Enter')
    await expect(dialog).toBeHidden()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('0,86')
    await expect(page.getByRole('textbox', { name: 'Rüstzeit 0010' })).toHaveValue('35')
    await expect(detailknopf(page, '0010')).toHaveAttribute('title', /tr und te aus dem Detail$/)
    await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('1')
    await expect(page.getByText('tr/te von Hand, nicht aus dem Detail')).toBeVisible()
  })

  test('1280 × 800: Zeitspalten und Knöpfe passen in ihre Spalte', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 })
    await openKalkulation(page)
    const dialog = await neuesDrehdetail(page, '0010')
    await dialog.getByRole('textbox', { name: 'Werkstückwechsel je Stück' }).fill('20')
    await dialog.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('40')
    await waehleMenue(dialog, 'Element hinzufügen', 'laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('30')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    await expect(dialog.getByRole('columnheader', { name: 'tn min' })).toBeVisible()
    const ueberlauf = await dialog.locator('.tw-detail-result, .tw-detail-list').evaluateAll((l) => l.map((e) => e.scrollWidth - e.clientWidth))
    expect(ueberlauf).toEqual([0, 0])
    const knopf = dialog.getByRole('button', { name: /^Aufspannung hinzufügen/ })
    expect(await knopf.evaluate((e) => [e.scrollWidth <= e.clientWidth, e.scrollHeight <= e.clientHeight])).toEqual([true, true])
  })

  test('Tastatur: F6 öffnet, Einfg wählt den Elementtyp, Esc bricht ohne Änderung ab', async ({ page }) => {
    await openKalkulation(page)
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0020' }).fill('')
    await page.getByRole('textbox', { name: 'Stückzeit 0020' }).focus()
    await page.keyboard.press('F6')
    const dialog = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0020/ })
    await expect(dialog).toBeVisible()
    // Der Dialog beginnt auf der ersten Technologie: Enter wählt Drehen.
    await expect(dialog.getByRole('button', { name: 'Drehen' })).toBeFocused()
    await page.keyboard.press('Enter')
    await page.keyboard.press('Insert')
    const menue = dialog.getByRole('menu', { name: 'Element hinzufügen' })
    await expect(menue.getByRole('menuitem').first()).toBeFocused()
    // Kürzel springt zum Element, Enter fügt es ein; das erste Esc schließt nur das Menü.
    await page.keyboard.type('ld')
    await page.keyboard.press('Enter')
    await expect(dialog.getByRole('button', { name: /^LD / })).toBeVisible()
    await page.keyboard.press('Insert')
    await expect(menue).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(menue).toHaveCount(0)
    await expect(dialog).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
    await expect(detailknopf(page, '0020')).toHaveAttribute('title', 'Detailkalkulation (F6)')
  })
})

test('Technologie vom Arbeitsplatz: mehrere wählbar mit Vorschlag, Laser ohne Drehfelder, unpassendes Detail bleibt mit Warnung', async ({ page, request }, info) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  const nr = testnummer(info)
  let kalkulation = 0
  try {
    const platz = await arbeitsplatzPerApi(request, nr)
    const geaendert = await request.put(`${FP}/arbeitsplaetze/${platz.id}`, { data: { ...platz, technologien: ['fraesen', 'drehen'] } })
    expect(geaendert.status()).toBe(200)

    const welle = await listenzeilen<{ id: string }>(request, `${KA}?nummer=${await demoWelle(request)}`)
    const auftrag = ((await (await request.get(`${KA}/${welle[0]?.id}`)).json()) as { auftrag: { arbeitsgaenge: Record<string, unknown>[] } }).auftrag
    const ag = { ...auftrag.arbeitsgaenge[0], satzUebersteuert: false }
    const neu = await request.post(KA, { data: { ...auftrag, bezeichnung: `Technologie E2E ${nr}`, arbeitsgaenge: [{ ...ag, detail: null, arbeitsplatz: nr }, { ...ag, nummer: '0020' }] } })
    expect(neu.status()).toBe(201)
    kalkulation = ((await neu.json()) as { nummer: number }).nummer
    await openKalkulationBearbeiten(page, kalkulation)

    // Zwei Technologien: Fräsen ist Haupttechnologie und vorgeschlagen, Drehen ist wählbar.
    const dialog = await openDetail(page, '0010')
    const wahl = dialog.getByRole('group', { name: 'Technologie' }).getByRole('button')
    await expect(wahl).toHaveText(['Fräsen', 'Drehen'])
    await expect(wahl.first()).toHaveAttribute('aria-pressed', 'true')
    await expect(dialog.getByRole('textbox', { name: 'Rohteil L' })).toBeVisible()
    await expect(dialog.getByRole('textbox', { name: 'Ausgangs-Ø' })).toHaveCount(0)
    await wahl.nth(1).click()
    await expect(dialog.getByRole('textbox', { name: 'Ausgangs-Ø' })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()

    // Arbeitsplatz des Drehdetails auf den Laser wechseln: Detail bleibt, Seite und Dialog warnen.
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0020' }).fill('3101')
    await expect(page.getByText('Detailkalkulation passt nicht zum Arbeitsplatz.')).toBeVisible()
    const detail = await openDetail(page, '0020')
    await expect(detail.getByText('Detail passt nicht zum Arbeitsplatz.')).toBeVisible()
    await expect(detail.getByRole('textbox', { name: 'Ausgangs-Ø' })).toHaveValue('40')
    await detail.getByRole('button', { name: 'Lasern' }).click()
    await expect(detail.getByRole('heading', { name: 'Für Lasern gibt es noch keine Detailkalkulation' })).toBeVisible()
    await detail.getByRole('button', { name: 'Vorhandenes Detail entfernen' }).click()
    await expect(detail).toBeHidden()
    await expect(page.getByText('Detailkalkulation passt nicht zum Arbeitsplatz.')).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0020' })).toHaveValue('2,53')
  } finally {
    if (kalkulation) await kalkulationLoeschen(request, kalkulation)
    await arbeitsplatzLoeschen(request, nr)
  }
})

test('Demo-Welle: Detail öffnen, Absatz ergänzen, sichern, wieder öffnen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  // Eigene Kopie der Welle, damit parallele Tests und die Demo unberührt bleiben
  const nummerDemo = await demoWelle(request)
  const demo = await listenzeilen<{ id: string }>(request, `/api/kalkulation?nummer=${nummerDemo}`)
  const auftrag = ((await (await request.get(`/api/kalkulation/${demo[0]?.id}`)).json()) as { auftrag: Record<string, unknown> }).auftrag
  const kopie = await request.post('/api/kalkulation', { data: { ...auftrag, bezeichnung: `Welle E2E ${Date.now()}` } })
  expect(kopie.status()).toBe(201)
  const nummer = ((await kopie.json()) as { nummer: number }).nummer
  try {
    await openKalkulationBearbeiten(page, nummer)
    await expect(page.getByTitle(/tr und te aus dem Detail$/)).toBeVisible()
    const dialog = await openDetail(page, '0010')
    await expect(te(dialog)).toContainText('2,53')
    await expect(dialog.getByRole('button', { name: /^LD Absatz Ø35/ })).toBeVisible()
    await dialog.getByRole('button', { name: /^LD Absatz Ø35/ }).click()
    await waehleMenue(dialog, 'Element hinzufügen', 'laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Bezeichnung' }).fill('Absatz Ø32')
    await dialog.getByRole('textbox', { name: 'Ø von' }).fill('35')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('32')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('30')
    await expect(te(dialog)).not.toContainText('2,53')
    const neu = (await te(dialog).textContent())?.replace(/[^\d,]/g, '') ?? ''
    await dialog.getByRole('button', { name: /tr\/te übernehmen/ }).click()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue(neu)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()
    await page.reload()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue(neu)
    const wieder = await openDetail(page, '0010')
    await expect(wieder.getByRole('button', { name: /^LD Absatz Ø32/ })).toBeVisible()
    await expect(te(wieder)).toContainText(neu)
  } finally {
    await kalkulationLoeschen(request, nummer)
  }
})

test('Schnittwerte (KA11): Richtwerte gekennzeichnet, Filter nach Kunststoff', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/t/KA11')
  await expect(page.getByRole('heading', { level: 1, name: 'Schnittwerte' })).toBeVisible()
  await expect(page.getByText('Richtwerte sind Startwerte.')).toBeVisible()
  await waehle(page.getByLabel('Werkstoffgruppe'), 'KW')
  await expect(page.getByRole('row', { name: /KW HM Drehen Schruppen 300 0,24 3/ })).toBeVisible()
})

test('Vorgaben in CR02 pflegen: Detail übernimmt sie als Vorschlag mit Herkunft', async ({ page, request }, info) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  const nr = testnummer(info)
  let kalkulation = 0
  try {
    await arbeitsplatzPerApi(request, nr)
    await openArbeitsplatz(page, nr)
    // Neue Arbeitsplätze ohne Technologie fallen auf; Haupttechnologie und weitere in CR02 pflegen.
    await expect(page.getByText('Technologie fehlt: Die Detailkalkulation fragt jedes Mal danach.')).toBeVisible()
    await waehle(page.getByRole('combobox', { name: 'Haupttechnologie' }), 'drehen')
    const karte = page.getByRole('region', { name: 'Vorgaben Detailkalkulation' })
    await karte.getByLabel('Verteilzeitzuschlag zv').fill('15')
    await karte.getByLabel('Werkstückwechsel je Stück').fill('30')
    await karte.getByLabel('Kalibrierfaktor th').fill('1,2')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} gesichert.` })).toBeVisible()
    await page.reload()
    await expect(page.getByLabel('Kalibrierfaktor th')).toHaveValue('1,2')
    await expect(page.getByLabel('Grundrüsten je Los')).toHaveValue('')
    await expect(page.getByRole('combobox', { name: 'Haupttechnologie' })).toHaveText('Drehen')

    const welle = await listenzeilen<{ id: string }>(request, `${KA}?nummer=${await demoWelle(request)}`)
    const auftrag = ((await (await request.get(`${KA}/${welle[0]?.id}`)).json()) as { auftrag: Record<string, unknown> }).auftrag
    const ag = { nummer: '0010', bezeichnung: 'Drehen', ruestzeitMin: 10, stueckzeitMin: 1, maschinensatzEuro: 95, arbeitsplatz: nr, satzUebersteuert: false, detail: null, zeitenUebersteuert: false }
    const neu = await request.post(KA, { data: { ...auftrag, bezeichnung: `Vorgaben E2E ${nr}`, arbeitsgaenge: [ag] } })
    expect(neu.status()).toBe(201)
    kalkulation = ((await neu.json()) as { nummer: number }).nummer
    await openKalkulationBearbeiten(page, kalkulation)
    const dialog = await openDetail(page, '0010')
    await expect(dialog.getByText(/Technologie aus dem Arbeitsplatz/)).toBeVisible()
    await drehkopf(dialog)
    await dialog.getByRole('textbox', { name: 'Ausgangs-Ø' }).fill('40')
    await waehleMenue(dialog, 'Element hinzufügen', 'laengsdrehen')
    await dialog.getByRole('textbox', { name: 'Ø bis' }).fill('30')
    await dialog.getByRole('textbox', { name: 'Länge' }).fill('50')
    // Werkstückwechsel 30 s, zv 15 %, Faktor 1,2 vom Arbeitsplatz: th 0,3488 · 1,2 = 0,4186; tn 0,1 + 0,5 → te 1,0186 · 1,15 = 1,17
    await expect(te(dialog)).toContainText('1,17')
    await expect(dialog.getByRole('textbox', { name: 'Verteilzeit zv' })).toHaveAttribute('placeholder', '15')
    await expect(dialog.getByText(`Vorgabe Arbeitsplatz ${nr}`).first()).toBeVisible()
    await expect(dialog.getByText('Kalibrierfaktor th 1,2')).toBeVisible()
    // Übersteuern im Kopf: zv 10 % → te 1,12
    await dialog.getByRole('textbox', { name: 'Verteilzeit zv' }).fill('10')
    await expect(te(dialog)).toContainText('1,12')
    await expect(dialog.getByText(`übersteuert · Vorgabe 15 % (Arbeitsplatz ${nr})`)).toBeVisible()
  } finally {
    if (kalkulation) await kalkulationLoeschen(request, kalkulation)
    await arbeitsplatzLoeschen(request, nr)
  }
})

test('Schnittwerte haben sich geändert: Hinweis mit „Neu rechnen“, Übernehmen hält den neuen Stand fest', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  const demo = await listenzeilen<{ id: string }>(request, `${KA}?nummer=${await demoWelle(request)}`)
  const auftrag = ((await (await request.get(`${KA}/${demo[0]?.id}`)).json()) as { auftrag: { arbeitsgaenge: { detail: Record<string, unknown> | null }[] } }).auftrag
  // Stand von damals: Schruppen P2/HM mit vc 250 (Tabelle heute: Richtwert 200)
  const stand = [{ werkstoffgruppe: 'P2', bearbeitung: 'schruppen', schneidstoff: 'HM', vcMMin: 250, fMmU: 0.3, apMm: 2.5, fzMm: null, zaehne: null, aeProzent: null, herkunft: 'Firma', hinweis: null }]
  const arbeitsgaenge = auftrag.arbeitsgaenge.map((a, i) => (i === 0 && a.detail ? { ...a, detail: { ...a.detail, schnittwertstand: stand } } : a))
  const kopie = await request.post(KA, { data: { ...auftrag, arbeitsgaenge, bezeichnung: `Welle Stand E2E ${Date.now()}` } })
  expect(kopie.status()).toBe(201)
  const nummer = ((await kopie.json()) as { nummer: number }).nummer
  try {
    await openKalkulationBearbeiten(page, nummer)
    const dialog = await openDetail(page, '0010')
    const hinweis = dialog.getByRole('status').filter({ hasText: 'Schnittwerte haben sich geändert – neu rechnen?' })
    await expect(hinweis).toBeVisible()
    await expect(hinweis).toContainText('P2/HM Drehen Schruppen: vc 250 →')
    await expect(te(dialog)).not.toContainText('2,53')
    await hinweis.getByRole('button', { name: 'Neu rechnen' }).click()
    await expect(hinweis).toBeHidden()
    await expect(te(dialog)).toContainText('2,53')
    await dialog.getByRole('button', { name: /tr\/te übernehmen/ }).click()
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('2,53')
  } finally {
    await kalkulationLoeschen(request, nummer)
  }
})
