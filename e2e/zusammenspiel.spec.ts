import path from 'node:path'
import { fileURLToPath } from 'node:url'
import type { APIRequestContext, Page } from '@playwright/test'
import { artikelLoeschen, expect, listenzeilen, mitDatenbank, OHNE_DB, test, testnummer, weiter } from './fixtures'

// Zusammenspiel der Module über den Artikel, Demomandant 900: Aufgabe (vorgang) → Artikel (material) → Zeichnung (dms) und zurück.
const PLATTE = path.join(path.dirname(fileURLToPath(import.meta.url)), 'dateien', '03-halteplatte.pdf')

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function vorartikel(request: APIRequestContext, kennung: string): Promise<string> {
  const r = await request.post('/api/material/vorartikel', { data: { kunde: `Demokunde ${kennung}`, zeichnungsnummer: `ZS-${kennung}`, index: 'A', bezeichnung: 'E2E Halteplatte', vorlage: 'fraesteil', werkstoff: 'C45' } })
  expect(r.status()).toBe(201)
  return ((await r.json()) as { artikel: string }).artikel
}
const aufgaben = (request: APIRequestContext, nummer: string, zahl: number) =>
  expect.poll(async () => (await listenzeilen(request, `/api/vorgang/aufgaben?nummern=${nummer}&sicht=Gruppe`)).length, { timeout: 15_000 }).toBe(zahl)

/** Zeichnung ablegen und das fehlende Gewicht ergänzen: danach fehlt nur noch die Freigabe. */
async function vervollstaendigen(page: Page, nummer: string) {
  await page.goto(`/#/vorartikel/${nummer}`)
  await page.getByTestId('dokumente-dateien').setInputFiles(PLATTE)
  await expect(page.getByText('03-halteplatte.pdf abgelegt.')).toBeVisible()
  await page.locator('#mm-stueckgewichtKg').fill('0,8')
  await page.keyboard.press('Control+s')
  await expect(page.getByText(`Vorartikel ${nummer} gesichert.`)).toBeVisible()
}

async function ausAufgabe(page: Page, nummer: string, tcode: string) {
  await page.goto('/#/aufgaben')
  await page.getByLabel('Suche').fill(nummer)
  await expect(page.getByRole('table', { name: 'Aufgabenliste' }).getByRole('row', { name: new RegExp(nummer) })).toBeVisible()
  await page.getByLabel('Suche').press('Enter')
  await page.getByRole('link', { name: `Öffnen (${tcode})` }).click()
}

test.use({ rolle: 'av' })

test('Aufgabe führt zum Vorartikel mit seiner Zeichnung; ein neuer Index meldet sich wieder und zeigt seine eigenen Dokumente', async ({ page, request }, info) => {
  const nummer = await vorartikel(request, testnummer(info))
  try {
    await vervollstaendigen(page, nummer)
    await aufgaben(request, nummer, 1)
    await ausAufgabe(page, nummer, 'MM05')
    await expect(page.getByRole('heading', { name: 'Dokumente zu Index A' })).toBeVisible()
    await expect(page.getByRole('list', { name: 'Dokumente', exact: true })).toContainText('03-halteplatte.pdf')
    await weiter(page, 'Zusammenfassung')
    await page.keyboard.press('Control+Enter')
    await expect(page.getByText(`Artikel ${nummer} freigegeben.`)).toBeVisible()
    await aufgaben(request, nummer, 0)

    await page.goto(`/#/artikel/${nummer}`)
    await page.locator('#ix-index').fill('B')
    await page.locator('#ix-aenderungsgrund').fill('Bohrung größer')
    await page.getByRole('button', { name: 'Neuer Index' }).click()
    await expect(page.getByRole('heading', { name: 'Dokumente zu Index B' })).toBeVisible()
    await aufgaben(request, nummer, 1)
    // Freizugeben ist B: seine Dokumente stehen da, nicht die des noch gültigen Index A. In der Anzeige gilt weiter A.
    await ausAufgabe(page, nummer, 'MM02')
    await expect(page.getByRole('heading', { name: 'Dokumente zu Index B' })).toBeVisible()
    await page.goto(`/#/artikel-anzeigen/${nummer}`)
    await expect(page.getByRole('heading', { name: 'Dokumente zu Index A' })).toBeVisible()
  } finally {
    await artikelLoeschen(request, nummer)
  }
})

test('Vorartikel löschen nimmt Aufgabe und Dokumente mit', async ({ page, request }, info) => {
  const nummer = await vorartikel(request, testnummer(info))
  const dokumente = () => request.get(`/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=${nummer}%2FA`)
  try {
    await vervollstaendigen(page, nummer)
    await aufgaben(request, nummer, 1)
    const { dokumente: [d] } = (await (await dokumente()).json()) as { dokumente: { id: string }[] }
    await artikelLoeschen(request, nummer)
    await aufgaben(request, nummer, 0)
    expect((await dokumente()).status()).toBe(404)
    expect((await request.get(`/api/dms/dokumente/${d?.id ?? ''}/versionen/1/inhalt`)).status()).toBe(404)
  } finally {
    await artikelLoeschen(request, nummer)
  }
})
