import AxeBuilder from '@axe-core/playwright'
import type { APIRequestContext, Page } from '@playwright/test'
import { VA } from './angebot-ansichten'
import { alsAdmin, bestaetige, expect, KA, mitDatenbank, OHNE_DB, test, vorartikelPerApi, waehle } from './fixtures'

// Kalkulation ohne Anfrage direkt ins Angebot, als Vertrieb. Klicks sind gezählt.
test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/status of 409/] })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

interface Satz { id: string; nummer: string; version: number; status: string }
interface Frei { nummer: number; bezeichnung: string; artikel: string }
/** 10 Stk 66,77 €, 50 Stk 176,10 €, 200 Stk 586,20 €, Werkzeug 132 €; von Hand gerechnet in AngebotDatenbankTests. */
async function freieKalkulation(kunde: string | null, frei = true): Promise<Frei> {
  const kennung = `FK${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}`.toUpperCase()
  const bezeichnung = `Freie Buchse ${kennung}`
  return alsAdmin(async (r) => {
    const artikel = await vorartikelPerApi(r, kennung)
    const antwort = await r.post(KA, { data: {
      bezeichnung, losgroesse: 50, materialeinzelkostenJeStueck: 1, saetze: [], preiseinheit: 1, staffelmengen: [10, 50, 200],
      arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Drehen', ruestzeitMin: 30, stueckzeitMin: 1, maschinensatzEuro: 30, lohnsatzEuro: 30 }],
      einmalkosten: [{ art: 'Werkzeug', bezeichnung: 'Formdrehmeißel', betragEuro: 120, verrechnung: 'Separat' }], teil: { artikel, index: 'A', kunde },
    } })
    expect(antwort.status(), await antwort.text()).toBe(201)
    const k = (await antwort.json()) as { id: string; nummer: number; version: number }
    if (frei) expect((await r.post(`${KA}/${k.id}/freigeben`, { data: { version: k.version } })).status()).toBe(200)
    return { nummer: k.nummer, bezeichnung, artikel }
  })
}
async function verwirf(r: APIRequestContext, nummer: string) {
  const a = (await (await r.get(`${VA}/nummer/${nummer}`)).json()) as Satz
  if (a.status === 'Entwurf') await r.post(`${VA}/${a.id}/verwerfen`, { data: { version: a.version, grund: 'Testende' } })
}
async function neueNummer(page: Page, alt = '-') {
  await page.waitForURL((u) => /angebote\/\d{7}/.test(u.hash) && !u.hash.includes(alt))
  return /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
}
async function barrierefrei(page: Page) {
  const { violations } = await new AxeBuilder({ page }).include('dialog[open]').analyze()
  expect(violations.filter((v) => v.impact === 'critical' || v.impact === 'serious').map((v) => v.id)).toEqual([])
}
/** Die Bezeichnung steht im Entwurf in einem Feld. */
const kalkuliert = (page: Page, k: Frei) => expect(zeilen(page)).toContainText(`Kalkulation ${k.nummer}/1`)
const zeilen = (page: Page) => page.locator('.tw-va-zeilen')

test('KA02: zwei Klicks zum Angebot, beim zweiten Mal Rückfrage; Vertrieb sieht keine Kosten', async ({ page, request }) => {
  const k = await freieKalkulation('E2E Freikunde')
  const angebote: string[] = []
  try {
    const erstelle = async () => {
      await page.goto(`/#/kalkulationen/${k.nummer}`)
      await page.getByRole('button', { name: 'Angebot erstellen' }).click()
      const dialog = page.getByRole('dialog', { name: `Kalkulation ${k.nummer} anbieten` })
      await expect(dialog.getByText('Leer: „E2E Freikunde“ aus der Kalkulation, ohne Stammsatz')).toBeVisible()
      await dialog.getByRole('button', { name: 'Angebot erstellen' }).click()
    }
    await erstelle()
    angebote.push(await neueNummer(page))
    await expect(page.getByText(`Mit den Preisen aus Kalkulation ${k.nummer}`, { exact: false })).toBeVisible()
    await kalkuliert(page, k)
    await expect(zeilen(page)).toContainText('66,77')
    await expect(zeilen(page)).toContainText('586,20')
    await expect(zeilen(page)).toContainText('132,00')
    await expect(page.locator('main')).not.toContainText(/Herstellkosten|Selbstkosten|Preisgrenze/)

    await erstelle()
    const frage = page.getByRole('alertdialog', { name: 'Trotzdem ein neues Angebot?' })
    await expect(frage).toContainText(`Angebot ${angebote[0]}/1`)
    await bestaetige(page, 'Trotzdem ein neues Angebot?', 'Trotzdem anlegen')
    angebote.push(await neueNummer(page, angebote[0]))
  } finally {
    for (const n of angebote) await verwirf(request, n)
  }
})

test('KA02: für einen Stammkunden in einen vorhandenen Entwurf', async ({ page, request }) => {
  const k = await freieKalkulation(null)
  const a = (await (await request.post(VA, { data: { partner: '100001', positionen: [{ art: 'Artikel', artikel: '40000001', mengen: [{ menge: 10, einheit: 'STK' }] }] } })).json()) as Satz
  try {
    await page.goto(`/#/kalkulationen/${k.nummer}`)
    await page.getByRole('button', { name: 'Angebot erstellen' }).click()
    const dialog = page.getByRole('dialog', { name: `Kalkulation ${k.nummer} anbieten` })
    await waehle(dialog.getByLabel('Kunde'), '100001')
    await dialog.getByRole('radio', { name: new RegExp(`^Entwurf ${a.nummer}/1, 1 Position`) }).check()
    await barrierefrei(page)
    await dialog.getByRole('button', { name: 'In Angebot übernehmen' }).click()
    expect(await neueNummer(page)).toBe(a.nummer)
    await expect(page.getByText(`Kalkulation ${k.nummer} übernommen.`)).toBeVisible()
    await kalkuliert(page, k)
  } finally {
    await verwirf(request, a.nummer)
  }
})

test('VA22: Position aus Kalkulation nach Teil gesucht, drei Klicks; nicht Freigegebenes nennt den Weg', async ({ page, request }) => {
  const [k, offen] = [await freieKalkulation('E2E Freikunde'), await freieKalkulation(null, false)]
  const a = (await (await request.post(VA, { data: { partner: '100001', positionen: [] } })).json()) as Satz
  try {
    await page.goto(`/#/angebote/${a.nummer}`)
    let klicks = 0
    const klick = async (name: string) => { klicks++; await page.getByRole('button', { name, exact: true }).click() }
    await klick('Aus Kalkulation …')
    const dialog = page.getByRole('dialog', { name: 'Position aus Kalkulation' })
    const feld = dialog.getByRole('combobox', { name: 'Kalkulation' })
    await expect(feld).toBeFocused()
    await feld.fill(String(offen.nummer))
    await expect(dialog.getByText(`Kalkulation ${offen.nummer} ist in Arbeit. Erst freigeben.`)).toBeVisible()
    await expect(dialog.getByRole('link', { name: `Kalkulation ${offen.nummer} öffnen` })).toBeVisible()
    await expect(dialog.getByRole('button', { name: 'Übernehmen' })).toBeDisabled()
    await feld.fill(k.bezeichnung)
    klicks++
    // Über den Wert, nicht den Text: Die Nummer steckt auch in Maßen anderer Bezeichnungen.
    await page.locator(`[role="option"][data-wert="${k.nummer}"]`).click()
    await expect(dialog.getByText('Kalkuliert ist für „E2E Freikunde“', { exact: false })).toBeVisible()
    await barrierefrei(page)
    await klick('Übernehmen')
    await kalkuliert(page, k)
    await expect(zeilen(page)).toContainText('176,10')
    expect(klicks).toBe(3)
  } finally {
    await verwirf(request, a.nummer)
  }
})

test('VA21: ohne Anfrage mit Kalkulation; ihr Kunde gilt', async ({ page, request }) => {
  const k = await freieKalkulation('E2E Freikunde')
  let nummer = ''
  try {
    await page.goto('/#/angebot-anlegen')
    await waehle(page.getByRole('combobox', { name: 'Kalkulation (optional)' }), String(k.nummer))
    await expect(page.getByText('Leer: „E2E Freikunde“ aus der Kalkulation')).toBeVisible()
    await page.getByRole('button', { name: 'Ohne Anfrage anlegen' }).click()
    nummer = await neueNummer(page)
    await kalkuliert(page, k)
  } finally {
    if (nummer) await verwirf(request, nummer)
  }
})
