import { arbeitsplatzLoeschen, arbeitsplatzPerApi, demoWelle, expect, KA, kalkulationLoeschen, mitDatenbank, OHNE_DB, openArbeitsplatz, openDetail, openKalkulation, openKalkulationBearbeiten, test, testnummer, waehle, waehleMenue } from './fixtures'

// Detailkalkulation im Arbeitsgang (KA02, F6): öffnen, Element hinzufügen, te ändert sich live, übernehmen, sichern, wieder öffnen.

/** Knopf „Detail“ in der Zeile; sein title nennt die Herkunft der Zeiten. */
const detailknopf = (page: import('@playwright/test').Page, ag: string) => page.getByRole('button', { name: new RegExp(`Detail\\s*Arbeitsgang ${ag}$`) })
const te = (dialog: import('@playwright/test').Locator) => dialog.getByRole('group', { name: 'te je Stück' })

test.describe('ohne Datenbank', () => {
  // Die Bausteinbibliothek braucht die Datenbank; ohne antwortet sie 503 (der Dialog zeigt einen Hinweis).
  test.use({ expectedConsoleErrors: [/503/] })

  test('Detail an einem neuen Arbeitsgang: Pflicht Werkstückwechsel, Absatz live, Übernehmen setzt tr/te', async ({ page }) => {
    await openKalkulation(page)
    const dialog = await openDetail(page, '0010')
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

  test('Tastatur: F6 öffnet, Einfg wählt den Elementtyp, Esc bricht ohne Änderung ab', async ({ page }) => {
    await openKalkulation(page)
    await page.getByRole('textbox', { name: 'Stückzeit 0020' }).focus()
    await page.keyboard.press('F6')
    const dialog = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0020/ })
    await expect(dialog).toBeVisible()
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

test('Demo-Welle: Detail öffnen, Absatz ergänzen, sichern, wieder öffnen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  // Eigene Kopie der Welle, damit parallele Tests und die Demo unberührt bleiben
  const nummerDemo = await demoWelle(request)
  const demo = (await (await request.get(`/api/kalkulation?nummer=${nummerDemo}`)).json()) as { id: string }[]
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
    const karte = page.getByRole('region', { name: 'Vorgaben Detailkalkulation' })
    await karte.getByLabel('Verteilzeitzuschlag zv').fill('15')
    await karte.getByLabel('Werkstückwechsel je Stück').fill('30')
    await karte.getByLabel('Kalibrierfaktor th').fill('1,2')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('status').filter({ hasText: `Arbeitsplatz ${nr} gesichert.` })).toBeVisible()
    await page.reload()
    await expect(page.getByLabel('Kalibrierfaktor th')).toHaveValue('1,2')
    await expect(page.getByLabel('Grundrüsten je Los')).toHaveValue('')

    const welle = (await (await request.get(`${KA}?nummer=${await demoWelle(request)}`)).json()) as { id: string }[]
    const auftrag = ((await (await request.get(`${KA}/${welle[0]?.id}`)).json()) as { auftrag: Record<string, unknown> }).auftrag
    const ag = { nummer: '0010', bezeichnung: 'Drehen', ruestzeitMin: 10, stueckzeitMin: 1, maschinensatzEuro: 95, arbeitsplatz: nr, satzUebersteuert: false, detail: null, zeitenUebersteuert: false }
    const neu = await request.post(KA, { data: { ...auftrag, bezeichnung: `Vorgaben E2E ${nr}`, arbeitsgaenge: [ag] } })
    expect(neu.status()).toBe(201)
    kalkulation = ((await neu.json()) as { nummer: number }).nummer
    await openKalkulationBearbeiten(page, kalkulation)
    const dialog = await openDetail(page, '0010')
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
  const demo = (await (await request.get(`${KA}?nummer=${await demoWelle(request)}`)).json()) as { id: string }[]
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
