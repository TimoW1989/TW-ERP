import type { APIRequestContext, Page } from '@playwright/test'
import { anfrageLoeschen, anfragePerApi, aktion, leseMappe } from './anfrage-ansichten'
import { artikelLoeschen, bestaetige, expect, KA, mitDatenbank, OHNE_DB, test, testnummer, vorartikelPerApi } from './fixtures'

// Kalkulation Paket 4: Baugruppe aus kalkulierten Teilen, neuer Stand auf Knopfdruck, Kostenbaustein, Tastaturwege. Zahlen von Hand gerechnet
// (Schema STANDARD: MGK 8, FLGK 10, VwGK 9, VtGK 6, Gewinn 12, Skonto 2 %; HK × 1,15 × 1,12 / 0,98 = HK × 1,3142857).
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

interface Gesichert { id: string; nummer: number; version: number; fassung: { status: string }; auftrag: Record<string, unknown> & { unterteile: { nummer: number; versionsnummer: number; menge: number }[] | null } }
const ag = (bezeichnung: string, tr: number, te: number) => ({ nummer: '0010', bezeichnung, ruestzeitMin: tr, stueckzeitMin: te, maschinensatzEuro: 60 })
async function kalkulation(request: APIRequestContext, bezeichnung: string, daten: object): Promise<Gesichert> {
  const r = await request.post(KA, { data: { bezeichnung, losgroesse: 10, einmalkosten: [], saetze: [], teil: { ohneArtikel: true }, ...daten } })
  expect(r.status(), await r.text()).toBe(201)
  return (await r.json()) as Gesichert
}
const lies = async (request: APIRequestContext, id: string) => (await (await request.get(`${KA}/${id}`)).json()) as Gesichert
const loesche = async (request: APIRequestContext, ids: (string | undefined)[]) => { for (const id of ids) if (id) await request.delete(`${KA}/${id}`) }
const teile = (page: Page) => page.getByRole('table', { name: 'Teile der Baugruppe' })
const vk = (page: Page) => page.getByRole('group', { name: /^Verkaufspreis je / })

test.describe('als Kalkulator', () => {
  test.use({ rolle: 'kalkulator', expectedConsoleErrors: [/status of 409/] })

  test('Baugruppe mit der Tastatur anlegen, Teil ändert sich, neuer Stand auf Knopfdruck; Teil zeigt die Verwendung', async ({ page, request }, info) => {
    const k = testnummer(info)
    // Platte 10 Stk: 40 × 1,08 = 43,20 + (10 + 20) min × 1 €/min = 73,20 €. Rippe 20 Stk: 40 × 1,08 = 43,20 + (10 + 20) = 73,20 €.
    const platte = await kalkulation(request, `Platte ${k}`, { materialeinzelkostenJeStueck: 4, fertiggewichtKg: 1.2, arbeitsgaenge: [ag('Lasern', 10, 2)] })
    const rippe = await kalkulation(request, `Rippe ${k}`, { materialeinzelkostenJeStueck: 2, fertiggewichtKg: 0.4, arbeitsgaenge: [ag('Lasern', 10, 1)] })
    let gestell: string | undefined
    try {
      await page.goto('/#/kalkulation')
      await page.getByRole('checkbox', { name: 'Ohne Artikel' }).check()
      await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill(`Gestell ${k}`)
      await page.getByRole('textbox', { name: 'Losgröße' }).fill('10')
      await page.getByRole('button', { name: 'Teil hinzufügen', exact: true }).click()
      await expect(page.getByRole('combobox', { name: 'Kalkulation, Teil 1' })).toBeFocused()
      await page.keyboard.type(`platte ${k}`)
      await expect(page.getByRole('option', { name: new RegExp(`Platte ${k}`) })).toBeVisible()
      await page.keyboard.press('Enter')
      await expect(teile(page).getByRole('link', { name: `Platte ${k}` })).toBeVisible()
      await page.getByRole('button', { name: 'Teil hinzufügen', exact: true }).click()
      await page.keyboard.type(String(rippe.nummer))
      await expect(teile(page).getByRole('link', { name: `Rippe ${k}` })).toBeVisible()
      // Tab übernimmt den ersten Vorschlag: Das ist die getippte Nummer, auch wenn neuere Kalkulationen dieselben Ziffern enthalten.
      await expect(page.getByRole('option').first()).toContainText(`Rippe ${k}`)
      await page.keyboard.press('Tab')
      await expect(page.getByRole('textbox', { name: 'Menge je Baugruppe, Teil 2' })).toBeFocused()
      await expect(page.getByRole('combobox', { name: 'Kalkulation, Teil 2' })).toHaveValue(`${rippe.nummer}/1`)
      await page.keyboard.type('2')
      await page.getByRole('button', { name: 'Gewicht der Teile übernehmen: 2 kg' }).click()
      await page.getByRole('textbox', { name: 'Bezeichnung 0010' }).fill('Schweißen')
      await page.getByRole('textbox', { name: 'Rüstzeit 0010' }).fill('20')
      await page.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('6')
      await page.getByRole('textbox', { name: 'Maschinensatz 0010' }).fill('60')
      // Teile 146,40 + Schweißen (20 + 60) = 226,40 € HK × 1,3142857 / 10 = 29,755 €.
      await expect(teile(page).locator('tfoot')).toContainText('146,40')
      await expect(vk(page)).toContainText('29,76')
      await expect(page.getByRole('row', { name: /Unterteile \(Herstellkosten\)/ })).toContainText('146,40')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/^Kalkulation \d+ angelegt\.$/)).toBeVisible()
      const nummer = /kalkulationen\/(\d+)/.exec(page.url())?.[1] ?? ''
      gestell = ((await (await request.get(`${KA}?nummer=${nummer}`)).json()) as { zeilen: { id: string }[] }).zeilen[0]?.id
      expect((await lies(request, gestell ?? '')).auftrag.unterteile?.map((u) => [u.nummer, u.menge])).toEqual([[platte.nummer, 1], [rippe.nummer, 2]])
      await expect(page.getByText('nicht gesichert', { exact: true })).toHaveCount(0)

      // Rippe wird teurer: 20 × 3 × 1,08 = 64,80 + 30 = 94,80 €. Die Baugruppe rechnet weiter mit 73,20 €, bis jemand übernimmt.
      const r = await request.put(`${KA}/${rippe.id}`, { data: { version: rippe.version, auftrag: { ...rippe.auftrag, materialeinzelkostenJeStueck: 3 } } })
      expect(r.status()).toBe(200)
      await page.reload()
      await expect(page.getByText('Ein Teil hat einen neuen Stand.')).toBeVisible()
      await expect(vk(page)).toContainText('29,76')
      await page.getByRole('button', { name: 'Neuen Stand übernehmen' }).click()
      // (73,20 + 94,80 + 80) × 1,3142857 / 10 = 32,594 €.
      await expect(vk(page)).toContainText('32,59')
      await expect(page.getByText('Ein Teil hat einen neuen Stand.')).toHaveCount(0)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()

      // Am Teil steht, wo es steckt; löschen lässt es sich nicht.
      await page.goto(`/#/kalkulationen/${rippe.nummer}`)
      await expect(page.getByRole('table', { name: 'Verwendet in Baugruppen' }).getByRole('row', { name: new RegExp(`Gestell ${k}`) })).toBeVisible()
      await page.getByRole('button', { name: 'Löschen', exact: true }).click()
      await bestaetige(page, `Kalkulation ${rippe.nummer} löschen?`)
      await expect(page.getByText('Nicht gelöscht.')).toBeVisible()
    } finally {
      await loesche(request, [gestell, rippe.id, platte.id])
    }
  })

  test('Teile mit freigeben: Vorschau nennt alle Teile, erst mit Artikel an jedem geht alles zusammen', async ({ page, request }, info) => {
    const k = testnummer(info)
    const artikel: string[] = []
    const mitArtikel = async (n: string) => { const a = await vorartikelPerApi(request, `${k}-${n}`); artikel.push(a); return { teil: { artikel: a, index: 'A' } } }
    const teilA = await mitArtikel('1')
    const rippe = await kalkulation(request, `Rippe ${k}`, { materialeinzelkostenJeStueck: 2, arbeitsgaenge: [ag('Lasern', 10, 1)], ...teilA })
    const platte = await kalkulation(request, `Platte ${k}`, { materialeinzelkostenJeStueck: 4, arbeitsgaenge: [ag('Lasern', 10, 2)] })
    const verweis = (x: Gesichert, menge: number) => ({ nummer: x.nummer, versionsnummer: 1, menge })
    const gestell = await kalkulation(request, `Gestell ${k}`, { materialeinzelkostenJeStueck: 0, arbeitsgaenge: [ag('Schweißen', 20, 6)], unterteile: [verweis(rippe, 2), verweis(platte, 1)], ...(await mitArtikel('2')) })
    try {
      await page.goto(`/#/kalkulationen/${gestell.nummer}`)
      const freigeben = page.getByRole('button', { name: 'Freigeben', exact: true })
      await freigeben.click()
      await expect(page.getByText('Noch nicht freigebbar.')).toBeVisible()
      await expect(page.getByText(new RegExp(`${platte.nummer}/1 Platte ${k}: Der Artikel fehlt`))).toBeVisible()

      expect((await request.put(`${KA}/${platte.id}`, { data: { version: platte.version, auftrag: { ...platte.auftrag, ...(await mitArtikel('3')) } } })).status()).toBe(200)
      await page.reload()
      await page.getByRole('button', { name: 'Neuen Stand übernehmen' }).click()
      await freigeben.click()
      const frage = page.getByRole('alertdialog', { name: `Kalkulation ${gestell.nummer}/1 und 2 Teile freigeben?` })
      await expect(frage.getByRole('listitem')).toHaveText([new RegExp(`^${rippe.nummer}/1 Rippe ${k}, Artikel ${artikel[0]} Index A$`), new RegExp(`^${platte.nummer}/1 Platte ${k}, Artikel`)])
      await page.keyboard.press('Escape')
      await expect(frage).toBeHidden()
      expect((await lies(request, rippe.id)).fassung.status).toBe('InArbeit')
      await freigeben.click()
      await bestaetige(page, /2 Teile freigeben\?$/, 'Alle freigeben')
      await expect(page.getByText(`Kalkulation ${gestell.nummer}/1 und 2 Teile freigegeben.`)).toBeVisible()
      for (const x of [rippe, platte, gestell]) expect((await lies(request, x.id)).fassung.status).toBe('Freigegeben')
    } finally {
      await loesche(request, [gestell.id, rippe.id, platte.id])
      for (const a of artikel) await artikelLoeschen(request, a)
    }
  })

  test('Ein eben gewähltes Teil ändert sich vor dem Sichern: nichts wird still überschrieben', async ({ page, request }, info) => {
    const k = testnummer(info)
    const rippe = await kalkulation(request, `Rippe ${k}`, { materialeinzelkostenJeStueck: 2, arbeitsgaenge: [ag('Lasern', 10, 1)] })
    const gestell = await kalkulation(request, `Gestell ${k}`, { materialeinzelkostenJeStueck: 0, arbeitsgaenge: [ag('Schweißen', 20, 6)] })
    try {
      await page.goto(`/#/kalkulationen/${gestell.nummer}`)
      await page.getByRole('button', { name: 'Teil hinzufügen', exact: true }).click()
      await page.keyboard.type(`${rippe.nummer}/1`)
      await expect(teile(page).getByRole('link', { name: `Rippe ${k}` })).toBeVisible()
      // 10 Stk: 21,60 + 20 = 41,60; + 80 = 121,60 € × 1,3142857 / 10 = 15,982 €.
      await expect(vk(page)).toContainText('15,98')
      expect((await request.put(`${KA}/${rippe.id}`, { data: { version: rippe.version, auftrag: { ...rippe.auftrag, materialeinzelkostenJeStueck: 3 } } })).status()).toBe(200)
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Nicht gesichert: Ein Teil hat sich geändert.')).toBeVisible()
      // 32,40 + 20 + 80 = 132,40 € → 17,401 €.
      await expect(vk(page)).toContainText('17,40')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${gestell.nummer} gesichert.`)).toBeVisible()
      // Kaufteil: 10 × 2 × 0,50 × 1,08 = 10,80 €; 143,20 € → 18,821 €.
      await page.getByRole('button', { name: 'Kaufteil hinzufügen' }).click()
      await expect(page.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' })).toBeFocused()
      for (const [name, wert] of [['Bezeichnung', 'Schraube'], ['Menge je Teil', '2'], ['Preis', '0,5']]) await page.getByRole('textbox', { name: `${name}, Material 1`, exact: true }).fill(wert ?? '')
      await expect(vk(page)).toContainText('18,82')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('nicht gesichert', { exact: true })).toHaveCount(0)
    } finally {
      await loesche(request, [gestell.id, rippe.id])
    }
  })

  test('Pulverbeschichtung rechnet tr, te und Verbrauch; andere Fläche im Kopf wird gemeldet', async ({ page, request }, info) => {
    const k = await kalkulation(request, `Haube ${testnummer(info)}`, { materialeinzelkostenJeStueck: 0, oberflaecheM2: 0.12, arbeitsgaenge: [ag('Pulvern', 0, 1)] })
    try {
      await page.goto(`/#/kalkulationen/${k.nummer}`)
      await expect(vk(page)).toContainText('1,31')
      await page.getByRole('textbox', { name: 'Stückzeit 0010' }).focus()
      await page.keyboard.press('F2')
      await page.getByRole('button', { name: /^Pulverbeschichtung rechnen/ }).click()
      const dialog = page.getByRole('dialog', { name: 'Pulverbeschichtung, Arbeitsgang 0010' })
      await expect(dialog.getByRole('textbox', { name: /^Oberfläche je Teil/ })).toHaveValue('0,12')
      await dialog.getByRole('textbox', { name: /^Pulverpreis/ }).fill('6,5')
      await dialog.getByRole('textbox', { name: /^Takt je Gehänge/ }).fill('4')
      await dialog.getByRole('textbox', { name: /^Teile je Gehänge/ }).fill('6')
      await dialog.getByRole('textbox', { name: /^Farbwechsel je Los/ }).fill('20')
      // 0,12 × 80 × 1,5 / 1000 / 0,6 = 0,024 kg × 6,50 = 0,156 €; 4 / 6 = 0,6667 min.
      await expect(dialog.getByRole('status')).toContainText('tr 20,00 min · te 0,6667 min · Verbrauch 0,1560 € je Stk')
      await page.keyboard.press('Enter')
      await expect(dialog).toBeHidden()
      await expect(page.getByRole('textbox', { name: 'Stückzeit 0010' })).toHaveValue('0,6667')
      await expect(page.getByRole('textbox', { name: 'Verbrauch je Stück 0010' })).toHaveValue('0,156')
      // (20 + 6,667) min × 1 €/min + 1,56 € = 28,227 € × 1,3142857 / 10 = 3,710 €.
      await expect(vk(page)).toContainText('3,71')
      await page.keyboard.press('Shift+F8')
      await expect(page.getByRole('textbox', { name: 'Oberfläche je Stück' })).toBeFocused()
      await page.keyboard.type('0,2')
      await expect(page.getByText('Arbeitsgang 0010 rechnet mit 0,12 m², im Kopf stehen 0,2 m².')).toBeVisible()
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${k.nummer} gesichert.`)).toBeVisible()
      await page.reload()
      await expect(page.getByText('Eingaben hinterlegt')).toBeVisible()
    } finally {
      await loesche(request, [k.id])
    }
  })

  test('Schnellkalkulation: F8 fügt die Oberfläche hinzu, Lieferantennummer steht dabei, Strg+Enter meldet die offene Rückfrage', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const r = await request.post(`${KA}/anfragen`, { data: { kopf: { kunde: `Demokunde ${kennung}`, staffelmengen: [50], hauptmenge: 50 }, zeilen: [{ zeichnungsnummer: `${kennung}-01`, index: 'A', bezeichnung: 'Passbuchse Ø40 × 25', werkstoff: 'C45', gewicht: '0,150 kg', oberflaeche: 'brüniert' }] } })
    const m = ((await r.json()) as { anfrage: Awaited<ReturnType<typeof anfragePerApi>> }).anfrage
    try {
      await aktion(request, m, 'Rueckfrage', 1, { grund: 'Sonstiges', text: 'Welche Norm?' })
      await page.goto(`/#/anfragen/${m.nummer}/1`)
      await expect(page.getByRole('region', { name: 'Arbeitsgänge' }).getByRole('button', { name: 'Übernehmen' })).toBeEnabled()
      await page.keyboard.press('F7')
      await expect(page.getByRole('button', { name: 'Brünieren hinzufügen' })).toBeVisible()
      await page.keyboard.press('F8')
      await expect(page.getByRole('textbox', { name: 'Preis 0030 je kg' })).toBeFocused()
      await expect(page.getByRole('combobox', { name: 'Lieferant 0030' })).toHaveValue('Demo Galvanik Nord')
      await page.keyboard.press('Shift+F8')
      await expect(page.getByRole('textbox', { name: 'Oberfläche je Stück' })).toBeFocused()
      for (const nr of ['0010', '0020']) await page.getByRole('textbox', { name: `Stückzeit ${nr}` }).fill('1')
      await page.keyboard.press('Control+Enter')
      await expect(page.getByText('Position 1 gesichert, Rückfrage noch offen.')).toBeVisible()
      expect((await leseMappe(request, m.nummer)).positionen[0]?.status).toBe('Rueckfrage')
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })
})

test.describe('nur lesen', () => {
  test.use({ rolle: 'lesen' })
  test('Teile sind sichtbar, ihre Kosten nicht', async ({ page }) => {
    await page.goto('/#/kalkulationen')
    await page.getByRole('link', { name: /Halter geschweißt/ }).or(page.getByRole('row', { name: /Halter geschweißt/ }).getByRole('link')).first().click()
    await expect(teile(page).getByRole('link', { name: 'Grundplatte 10 mm zum Halter' })).toBeVisible()
    await expect(teile(page)).not.toContainText('HK')
    await expect(teile(page)).not.toContainText('€')
    await expect(page.getByRole('button', { name: 'Teil hinzufügen', exact: true })).toHaveCount(0)
  })
})
