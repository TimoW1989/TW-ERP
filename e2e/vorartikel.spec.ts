import type { Page } from '@playwright/test'
import { artikelLoeschen, bestaetige, expect, mitDatenbank, OHNE_DB, openLaunchpad, test, testnummer, waehle, listenzeilen } from './fixtures'

// Vorartikel (MM05, Paket A1) gegen den Host mit Datenbank, Demomandant 900: erfassen, Dublette mit neuem Index, Freigabe
// durch die AV, Archiv. Eigene Artikel werden am Ende gelöscht.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

async function erfasse(page: Page, teil: { kunde?: string; zeichnung: string; index: string; bezeichnung: string; verfahren?: string }) {
  if (teil.kunde) await page.locator('#ve-kunde').fill(teil.kunde)
  await page.locator('#ve-zeichnungsnummer').fill(teil.zeichnung)
  await page.locator('#ve-index').fill(teil.index)
  if (teil.verfahren) await waehle(page.locator('#ve-vorlage'), teil.verfahren)
  await page.locator('#ve-bezeichnung').fill(teil.bezeichnung)
  await page.keyboard.press('Control+s')
}
const nummerAus = async (page: Page, titel: RegExp) => /5\d{7}/.exec(await page.getByRole('status').filter({ hasText: titel }).first().innerText())?.[0] ?? ''

test.describe('Vorartikel als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('Anfrage erfassen: zwei Teile, Dublette ergänzt den Index; in Liste und Suche ausgeblendet', async ({ page, browser }, info) => {
    const kennung = testnummer(info)
    const nummern: string[] = []
    try {
      await openLaunchpad(page)
      await page.getByRole('button', { name: /Vorartikel.*MM05/ }).click()
      await expect(page.locator('#va-suche')).toBeFocused()
      await page.keyboard.press('Insert')
      await expect(page.locator('#ve-kunde')).toBeFocused()
      await erfasse(page, { kunde: `Demokunde ${kennung}`, zeichnung: `FL-${kennung}-1`, index: 'A', bezeichnung: 'E2E Flansch', verfahren: 'drehteil' })
      const erster = await nummerAus(page, /^.?\s*Vorartikel 5\d{7} angelegt/)
      nummern.push(erster)
      // Kunde und Verfahren bleiben für das nächste Teil stehen, der Fokus auf der Zeichnungsnummer.
      await expect(page.locator('#ve-kunde')).toHaveValue(`Demokunde ${kennung}`)
      await expect(page.locator('#ve-zeichnungsnummer')).toBeFocused()
      await expect(page.locator('#ve-zeichnungsnummer')).toHaveValue('')
      await erfasse(page, { zeichnung: `FL-${kennung}-2`, index: 'A', bezeichnung: 'E2E Deckel' })
      await expect(page.getByText(/^Vorartikel 5\d{7} angelegt\.$/)).not.toContainText(erster)
      nummern.push(await nummerAus(page, /angelegt/))
      // Andere Schreibweise derselben Zeichnung mit neuem Index.
      await erfasse(page, { kunde: `demokunde  ${kennung}`, zeichnung: `fl ${kennung}.1`, index: 'B', bezeichnung: 'E2E Flansch' })
      await expect(page.getByText(`Zeichnung schon bekannt: Artikel ${erster}.`)).toBeVisible()

      await page.keyboard.press('Escape')
      await bestaetige(page, 'Eingaben verwerfen?', 'Verwerfen').catch(() => undefined)
      await page.locator('#va-suche').fill(kennung)
      const zeilen = page.getByRole('table', { name: 'Vorartikelliste' }).locator('tbody tr')
      await expect(zeilen).toHaveCount(2)
      await expect(zeilen.filter({ hasText: erster })).toContainText('B in Arbeit (+1)')
      await expect(zeilen.filter({ hasText: erster })).toContainText('Werkstoff, Stückgewicht, Indexfreigabe')

      await page.goto('/#/artikel')
      await expect(page.getByRole('link', { name: '50000001', exact: true })).toBeVisible()
      // Über die Suche: Mit den Vorartikeln anderer Tests hat die Liste mehr als eine Seite, und neue Nummern stehen hinten.
      await page.goto(`/#/artikel?suche=${kennung}`)
      await expect(page.locator('#mm-suche')).toHaveValue(kennung)
      await expect(page.getByText(/^0 von \d+ Artikeln/)).toBeVisible()
      await expect(page.getByRole('link', { name: erster, exact: true })).toHaveCount(0)
      await waehle(page.locator('#mm-auswahl'), 'MitVorartikeln')
      await expect(page.getByRole('link', { name: erster, exact: true })).toBeVisible()
      await expect(page.getByText(/davon \d+ Vorartikel/)).toBeVisible()
      // Der Vertrieb sieht, was fehlt, gibt aber nicht frei.
      await page.getByRole('link', { name: erster, exact: true }).click()
      await expect(page.getByText('Freigeben darf die Arbeitsvorbereitung.')).toBeVisible()
      await expect(page.getByRole('button', { name: 'Artikel freigeben' })).toHaveCount(0)
    } finally {
      const admin = await browser.newContext({ storageState: 'test-results/.auth/admin.json', baseURL: info.project.use.baseURL, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
      for (const nr of nummern) await artikelLoeschen(admin.request, nr)
      await admin.close()
    }
  })
})

test.describe('Freigabe als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('ergänzen, Index freigeben, Artikel freigeben; vorher keine Charge', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const neu = await request.post('/api/material/vorartikel', { data: { kunde: `Demokunde ${kennung}`, zeichnungsnummer: `AV-${kennung}`, index: 'A', bezeichnung: 'E2E Bolzen', vorlage: 'fraesteil' } })
    expect(neu.status()).toBe(201)
    const nr = ((await neu.json()) as { artikel: string }).artikel
    try {
      await page.goto('/#/charge-anlegen')
      await page.locator('#msc-artikel').fill(nr)
      await page.locator('#msc-menge').fill('1')
      await waehle(page.locator('#msc-einheit'), 'STK')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('alert').filter({ hasText: `Artikel ${nr} ist ein Vorartikel` }).first()).toBeVisible()
      await page.keyboard.press('Escape')
      await bestaetige(page, 'Eingaben verwerfen?', 'Verwerfen')

      await page.goto('/#/vorartikel')
      await page.locator('#va-suche').fill(kennung)
      await expect(page.getByRole('link', { name: nr, exact: true })).toHaveAttribute('href', `#/vorartikel/${nr}`)
      // Der zweite Weg über den Artikel (MM02) bleibt: dieselben Pflichtangaben, Index und Artikel getrennt freigeben.
      await page.goto(`/#/artikel/${nr}`)
      await expect(page.getByRole('heading', { level: 1, name: `${nr} E2E Bolzen` })).toBeVisible()
      const fehlt = page.getByRole('list', { name: 'Zur Freigabe fehlt' })
      await expect(fehlt.getByRole('listitem')).toHaveCount(3)
      const freigeben = page.getByRole('button', { name: 'Artikel freigeben' })
      await expect(freigeben).toBeDisabled()
      // Ein offener Punkt führt zu seinem Feld.
      await fehlt.getByRole('button', { name: /Stückgewicht/ }).click()
      await expect(page.locator('#mm-stueckgewichtKg')).toBeFocused()

      // Das Verfahren steht erst nach der Kalkulation fest: am Vorartikel noch änderbar.
      await waehle(page.locator('#mm-vorlage'), 'drehteil')
      await page.locator('#mm-werkstoff').fill('C45')
      await page.locator('#mm-stueckgewichtKg').fill('0,42')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Artikel ${nr} gesichert.`)).toBeVisible()
      await expect(fehlt.getByRole('listitem')).toHaveText(['Kein Zeichnungsindex ist freigegeben.'])
      await page.getByRole('button', { name: 'Index A freigeben' }).click()
      await expect(page.getByText('vollständig', { exact: true })).toBeVisible()
      await freigeben.click()
      await expect(page.getByText(`Artikel ${nr} freigegeben.`)).toBeVisible()
      await expect(page.getByText('Aktiv', { exact: true })).toBeVisible()
      await expect(page.locator('#mm-vorlage')).toHaveAttribute('readonly', '')
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Vorartikel')
      await page.goto('/#/artikel')
      await expect(page.getByRole('link', { name: nr, exact: true })).toBeVisible()
    } finally {
      await artikelLoeschen(request, nr)
    }
  })

  test('Archiv: Vorschlag nach der Frist, bestätigen, wieder aufnehmen', async ({ page, request }) => {
    // Demo-Vorartikel 50000006: vor 30 Monaten angefragt.
    const [a] = await listenzeilen<{ id: string; version: number; status: string }>(request, '/api/material/artikel?nummer=50000006')
    test.skip(!a || a.status !== 'Vorartikel', 'Demo-Vorartikel 50000006 schon bearbeitet – Demomandant zurücksetzen')
    await page.goto('/#/vorartikel')
    await waehle(page.locator('#va-ansicht'), 'Archivvorschlag')
    const auswahl = page.getByRole('checkbox', { name: 'Artikel 50000006 auswählen' })
    test.skip((await auswahl.waitFor({ timeout: 5000 }).then(() => true, () => false)) === false, 'Demo-Vorartikel 50000006 wurde zuletzt geändert')
    await expect(page.getByRole('button', { name: 'Archivieren' })).toBeDisabled()
    await auswahl.check()
    await page.getByRole('button', { name: '1 archivieren' }).click()
    await bestaetige(page, 'Einen Vorartikel archivieren?', 'Archivieren')
    await expect(page.getByText('1 archiviert.')).toBeVisible()
    await waehle(page.locator('#va-ansicht'), 'Archiviert')
    await page.getByRole('link', { name: '50000006', exact: true }).click()
    await expect(page.getByText('Der Artikel ist überall ausgeblendet')).toBeVisible()
    await expect(page.locator('#mm-bezeichnung')).toBeDisabled()
    await page.getByRole('button', { name: 'Wieder aufnehmen' }).click()
    await expect(page.getByText('Artikel 50000006 wieder aufgenommen.')).toBeVisible()
    await expect(page.locator('#mm-bezeichnung')).toBeEnabled()
  })
})

test.describe('Vorartikel ohne Recht', () => {
  test.use({ rolle: 'lesen' })

  test('Nur lesen: keine Kachel, Direktaufruf abgewiesen, Filter in der Artikelliste geht', async ({ page }) => {
    await openLaunchpad(page)
    await expect(page.getByRole('button', { name: /MM05/ })).toHaveCount(0)
    await page.goto('/#/vorartikel')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
    await page.goto('/#/artikel')
    await waehle(page.locator('#mm-auswahl'), 'Vorartikel')
    await expect(page.getByRole('link', { name: '50000004', exact: true })).toBeVisible()
  })
})
