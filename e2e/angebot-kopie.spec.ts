import type { APIRequestContext, Page } from '@playwright/test'
import { anfrageLoeschen } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg, VA } from './angebot-ansichten'
import { alsAdmin, bestaetige, expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'

// Angebot kopieren und offene Positionen übernehmen, als Vertrieb. Klicks sind gezählt: Knopf und „Entwurf anlegen“.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

interface Satz { id: string; nummer: string; version: number; status: string }
const lies = async (r: APIRequestContext, nummer: string) => (await (await r.get(`${VA}/nummer/${nummer}`)).json()) as Satz
/** Erst die Seite verlassen: Sie rechnet kurz nach jeder Eingabe nach, und auf ein schon verworfenes Angebot käme 409. */
async function verwirf(page: Page, r: APIRequestContext, nummer: string) {
  await page.goto('about:blank')
  const a = await lies(r, nummer)
  if (a.status === 'Entwurf') await r.post(`${VA}/${a.id}/verwerfen`, { data: { version: a.version, grund: 'Testende' } })
}
const ZUSCHNITT = { art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, mengen: [{ menge: 2, einheit: 'STK' }] }
const ARTIKEL = { art: 'Artikel', artikel: '40000001', mengen: [{ menge: 10, einheit: 'STK' }] }
async function ohneAnfrage(r: APIRequestContext, partner: string, positionen: object[]): Promise<Satz> {
  const antwort = await r.post(VA, { data: { partner, positionen } })
  expect(antwort.status(), await antwort.text()).toBe(201)
  return (await antwort.json()) as Satz
}
/** Nummer des neuen Angebots; die alte steht vorher in der Adresse. */
async function neueNummer(page: Page, alt: string) {
  await page.waitForURL((u) => /angebote\/\d{7}/.test(u.hash) && !u.hash.includes(alt))
  return /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
}
function zaehler(page: Page) {
  const z = { klicks: 0 }
  return { z, klick: async (name: string | RegExp) => { z.klicks++; await page.getByRole('button', { name }).click() } }
}

test('VA22: kopieren in zwei Klicks, alter Preis daneben, Verweis in beide Richtungen', async ({ page, request }) => {
  const a = await ohneAnfrage(request, '100001', [ZUSCHNITT, ARTIKEL])
  let neu = ''
  try {
    await page.goto(`/#/angebote/${a.nummer}`)
    const { z, klick } = zaehler(page)
    await klick('Kopieren …')
    const dialog = page.getByRole('dialog', { name: `Angebot ${a.nummer}/1 kopieren` })
    await expect(dialog.getByText('2 Positionen kommen mit', { exact: false })).toBeVisible()
    await expect(dialog.getByRole('table')).toContainText('gleich')
    await klick('Entwurf anlegen')
    neu = await neueNummer(page, a.nummer)
    expect(z.klicks).toBe(2)
    await expect(page.getByText(`Angebot ${neu} angelegt.`)).toBeVisible()
    await expect(page.getByText(/^Im alten Angebot: 2\sStk/)).toBeVisible()
    await page.getByRole('link', { name: `Angebot ${a.nummer}/1` }).click()
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^Angebot ${a.nummer}/1`) })).toBeVisible()
    await expect(page.getByRole('link', { name: `Angebot ${neu}/1` })).toBeVisible()
    expect((await lies(request, a.nummer)).version).toBe(a.version)
  } finally {
    if (neu) await verwirf(page, request, neu)
    await verwirf(page, request, a.nummer)
  }
})

test('VA22: für einen anderen Kunden, nur eine Position', async ({ page, request }) => {
  const a = await ohneAnfrage(request, '100001', [ZUSCHNITT, ARTIKEL])
  let neu = ''
  try {
    await page.goto(`/#/angebote/${a.nummer}`)
    await page.getByRole('button', { name: 'Kopieren …' }).click()
    const dialog = page.getByRole('dialog')
    await waehle(dialog.getByLabel('Für einen anderen Kunden (optional)'), '100002')
    await expect(dialog.getByText(/gelten dessen Bedingungen, Sprache, Währung und Preise/)).toBeVisible()
    await dialog.getByRole('checkbox', { name: /^Position 20 / }).uncheck()
    await expect(dialog.getByText('1 Position kommt mit', { exact: false })).toBeVisible()
    await dialog.getByRole('button', { name: 'Entwurf anlegen' }).click()
    neu = await neueNummer(page, a.nummer)
    await expect(page.getByRole('link', { name: 'Kunde 100002' })).toBeVisible()
    await expect(page.locator('.tw-va-zeilen > tbody')).toHaveCount(1)
  } finally {
    if (neu) await verwirf(page, request, neu)
    await verwirf(page, request, a.nummer)
  }
})

test('VA22 und VA25: nach der Teilabsage die offenen Positionen in zwei Klicks', async ({ page, request }) => {
  const m = await alsAdmin((r) => anfrageZumAnbieten(r, `VK${Date.now().toString(36).toUpperCase()}`, 2, [50]))
  const neue: string[] = []
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await page.getByRole('button', { name: 'Angebot anlegen' }).click()
    await page.waitForURL(/angebote\/\d{7}/)
    const nummer = /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^Angebot ${nummer}/1`) })).toBeVisible()
    await page.keyboard.press('Control+Enter')
    await bestaetige(page, `Angebot ${nummer}/1 ausgeben?`, 'Ausgeben')
    await expect(page.getByText(`Angebot ${nummer}/1 ausgegeben.`)).toBeVisible()
    await expect(page.getByRole('button', { name: /^Offene Positionen/ })).toHaveCount(0)
    await page.getByRole('button', { name: 'Absage …' }).click()
    const dialog = page.getByRole('dialog')
    await waehle(dialog.getByLabel(/Warum bestellt der Kunde nicht/), 'Preis')
    await dialog.getByRole('checkbox', { name: /^10 / }).uncheck()
    await dialog.getByRole('button', { name: 'Positionen absagen' }).click()
    await expect(page.getByText('Absage festgehalten; der Rest des Angebots bleibt offen.')).toBeVisible()

    const { z, klick } = zaehler(page)
    await klick('Offene Positionen in neues Angebot …')
    await expect(dialog.getByRole('checkbox', { name: /^Position 10 / })).toBeChecked()
    await expect(dialog.getByText('abgesagt', { exact: true })).toBeVisible()
    await klick('Entwurf anlegen')
    neue.push(await neueNummer(page, nummer))
    expect(z.klicks).toBe(2)
    await expect(page.getByText(/^Offene Positionen aus/)).toBeVisible()
    await expect(page.getByRole('link', { name: `Anfrage ${m.nummer}` })).toBeVisible()

    // In der Liste schlägt derselbe Knopf gleich die offenen Positionen vor und nennt das schon angelegte Angebot.
    await page.goto(`/#/angebote-nachfassen?suche=${nummer}`)
    await page.getByRole('button', { name: `Kopieren, ${nummer}/1` }).click()
    await expect(dialog.getByRole('checkbox', { name: 'Nur, was noch offen ist' })).toBeChecked()
    await expect(dialog.getByText(new RegExp(`schon in Angebot ${neue[0] ?? ''}`))).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(dialog).toHaveCount(0)
  } finally {
    for (const n of neue) await verwirf(page, request, n)
    await alsAdmin(async (r) => { await raeumeAngeboteWeg(r, m.nummer); await anfrageLoeschen(r, m.nummer) })
  }
})
