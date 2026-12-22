import type { Locator, Page } from '@playwright/test'
import { expect, KA, kalkulationLoeschen, listenzeilen, mitDatenbank, ohneArtikel, neuesFraesdetail, OHNE_DB, openArbeitsplatz, openDetail, openKalkulation, test, verkaufspreis, waehle, waehleMenue } from './fixtures'

// Detailkalkulation Fräsen (Paket 5b): zwei Praxisteile als Kalkulator auf 2201, Vorschläge mit Herkunft, Hinweise zum Arbeitsraum.

const te = (dialog: Locator) => dialog.getByRole('group', { name: 'te je Stück' })

/** Zählt jede Eingabe, die der Kalkulator macht: Feld ausfüllen, Auswahl, Schalter, Element einfügen, Knopf. */
function zaehler(dialog: Locator) {
  const stand = { eingaben: 0 }
  return {
    stand,
    feld: async (name: string | RegExp, wert: string) => { stand.eingaben++; await dialog.getByRole('textbox', { name, exact: true }).fill(wert) },
    wahl: async (name: string, wert: string) => { stand.eingaben++; await waehle(dialog.getByRole('combobox', { name }), wert) },
    schalter: async (name: string) => { stand.eingaben++; await dialog.getByRole('checkbox', { name, exact: true }).check() },
    element: async (typ: string) => { stand.eingaben++; await waehleMenue(dialog, 'Element hinzufügen', typ) },
    knopf: async (name: string | RegExp) => { stand.eingaben++; await dialog.getByRole('button', { name }).click() },
  }
}

/** Neue Kalkulation (KA01) mit einem Arbeitsgang auf der Fräsmaschine 2201; die Technologie kommt vom Arbeitsplatz. */
async function neuesTeil(page: Page, bezeichnung: string) {
  await page.goto('/#/kalkulation')
  await ohneArtikel(page)
  await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill(bezeichnung)
  await page.getByRole('textbox', { name: 'Losgröße' }).fill('50')
  await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('2201')
  await page.keyboard.press('Tab')
  const dialog = await openDetail(page, '0010')
  await expect(dialog.getByText(/Technologie aus dem Arbeitsplatz/)).toBeVisible()
  await expect(dialog.getByRole('group', { name: 'Technologie' }).getByRole('button')).toHaveText(['Fräsen', 'Bohren'])
  return dialog
}

async function sichern(page: Page) {
  await page.keyboard.press('Control+s')
  const meldung = page.getByText(/^Kalkulation \d+ angelegt\.$/)
  await expect(meldung).toBeVisible()
  return Number(/\d+/.exec((await meldung.textContent()) ?? '')?.[0] ?? 0)
}

const aufraeumen = async (page: Page, bezeichnung: string) => {
  for (const k of await listenzeilen<{ nummer: number; bezeichnung: string }>(page.request, `${KA}?suche=${encodeURIComponent(bezeichnung)}`)) if (k.bezeichnung === bezeichnung) await kalkulationLoeschen(page.request, k.nummer)
}

test.describe('Praxisteile als Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('Halteplatte Aluminium 200 × 80 × 15 mit 4 Bohrungen Ø 9, zwei Aufspannungen', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    const name = `Halteplatte E2E ${Date.now()}`
    try {
      const dialog = await neuesTeil(page, name)
      const z = zaehler(dialog)
      await z.wahl('Werkstoffgruppe', 'N1')
      await z.wahl('Schneidstoff', 'HM')
      await z.feld('Rohteil L', '205')
      await z.feld('Rohteil B', '85')
      await z.feld('Rohteil H', '18')
      await z.feld('Fertigteil L', '200')
      await z.feld('Fertigteil B', '80')
      await z.feld('Fertigteil H', '15')
      await z.wahl('Spannmittel', 'SB')
      await z.element('planfraesen')
      await z.feld('Abtrag', '1,5')
      await z.element('konturfraesen')
      await z.element('bohren')
      await z.feld('Ø', '9')
      await z.feld('Anzahl', '4')
      await z.element('kantenfase')
      await z.knopf(/^Aufspannung hinzufügen/)
      await z.element('planfraesen')
      await z.feld('Abtrag', '1,5')
      await z.element('kantenfase')
      // Umfang, Aufmaß und Tiefen kommen aus Roh- und Fertigteil. Von Hand: th 1,4495 (Bohren 0,0407 bei 15 mm, sonst wie FraesenTests);
      // tn 0,3665; 6 Wechsel · 4 s = 0,4; Schraubstock 2 · 30 s → te 3,54; tr 30 + 4 · 5 = 50
      await expect(te(dialog)).toContainText('3,54')
      await expect(dialog.getByRole('group', { name: 'tr je Los' })).toContainText('50')
      await z.knopf(/tr\/te übernehmen/)
      expect(z.stand.eingaben).toBe(21)
      await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('3,54')
      await expect(verkaufspreis(page)).not.toContainText('–')
      const nummer = await sichern(page)

      await page.goto(`/#/kalkulationen/${nummer}`)
      const wieder = await openDetail(page, '0010')
      await expect(te(wieder)).toContainText('3,54')
      await wieder.getByRole('button', { name: /^PF Planfräsen/ }).first().click()
      await expect(wieder.getByRole('textbox', { name: 'Abtrag' })).toHaveValue('1,5')
      await expect(wieder.getByText(/^Bahnen = ⌈Breite \/ ae⌉/)).toBeVisible()
    } finally {
      await aufraeumen(page, name)
    }
  })

  test('Gleitleiste PE 1000 500 × 40 × 20 mit 6 Bohrungen Ø 6,6, vier je Zuschnitt auf der Vakuumplatte', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    const name = `Gleitleiste E2E ${Date.now()}`
    try {
      const dialog = await neuesTeil(page, name)
      const z = zaehler(dialog)
      await z.wahl('Werkstoffgruppe', 'KW')
      await z.wahl('Schneidstoff', 'HM')
      await z.feld('Rohteil L', '520')
      await z.feld('Rohteil B', '200')
      await z.feld('Rohteil H', '22')
      await z.feld('Fertigteil L', '500')
      await z.feld('Fertigteil B', '40')
      await z.feld('Fertigteil H', '20')
      await z.wahl('Spannmittel', 'VP')
      await z.feld('Teile je Zuschnitt', '4')
      await z.element('planfraesen')
      await z.feld('Abtrag', '2')
      await z.element('konturfraesen')
      await z.schalter('aus dem Vollen (Trennschnitt)')
      await z.element('bohren')
      await z.feld('Ø', '6,6')
      await z.feld('Anzahl', '6')
      await z.element('kantenfase')
      // Von Hand: th 4,3630; tn 0,4416; 4 Wechsel · 4 s / 4 = 0,0667; Vakuumplatte 25 s / 4 = 0,1042 → te 5,47 (FraesenTests)
      await expect(te(dialog)).toContainText('5,47')
      await dialog.getByText('Rechenweg te und tr').click()
      await expect(dialog.getByText(/^Teile je Aufspannung = .* = 1 · 4 = 4/)).toBeVisible()
      await expect(dialog.getByText(/Vorgabe Richtwert Vakuumplatte/)).toBeVisible()
      // Zu langer Zuschnitt: Hinweis statt Sperre.
      await dialog.getByRole('textbox', { name: 'Rohteil L' }).fill('700')
      await expect(dialog.getByText(/ist größer als die Vakuumplatte 600 × 400 mm/)).toBeVisible()
      await expect(dialog.getByRole('button', { name: /tr\/te übernehmen/ })).toBeEnabled()
      await dialog.getByRole('textbox', { name: 'Rohteil L' }).fill('520')
      await expect(te(dialog)).toContainText('5,47')
      await z.knopf(/tr\/te übernehmen/)
      expect(z.stand.eingaben).toBe(19)
      await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('5,47')
      await sichern(page)
    } finally {
      await aufraeumen(page, name)
    }
  })
})

test('Ohne Arbeitsplatz: Fräsen nimmt das Rohteil als Vorschlag, Bohren hat eigene Angaben und Vorschläge', async ({ page }) => {
  await openKalkulation(page)
  const dialog = await neuesFraesdetail(page, '0010')
  await waehleMenue(dialog, 'Element hinzufügen', 'planfraesen')
  // N1, Ø 63: 583,25 / 3.751,51 = 0,1555; tn 2 s; Schraubstock 30 s → (0,1555 + 0,0333 + 0,5) · 1,1 = 0,76
  await expect(te(dialog)).toContainText('0,76')
  await expect(dialog.getByText('Länge = 200 mm (Rohteil)')).toBeVisible()
  await expect(dialog.getByText('30 s (Vorgabe)')).toBeVisible()

  await dialog.getByRole('group', { name: 'Technologie' }).getByRole('button', { name: 'Bohren' }).click()
  await waehle(dialog.getByRole('combobox', { name: 'Positionierart' }), 'AR')
  await expect(dialog.getByText('Vorgabe Richtwert Positionieren nach Anriss')).toBeVisible()
  await expect(dialog.getByRole('textbox', { name: 'Nebenzeit je Schnitt' })).toHaveAttribute('placeholder', '15')
  await dialog.getByRole('button', { name: /Element hinzufügen/ }).click()
  await expect(dialog.getByRole('menuitem', { name: /Planfräsen/ })).toHaveCount(0)
  await expect(dialog.getByRole('menuitem', { name: /Gewindebohren/ })).toBeVisible()
})

test('Arbeitsraum in CR02 nur bei Fräs- und Bohrmaschinen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await openArbeitsplatz(page, '2201')
  const karte = page.getByRole('region', { name: 'Arbeitsraum' })
  await expect(karte.getByLabel('Größter Vorschub')).toHaveValue('20.000')
  await expect(karte.getByLabel('Vakuumplatte Länge')).toHaveValue('600')
  await openArbeitsplatz(page, '3101')
  await expect(page.getByRole('region', { name: 'Maschinendaten' })).toBeVisible()
  await expect(karte).toHaveCount(0)
})

test('KA11: Fräserklassen als eigene Richtwerttabelle, gekennzeichnet', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/t/KA11')
  await waehle(page.getByRole('combobox', { name: 'Tabelle' }), { text: 'Fräsen: Fräserklassen' })
  await expect(page.getByRole('row', { name: /bis 12 mm 1 1 Richtwert/ })).toBeVisible()
})
