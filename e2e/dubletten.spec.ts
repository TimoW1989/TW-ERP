import type { APIRequestContext, Page } from '@playwright/test'
import { anfrageLoeschen, fuegeEin } from './anfrage-ansichten'
import { artikelLoeschen, bestaetige, bisAngaben, expect, listenzeilen, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, testnummer, vorartikelPerApi } from './fixtures'

// Artikeldubletten gegen den Host mit Datenbank, Demomandant 900: Anlage hält an, Bestandsliste MM07, Teileliste. Angelegtes wird gelöscht.
const MAT = '/api/material'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function handelsware(request: APIRequestContext, bezeichnung: string, x: Record<string, unknown> = {}): Promise<string> {
  const r = await request.post(`${MAT}/artikel`, { data: { vorlage: 'handelsware', bezeichnung, basiseinheit: 'STK', lagereinheit: 'STK', version: 0, ...x } })
  expect(r.status(), await r.text()).toBe(201)
  return ((await r.json()) as { nummer: string }).nummer
}
const neueNummer = async (page: Page) => /^\d{8}/.exec(await page.getByRole('heading', { level: 1, name: /^7\d{7} / }).innerText())?.[0] ?? ''

test.describe('Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('MM01: gleiche Teilenummer hält an; vorhandenen verwenden nimmt die Eingaben mit, zurück sind sie noch da, mit Grund entsteht ein eigener', async ({ page, request }, info) => {
    const k = testnummer(info)
    const nummern = [await handelsware(request, `E2E Ring ${k}`, { herstellerTeilenummer: `HT-${k}` })]
    const da = nummern[0] ?? ''
    try {
      const erfasse = async () => {
        await page.goto('/#/artikel-anlegen')
        await bisAngaben(page, 'Handelsware', 'handelsware', '')
        await page.locator('#mm-hersteller').fill('Demoteile')
        await page.locator('#mm-herstellerTeilenummer').fill(`HT-${k}`)
        await page.locator('#mm-bezeichnung').fill(`E2E Ring klein ${k}`)
        await expect(page.getByText('Den Artikel gibt es schon.')).toBeVisible()
        await page.keyboard.press('Control+s')
        await expect(page.locator('#mm-dublettengrund')).toBeFocused()
      }
      await erfasse()
      await page.getByRole('button', { name: `${da} verwenden` }).click()
      await expect(page).toHaveURL(new RegExp(`#/artikel/${da}`))
      await page.getByRole('button', { name: 'Zurück zur Anlage' }).click()
      await expect(page.locator('#mm-bezeichnung')).toHaveValue(`E2E Ring klein ${k}`)
      await expect(page.locator('#mm-herstellerTeilenummer')).toHaveValue(`HT-${k}`)

      await page.getByRole('button', { name: `${da} verwenden` }).click()
      await expect(page.getByText('Fehlt hier: Hersteller Demoteile')).toBeVisible()
      await page.getByRole('button', { name: 'Leere Felder füllen' }).click()
      await expect(page.locator('#mm-hersteller')).toHaveValue('Demoteile')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Artikel ${da} gesichert`)).toBeVisible()

      await erfasse()
      await page.locator('#mm-dublettengrund').fill('andere Verpackung')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('button', { name: 'Weiteren Artikel anlegen' })).toBeFocused()
      const neu = await neueNummer(page)
      nummern.push(neu)
      await page.goto(`/#/artikel/${neu}`)
      await expect(page.getByText(`Trotz ${da}: andere Verpackung`).first()).toBeVisible()
    } finally {
      for (const nr of nummern) await artikelLoeschen(request, nr)
    }
  })

  test('MM07: kein Duplikat bleibt gemerkt, lebt mit geänderten Merkmalen auf; Ersetzen sperrt und schlägt den Nachfolger vor', async ({ page, request }, info) => {
    const k = testnummer(info)
    const a = await handelsware(request, `E2E Bolzen ${k} lang`)
    const b = await handelsware(request, `e2e bolzen-${k}, LANG`)
    try {
      await tcodeOeffnen(page, 'MM07')
      await page.locator('#du-suche').fill(k)
      const gruppe = page.getByRole('region', { name: new RegExp(`^${a}`) })
      await expect(gruppe).toContainText(`${a} / ${b}`)
      await gruppe.getByRole('button', { name: `${a} und ${b} sind kein Duplikat` }).click()
      const frage = page.getByRole('alertdialog')
      await frage.getByRole('textbox').fill('andere Oberfläche')
      await frage.getByRole('button', { name: 'Merken' }).click()
      await expect(page.getByText(`${a} und ${b} sind kein Duplikat.`)).toBeVisible()
      await expect(gruppe).toHaveCount(0)

      // Merkmal geändert: Das Paar ist wieder offen.
      const [satz] = await listenzeilen<{ id: string }>(request, `${MAT}/artikel?nummer=${b}`)
      const ganz = (await (await request.get(`${MAT}/artikel/${satz?.id}`)).json()) as Record<string, unknown>
      expect((await request.put(`${MAT}/artikel/${satz?.id}`, { data: { ...ganz, bezeichnung: `Bolzen E2E ${k} lang` } })).status()).toBe(200)
      await page.reload()
      await expect(gruppe).toBeVisible()

      await gruppe.getByRole('button', { name: `${a} gilt, ${b} sperren` }).click()
      await expect(page.getByRole('alertdialog')).toContainText('wird nirgends verwendet')
      await bestaetige(page, `Artikel ${b} sperren, ${a} gilt?`, 'Sperren und ersetzen')
      await expect(page.getByText(`Artikel ${b} ist gesperrt und durch ${a} ersetzt.`)).toBeVisible()
      await expect(gruppe).toHaveCount(0)

      await page.goto('/#/artikel-anlegen')
      await bisAngaben(page, 'Handelsware', 'handelsware', '')
      await page.locator('#mm-bezeichnung').fill(`Bolzen E2E ${k} lang`)
      await expect(page.getByRole('button', { name: `${a} verwenden` }).first()).toBeVisible()
    } finally {
      for (const nr of [b, a]) await artikelLoeschen(request, nr)
    }
  })
})

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('KA21: andere Schreibweise der Zeichnung wird mit einem Klick auf den vorhandenen Artikel umgestellt; MM07 fehlt', async ({ page, request }, info) => {
    const k = testnummer(info)
    const kunde = `Demokunde ${k}`
    const nummer = await vorartikelPerApi(request, k, { kunde, zeichnungsnummer: `FL-${k}-10`, index: 'A', bezeichnung: 'Flansch' })
    let mappe = 0
    try {
      await openLaunchpad(page)
      await expect(page.getByRole('button', { name: /MM07/ })).toHaveCount(0)
      await page.goto('/#/anfrage-anlegen')
      await page.locator('#an-kunde').fill(kunde)
      await fuegeEin(page, `Zeichnung\tIndex\tBezeichnung\nFL-${k}-10-B\t\tFlansch\nFL-${k}-20\tA\tDeckel`)
      await page.getByRole('button', { name: 'Vorhandenen Artikel verwenden' }).click()
      await expect(page.getByLabel('Zeichnung, Zeile 1', { exact: true })).toHaveValue(`FL-${k}-10`)
      await expect(page.getByLabel('Index, Zeile 1', { exact: true })).toHaveValue('B')
      await expect(page.locator('#an-uebernehmen')).toBeFocused()
      await page.keyboard.press('Enter')
      await expect(page.getByRole('heading', { level: 1, name: /1\d{6}/ })).toBeVisible()
      mappe = Number(/1\d{6}/.exec(await page.getByRole('heading', { level: 1 }).innerText())?.[0])
      const artikel = await listenzeilen<{ nummer: string }>(request, `${MAT}/artikel?auswahl=MitVorartikeln&suche=${k}`)
      expect(artikel).toHaveLength(2)
      expect(artikel.map((x) => x.nummer)).toContain(nummer)
    } finally {
      if (mappe) await anfrageLoeschen(request, mappe)
      await artikelLoeschen(request, nummer)
    }
  })
})

async function tcodeOeffnen(page: Page, code: string) {
  await page.goto('/#/')
  await tcodeFeld(page).fill(`/n${code}`)
  await tcodeFeld(page).press('Enter')
  await expect(page.getByRole('heading', { level: 1, name: 'Mögliche Dubletten' })).toBeVisible()
}
