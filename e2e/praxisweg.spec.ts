import type { Page } from '@playwright/test'
import { artikelLoeschen, bestaetige, expect, mitDatenbank, OHNE_DB, test, testnummer, waehle } from './fixtures'

// Fehler aus dem Praxisweg (Paket R2) gegen den Host mit Datenbank, Demomandant 900: Abweichungen einer bekannten Zeichnung, Werkstoff wie
// auf der Zeichnung, Berichtigen durch den Vertrieb, Sperrgrund, „Index offen“ und Löschschutz. Eigene Artikel werden am Ende weggeräumt.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const V = '/api/material/vorartikel'
interface Teil { kunde: string; zeichnungsnummer: string; index: string; bezeichnung: string; vorlage: string; werkstoff?: string }
const teil = (kennung: string, x: Partial<Teil> = {}): Teil => ({ kunde: `Demokunde ${kennung}`, zeichnungsnummer: `PW-${kennung}`, index: 'A', bezeichnung: 'E2E Welle', vorlage: 'drehteil', ...x })
const zeile = (page: Page, nummer: string) => page.getByRole('table', { name: 'Vorartikelliste' }).getByRole('row').filter({ hasText: nummer })

test.describe('Praxisweg als Vertrieb', () => {
  test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/status of 400/] })

  test('Werkstoff der Zeichnung, Tippfehler berichtigen, bekannte Zeichnung mit anderem Werkstoff', async ({ page, request, browser }, info) => {
    const kennung = testnummer(info)
    let nummer = ''
    try {
      await page.goto('/#/vorartikel')
      await expect(page.locator('#va-suche')).toBeFocused()
      await page.keyboard.press('Insert')
      const t = teil(kennung)
      await page.locator('#ve-kunde').fill(t.kunde)
      await page.locator('#ve-zeichnungsnummer').fill(t.zeichnungsnummer)
      await page.locator('#ve-index').fill(t.index)
      await waehle(page.locator('#ve-vorlage'), 'drehteil')
      await page.locator('#ve-bezeichnung').fill('E2E Wlele')
      await page.locator('#ve-werkstoff').fill('C45 (1.0503)')
      await page.keyboard.press('Control+s')
      const meldung = page.getByRole('status').filter({ hasText: /Vorartikel 5\d{7} angelegt/ })
      await expect(meldung).toBeVisible()
      nummer = /5\d{7}/.exec(await meldung.innerText())?.[0] ?? ''
      await expect(zeile(page, nummer)).toContainText('C45 (1.0503) laut Zeichnung')
      await expect(zeile(page, nummer)).toContainText('Werkstoff, Stückgewicht')
      await page.getByRole('button', { name: '1.0503 C45 zuordnen' }).click()
      await expect(zeile(page, nummer)).not.toContainText('laut Zeichnung')

      // Tippfehler gleich aus der Meldung heraus berichtigen; eine schon vergebene Zeichnung wird am Feld abgewiesen.
      await meldung.getByRole('button', { name: 'Berichtigen' }).click()
      const form = page.getByRole('form', { name: `Vorartikel ${nummer} berichtigen` })
      await expect(form.locator('#ve-bezeichnung')).toHaveValue('E2E Wlele')
      await expect(form.locator('#ve-werkstoff')).toHaveValue('C45 (1.0503)')
      await form.locator('#ve-kunde').fill('Demokunde 10002')
      await form.locator('#ve-zeichnungsnummer').fill('FL 3300-1')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#ve-zeichnungsnummer-msg')).toContainText('Artikel 50000004')
      await form.locator('#ve-kunde').fill(t.kunde)
      await form.locator('#ve-zeichnungsnummer').fill(t.zeichnungsnummer)
      await form.locator('#ve-bezeichnung').fill(t.bezeichnung)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Vorartikel ${nummer} berichtigt.`)).toBeVisible()
      await expect(form).toHaveCount(0)
      await expect(zeile(page, nummer)).toContainText('E2E Welle')

      // Dieselbe Zeichnung kommt mit anderem Werkstoff und Verfahren wieder.
      await page.keyboard.press('Insert')
      await page.locator('#ve-kunde').fill(t.kunde)
      await page.locator('#ve-zeichnungsnummer').fill(t.zeichnungsnummer.toLowerCase())
      await page.locator('#ve-index').fill('A')
      await waehle(page.locator('#ve-vorlage'), 'fraesteil')
      await page.locator('#ve-bezeichnung').fill(t.bezeichnung)
      await page.locator('#ve-werkstoff').fill('42CrMo4+QT')
      await page.keyboard.press('Control+s')
      const tabelle = page.getByRole('table', { name: `Anfrage weicht von Artikel ${nummer} ab` })
      await expect(tabelle.getByRole('row', { name: /^Werkstoff C45 \(1\.0503\) 42CrMo4\+QT/ })).toBeVisible()
      await expect(tabelle.getByRole('row', { name: /^Verfahren Drehteil Frästeil/ })).toBeVisible()
      await expect(zeile(page, nummer)).toContainText('Drehteil')
      await tabelle.getByRole('button', { name: 'Verfahren Frästeil übernehmen' }).click()
      await expect(zeile(page, nummer)).toContainText('Frästeil')
      await expect(tabelle.getByRole('row', { name: /^Werkstoff/ })).toBeVisible()
      const [a] = (await (await request.get(`/api/material/artikel?nummer=${nummer}`)).json()) as { werkstoff: string; werkstoffText: string; vorlage: string }[]
      expect(a).toMatchObject({ werkstoff: '1.0503', werkstoffText: 'C45 (1.0503)', vorlage: 'fraesteil' })

      // Von der Arbeitsvorbereitung erfasst: kein Knopf, der Server lehnt ab.
      await expect(page.getByRole('button', { name: 'Vorartikel 50000004 berichtigen' })).toHaveCount(0)
    } finally {
      const admin = await browser.newContext({ storageState: 'test-results/.auth/admin.json', baseURL: info.project.use.baseURL, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
      if (nummer) await artikelLoeschen(admin.request, nummer)
      await admin.close()
    }
  })
})

test.describe('Praxisweg als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 409/] })

  test('Neuer Index am freigegebenen Artikel: Aufgabe in MM05, öffnen und freigeben; danach nicht mehr löschbar', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const t = teil(kennung, { werkstoff: 'C45' })
    const neu = (await (await request.post(V, { data: t })).json()) as { id: string; artikel: string }
    try {
      const [a] = (await (await request.get(`/api/material/artikel?nummer=${neu.artikel}`)).json()) as Record<string, unknown>[]
      const put = await request.put(`/api/material/artikel/${neu.id}`, { data: { ...a, stueckgewichtKg: 0.8, einheiten: [] } })
      expect(put.status(), await put.text()).toBe(200)
      expect((await request.post(`/api/material/artikel/${neu.id}/freigeben`, { data: { version: 2, indexFreigeben: true } })).status()).toBe(200)
      expect(((await (await request.post(V, { data: { ...t, index: 'B' } })).json()) as { befund: string }).befund).toBe('IndexErgaenzt')

      await page.goto('/#/vorartikel')
      await page.getByRole('button', { name: 'Index offen anzeigen' }).click()
      await expect(page.locator('#va-ansicht')).toHaveText(/^Index offen \(\d+\)$/)
      await page.locator('#va-suche').fill(kennung)
      await expect(zeile(page, neu.artikel)).toContainText('B in Arbeit')
      await zeile(page, neu.artikel).getByRole('link', { name: neu.artikel }).click()
      await expect(page.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B in Arbeit/ })).toBeVisible()
      await page.goBack()
      await waehle(page.locator('#va-ansicht'), 'IndexOffen')
      await page.locator('#va-suche').fill(kennung)
      await page.getByRole('button', { name: `Index B freigeben, Artikel ${neu.artikel}` }).click()
      await bestaetige(page, `Index B an Artikel ${neu.artikel} freigeben?`, 'Freigeben')
      await expect(page.getByText(`Index B an Artikel ${neu.artikel} freigegeben.`)).toBeVisible()
      await expect(zeile(page, neu.artikel)).toHaveCount(0)

      await page.goto(`/#/artikel/${neu.artikel}`)
      await page.getByRole('button', { name: 'Löschen', exact: true }).click()
      await bestaetige(page, `Artikel ${neu.artikel} löschen?`)
      const nicht = page.getByRole('alert').filter({ hasText: 'Nicht gelöscht.' })
      await expect(nicht).toContainText('sperren oder archivieren statt löschen')
      await nicht.getByRole('button', { name: 'Archivieren' }).click()
      await bestaetige(page, `Artikel ${neu.artikel} archivieren?`, 'Archivieren')
      await expect(page.getByText(`Artikel ${neu.artikel} archiviert.`)).toBeVisible()
      await expect(page.locator('#mm-bezeichnung')).toBeDisabled()
    } finally {
      await artikelLoeschen(request, neu.artikel)
    }
  })

  test('Gesperrter Artikel erneut angefragt nennt den Grund; die Führung schlägt den Werkstoff der Zeichnung vor', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const t = teil(kennung, { werkstoff: 'EN AW-6082 T6', vorlage: 'fraesteil' })
    const neu = (await (await request.post(V, { data: t })).json()) as { artikel: string }
    try {
      await page.goto(`/#/vorartikel/${neu.artikel}`)
      const hinweis = page.getByRole('status').filter({ hasText: 'Auf der Zeichnung steht „EN AW-6082 T6“.' })
      await hinweis.getByRole('button', { name: /^EN AW-6082 .* wählen$/ }).click()
      await expect(page.locator('#aa-werkstoff-aendern')).toBeVisible()
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Vorartikel ${neu.artikel} gesichert.`)).toBeVisible()

      await page.goto(`/#/artikel/${neu.artikel}`)
      await page.getByRole('button', { name: 'Sperren', exact: true }).click()
      await page.getByLabel('Sperrgrund').fill('Zeichnung nicht prüfbar')
      await page.keyboard.press('Enter')
      await expect(page.getByText('Grund: Zeichnung nicht prüfbar')).toBeVisible()

      await page.goto('/#/vorartikel')
      await expect(zeile(page, neu.artikel)).toContainText('Zeichnung nicht prüfbar')
      await page.keyboard.press('Insert')
      await page.locator('#ve-kunde').fill(t.kunde)
      await page.locator('#ve-zeichnungsnummer').fill(t.zeichnungsnummer)
      await page.locator('#ve-index').fill('A')
      await waehle(page.locator('#ve-vorlage'), 'fraesteil')
      await page.locator('#ve-bezeichnung').fill(t.bezeichnung)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Artikel ${neu.artikel} ist gesperrt: Zeichnung nicht prüfbar.`)).toBeVisible()
    } finally {
      await artikelLoeschen(request, neu.artikel)
    }
  })
})
