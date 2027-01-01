import { expect, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test } from './fixtures'

// Befehlsfeld (Welle 18): Funktionen nach Namen; Kürzel, Nummern und Scans gehen an den Vorschlägen vorbei.
test('„schn“ findet Schnittwerte und Verschnittplan; Pfeil und Enter öffnen, Esc schließt', async ({ page }) => {
  await openLaunchpad(page)
  const feld = tcodeFeld(page)
  const liste = page.getByRole('listbox', { name: 'Funktionen' })
  await feld.pressSequentially('schn')
  await expect(liste.getByRole('option').first()).toHaveText('KA11Schnittwerte')
  await expect(liste.getByRole('option').nth(1)).toHaveText('KA31Verschnittplan')
  // Die Liste liegt ganz im Bild und über der Kopfleiste, sie wird nicht abgeschnitten.
  await expect(liste.getByRole('option').last()).toBeInViewport({ ratio: 1 })
  await page.keyboard.press('Escape')
  await expect(liste).toHaveCount(0)
  await expect(feld).toHaveValue('schn')
  await feld.pressSequentially('i')
  await page.keyboard.press('ArrowDown')
  await expect(liste.getByRole('option', { selected: true })).toHaveText('KA11Schnittwerte')
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/#\/schnittwerte$/)
  await expect(feld).toHaveValue('')
  // Mit der Maus.
  await feld.fill('verschnitt')
  await liste.getByRole('option', { name: /KA31/ }).click()
  await expect(page).toHaveURL(/#\/verschnittplan$/)
})

test('Die Fußzeile sagt vorher, was Enter tut; im niedrigen Fenster bleibt der gewählte Vorschlag im Bild', async ({ page }) => {
  // 1366 × 768 bei 200 % Zoom.
  await page.setViewportSize({ width: 683, height: 300 })
  await openLaunchpad(page)
  const fuss = page.locator('.tw-vorschlag .tw-klappe-fuss')
  await tcodeFeld(page).pressSequentially('an')
  await expect(fuss).toContainText('Enter sucht „an“ als Nummer')
  await expect(fuss).toBeInViewport({ ratio: 1 })
  await expect(page.getByRole('option')).toHaveCount(8)
  for (let i = 0; i < 8; i++) {
    await page.keyboard.press('ArrowDown')
    await expect(page.getByRole('option', { selected: true })).toBeInViewport({ ratio: 0.9 })
  }
  await tcodeFeld(page).fill('ka22')
  await expect(fuss).toContainText('Enter öffnet KA22')
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/#\/anfragen$/)
})

test('Scan: Zeichen und Enter ohne Pause öffnen Beleg und Etikett, auch mit der Maus auf der Liste', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await openLaunchpad(page)
  const feld = tcodeFeld(page)
  // Der Zeiger steht dort, wo die Vorschläge aufgehen.
  await feld.fill('pr')
  await page.getByRole('option').first().hover()
  await feld.fill('')
  for (const [scan, ziel] of [['50000005', /#\/artikel\/50000005$/], ['T-10001', /T-10001$/], ['PMPM-00001', /PM-00001/], ['WKWK-000001', /WK-000001$/], ['pmpmß00001', /PM-00001/], ['ka22', /#\/anfragen$/], ['/nKA03', /#\/kalkulationen$/], ['MM03 50000005', /#\/artikel-anzeigen\/50000005$/]] as const) {
    await feld.focus()
    await page.keyboard.type(`${scan}\n`)
    await expect(page).toHaveURL(ziel)
    await expect(page.getByRole('listbox', { name: 'Funktionen' })).toHaveCount(0)
  }
})

test('Enter ohne Wahl sucht wie bisher eine Nummer; die Meldung nennt passende Funktionen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await openLaunchpad(page)
  await tcodeFeld(page).fill('Schnittwerte')
  await page.keyboard.press('Enter')
  const meldung = page.locator('#tcode-error')
  await expect(meldung).toContainText('„Schnittwerte“ gibt es nicht, weder als Transaktion noch als Nummer.')
  await meldung.getByRole('link', { name: 'Schnittwerte (KA11)' }).click()
  await expect(page).toHaveURL(/#\/schnittwerte$/)
})

test.describe('Werker', () => {
  test.use({ rolle: 'werker' })
  test('sieht nur, was er öffnen darf; am schmalen Bildschirm passt die Liste ins Fenster', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width: 800, height: 1000 })
    await openLaunchpad(page)
    await tcodeFeld(page).fill('angebot')
    await expect(page.getByRole('listbox', { name: 'Funktionen' })).toHaveCount(0)
    await tcodeFeld(page).fill('melden')
    await expect(page.getByRole('option')).toHaveText(['QM01Befund melden', 'CO11Rückmelden', 'WZ31Werkzeugausgabe'])
    const kasten = await page.locator('.tw-vorschlag').boundingBox()
    expect(kasten!.x + kasten!.width).toBeLessThanOrEqual(800)
  })
})
