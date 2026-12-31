import type { Page } from '@playwright/test'
import {
  bestaetige,
  demoKalkulation,
  demoWelle,
  expect,
  KA,
  kalkulationLoeschen,
  losgroesse,
  mitDatenbank,
  OHNE_DB,
  openKalkulation,
  openKalkulationBearbeiten,
  test,
  testnummer,
  verkaufspreis,
  waehle,
  KA_ALTE_ZUERST,
  listenzeilen,
} from './fixtures'

// Kalkulationsseite (Paket G2): kompakter Kopf, einzeilige Arbeitsgänge ohne Überlauf, Werte unter ihren Köpfen, Tastaturfluss,
// Anzeige nach Rechten; Schemapflege aufklappbar, „Rüsten/Laufen teilen“, Stilllegen.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const demoDistanzbuchse = async (page: Page) =>
  (await listenzeilen<{ nummer: number; bezeichnung: string }>(page.request, KA_ALTE_ZUERST)).find((k) => k.bezeichnung.startsWith('Distanzbuchse'))?.nummer ?? 0
const agTabelle = (page: Page) => page.getByRole('table', { name: 'Arbeitsgänge' })
const agNummern = (page: Page) => page.getByRole('textbox', { name: /^AG-Nummer Zeile/ }).evaluateAll((l) => l.map((e) => (e as HTMLInputElement).value))

/** Überstand der Seite und jeder Tabellenregion, Inhalte jenseits der Kartenkante, abgeschnittene Bezeichnungen. */
const messe = (page: Page) => page.evaluate(() => {
  const main = document.querySelector('.tw-main') as HTMLElement
  const ueber = (el: Element) => el.scrollWidth - el.clientWidth
  const jenseits = [...document.querySelectorAll('.tw-tabelle-region')].flatMap((region) => {
    const karte = (region.closest('.tw-card') as HTMLElement).getBoundingClientRect()
    return [...region.querySelectorAll('input, textarea, button, td, th')].filter((el) => { const r = el.getBoundingClientRect(); return r.width > 1 && r.right > karte.right + 0.5 }).map((el) => el.outerHTML.slice(0, 80))
  })
  const gekuerzt = [...document.querySelectorAll<HTMLTextAreaElement>('.tw-ag textarea')].filter((t) => t.scrollHeight > t.clientHeight + 1 || t.scrollWidth > t.clientWidth + 1).map((t) => t.value)
  return { seite: ueber(main), regionen: [...document.querySelectorAll('.tw-tabelle-region')].map(ueber), jenseits, gekuerzt }
})

/** Rechte Textkante der Zahlen je Spalte gegen die ihres Kopfes (px). */
const spaltenversatz = (page: Page) => page.evaluate(() => {
  const tabelle = document.querySelector('.tw-ag-tabelle') as HTMLTableElement
  const textkante = (el: Element) => { const r = document.createRange(); r.selectNodeContents(el); return r.getBoundingClientRect().right }
  const koepfe = [...tabelle.querySelectorAll('thead th')]
  return [...tabelle.querySelectorAll<HTMLTableRowElement>('tbody tr[data-zeile]:not([data-fremd]):not(.tw-row-sub)')].flatMap((zeile) =>
    [...zeile.cells].flatMap((zelle, i) => {
      const kopf = koepfe[i]
      if (!kopf?.classList.contains('tw-end')) return []
      const feld = zelle.querySelector('input')
      const s = feld ? getComputedStyle(feld) : null
      const kante = feld && s ? feld.getBoundingClientRect().right - parseFloat(s.borderRightWidth) - parseFloat(s.paddingRight) : textkante(zelle)
      return [{ spalte: kopf.textContent, versatz: Math.round((kante - textkante(kopf)) * 10) / 10 }]
    }))
})

for (const thema of ['light', 'dark'] as const) {
  test.describe(`Maße ${thema === 'light' ? 'hell' : 'dunkel'}`, () => {
    for (const width of [1024, 1280, 1500, 1707]) {
      test(`${width} px: kein Überlauf, Zahlen unter ihren Köpfen, volle Bezeichnungen`, async ({ page, request }) => {
        await page.setViewportSize({ width, height: 960 })
        await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), thema)
        await page.goto('/#/schema-anlegen')
        await expect(page.getByText('Schema ist gültig.')).toBeVisible()
        await page.getByRole('button', { name: 'Einzelheiten Zeile 40' }).click()
        expect(await messe(page)).toMatchObject({ seite: 0, regionen: [0], jenseits: [] })

        for (const nummer of [await demoKalkulation(request), await demoWelle(request), await demoDistanzbuchse(page)]) {
          await openKalkulationBearbeiten(page, nummer, thema)
          await expect(page.locator('html')).toHaveAttribute('data-theme', thema)
          await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
          expect(await messe(page)).toEqual({ seite: 0, regionen: [0, 0], jenseits: [], gekuerzt: [] })
          const versatz = await spaltenversatz(page)
          expect(versatz.length).toBeGreaterThanOrEqual(7)
          expect(versatz.filter((v) => Math.abs(v.versatz) > 1.5)).toEqual([])
        }
        // Lange Bezeichnung: bricht um statt abzuschneiden.
        await page.getByRole('textbox', { name: 'Bezeichnung 0010' }).fill('Drehen CNC mit Stangenlader, beide Seiten fertig, Bohrung Ø12 H7 gerieben, Kanten gebrochen 0,5 × 45°, Nut nach Zeichnung')
        expect((await messe(page)).gekuerzt).toEqual([])
      })
    }
  })
}

test('Schmaler als die Tabelle: nur ihre Region scrollt, die Seite nicht', async ({ page, request }) => {
  await page.setViewportSize({ width: 800, height: 960 })
  await openKalkulationBearbeiten(page, await demoKalkulation(request))
  const m = await messe(page)
  expect(m.seite).toBe(0)
  expect(m.regionen[0]).toBeGreaterThan(0)
})

test('Ergebnis und Sichern bleiben beim Scrollen sichtbar; Fokusziele nicht unter dem Kopf', async ({ page, request }) => {
  await page.setViewportSize({ width: 1280, height: 800 })
  await openKalkulationBearbeiten(page, await demoKalkulation(request))
  await page.getByRole('heading', { name: 'Änderungen' }).scrollIntoViewIfNeeded()
  await page.locator('.tw-main').evaluate((m) => m.scrollTo(0, m.scrollHeight))
  await expect(verkaufspreis(page)).toBeInViewport({ ratio: 1 })
  await expect(page.getByRole('button', { name: /^Sichern/ })).toBeInViewport({ ratio: 1 })
  // Auch die Meldung nach dem Sichern (hier: abgelehnt) steht im Kopf, nicht oben außerhalb des Bilds.
  await page.getByRole('textbox', { name: '120 Gewinn' }).fill('viel')
  await page.keyboard.press('Control+s')
  const meldung = page.getByRole('alert').filter({ hasText: 'Nicht gesichert.' })
  await expect(meldung).toBeInViewport({ ratio: 1 })
  await meldung.getByRole('button', { name: 'Meldung schließen' }).click()
  await expect(meldung).toHaveCount(0)
  // Rückwärts mit der Tastatur bis in die Arbeitsgänge: das Feld mit dem Fokus liegt frei.
  await page.getByRole('combobox', { name: 'Kalkulationsschema' }).focus()
  for (let i = 0; i < 14; i++) {
    await page.keyboard.press('Shift+Tab')
    const frei = await page.evaluate(() => {
      const kopf = (document.querySelector('.tw-objhead') as HTMLElement).getBoundingClientRect().bottom
      return (document.activeElement as HTMLElement).getBoundingClientRect().top >= kopf
    })
    expect(frei, `Schritt ${i}`).toBe(true)
  }
})

test('Referenzen centgleich: 25,03 / 202,35 / 217,27 / 29,62 €', async ({ page, request }) => {
  await openKalkulationBearbeiten(page, await demoKalkulation(request))
  await expect(verkaufspreis(page)).toContainText('25,03 €')
  await losgroesse(page).fill('1')
  await expect(verkaufspreis(page)).toContainText('202,35 €')
  await losgroesse(page).fill('50')
  await waehle(page.getByRole('combobox', { name: 'Kalkulationsschema' }), { text: 'FGK-PROVISION 1' })
  await expect(verkaufspreis(page)).toContainText('29,62 €')
  await expect(page.getByText('nicht gesichert', { exact: true })).toBeVisible()
  await waehle(page.getByRole('combobox', { name: 'Kalkulationsschema' }), { text: 'STANDARD 1 (Vorgabe)' })
  await expect(page.getByText('nicht gesichert', { exact: true })).toHaveCount(0)
  await openKalkulationBearbeiten(page, await demoDistanzbuchse(page))
  await expect(verkaufspreis(page)).toContainText('217,27 €')
})

test.describe('Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('nur Tastatur: Kopf, drei Arbeitsgänge, Spalte nachtragen, sichern', async ({ page, request }, info) => {
    const name = `E2E Tastatur ${testnummer(info)}`
    const tippe = async (...tasten: string[]) => { for (const t of tasten) await (/^(Tab|Enter|Insert|F2|Arrow\w+|Control(OrMeta)?\+\w+)$/.test(t) ? page.keyboard.press(t) : page.keyboard.type(t)) }
    await page.goto('/#/kalkulation')
    await expect(page.getByRole('combobox', { name: 'Artikel', exact: true })).toBeFocused()
    // Ohne Artikel: Kunde überspringen, Leertaste setzt das Kästchen. Dann der Kopf in Eingabereihenfolge; die Preiseinheit bleibt.
    await tippe('Tab', 'Tab')
    await page.keyboard.press('Space')
    await tippe('Tab')
    await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toBeFocused()
    await tippe(name, 'Tab', '20', 'Tab', '10 50', 'Tab', 'Tab', '12,50', 'Tab', 'PA6 Platte 25 mm')
    await expect(page.getByLabel('Material (Rechenweg)')).toBeFocused()
    // Über „Weitere Angaben“ in die erste Zeile: Nummer, Arbeitsplatz.
    await tippe('Tab')
    await expect(page.locator('.tw-mehr > summary')).toBeFocused()
    // Verweis „Materialpreise“, dann Material.
    await tippe('Tab', 'Tab')
    await expect(page.getByRole('button', { name: 'Material hinzufügen' })).toBeFocused()
    // Teil einer Baugruppe hinzufügen, Arbeitsgangfolge, Nummer, Arbeitsplatz.
    await tippe('Tab')
    await expect(page.getByRole('button', { name: 'Teil hinzufügen', exact: true })).toBeFocused()
    await tippe('Tab')
    await expect(page.getByRole('combobox', { name: 'Arbeitsgangfolge' })).toBeFocused()
    await tippe('Tab', 'Tab', '2201')
    // Tab übernimmt den Arbeitsplatz und geht über die Bezeichnung zu tr und te; Einfg legt den nächsten an.
    await tippe('Tab', 'Tab', '30', 'Tab', '6,5', 'Insert')
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0020' })).toBeFocused()
    await tippe('3301', 'Tab', 'Tab', '5', 'Insert')
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0030' })).toBeFocused()
    await tippe('3301', 'Tab', 'Entgraten und Prüfen', 'Tab', 'Tab', '1,5')
    // te der zweiten Zeile nachtragen: Pfeil auf bleibt in der Spalte und markiert den Wert.
    await tippe('ArrowUp')
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0020' })).toBeFocused()
    await tippe('0,8', 'Enter')
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0030' })).toBeFocused()
    await tippe('Enter')
    await expect(page.getByRole('button', { name: 'Arbeitsgang hinzufügen', exact: true })).toBeFocused()
    await expect(verkaufspreis(page)).not.toContainText('–')
    await tippe('Control+s')
    await expect(page).toHaveURL(/#\/kalkulationen\/\d+$/)
    const nummer = Number(/(\d+)$/.exec(page.url())?.[1])
    try {
      // Sichern nimmt dem Kalkulator den Platz nicht: Fokus bleibt in der Tabelle, auch beim nächsten Strg+S.
      await expect(page.getByRole('button', { name: 'Arbeitsgang hinzufügen', exact: true })).toBeFocused()
      const tr = page.getByRole('textbox', { name: 'Rüstzeit 0030' })
      await tr.focus()
      await tippe('ControlOrMeta+a', '3', 'Control+s')
      await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()
      await expect(tr).toBeFocused()
      const { auftrag } = (await (await request.get(`${KA}/${(await listenzeilen<{ id: string }>(request, `${KA}?nummer=${nummer}`))[0]?.id}`)).json()) as { auftrag: { losgroesse: number; materialHinweis: string; arbeitsgaenge: object[] } }
      expect(auftrag).toMatchObject({ losgroesse: 20, materialeinzelkostenJeStueck: 12.5, materialHinweis: 'PA6 Platte 25 mm' })
      expect(auftrag.arbeitsgaenge).toMatchObject([
        { nummer: '0010', arbeitsplatz: '2201', bezeichnung: 'Fräsen 5-Achs', ruestzeitMin: 30, stueckzeitMin: 6.5, satzUebersteuert: false },
        { nummer: '0020', arbeitsplatz: '3301', bezeichnung: 'Entgraten', ruestzeitMin: 5, stueckzeitMin: 0.8 },
        { nummer: '0030', arbeitsplatz: '3301', bezeichnung: 'Entgraten und Prüfen', stueckzeitMin: 1.5 },
      ])
    } finally {
      await kalkulationLoeschen(request, nummer)
    }
  })

  test('Einfg mitten in der Tabelle, Entf löscht nur Text, Strg+Entf fragt', async ({ page }) => {
    await openKalkulation(page)
    const te = page.getByRole('textbox', { name: 'Stückzeit 0020' })
    await te.focus()
    await page.keyboard.press('Insert')
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0025' })).toBeFocused()
    expect(await agNummern(page)).toEqual(['0010', '0020', '0025', '0030', '0040', '0050'])
    // Leere Zeile: ohne Rückfrage; der Fokus geht zur nächsten.
    await page.keyboard.press('Control+Delete')
    expect(await agNummern(page)).toEqual(['0010', '0020', '0030', '0040', '0050'])
    await expect(page.getByRole('combobox', { name: 'Arbeitsplatz 0030' })).toBeFocused()

    await te.fill('0,8')
    await te.selectText()
    await page.keyboard.press('Delete')
    await expect(te).toHaveValue('')
    expect(await agNummern(page)).toHaveLength(5)
    await page.keyboard.press('Control+Delete')
    const frage = page.getByRole('alertdialog', { name: 'Arbeitsgang 0020 entfernen?' })
    await expect(frage).toContainText('Entgraten')
    await page.keyboard.press('Escape')
    await expect(frage).toHaveCount(0)
    await expect(te).toBeFocused()
    await page.keyboard.press('Control+Delete')
    await bestaetige(page, 'Arbeitsgang 0020 entfernen?', 'Entfernen')
    expect(await agNummern(page)).toEqual(['0010', '0030', '0040', '0050'])
    await expect(page.getByRole('textbox', { name: 'Stückzeit 0030' })).toBeFocused()
  })

  test('Aufklappen: Nebenwerte (F2), abweichende sichtbar, Rechenweg im Schema', async ({ page }) => {
    await openKalkulation(page)
    const ag = agTabelle(page)
    await expect(ag.getByRole('textbox', { name: 'Bedienanteil 0010' })).toHaveCount(0)
    await page.getByRole('textbox', { name: 'Stückzeit 0010' }).focus()
    await page.keyboard.press('F2')
    const bedienanteil = ag.getByRole('textbox', { name: 'Bedienanteil 0010' })
    await bedienanteil.fill('0,5')
    // Laufsatz = Maschine 110 + Lohn 35 × 0,5
    await expect(ag.getByRole('row', { name: /^(Nebenwerte 0010|0010)/ }).first()).toContainText('127,50')
    await ag.getByRole('button', { name: 'Nebenwerte 0010' }).click()
    await expect(bedienanteil).toHaveCount(0)
    await expect(ag.getByText('Bedienanteil 0,5')).toBeVisible()

    const zeile = page.getByRole('table', { name: 'Kalkulationsschema' }).getByRole('row', { name: /^40 Rüstkosten/ })
    await expect(zeile).toContainText('4 Arbeitsgänge · 55 min')
    await expect(zeile.getByText(/^0010: 15 min/)).toBeHidden()
    await zeile.getByText('Rechenweg').click()
    await expect(zeile.getByText(/^0010: 15 min \/ 60 × \(110,00/)).toBeVisible()
  })

  test.describe('fehlende Angabe', () => {
    test.use({ expectedConsoleErrors: [/status of 400 \(Bad Request\)/] })

    test('Fremdleistung je kg ohne Gewicht: „Weitere Angaben“ klappt auf, Meldung am Feld', async ({ page }) => {
      await openKalkulation(page)
      const gewicht = page.getByRole('textbox', { name: 'Fertiggewicht je Stück' })
      await expect(gewicht).toBeHidden()
      await waehle(page.getByRole('combobox', { name: 'Abrechnung 0050' }), 'JeKg')
      await expect(gewicht).toBeVisible()
      await expect(gewicht).toHaveAttribute('aria-invalid', 'true')
      await gewicht.fill('0,59')
      await expect(gewicht).not.toHaveAttribute('aria-invalid', 'true')
      await expect(verkaufspreis(page)).not.toContainText('–')
      await expect(page.locator('.tw-mehr > summary')).toContainText('Fertiggewicht 0,59 kg')
    })
  })

  test('KS02: Rüsten/Laufen teilen ändert den Preis nicht; verteilte Teile sperren den Schalter', async ({ page }) => {
    await page.goto('/#/schema-anlegen')
    const probe = page.getByText(/Konsole 3 mm.*25,03\s€ je Stück/)
    await expect(probe).toBeVisible()
    const teilen = page.getByRole('checkbox', { name: 'Rüsten/Laufen teilen' })
    await expect(teilen).not.toBeChecked()
    await page.getByRole('button', { name: 'Einzelheiten Zeile 40' }).click()
    const kostenarten = page.getByRole('group', { name: 'Kostenarten Zeile 40' })
    await expect(kostenarten.getByRole('checkbox')).toHaveCount(6)
    await teilen.check()
    await expect(kostenarten.getByRole('checkbox')).toHaveCount(10)
    await expect(kostenarten.getByRole('checkbox', { checked: true })).toHaveCount(3)
    await expect(page.getByText('Schema ist gültig.')).toBeVisible()
    await expect(probe).toBeVisible()
    await kostenarten.getByRole('checkbox', { name: 'Rüsten Lohn' }).uncheck()
    await expect(teilen).toBeDisabled()
    await expect(page.getByRole('list', { name: 'Prüfmeldungen' })).toContainText('Rüsten Lohn')
    await kostenarten.getByRole('checkbox', { name: 'Rüsten Lohn' }).check()
    await teilen.uncheck()
    await expect(kostenarten.getByRole('checkbox')).toHaveCount(6)
    await expect(kostenarten.getByRole('checkbox', { name: 'Rüsten', exact: true })).toBeChecked()
    // Die Rolle steht auch zugeklappt da.
    await expect(page.getByRole('row').filter({ has: page.getByRole('textbox', { name: 'Bezeichnung Zeile 80' }) })).toContainText('Herstellkosten')
  })

  test('Kachel Kalkulationsschemata; aktives, unbenutztes Schema stilllegen', async ({ page, request }, info) => {
    const kennung = `E2E-S${testnummer(info)}`
    const vorlage = ((await (await request.get(`${KA}/schemata/auswahl`)).json()) as { zeilen: object[]; vorgabe: boolean }[]).find((s) => s.vorgabe)
    const s = (await (await request.post(`${KA}/schemata`, { data: { kennung, bezeichnung: 'E2E Fehlanlage', zeilen: vorlage?.zeilen } })).json()) as { id: string; version: number }
    expect((await request.post(`${KA}/schemata/${s.id}/aktivieren`, { data: { version: s.version } })).status()).toBe(200)

    await page.goto('/#/')
    await page.getByRole('button', { name: /^Kalkulationsschemata/ }).click()
    await page.getByRole('link', { name: kennung }).click()
    await page.getByRole('button', { name: 'Stilllegen' }).click()
    await bestaetige(page, `Schema ${kennung} 1 stilllegen?`, 'Stilllegen')
    await expect(page.getByText(`${kennung} 1 stillgelegt.`)).toBeVisible()
    await expect(page.getByText('Abgelöst', { exact: true }).first()).toBeVisible()
    await expect(page.getByRole('button', { name: 'Stilllegen' })).toHaveCount(0)
    await expect(page.getByRole('table', { name: 'Änderungen' }).getByRole('row').filter({ hasText: 'Status' }).first()).toContainText(/Aktiv\s*Abgelöst/)
    const auswahl = (await (await request.get(`${KA}/schemata/auswahl`)).json()) as { kennung: string }[]
    expect(auswahl.map((x) => x.kennung)).not.toContain(kennung)
    // Die Vorgabe lässt sich nicht stilllegen.
    await page.goto('/#/schemata')
    await page.getByRole('link', { name: 'STANDARD', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Neue Version' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Stilllegen' })).toHaveCount(0)
  })
})

// Spalten nach Recht: ohne Kosten keine leeren Spalten, ohne Schreibrecht keine Knöpfe.
const KOSTENSPALTEN = ['Nebenwerte', 'AG', 'Arbeitsplatz', 'Arbeitsgang', 'tr min', 'te min', 'Zeit ist', 'Maschine €/h', 'Lohn €/h', 'Laufsatz €/h', 'Rüsten €', 'Laufen €', 'Detailkalkulation', 'Entfernen']
const OHNE_KOSTEN = ['Nebenwerte', 'AG', 'Arbeitsplatz', 'Arbeitsgang', 'tr min', 'te min', 'Zeit ist']
for (const [rolle, spalten, kachel] of [['kalkulator', KOSTENSPALTEN, 1], ['av', KOSTENSPALTEN, 0], ['vertrieb', OHNE_KOSTEN, 0], ['lesen', OHNE_KOSTEN, 1]] as const) {
  test.describe(`Rolle ${rolle}`, () => {
    test.use({ rolle })

    test('Spalten, Kopf, Tastatur und Kachel nach Recht; keine leeren Spalten, kein Überlauf', async ({ page, request }) => {
      await page.setViewportSize({ width: 1280, height: 960 })
      const mitKosten = spalten === KOSTENSPALTEN
      await openKalkulationBearbeiten(page, await demoKalkulation(request))
      await expect(agTabelle(page).getByRole('columnheader')).toHaveText([...spalten])
      expect(await messe(page)).toMatchObject({ seite: 0, regionen: [0, 0], jenseits: [], gekuerzt: [] })
      await expect(page.getByLabel('Material je Stück')).toHaveCount(mitKosten ? 1 : 0)
      await expect(page.getByRole('group', { name: 'Herstellkosten je Stück' })).toHaveCount(mitKosten ? 1 : 0)
      if (!mitKosten) {
        // Ohne Kosten steht die Staffel schon bei 1280 px neben den Arbeitsgängen.
        await expect(page.getByRole('table', { name: 'Staffelpreise' })).toBeInViewport({ ratio: 1 })
        await page.keyboard.press('Insert')
        await expect(page.getByRole('textbox', { name: /^AG-Nummer/ })).toHaveCount(5)
        // Aufklappen geht auch schreibgeschützt.
        await page.getByText('Weitere Angaben').click()
        await expect(page.getByRole('textbox', { name: 'Ausschuss' })).toBeVisible()
        const klappe = page.getByRole('button', { name: 'Nebenwerte 0050' })
        await expect(page.getByRole('textbox', { name: 'Lieferzeit 0050' })).toHaveValue('5')
        await klappe.focus()
        await page.keyboard.press('Enter')
        await expect(page.getByRole('textbox', { name: 'Lieferzeit 0050' })).toHaveCount(0)
        await expect(agTabelle(page).getByText('Lieferzeit 5 AT')).toBeVisible()
      }
      await page.goto('/#/')
      await expect(page.getByRole('heading', { level: 2, name: 'Kalkulation und Preise' })).toBeVisible()
      await expect(page.getByRole('button', { name: /^Kalkulationsschemata/ })).toHaveCount(kachel)
    })
  })
}

test('Änderungsprotokoll: neuer Arbeitsgang ohne leere Felder, Bezeichnungen mit Einheit (KA02, CR02)', async ({ page, request }, info) => {
  const res = await request.post(KA, { data: { teil: { ohneArtikel: true }, bezeichnung: `E2E Protokoll ${testnummer(info)}`, losgroesse: 10, materialeinzelkostenJeStueck: 1, arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Kanten', ruestzeitMin: 20, stueckzeitMin: 0.5, maschinensatzEuro: 60, lohnsatzEuro: 30 }], einmalkosten: [], saetze: [] } })
  const { nummer } = (await res.json()) as { nummer: number }
  try {
    await page.setViewportSize({ width: 1280, height: 960 })
    await openKalkulationBearbeiten(page, nummer)
    await page.getByRole('textbox', { name: 'Rüstzeit 0010' }).fill('25')
    await page.getByRole('button', { name: 'Arbeitsgang hinzufügen', exact: true }).click()
    await page.keyboard.type('3201')
    await page.getByRole('textbox', { name: 'Stückzeit 0020' }).fill('0,8')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()
    const zeilen = await page.getByRole('table', { name: 'Änderungen' }).locator('tbody tr').evaluateAll((l) => l.map((tr) => [...(tr as HTMLTableRowElement).cells].slice(3).map((c) => (c.textContent ?? '').replace(/\s/g, ' '))))
    expect(zeilen).toContainEqual(['Arbeitsgang 0010 · Rüstzeit tr', '20 min', '25 min'])
    expect(zeilen).toContainEqual(['Arbeitsgang 0020 · Stückzeit te', '–', '0,8 min'])
    expect(zeilen).toContainEqual(['Arbeitsgang 0020 · Maschinensatz', '–', '58 €/h'])
    expect(zeilen).toContainEqual(['Ergebnis', '', 'neu gerechnet'])
    expect(zeilen.filter(([feld, , neu]) => feld?.startsWith('Arbeitsgang') && (neu === 'geändert' || neu === '–'))).toEqual([])
    expect((await messe(page)).seite).toBe(0)
    expect(await page.getByRole('table', { name: 'Änderungen' }).evaluate((t) => t.getBoundingClientRect().right <= (t.closest('.tw-card')?.getBoundingClientRect().right ?? 0))).toBe(true)
    // Keine Eigenschaftsnamen des Programms.
    expect(zeilen.filter(([feld]) => /[a-z][A-Z]|Euro|Prozent|ae|ue(?!r)|oe/.test(feld ?? ''))).toEqual([])
  } finally {
    await kalkulationLoeschen(request, nummer)
  }
})

test('Arbeitsplatz schneller eingetippt, als die Liste lädt: Bezeichnung und Sätze kommen nach', async ({ page }) => {
  await page.route('**/api/kalkulation/arbeitsplaetze*', async (r) => { await new Promise((fertig) => setTimeout(fertig, 1500)); await r.continue() })
  await page.goto('/#/kalkulation')
  await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill('Schnell getippt')
  await page.getByRole('textbox', { name: 'Losgröße' }).fill('50')
  await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('2201')
  await page.keyboard.press('Tab')
  await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('3,5')
  await expect(verkaufspreis(page)).not.toContainText('–')
  await expect(page.getByText('Stammsatz geändert.')).toHaveCount(0)
  await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('3,5')
})
