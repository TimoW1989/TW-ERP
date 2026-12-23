import type { Page } from '@playwright/test'
import { artikelLoeschen, bestaetige, expect, KA, kalkulationLoeschen, listenzeilen, mitDatenbank, materialpreis, OHNE_DB, test, testnummer, verkaufspreis, vorartikelPerApi, waehle, waehleMenue } from './fixtures'

// Kalkulation Paket 3 als Kalkulator: Teil aus dem Vorartikel, Zuschnitt mit mehreren Teilen, Zeit je Zuschnitt, Freigabe, neue Version,
// Wiederholteil, neuer Index. Zahlen von Hand gerechnet.
test.use({ rolle: 'kalkulator' })
// Nacheinander: die Tests teilen sich den Materialpreis von PE1000.
test.describe.configure({ mode: 'default' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const nummerAusUrl = (page: Page) => Number(/#\/kalkulationen\/(\d+)/.exec(page.url())?.[1])
const material = (page: Page) => page.getByRole('table', { name: 'Material' })

/** Zählt jede Eingabe: ein ausgefülltes oder gewähltes Feld bzw. ein Klick auf einen fachlichen Knopf. */
function zaehler(page: Page) {
  const stand = { felder: 0, knoepfe: 0 }
  return {
    stand,
    feld: async (rolle: 'textbox' | 'combobox', name: string, wert: string) => {
      stand.felder++
      await page.getByRole(rolle, { name, exact: true }).fill(wert)
    },
    waehle: async (name: string, wert: string) => { stand.felder++; await waehle(page.getByRole('combobox', { name, exact: true }), wert) },
    knopf: async (name: string | RegExp) => { stand.knoepfe++; await page.getByRole('button', { name }).click() },
  }
}

/** Gleitleiste 500 × 40 × 20 aus der 20-mm-Platte 30000001, vier je Zuschnitt 520 × 180, 50 Stück und Staffel 10/200. */
async function kalkuliereGleitleiste(page: Page, artikel: string) {
  const z = zaehler(page)
  await page.goto('/#/kalkulation')
  await z.feld('combobox', 'Artikel', artikel)
  await page.keyboard.press('Tab')
  await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toHaveValue('Gleitleiste PE 1000 500 × 40 × 20')
  await expect(page.getByRole('combobox', { name: 'Index', exact: true })).toHaveText('A')
  await z.feld('textbox', 'Losgröße', '50')
  await z.feld('textbox', 'Staffelmengen', '10 200')
  await z.knopf('Material hinzufügen')
  await z.feld('combobox', 'Artikel oder Werkstoff, Material 1', '30000001')
  await page.keyboard.press('Tab')
  await expect(page.getByRole('textbox', { name: 'Dicke d, Material 1' })).toHaveValue('20')
  await expect(page.getByRole('textbox', { name: 'Preis, Material 1' })).toHaveValue('5,00')
  await z.feld('textbox', 'Zuschnitt L, Material 1', '520')
  await z.feld('textbox', 'Zuschnitt B, Material 1', '180')
  await z.feld('textbox', 'Teile je Zuschnitt, Material 1', '4')
  await z.feld('combobox', 'Arbeitsplatz 0010', '2201')
  await page.keyboard.press('Tab')
  await z.feld('textbox', 'Rüstzeit 0010', '30')
  await z.feld('textbox', 'Stückzeit 0010', '8')
  await z.knopf('Nebenwerte 0010')
  await z.waehle('Zeitbezug 0010', 'JeZuschnitt')
  await z.knopf(/^Arbeitsgang hinzufügen/)
  await z.feld('combobox', 'Arbeitsplatz 0020', '3301')
  await page.keyboard.press('Tab')
  await z.feld('textbox', 'Stückzeit 0020', '0,5')
  return z.stand
}

test('Gleitleiste vom Vorartikel bis zur zweiten Version und zum Wiederholteil', async ({ page, request }, info) => {
  test.setTimeout(120_000)
  const kennung = testnummer(info)
  await materialpreis(request, 'PE1000', 5)
  const artikel = await vorartikelPerApi(request, kennung, { bezeichnung: 'Gleitleiste PE 1000 500 × 40 × 20' })
  const nummern: number[] = []
  try {
    const eingaben = await kalkuliereGleitleiste(page, artikel)
    // 50 Teile, 4 je Zuschnitt → 13 Zuschnitte, 2 Plätze frei; 520 × 180 × 20 × 0,93 = 1,74096 kg × 13 = 22,632 kg × 5 € = 113,16 €.
    const bedarf = page.getByLabel('Bedarf, Material 1', { exact: true })
    await expect(bedarf).toContainText('13 Zuschnitte, 2 Plätze frei')
    await expect(bedarf).toContainText('22,632 kg')
    await expect(bedarf).toContainText(/Materialpreis PE1000 ab \d\d\.\d\d\.\d{4}, Stichtag \d\d\.\d\d\.\d{4}/)
    await expect(material(page).locator('tbody tr').first()).toContainText('113,16')
    await expect(page.getByRole('table', { name: 'Arbeitsgänge' })).toContainText('190,67') // 13 × 8 min / 60 × 110 €/h
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).locator('tbody tr')).toHaveCount(3)
    info.annotations.push({ type: 'Eingaben ohne Detail', description: `${eingaben.felder} Felder, ${eingaben.knoepfe} Knöpfe` })
    expect(eingaben.felder).toBeLessThanOrEqual(13)

    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
    const nummer = nummerAusUrl(page)
    nummern.push(nummer)

    // Freigeben: danach ist alles schreibgeschützt, der Weg geht über eine neue Version.
    await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
    await bestaetige(page, `Kalkulation ${nummer}/1 freigeben?`, 'Freigeben')
    await expect(page.getByText(`Kalkulation ${nummer}/1 freigegeben.`)).toBeVisible()
    await expect(page.getByText('Freigegeben', { exact: true }).first()).toBeVisible()
    await expect(page.getByRole('textbox', { name: 'Losgröße' })).toBeDisabled()
    await expect(page.getByRole('button', { name: /^Sichern/ })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Löschen', exact: true })).toHaveCount(0)
    const preis = (await verkaufspreis(page).textContent()) ?? ''

    await page.getByRole('button', { name: 'Neue Version' }).click()
    const frage = page.getByRole('alertdialog', { name: `Neue Version von Kalkulation ${nummer}` })
    await frage.getByRole('textbox', { name: 'Änderungsgrund' }).fill('Kunde nimmt 60 Stück')
    await frage.getByRole('button', { name: 'Neue Version' }).click()
    await expect(page.getByText(`Version ${nummer}/2 angelegt.`)).toBeVisible()
    await expect(verkaufspreis(page)).toHaveText(preis)
    await page.getByRole('textbox', { name: 'Losgröße' }).fill('60')
    await page.getByRole('textbox', { name: 'Staffelmengen' }).fill('10 50 200')
    // Freigeben sichert offene Eingaben vorher.
    await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
    await bestaetige(page, `Kalkulation ${nummer}/2 freigeben?`, 'Freigeben')
    await expect(page.getByText(`Kalkulation ${nummer}/2 freigegeben.`)).toBeVisible()
    const versionen = page.getByRole('table', { name: 'Versionen' })
    await expect(versionen.getByRole('row', { name: new RegExp(`^${nummer}/2 Freigegeben Kunde nimmt 60 Stück`) })).toBeVisible()
    await expect(versionen.getByRole('row', { name: new RegExp(`^${nummer}/1 Abgelöst Erste Version`) })).toBeVisible()
    await expect(page.getByRole('table', { name: 'Staffelpreise im Vergleich' }).locator('tbody tr')).toHaveCount(4)
    await versionen.getByRole('link', { name: `${nummer}/1` }).click()
    await expect(page).toHaveURL(new RegExp(`#/kalkulationen/${nummer}/1$`))
    await expect(page.getByText(`Version ${nummer}/1 ist abgelöst.`)).toBeVisible()
    await expect(verkaufspreis(page)).toHaveText(preis)

    // Wiederholteil: Artikel wählen, übernehmen, sichern.
    await materialpreis(request, 'PE1000', 6)
    await page.goto('/#/kalkulation')
    await page.getByRole('combobox', { name: 'Artikel', exact: true }).fill(artikel)
    const karte = page.getByRole('region', { name: 'Dieses Teil ist schon kalkuliert' })
    await expect(karte).toContainText(`Kalkulation ${nummer}/2`)
    await expect(karte).toContainText('von heute')
    await expect(karte.getByRole('list', { name: 'Abweichungen seit damals' })).toContainText(/Materialpreis 5,00\s€ → 6,00\s€ je kg/)
    await expect(karte.getByRole('table').locator('tbody tr')).toHaveCount(4)
    await karte.getByRole('button', { name: 'Mit heutigen Werten übernehmen' }).click()
    await expect(page.getByRole('textbox', { name: 'Losgröße' })).toHaveValue('60')
    await expect(page.getByRole('textbox', { name: 'Preis, Material 1' })).toHaveValue('6,00')
    await expect(karte).toHaveCount(0)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
    nummern.push(nummerAusUrl(page))
  } finally {
    await materialpreis(request, 'PE1000', 5)
    for (const n of nummern) await kalkulationLoeschen(request, n)
    await artikelLoeschen(request, artikel)
  }
})

test('Gleitleiste mit Fräsdetail: Werkstoffgruppe, Rohteil und Teile je Zuschnitt sind schon da', async ({ page, request }, info) => {
  await materialpreis(request, 'PE1000', 5)
  const artikel = await vorartikelPerApi(request, testnummer(info), { bezeichnung: 'Gleitleiste PE 1000 500 × 40 × 20' })
  try {
    const z = zaehler(page)
    await page.goto('/#/kalkulation')
    await z.feld('combobox', 'Artikel', artikel)
    await page.keyboard.press('Tab')
    await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toHaveValue(/Gleitleiste/)
    await z.feld('textbox', 'Losgröße', '50')
    await z.feld('textbox', 'Staffelmengen', '10 200')
    await z.knopf('Material hinzufügen')
    await z.feld('combobox', 'Artikel oder Werkstoff, Material 1', 'PE1000')
    await page.keyboard.press('Tab')
    // Zuschnitt 22 mm, gehobelt aus der 25-mm-Platte.
    await z.feld('textbox', 'Zuschnitt L, Material 1', '520')
    await z.feld('textbox', 'Zuschnitt B, Material 1', '200')
    await z.feld('textbox', 'Dicke d, Material 1', '25')
    await z.feld('textbox', 'Teile je Zuschnitt, Material 1', '4')
    await z.knopf('mehr Angaben zu Material 1')
    await z.feld('textbox', 'Endstärke nach dem Hobeln, Material 1', '22')
    await z.feld('combobox', 'Arbeitsplatz 0010', '2201')
    await page.keyboard.press('Tab')
    await page.getByRole('button', { name: /Detail\s*Arbeitsgang 0010$/ }).click()
    const dialog = page.getByRole('dialog', { name: /^Detailkalkulation Arbeitsgang 0010/ })
    await expect(dialog.getByRole('combobox', { name: 'Werkstoffgruppe' })).toHaveValue(/^KW/)
    for (const [name, wert] of [['Rohteil L', '520'], ['Rohteil B', '200'], ['Rohteil H', '22'], ['Teile je Zuschnitt', '4']] as const) await expect(dialog.getByRole('textbox', { name })).toHaveValue(wert)
    const feld = async (name: string, wert: string) => { z.stand.felder++; await dialog.getByRole('textbox', { name, exact: true }).fill(wert) }
    const element = async (typ: string) => { z.stand.felder++; await waehleMenue(dialog, 'Element hinzufügen', typ) }
    z.stand.felder += 2
    await waehle(dialog.getByRole('combobox', { name: 'Schneidstoff' }), 'HM')
    await waehle(dialog.getByRole('combobox', { name: 'Spannmittel' }), 'VP')
    for (const [name, wert] of [['Fertigteil L', '500'], ['Fertigteil B', '40'], ['Fertigteil H', '20']] as const) await feld(name, wert)
    await element('planfraesen')
    await feld('Abtrag', '2')
    await element('konturfraesen')
    z.stand.felder++
    await dialog.getByRole('checkbox', { name: 'aus dem Vollen (Trennschnitt)', exact: true }).check()
    await element('bohren')
    await feld('Ø', '6,6')
    await feld('Anzahl', '6')
    await element('kantenfase')
    // Wie im Test Fräsen von Hand gerechnet: te 5,47.
    await expect(dialog.getByRole('group', { name: 'te je Stück' })).toContainText('5,47')
    z.stand.knoepfe++
    await dialog.getByRole('button', { name: /tr\/te übernehmen/ }).click()
    await z.knopf(/^Arbeitsgang hinzufügen/)
    await z.feld('combobox', 'Arbeitsplatz 0020', '3301')
    await page.keyboard.press('Tab')
    await z.feld('textbox', 'Stückzeit 0020', '0,5')
    await expect(verkaufspreis(page)).not.toContainText('–')
    await expect(page.getByRole('button', { name: /^Rohteil aus Detail/ })).toHaveCount(0)
    info.annotations.push({ type: 'Eingaben mit Detail', description: `${z.stand.felder} Felder, ${z.stand.knoepfe} Knöpfe` })
    expect(z.stand.felder).toBeLessThanOrEqual(25)
    // Teile je Zuschnitt im Material geändert: das Rohteil aus dem Detail steht als Vorschlag bereit.
    await page.getByRole('textbox', { name: 'Teile je Zuschnitt, Material 1' }).fill('2')
    await page.getByRole('button', { name: 'Rohteil aus Detail 0010 übernehmen: 520 × 200 × 22 mm, 4 Teile je Zuschnitt' }).click()
    await expect(page.getByRole('textbox', { name: 'Teile je Zuschnitt, Material 1' })).toHaveValue('4')
  } finally {
    await artikelLoeschen(request, artikel)
  }
})

test('Zwischenstärke, Verschieben, Oberfläche aus Maßen und Rohteilvorschlag', async ({ page }) => {
  await page.goto('/#/kalkulation/beispiel')
  await expect(verkaufspreis(page)).toContainText('25,03 €')
  // Reihenfolge: Laser hinter Entgraten; Nummern bleiben aufsteigend, der Preis gleich, der Fokus in der Zeile.
  const te = page.getByRole('textbox', { name: 'Stückzeit 0010' })
  await te.focus()
  await page.keyboard.press('Control+ArrowDown')
  await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0020' })).toHaveValue('3101')
  await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0010' })).toHaveValue('3301')
  await expect(page.getByRole('textbox', { name: 'Stückzeit 0020' })).toBeFocused()
  await page.keyboard.press('Control+ArrowUp')
  await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0010' })).toHaveValue('3101')
  await expect(verkaufspreis(page)).toContainText('25,03 €')

  await page.getByText('Weitere Angaben').click()
  const hilfe = page.getByRole('group', { name: 'Oberfläche aus Maßen' })
  for (const [name, wert] of [['Länge in mm', '500'], ['Breite in mm', '40'], ['Höhe in mm', '20']] as const) await hilfe.getByRole('textbox', { name }).fill(wert)
  await expect(hilfe.getByRole('status')).toContainText('= 0,0616 m²')
  await hilfe.getByRole('button', { name: 'Oberfläche übernehmen' }).click()
  await expect(page.getByRole('textbox', { name: 'Oberfläche je Stück' })).toHaveValue('0,0616')

  // 23 mm aus 25 mm: Material nach Ausgangsdicke, Abtrag 2 mm.
  await page.getByRole('button', { name: 'Material hinzufügen' }).click()
  await page.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' }).fill('PE1000')
  for (const [name, wert] of [['Zuschnitt L', '500'], ['Zuschnitt B', '300'], ['Dicke d', '25'], ['Teile je Zuschnitt', '4'], ['Preis', '4']] as const) await page.getByRole('textbox', { name: `${name}, Material 1` }).fill(wert)
  const kosten = material(page).locator('tbody tr').first()
  await expect(kosten).toContainText('181,35')
  await page.getByRole('button', { name: 'mehr Angaben zu Material 1' }).click()
  await page.getByRole('textbox', { name: 'Endstärke nach dem Hobeln, Material 1' }).fill('23')
  await expect(page.getByLabel('Bedarf, Material 1', { exact: true })).toContainText('gehobelt auf 23 mm (Abtrag 2,0 mm)')
  await expect(kosten).toContainText('181,35')
})

test.describe('fehlende Angaben', () => {
  test.use({ expectedConsoleErrors: [/status of 400 \(Bad Request\)/] })

  test('Sichern ohne Artikel nennt das Feld; ohne Artikel lässt sich nicht freigeben', async ({ page, request }, info) => {
    await page.goto('/#/kalkulation/beispiel')
    await expect(verkaufspreis(page)).toContainText('25,03 €')
    await page.getByRole('checkbox', { name: 'Ohne Artikel' }).uncheck()
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('alert').filter({ hasText: 'Nicht gesichert.' })).toContainText('Artikel fehlt')
    await expect(page.getByRole('combobox', { name: 'Artikel', exact: true })).toBeFocused()
    await page.getByRole('checkbox', { name: 'Ohne Artikel' }).check()
    await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill(`E2E Überschlag ${testnummer(info)}`)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
    const nummer = nummerAusUrl(page)
    try {
      await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
      await expect(page.getByRole('alert').filter({ hasText: 'Noch nicht freigebbar.' })).toContainText('ohne Artikel')
    } finally {
      await kalkulationLoeschen(request, nummer)
    }
  })
})

test('Neuer Index: Hinweis in der Kalkulation und offene Vorgänge am Artikel', async ({ page, request }, info) => {
  const artikel = await vorartikelPerApi(request, testnummer(info))
  const k = (await (await request.post(KA, { data: { bezeichnung: 'E2E Index', losgroesse: 10, materialeinzelkostenJeStueck: 1, arbeitsgaenge: [], einmalkosten: [], saetze: [], teil: { artikel, index: 'A' } } })).json()) as { nummer: number }
  try {
    const [a] = await listenzeilen<{ id: string; version: number }>(request, `/api/material/artikel?nummer=${artikel}`)
    expect((await request.post(`/api/material/artikel/${a?.id}/indizes`, { data: { index: 'B', aenderungsgrund: 'Bohrung größer', version: a?.version } })).status()).toBe(200)
    await page.goto(`/#/artikel/${artikel}`)
    const offen = page.getByRole('list', { name: 'Offene Vorgänge mit älterem Index' })
    await expect(offen).toContainText(`Kalkulation ${k.nummer}/1: Index A, in Arbeit`)
    await offen.getByRole('link').click()
    await page.getByRole('button', { name: 'Auf Index B umstellen' }).click()
    await expect(page.getByRole('combobox', { name: 'Index', exact: true })).toHaveText('B')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Kalkulation ${k.nummer} gesichert.`)).toBeVisible()
    await expect(page.getByText('Neuer Zeichnungsindex.')).toHaveCount(0)
    await page.goto('/#/kalkulationen')
    await expect(page.getByRole('table', { name: 'Kalkulationsliste' }).getByRole('row', { name: /E2E Index/ })).toContainText(`${artikel} B`)
  } finally {
    await kalkulationLoeschen(request, k.nummer)
    await artikelLoeschen(request, artikel)
  }
})

test('„Kalkulieren“ am Artikel: nach dem Sichern gilt nichts mehr als ungesichert', async ({ page, request }, info) => {
  const artikel = await vorartikelPerApi(request, testnummer(info), { kunde: 'Demokunde Sprung' })
  let nummer = 0
  try {
    await page.goto(`/#/artikel/${artikel}`)
    await page.getByRole('link', { name: 'Kalkulieren' }).or(page.getByRole('button', { name: 'Kalkulieren' })).click()
    await expect(page).toHaveURL(new RegExp(`#/kalkulation/artikel/${artikel}$`))
    await expect(page.getByRole('combobox', { name: 'Index', exact: true })).toHaveText('A')
    await expect(page.getByRole('combobox', { name: 'Kunde', exact: true })).toHaveValue('Demokunde Sprung')
    await page.getByRole('textbox', { name: 'Losgröße' }).fill('20')
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('3301')
    await page.keyboard.press('Tab')
    await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('2')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
    nummer = nummerAusUrl(page)
    // Der Stamm wird nach dem Adresswechsel noch einmal gelesen; er darf das gesicherte Formular nicht mehr anfassen.
    await page.waitForResponse((r) => r.url().includes(artikel) && r.ok(), { timeout: 2000 }).catch(() => undefined)
    await expect(page.getByText('nicht gesichert', { exact: true })).toHaveCount(0)
    await page.keyboard.press('F3')
    await expect(page.getByRole('heading', { level: 1, name: 'Kalkulationen' })).toBeVisible()
  } finally {
    if (nummer) await kalkulationLoeschen(request, nummer)
    await artikelLoeschen(request, artikel)
  }
})

test('KA13: bisherige Richtpreise sind nur noch zum Nachlesen da und führen zu den Materialpreisen', async ({ page }) => {
  await page.goto('/#/t/KA13')
  await expect(page.getByRole('heading', { level: 1, name: 'Richtpreise Material' })).toBeVisible()
  await expect(page.getByText('Abgelöst durch die Materialpreise.')).toBeVisible()
  await expect(page.getByRole('textbox')).toHaveCount(1) // nur der Transaktionscode
  await page.getByRole('link', { name: 'Materialpreise öffnen' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Materialpreise' })).toBeVisible()
})

test.describe('AV', () => {
  test.use({ rolle: 'av' })
  test('sieht Materialpreise, ändert sie nicht und kann nicht freigeben', async ({ page, request }) => {
    await page.goto('/#/materialpreise')
    await expect(page.getByRole('table', { name: 'Materialpreise' })).toContainText('PE1000')
    await expect(page.getByRole('button', { name: /anlegen|^Neuer Preis|^Berichtigen|^Löschen/ })).toHaveCount(0)
    const [k] = await listenzeilen<{ nummer: number }>(request, `${KA}?sortierung=nummer`)
    await page.goto(`/#/kalkulationen/${k?.nummer}`)
    await expect(page.getByRole('button', { name: /^Sichern/ })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Freigeben', exact: true })).toHaveCount(0)
  })
})
