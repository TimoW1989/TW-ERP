import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'

// Ansichten der Verkaufspreise für axe (a11y.spec) und Visual (preise.visual); nur Demolisten 500000–500002 und V-000001, nichts wird gesichert.
type Thema = 'light' | 'dark'
const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const auskunft = async (p: Page, t: Thema, kunde: string, menge: string) => {
  await oeffne(p, t, 'preisauskunft')
  await p.getByLabel('Kunde').fill(kunde)
  await p.getByRole('option', { name: new RegExp(kunde) }).click()
  await p.getByRole('combobox', { name: /^Artikel/ }).fill('30000001')
  await p.keyboard.press('Tab')
  await expect(p.getByLabel('Einheit')).toBeEnabled()
  await waehle(p.getByLabel('Einheit'), 'KG')
  await p.getByLabel('Menge').fill(menge)
  // Fester Tag: Mit „heute“ sähe das Bild jeden Tag anders aus.
  await p.getByLabel('Stichtag').fill('2027-03-15')
  await expect(p.locator('.tw-vk-preis')).toBeVisible()
  await expect(p.locator('.tw-vk-ergebnis')).toHaveAttribute('aria-busy', 'false')
}

/** Zuschnitt nach Maß eingeben; der Umschalter steht schon darauf. */
export async function zuschnitt(p: Page, werkstoff: string, sorte: string | null, laenge: string, breite: string, staerke: string, menge: string, oberflaeche = 'Gehobelt') {
  await waehle(p.getByRole('combobox', { name: /^Werkstoff/ }), werkstoff)
  if (sorte) await waehle(p.getByRole('combobox', { name: 'Sorte' }), sorte)
  await p.getByLabel('Länge').fill(laenge)
  await p.getByLabel('Breite').fill(breite)
  await p.getByLabel('Stärke').fill(staerke)
  await waehle(p.getByRole('combobox', { name: 'Oberfläche' }), oberflaeche)
  await p.getByLabel('Menge').fill(menge)
}

/** Stand vor der Übernahme, nur im Browser gespielt: In der Datenbank gälte er für alle Tests zugleich. */
export async function altwerte(p: Page) {
  const zeilen = [['PE1000', 'PE-UHMW (PE 1000)', 5, true], ['PP-H', 'PP-H', 3.9, true], ['ALT-1', null, 2.75, false]].map(([werkstoff, bezeichnung, preis, bekannt]) => ({ werkstoff, bezeichnung, preis, einheit: 'KG', stand: '2026-11-02', bekannt }))
  let lauf: unknown = null
  const stand = () => ({ offen: lauf === null, quelle: 'Richtpreise (KA13)', zeilen: lauf === null ? zeilen : [], lauf })
  await p.route('**/api/preise/einsatz/uebernahme', async (r) => {
    if (r.request().method() === 'POST') {
      if (JSON.stringify(r.request().postDataJSON()) !== JSON.stringify({ zeilen: zeilen.map(({ werkstoff, preis, stand: ab }) => ({ werkstoff, preis, stand: ab })) })) { await r.fulfill({ status: 400 }); return }
      lauf = { id: '7e570000-0000-4000-8000-000000000016', quelle: 'Richtpreise (KA13)', anzahl: 3, erstelltVon: 'demo.kalkulator', erstelltAm: '2026-12-23T09:00:00Z', gesperrt: null, version: 1 }
    }
    await r.fulfill({ json: stand() })
  })
  await p.route('**/api/preise/einsatz/uebernahme/*/zuruecknehmen', async (r) => { lauf = null; await r.fulfill({ json: stand() }) })
}

/** V-000001 wartet auf Freigabe, nur im Browser gespielt: In der Datenbank änderte es den Preis des Demokunden für alle Tests. */
async function wartend(p: Page) {
  const stand = { stand: 'WartetAufFreigabe', freigabe: 'Wartet', freigabeVon: null, freigabeAm: null, bemerkung: 'Jahresmenge 5 t zugesagt' }
  await p.route('**/api/preise/vereinbarungen?*', async (r) => {
    const antwort = await r.fetch()
    const seite = (await antwort.json()) as { zeilen: object[] }
    await r.fulfill({ response: antwort, json: { ...seite, zeilen: seite.zeilen.map((z) => ({ ...z, ...stand })) } })
  })
  await p.route('**/api/preise/vereinbarungen/*/freigabe', async (r) => {
    const antwort = await r.fetch()
    const ansicht = (await antwort.json()) as { vereinbarung: object }
    const stufe = (abMenge: number, preis: number, standard: number, abweichungProzent: number, bisher: number) => ({ abMenge, preis, standard, standardAm: '2027-01-01', standardAus: 'Liste 500000/1', abweichungProzent, ueberGrenze: abweichungProzent > 5, unklar: false, bisher, bisherWaehrung: 'EUR', bisherAus: 'Kundenblatt 500001/1' })
    await r.fulfill({ response: antwort, json: { ...ansicht, vereinbarung: { ...ansicht.vereinbarung, ...stand }, stufen: [stufe(500, 11.8, 12.4, 4.8387, 12), stufe(1000, 11.2, 11.8, 5.0847, 11.4)], hinweis: 'Der Preis ab 1.000 Stk liegt 5,1 % unter dem Standardpreis.', entscheiden: true, warumNicht: null, grenze: 5 } })
  })
}

/** Eine Staffel mit mehrdeutigem „1.250“, eine gute Zeile, eine mit unbekanntem Werkstoff. */
export const BEISPIELDATEI = 'Werkstoff;Sorte;Dicke von;Dicke bis;Ab Menge;Preis;Einheit\nPE1000;REIN;20;30;0;6,80;kg\nPE1000;REIN;20;30;1.250;6,20;kg\nPE1000;REIN;40;50;0;7,10;kg\nXX99;;10;20;0;5;kg\n'

export const PREISANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'listen', titel: 'Preislisten (VK12)', open: async (p, t) => { await oeffne(p, t, 'preislisten?suche=demo'); await expect(p.getByRole('link', { name: '500002/1', exact: true })).toBeVisible() } },
  { name: 'anzeigen', titel: 'Freigegebene Liste (VK13)', open: async (p, t) => { await oeffne(p, t, 'preislisten-anzeigen/500000'); await expect(p.getByText('Sicherungsring')).toBeVisible() } },
  { name: 'auskunft', titel: 'Preisauskunft mit Kundenpreis (VK33)', open: async (p, t) => { await auskunft(p, t, '100001', '99'); await p.getByText('Rechenweg').click(); await expect(p.getByRole('cell', { name: 'Positionswert' })).toBeVisible() } },
  { name: 'abgelaufen', titel: 'Preisauskunft mit abgelaufenem Kundenblatt', open: async (p, t) => { await auskunft(p, t, '100002', '99'); await expect(p.getByText(/seit 30\.06\.2026 abgelaufen/)).toBeVisible() } },
  { name: 'anlegen', titel: 'Preisliste anlegen mit Staffel und Fehlern (VK11)', open: async (p, t) => {
    await oeffne(p, t, 'preisliste-anlegen')
    await p.getByLabel('Bezeichnung').fill('Platten 2027')
    await p.getByLabel('Gültig ab').fill('2027-01-01')
    await p.getByRole('button', { name: 'Preisgruppe hinzufügen' }).click()
    await waehle(p.getByRole('combobox', { name: 'Werkstoff, Zeile 1' }), 'PE1000')
    await waehle(p.getByRole('combobox', { name: 'Sorte, Zeile 1' }), 'REIN')
    await p.getByLabel('Dicke von, Zeile 1').fill('20')
    await p.getByLabel('Dicke bis, Zeile 1').fill('30')
    await p.getByLabel('Preis, Zeile 1').fill('6,80')
    await p.getByRole('button', { name: '+ Stufe, Zeile 1' }).click()
    await p.getByLabel('Stufe 2 ab Menge, Zeile 1').fill('100')
    await p.getByLabel('Preis Stufe 2, Zeile 1').fill('6,20')
    await p.getByRole('button', { name: 'Artikel hinzufügen' }).click()
    await p.getByRole('combobox', { name: 'Artikel, Zeile 2' }).fill('40000001')
    await p.keyboard.press('Tab')
    await p.keyboard.press('Control+s')
    await expect(p.getByText('Der Preis fehlt.', { exact: true })).toBeVisible()
  } },
  { name: 'matrix', titel: 'Preisliste als Matrix bearbeiten, Staffel einer Zelle offen (VK11)', open: async (p, t) => {
    await oeffne(p, t, 'preisliste-anlegen')
    await p.getByLabel('Bezeichnung').fill('Platten 2027')
    await p.getByLabel('Gültig ab').fill('2027-01-01')
    await p.getByLabel('Währung').fill('EUR')
    await p.getByRole('button', { name: 'Matrix' }).click()
    for (const [von, bis] of [['1', '19,9'], ['20', '30'], ['30,1', '80']] as const) {
      await p.getByLabel('Neue Dicke von mm').fill(von)
      await p.getByLabel('Neue Dicke bis mm').fill(bis)
      await p.getByLabel('Neue Dicke bis mm').press('Enter')
    }
    for (const [sorte, preise] of [['REIN', ['7,40', '6,80', '7,10']], ['Schwarz', ['5,20', '4,90', '4,90']]] as const) {
      await p.getByRole('button', { name: 'Material hinzufügen' }).click()
      await waehle(p.getByRole('combobox', { name: 'Werkstoff des neuen Materials' }), 'PE1000')
      await waehle(p.getByRole('combobox', { name: 'Sorte des neuen Materials' }), sorte)
      await p.getByRole('button', { name: 'Übernehmen' }).click()
      for (const [j, dicke] of ['1–19,9', '20–30', '30,1–80'].entries()) await p.getByRole('textbox', { name: `PE1000 ${sorte}, ${dicke} mm` }).fill(preise[j] ?? '')
    }
    await p.getByRole('textbox', { name: 'PE1000 REIN, 20–30 mm', exact: true }).press('F2')
    await p.getByRole('button', { name: 'Stufe hinzufügen' }).click()
    await p.getByLabel('Stufe 2 ab Menge, PE1000 REIN').fill('100')
    await p.getByLabel('Preis Stufe 2, PE1000 REIN').fill('6,20')
    await p.getByLabel('Mindestpreis je Position, PE1000 REIN').fill('45')
    await expect(p.getByText('2 Stufen, mind. 45')).toBeVisible()
  } },
  { name: 'matrix-anzeigen', titel: 'Freigegebene Liste als Matrix (VK13)', open: async (p, t) => { await oeffne(p, t, 'preislisten-anzeigen/500000'); await p.getByRole('button', { name: 'Matrix' }).click(); await expect(p.getByRole('table', { name: /^Preise nach Material und Dicke/ })).toBeVisible(); await expect(p.getByText('Sicherungsring')).toBeVisible() } },
  { name: 'zuschnitt', titel: 'Preisauskunft Zuschnitt nach Maß mit Zwischenstärke und Belegzeilen (VK33)', open: async (p, t) => {
    await oeffne(p, t, 'preisauskunft')
    await p.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await p.getByLabel('Kunde').fill('100002')
    await p.getByRole('option', { name: /100002/ }).click()
    await zuschnitt(p, 'PE500', 'Schwarz-Bunt', '1000', '500', '18', '2')
    await p.getByLabel('Stichtag').fill('2027-03-15')
    await expect(p.getByText('Summe netto')).toBeVisible()
    await expect(p.locator('.tw-vk-ergebnis')).toHaveAttribute('aria-busy', 'false')
  } },
  { name: 'mengenhinweis', titel: 'Interner Hinweis: größere Menge kostet weniger (VK33)', open: async (p, t) => {
    await oeffne(p, t, 'preisauskunft')
    await p.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await p.getByLabel('Stichtag').fill('2027-03-15')
    await zuschnitt(p, 'PE1000', 'REIN', '400', '400', '20', '33')
    await expect(p.getByRole('button', { name: /^34\sStk übernehmen$/ })).toBeVisible()
  } },
  { name: 'vereinbarungen', titel: 'Vereinbarte Preise (VK19)', open: async (p, t) => { await oeffne(p, t, 'vereinbarungen?suche=d-1'); await expect(p.getByRole('link', { name: 'V-000001' })).toBeVisible() } },
  { name: 'vereinbarung', titel: 'Eine Vereinbarung (VK19)', open: async (p, t) => { await oeffne(p, t, 'vereinbarungen/V-000001'); await expect(p.getByText('Rahmenvertrag D-1')).toBeVisible() } },
  { name: 'freigabe', titel: 'Eine Vereinbarung wartet auf Freigabe (VK19)', open: async (p, t) => {
    await wartend(p)
    await oeffne(p, t, 'vereinbarungen/V-000001')
    await expect(p.getByRole('button', { name: 'Freigeben' })).toBeVisible()
    await expect(p.getByRole('table', { name: /^Vergleich mit dem Standardpreis/ })).toBeVisible()
  } },
  { name: 'vereinbaren', titel: 'Preis vereinbaren mit Fehlern (VK19)', open: async (p, t) => {
    await oeffne(p, t, 'vereinbarungen')
    await p.getByRole('button', { name: 'Vereinbarung anlegen' }).click()
    const d = p.getByRole('dialog')
    await d.getByLabel('Artikel').fill('40000001')
    await p.keyboard.press('Tab')
    await expect(d.getByText('Standardzuschnitt', { exact: false }).or(d.locator('#vb-artikel-msg')).first()).toBeVisible()
    await d.getByLabel('Gültig ab').fill('2027-01-01')
    await d.getByRole('button', { name: 'Stufe hinzufügen' }).click()
    await d.getByLabel('Preis Stufe 1').fill('15,20')
    await d.getByLabel('Stufe 2 ab Menge').fill('50')
    await d.getByRole('button', { name: 'Anlegen' }).click()
    await expect(d.getByText('Der Preis fehlt.')).toBeVisible()
  } },
  { name: 'sammelaenderung', titel: 'Preise ändern mit Vorschau alt und neu (VK15)', open: async (p, t) => {
    await oeffne(p, t, 'preise-aendern')
    // Beginn weit genug vorn: Der Test darf auch in ein paar Jahren laufen.
    await p.getByLabel('Wert').fill('4')
    await p.getByLabel('Gültig ab').fill('2099-01-01')
    await p.getByRole('searchbox', { name: 'Suchen' }).fill('(Demo)')
    await p.getByRole('checkbox', { name: '500000 wählen' }).check()
    await p.getByRole('button', { name: 'Vorschau' }).click()
    await expect(p.getByRole('table', { name: 'Preise alt und neu, 500000' })).toBeVisible()
  } },
  { name: 'einlesen', titel: 'Preisliste aus CSV mit mehrdeutigen Zahlen', open: async (p, t) => {
    await oeffne(p, t, 'preisliste-einlesen')
    await p.getByTestId('ve-datei').setInputFiles({ name: 'preise.csv', mimeType: 'text/csv', buffer: Buffer.from(BEISPIELDATEI) })
    await p.getByLabel('Bezeichnung').fill('Platten 2027')
    await p.getByLabel('Gültig ab').fill('2027-01-01')
    await expect(p.getByText('Erst sagen, was der Punkt in den Zahlen bedeutet.')).toBeVisible()
  } },
  { name: 'material', titel: 'Materialpreise (VK16)', open: async (p, t) => { await oeffne(p, t, 'materialpreise?suche=pe'); await expect(p.getByRole('table', { name: 'Materialpreise' }).getByRole('row', { name: /PE1000/ })).toBeVisible() } },
  { name: 'materialpreis', titel: 'Materialpreis anlegen mit Fehlern (VK16)', open: async (p, t) => {
    await oeffne(p, t, 'materialpreise?suche=keiner')
    await p.getByRole('button', { name: 'Materialpreis anlegen' }).click()
    const d = p.getByRole('dialog', { name: 'Neuer Materialpreis' })
    await waehle(d.getByRole('combobox', { name: /^Werkstoff/ }), 'PE1000')
    await waehle(d.getByRole('combobox', { name: 'Form' }), 'Platte')
    await d.getByLabel('Gültig ab').fill('2027-01-01')
    await d.getByRole('button', { name: 'Sichern' }).click()
    await expect(d.getByText('Der Preis fehlt.')).toBeVisible()
  } },
  { name: 'uebernahme', titel: 'Bisherige Richtpreise übernehmen (VK16)', open: async (p, t) => {
    await altwerte(p)
    await oeffne(p, t, 'materialpreise')
    await expect(p.getByRole('button', { name: '3 Preise übernehmen' })).toBeVisible()
  } },
  { name: 'druck', titel: 'Druckansicht der Preisliste', open: async (p, t) => { await oeffne(p, t, 'preislisten-druck/500000/1'); await expect(p.getByText('Sicherungsring')).toBeVisible() } },
  { name: 'regeln', titel: 'Preisregeln und Zuschläge (OVK1)', open: async (p, t) => { await oeffne(p, t, 'preisregeln'); await expect(p.getByText('kein Zuschlag')).toBeVisible(); await expect(p.getByLabel('Preise runden auf')).toBeVisible() } },
  { name: 'regel', titel: 'Zuschlag hinzufügen (OVK1)', open: async (p, t) => {
    await oeffne(p, t, 'preisregeln')
    await p.getByRole('button', { name: 'Zuschlag hinzufügen' }).click()
    const d = p.getByRole('dialog')
    await waehle(d.getByRole('combobox', { name: 'Werkstoff' }), 'PE1000')
    await d.getByLabel('Wert').fill('0,35')
    await d.getByLabel('Gültig ab').fill('2027-01-01')
    await expect(d.getByLabel('Dicke von')).toBeVisible()
  } },
]
