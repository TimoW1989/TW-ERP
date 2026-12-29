import type { APIRequestContext, Page } from '@playwright/test'
import { AN, anfrageLoeschen, anfragePerApi, kalkuliere, leseMappe } from './anfrage-ansichten'
import { authDatei } from './anmeldung-zustand'
import { bestaetige, expect, KA, listenzeilen, mitDatenbank, OHNE_DB, test, testnummer } from './fixtures'

// Vertrieb ändert Mengen, Kalkulator rechnet nach: beide Rollen in eigenen Fenstern, Demomandant 900.
// Preise von Hand (kalkuliere, Position 1): Rüsten 30 min und 2,5 min je Stück zu 83 €/h, Material 1,20 € × 1,08, Aufschlag × 1,15 × 1,12 / 0,98 = 1,3142857:
// 50 Stk (41,50 + 172,9167 + 64,80) × 1,3142857 / 50 = 7,34 €; 80 Stk (41,50 + 276,6667 + 103,68) × 1,3142857 / 80 = 6,93 €.
const TEIL = [['01', 'A', 'Distanzbuchse', 'C45', '0,150 kg']] as const

test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/status of (400|409)/] })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const zeile = (page: Page, nr = 1) => page.locator(`[data-position="${nr}"]`)
const befehl = async (page: Page, name: string, nr = 1) => {
  await page.getByRole('button', { name: `Befehle zu Position ${nr}` }).click()
  await page.getByRole('menuitem', { name }).click()
}
const aufgabe = (request: APIRequestContext, typ: string, nummer: number) =>
  expect.poll(async () => (await listenzeilen<{ typ: string }>(request, '/api/vorgang/aufgaben?sicht=Gruppe&seitengroesse=200')).filter((a) => JSON.stringify(a).includes(String(nummer)) && a.typ === typ).length, { timeout: 20_000 })

test('Neue Mengen: ein Klick im Vertrieb, zwei beim Kalkulator, Ergebnis an der Position', async ({ page, request, browser, baseURL }, info) => {
  const kontext = await browser.newContext({ baseURL, storageState: authDatei('kalkulator'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  const m = await anfragePerApi(request, testnummer(info), {}, TEIL)
  try {
    await kalkuliere(kontext.request, m, 1, { frei: true })
    await page.goto(`/#/anfragen/${m.nummer}`)
    await expect(zeile(page)).toContainText('7,34 €')

    // Reiner Text: keine Frage.
    await befehl(page, 'Weitere Angaben (F2)')
    await page.getByRole('dialog').getByRole('textbox', { name: 'Bemerkung' }).fill('Bitte mit Zeugnis')
    await page.getByRole('button', { name: 'Sichern', exact: true }).last().click()
    await expect(page.getByRole('dialog')).toHaveCount(0)

    await befehl(page, 'Weitere Angaben (F2)')
    await page.getByRole('dialog').getByRole('textbox', { name: 'Eigene Staffelmengen' }).fill('80 200')
    await page.getByRole('dialog').getByRole('textbox', { name: 'Eigene Hauptmenge' }).fill('80')
    await page.keyboard.press('Enter')
    const frage = page.getByRole('dialog', { name: 'Nachkalkulieren lassen?' })
    await expect(frage).toContainText('Mengen 10 / 50 / 200 Stk → 80 / 200 Stk')
    await expect(frage.getByRole('button', { name: 'Nachkalkulieren lassen' })).toBeFocused()
    await expect(frage.locator('#nk-bis')).not.toHaveValue('')
    await page.keyboard.press('Enter')
    await expect(page.getByText('Nachkalkulation angefragt.')).toBeVisible()
    await expect(zeile(page)).toContainText('gültig bis zur neuen Fassung: 7,34 € bei 50 Stk')

    await aufgabe(kontext.request, 'kalkulation.anfrage.nachkalkulation', m.nummer).toBe(1)
    const k = await kontext.newPage()
    // Der Weg des Kalkulators beginnt bei der Aufgabe; sie führt zur Position.
    await k.goto('/#/aufgaben')
    await k.getByLabel('Suche').fill(String(m.nummer))
    await k.getByRole('table', { name: 'Aufgabenliste' }).getByRole('row', { name: /Nachkalkul/ }).filter({ hasText: String(m.nummer) }).click()
    await expect(k).toHaveURL(new RegExp(`#/anfragen/${m.nummer}/1$`))
    const karte = k.getByRole('region', { name: 'Neue Angaben vom Vertrieb' })
    await expect(karte.getByRole('table', { name: 'Preise bisher und neu' }).getByRole('row').nth(3)).toHaveText(/80\s*–\s*6,93\s€/)
    await karte.getByRole('button', { name: 'Übernehmen und freigeben …' }).click()
    const freigabe = k.getByRole('alertdialog', { name: /freigeben\?$/ })
    await expect(freigabe).toContainText(/6,93\s€ je Stück bei 80 Stk/)
    await freigabe.getByRole('button', { name: 'Freigeben' }).click()
    await expect(k.getByText(/^Kalkulation \d+\/2 freigegeben\./)).toBeVisible()
    await expect(k.locator('#card-nachkalkulation')).toHaveCount(0)

    await page.reload()
    await expect(zeile(page)).toContainText(/Neue Fassung \d+\/2 ist frei\./)
    await expect(zeile(page)).toContainText('6,93 €')
    await aufgabe(request, 'kalkulation.anfrage.fassung', m.nummer).toBe(1)
    await aufgabe(kontext.request, 'kalkulation.anfrage.nachkalkulation', m.nummer).toBe(0)
  } finally {
    await anfrageLoeschen(kontext.request, m.nummer)
    await kontext.close()
  }
})

test('Später und Rücknahme; hat der Kalkulator begonnen, sagt die Seite es', async ({ page, request, browser, baseURL }, info) => {
  const kontext = await browser.newContext({ baseURL, storageState: authDatei('kalkulator'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  const m = await anfragePerApi(request, testnummer(info), {}, TEIL)
  try {
    await kalkuliere(kontext.request, m, 1, { frei: true })
    await page.goto(`/#/anfragen/${m.nummer}`)
    // Mengen im Kopf betreffen alle Positionen ohne eigene Vorgabe.
    await page.getByRole('button', { name: 'Kopfdaten bearbeiten' }).click()
    await page.locator('#an-staffel').fill('80 200')
    await page.locator('#an-hauptmenge').fill('80')
    await page.keyboard.press('Control+s')
    await page.getByRole('dialog', { name: 'Nachkalkulieren lassen?' }).getByRole('button', { name: 'Später' }).click()
    await expect(zeile(page)).toContainText('noch nicht nachkalkuliert: Mengen 10 / 50 / 200 Stk → 80 / 200 Stk')

    await befehl(page, 'Nachkalkulieren lassen')
    await page.keyboard.press('Enter')
    await expect(zeile(page)).toContainText('Nachkalkulation angefragt')
    await befehl(page, 'Nachkalkulation zurücknehmen')
    await bestaetige(page, 'Nachkalkulation zu Position 1 zurücknehmen?', 'Zurücknehmen')
    await expect(zeile(page)).toContainText('freigegeben')
    expect((await leseMappe(request, m.nummer)).positionen[0]?.vorgabe.staffelmengen).toEqual([10, 50, 200])

    await befehl(page, 'Weitere Angaben (F2)')
    await page.getByRole('dialog').getByRole('textbox', { name: 'Eigene Staffelmengen' }).fill('80')
    await page.getByRole('dialog').getByRole('textbox', { name: 'Eigene Hauptmenge' }).fill('80')
    await page.keyboard.press('Enter')
    await page.getByRole('dialog', { name: 'Nachkalkulieren lassen?' }).getByRole('button', { name: 'Nachkalkulieren lassen' }).click()
    await expect(zeile(page)).toContainText('Nachkalkulation angefragt')
    // Der Kalkulator beginnt, während die Seite des Vertriebs noch den alten Stand zeigt.
    const p = (await leseMappe(request, m.nummer)).positionen[0]!
    const pfad = `${AN}/${m.id}/positionen/${p.id}/nachkalkulation`
    const v = (await (await kontext.request.get(pfad)).json()) as { version: number; grundlage: { id: string; zeilenversion: number } }
    expect((await kontext.request.post(`${pfad}/uebernehmen`, { data: { version: v.version, kalkulation: v.grundlage.id, kalkulationsversion: v.grundlage.zeilenversion } })).status()).toBe(201)
    await befehl(page, 'Nachkalkulation zurücknehmen')
    await bestaetige(page, 'Nachkalkulation zu Position 1 zurücknehmen?', 'Zurücknehmen')
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(zeile(page)).toContainText('Wird nachkalkuliert')
    await page.getByRole('button', { name: 'Befehle zu Position 1' }).click()
    await expect(page.getByRole('menuitem', { name: 'Nachkalkulation zurücknehmen' })).toHaveCount(0)
  } finally {
    await anfrageLoeschen(kontext.request, m.nummer)
    await kontext.close()
  }
})

test.describe('Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })
  test('Unbekannter Werkstoff: Freigabe erst nach Bestätigung, mit Weg zum Artikel', async ({ page, request }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, [['01', 'A', 'Lagerbock', 'Sonderguss XQ 17', '']])
    try {
      const p = m.positionen[0]!
      const r = await request.post(`${KA}?anfrageposition=${p.id}`, { data: {
        bezeichnung: p.bezeichnung, losgroesse: 50, staffelmengen: [10, 50, 200], materialeinzelkostenJeStueck: 0, saetze: [], einmalkosten: [], teil: { artikel: p.artikel, index: p.index },
        arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Fräsen', ruestzeitMin: 30, stueckzeitMin: 5, maschinensatzEuro: 45, lohnsatzEuro: 38 }],
        materialpositionen: [{ bezeichnung: 'Rundstahl C45', art: 'Zuschnitt', werkstoff: '1.0503', form: 'StangeRund', mass1: 60, laenge: 80, dichteGcm3: 7.85, einheit: 'KG', preisEuro: 1.35 }],
      } })
      expect(r.status(), await r.text()).toBe(201)
      await page.goto(`/#/anfragen/${m.nummer}/1`)
      await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
      const frage = page.getByRole('alertdialog', { name: /freigeben\?$/ })
      await expect(frage).toContainText('Werkstoff der Anfrage konnte nicht geprüft werden: „Sonderguss XQ 17“')
      await expect(frage.getByRole('link', { name: `Werkstoff am Artikel ${p.artikel} zuordnen` })).toHaveAttribute('href', new RegExp(p.artikel))
      await frage.getByRole('button', { name: 'Material stimmt, freigeben' }).click()
      await expect(page.getByText(/^Kalkulation \d+\/1 freigegeben\./)).toBeVisible()
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })
})
