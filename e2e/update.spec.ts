import { expect, mitDatenbank, OHNE_DB, test, tcodeFeld, funktion } from './fixtures'
import { openUpdate, starteUpdate, Updatedienst } from './update-dienst'

// Update über die Oberfläche (SPAM) mit simuliertem Betriebsdienst: Erfolg, Rückfall, Neustart, Abbrechen, Prod gesperrt.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const sperre = (page: import('@playwright/test').Page) => page.getByRole('dialog', { name: 'TW-ERP wird aktualisiert' })

test.describe('während des Neustarts', () => {
  test.use({ expectedConsoleErrors: [/ERR_CONNECTION_REFUSED|status of 400/] })

  test('Erfolg: Vorlauf, Fortschritt, Neustart, neue Version, Neuladen; Eingaben anderer Seiten bleiben stehen', async ({ page, context }) => {
    const dienst = new Updatedienst()
    await openUpdate(page, dienst)
    // Zweiter Benutzer mit offener Eingabe.
    const kollege = await context.newPage()
    await dienst.einrichten(kollege)
    await kollege.goto('/#/passwort')
    await kollege.getByLabel('Bisheriges Passwort').fill('halb getippt')

    const dialog = await starteUpdate(page, '5', 'falsch')
    await expect(dialog.getByText(/Passwort falsch/)).toBeVisible()
    await dialog.getByLabel(/^Ihr Passwort/).fill('richtig')
    await dialog.getByRole('button', { name: 'Update starten' }).click()
    await expect(page.getByText('Startet in 5 Minuten')).toBeVisible()
    expect(dienst.startanfragen.at(-1)).toEqual({ version: '2026.12.15', vorlaufMinuten: 5, passwort: 'richtig' })
    await kollege.reload()
    await kollege.getByLabel('Bisheriges Passwort').fill('halb getippt')
    await expect(kollege.getByText('Update in 5 Minuten, bitte sichern.')).toBeVisible()

    // Paket laden: noch bedienbar. Ab der Sicherung gesperrt.
    dienst.schritt('holen')
    await expect(kollege.getByText('Update beginnt, bitte jetzt sichern.')).toBeVisible({ timeout: 15_000 })
    await expect(sperre(kollege)).toHaveCount(0)
    dienst.schritt('sichern')
    await expect(sperre(kollege)).toBeVisible()
    await expect(sperre(page)).toBeVisible()
    await kollege.keyboard.press('Escape')
    await expect(sperre(kollege)).toBeVisible()

    dienst.schritt('stoppen')
    dienst.erreichbar = false
    await expect(sperre(kollege).getByRole('status')).toContainText('TW-ERP startet neu')
    dienst.beende('erfolgreich')
    dienst.erreichbar = true

    await expect(sperre(kollege)).toHaveCount(0)
    await expect(kollege.getByText('TW-ERP läuft jetzt mit Version 2026.12.15.')).toBeVisible()
    await expect(kollege.getByLabel('Bisheriges Passwort')).toHaveValue('halb getippt')
    await expect(page.getByRole('table', { name: 'Protokoll' }).getByRole('row', { name: /2026\.12\.14 2026\.12\.15 chef Erfolgreich/ })).toBeVisible()
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(page.getByText('Diese Umgebung ist auf dem neuesten Stand.')).toBeVisible()
    await expect(page.getByText(/TW-ERP läuft jetzt mit Version/)).toHaveCount(0)
  })

  test('Rückfall: gleiche Version, Grund auf der Seite, neuer Versuch möglich', async ({ page }) => {
    const dienst = new Updatedienst()
    await openUpdate(page, dienst)
    await starteUpdate(page, '0', 'richtig')
    await expect(page.getByText(/^Update .*, bitte sichern\.$/)).toBeVisible()
    dienst.schritt('migrieren')
    dienst.erreichbar = false
    await expect(sperre(page)).toBeVisible()
    dienst.beende('rueckfall', 'Health-Check nach 60 s nicht grün')
    dienst.erreichbar = true

    await expect(sperre(page)).toHaveCount(0)
    await expect(page.getByText('Das Update auf 2026.12.15 wurde nicht eingespielt.')).toBeVisible()
    await expect(page.getByRole('alert').filter({ hasText: 'ist gescheitert' })).toContainText('Die vorige Version 2026.12.14 läuft wieder')
    await expect(page.getByRole('alert').filter({ hasText: 'ist gescheitert' })).toContainText('Health-Check nach 60 s nicht grün')
    await expect(page.getByRole('button', { name: '2026.12.15 einspielen …' })).toBeEnabled()
  })
})

test('Vorlauf abbrechen: Hinweis verschwindet, nichts geändert', async ({ page }) => {
  const dienst = new Updatedienst()
  await openUpdate(page, dienst)
  await starteUpdate(page, '10', 'richtig')
  await page.getByRole('button', { name: 'Update abbrechen' }).click()
  await expect(page.getByText('Update abgebrochen.')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Update auf 2026.12.15' })).toHaveCount(0)
  await expect(page.getByRole('table', { name: 'Protokoll' })).toContainText('Abgebrochen von chef.')
  await expect(page.getByRole('button', { name: '2026.12.15 einspielen …' })).toBeEnabled()
})

test('Prod gesperrt, bis die Version in Dev lief', async ({ page }) => {
  await openUpdate(page, new Updatedienst({ umgebung: 'prod' }))
  await expect(page.getByRole('button', { name: '2026.12.15 einspielen …' })).toBeDisabled()
  await expect(page.getByText(/^Gesperrt: Version 2026\.12\.15 lief auf diesem Rechner noch nicht erfolgreich/)).toBeVisible()
  await page.unrouteAll()
  await openUpdate(page, new Updatedienst({ umgebung: 'prod', inDevGelaufen: true }))
  await page.reload()
  await expect(page.getByRole('button', { name: '2026.12.15 einspielen …' })).toBeEnabled()
})

test('Ohne Internet: Meldung, Rest funktioniert; „Jetzt prüfen“ und Einstellungen', async ({ page }) => {
  const dienst = new Updatedienst({ ohneInternet: true })
  await openUpdate(page, dienst)
  await expect(page.getByText(/Keine Verbindung zur Bezugsquelle/)).toBeVisible()
  await page.getByRole('button', { name: 'Jetzt prüfen' }).click()
  await expect(page.getByText('Prüfung ohne Ergebnis.')).toBeVisible()
  await expect(page.getByText('Prüfung nicht möglich.')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Jetzt prüfen' })).toBeEnabled()
  await page.getByRole('checkbox', { name: /Einmal täglich/ }).uncheck()
  await page.getByLabel(/^Vorlauf/).fill('200')
  await page.getByRole('button', { name: 'Einstellungen sichern' }).click()
  await expect(page.getByText('Ganze Minuten zwischen 0 und 120 angeben.')).toBeVisible()
  await page.getByLabel(/^Vorlauf/).fill('15')
  await page.getByRole('button', { name: 'Einstellungen sichern' }).click()
  await expect(page.getByText('Einstellungen gesichert.')).toBeVisible()
  expect(dienst.einstellungen).toEqual({ taeglichPruefen: false, vorlaufMinuten: 15 })
})

test('„Jetzt prüfen“ nennt das Ergebnis: neue Version oder neuester Stand', async ({ page }) => {
  const dienst = new Updatedienst()
  await openUpdate(page, dienst)
  await page.getByRole('button', { name: 'Jetzt prüfen' }).click()
  await expect(page.getByText('Neue Version 2026.12.15 verfügbar.')).toBeVisible()
  dienst.version = '2026.12.15'
  await page.reload()
  await page.getByRole('button', { name: 'Jetzt prüfen' }).click()
  await expect(page.getByText('Auf dem neuesten Stand.', { exact: true })).toBeVisible()
})

test('Ohne Betriebsdienst steht der Einrichtungsbefehl da', async ({ page }) => {
  await openUpdate(page, new Updatedienst({ dienst: 'fehlt', umgebung: 'prod' }))
  await expect(page.getByLabel('Einrichtungsbefehl')).toHaveText('& "C:\\TW-ERP\\prod\\aktuell\\twerp-betrieb.exe" einrichten --umgebung prod')
  await expect(page.getByRole('button', { name: 'Jetzt prüfen' })).toBeDisabled()
})

test('Ausgefallene nächtliche Sicherung: Warnung auf der Startseite führt zum Befehl', async ({ page }) => {
  const dienst = new Updatedienst({ umgebung: 'prod' })
  dienst.sicherung = { zuletzt: '2026-12-20T00:10:00Z', warnung: 'zuAlt' }
  await dienst.einrichten(page)
  await page.goto('/#/')
  const streifen = page.getByRole('status').filter({ hasText: 'Die nächtliche Sicherung ist ausgefallen.' })
  await expect(streifen).toBeVisible()
  await streifen.getByRole('link', { name: 'Zum Update' }).click()
  await expect(page.getByText('twerp-betrieb sichern --umgebung prod --naechtlich')).toBeVisible()
  await expect(streifen).toHaveCount(1)
})

test.describe('ohne Systemverwalter (echter Host)', () => {
  test.use({ expectedConsoleErrors: [/status of 403/] })

  test('nicht auf der Startseite, kein Zugriff über T-Code und Direktlink, Server lehnt ab', async ({ page, request }) => {
    await page.goto('/#/')
    await expect(funktion(page, 'SM01')).toHaveCount(1)
    await expect(page.getByText('SPAM')).toHaveCount(0)
    await tcodeFeld(page).fill('/nSPAM')
    await tcodeFeld(page).press('Enter')
    await expect(page.getByText(/Keine Berechtigung für SPAM/)).toBeVisible()
    const res = await request.post('/api/system/update', { data: { version: '2026.12.15', vorlaufMinuten: 0, passwort: 'x' } })
    expect(res.status()).toBe(403)
    expect((await request.get('/api/system/update/hinweis')).status()).toBe(200)
  })
})
