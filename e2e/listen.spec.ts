import type { Page } from '@playwright/test'
import { expect, listenzeilen, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'

// Listen großer Bestände: Seiten, Suche und Sortierung vom Server, Stand in der Adresse. Damit der kleine Demobestand mehrere Seiten
// ergibt, bittet der Test den echten Server um kürzere Seiten.
const kurzeSeiten = (page: Page, pfad: string, groesse: number) =>
  page.route((u) => u.pathname === pfad && !u.searchParams.has('nummer') && !u.searchParams.has('nummern'), (r) => {
    const u = new URL(r.request().url())
    u.searchParams.set('groesse', String(groesse))
    return r.continue({ url: u.toString() })
  })
const MM = '/api/material/artikel'
const seiten = (page: Page) => page.getByRole('navigation', { name: 'Seiten' })
const nummern = (page: Page) => page.getByRole('table').locator('tbody tr td:first-child a').allTextContents()

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

test('MM03: blättern ohne Lücken und Doppelte, „Zurück“ und Neuladen behalten die Seite', async ({ page, request }) => {
  await kurzeSeiten(page, MM, 5)
  await page.goto('/#/artikel')
  await expect(seiten(page).getByRole('status')).toContainText('Seite 1 von')
  const alle = (await listenzeilen<{ nummer: string }>(request, `${MM}?gesperrt=false&groesse=200&sortierung=nummer`)).map((a) => a.nummer)
  await expect(page.getByText(new RegExp(`^${alle.length} von \\d+ Artikeln$`))).toBeVisible()

  const gesehen = await nummern(page)
  for (let s = 2; s <= Math.min(4, Math.ceil(alle.length / 5)); s++) {
    // Abwechselnd Knopf und Taste.
    if (s % 2) await page.keyboard.press('Alt+PageDown')
    else await seiten(page).getByRole('button', { name: 'Weiter' }).click()
    await expect(seiten(page).getByRole('status')).toContainText(`Seite ${s} von`)
    gesehen.push(...(await nummern(page)))
  }
  expect(gesehen).toEqual(alle.slice(0, gesehen.length))

  const vorher = await nummern(page)
  await expect(page).toHaveURL(/#\/artikel\?seite=\d$/)
  await page.getByRole('link', { name: vorher[1], exact: true }).click()
  await expect(page.locator('h1.tw-objhead-title')).toContainText(vorher[1] ?? '')
  await page.goBack()
  await expect(page.getByRole('link', { name: vorher[0], exact: true })).toBeVisible()
  expect(await nummern(page)).toEqual(vorher)
  await page.reload()
  await expect(page.getByRole('link', { name: vorher[0], exact: true })).toBeVisible()
  await seiten(page).getByRole('button', { name: 'Letzte' }).click()
  await expect(seiten(page).getByRole('button', { name: 'Weiter' })).toHaveAttribute('aria-disabled', 'true')
  await expect(seiten(page).getByRole('button', { name: 'Letzte' })).toBeFocused()
})

test('MM03: Suche und Filter gelten über den ganzen Bestand und stehen in der Adresse; Enter vor der Antwort öffnet den Treffer', async ({ page }) => {
  await kurzeSeiten(page, MM, 3)
  await page.goto('/#/artikel')
  await expect(seiten(page)).toBeVisible()
  // 20000001 steht nicht auf der ersten Seite.
  expect(await nummern(page)).not.toContain('20000001')
  await page.locator('#mm-suche').pressSequentially('rund c45')
  await page.keyboard.press('Enter')
  await expect(page.locator('h1.tw-objhead-title')).toContainText('20000001')
  await page.goBack()
  await expect(page.locator('#mm-suche')).toHaveValue('rund c45')
  await expect(page).toHaveURL(/#\/artikel\?suche=rund\+c45$/)
  await expect.poll(() => nummern(page)).toEqual(['20000001'])
  // Derselbe Transaktionscode noch einmal: die Liste beginnt frisch.
  await page.getByLabel('Transaktionscode').fill('/nMM03')
  await page.keyboard.press('Enter')
  await expect(page.locator('#mm-suche')).toHaveValue('')
  await expect(seiten(page)).toBeVisible()
  // Lesezeichen auf eine Seite, die es nicht (mehr) gibt: letzte Seite statt leerer Liste.
  await page.goto('/#/artikel?seite=900')
  await expect(seiten(page).getByRole('button', { name: 'Letzte' })).toHaveAttribute('aria-disabled', 'true')
  expect((await nummern(page)).length).toBeGreaterThan(0)
})

test('KA03: sortieren per Tastatur, absteigend beim zweiten Mal', async ({ page }) => {
  await page.goto('/#/kalkulationen')
  const kopf = page.getByRole('columnheader', { name: 'Losgröße Stk' })
  await expect(page.getByRole('columnheader', { name: 'Nummer' })).toHaveAttribute('aria-sort', 'descending')
  await kopf.getByRole('button').focus()
  const spalte = async () => (await page.getByRole('table').locator('tbody tr td:nth-child(4)').allTextContents()).map((t) => Number(t.replace(/\./g, '')))
  await page.keyboard.press('Enter')
  await expect(kopf).toHaveAttribute('aria-sort', 'ascending')
  await expect(page.getByRole('table')).toHaveAttribute('aria-busy', 'false')
  const auf = await spalte()
  expect(auf).toEqual([...auf].sort((a, b) => a - b))
  await page.keyboard.press('Enter')
  await expect(kopf).toHaveAttribute('aria-sort', 'descending')
  await expect(page.getByRole('table')).toHaveAttribute('aria-busy', 'false')
  const ab = await spalte()
  expect(ab).toEqual([...ab].sort((a, b) => b - a))
  await expect(page).toHaveURL(/sortierung=-losgroesse/)
})

test('MSC1: Artikel und Eltern-Charge sucht der Server beim Tippen', async ({ page }) => {
  await page.goto('/#/charge-anlegen')
  await waehleNachSuche(page, page.locator('#msc-artikel'), 'rund c45', '20000001')
  await expect(page.locator('#msc-artikel')).toHaveValue('20000001')
  await expect(page.getByText('Rundstahl Ø 40 C45 · Neuware')).toBeVisible()
  await waehle(page.locator('#msc-stufe'), 'Zuschnitt')
  const eltern = page.getByRole('combobox', { name: 'Eltern-Charge 1' })
  if ((await eltern.count()) === 0) await page.getByRole('button', { name: 'Eltern-Charge hinzufügen' }).click()
  await waehleNachSuche(page, eltern, 'rundstahl', '26-000013')
  await expect(eltern).toHaveValue('26-000013')
})

test('MB56: Charge suchen, Enter öffnet den Nachweis', async ({ page }) => {
  await page.goto('/#/verwendung')
  const feld = page.locator('#mb56-charge')
  await feld.pressSequentially('26-000006')
  await page.keyboard.press('Enter')
  await expect(page.locator('h1.tw-objhead-title')).toHaveText('Verwendungsnachweis 26-000006')
})

async function waehleNachSuche(page: Page, feld: ReturnType<Page['locator']>, suche: string, wert: string) {
  await feld.pressSequentially(suche)
  await page.locator(`.tw-klappe [role="option"][data-wert="${wert}"]`).click()
}

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('ohne Herstellkosten: keine Spalte und kein Sortieren danach', async ({ page, request }) => {
    await page.goto('/#/kalkulationen')
    await expect(page.getByRole('columnheader', { name: 'Preis', exact: true })).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'HK je Stk' })).toHaveCount(0)
    const verboten = await request.get('/api/kalkulation?sortierung=-herstellkostenJeStueck')
    expect(verboten.status()).toBe(403)
    expect(((await verboten.json()) as { berechtigung: string }).berechtigung).toBe('kalkulation.details.sehen')
  })
})
