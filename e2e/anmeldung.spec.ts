import type { Page } from '@playwright/test'
import { ROLLEN } from './anmeldung-zustand'
import { expect, mitDatenbank, test, verkaufspreis, bestaetige, funktion } from './fixtures'

// Anmeldung ohne gespeicherte Sitzung: Anmelden, falsches Passwort, Abmelden, Direktlink, SU01 und PFCG.
// Ohne Datenbank (Gast-Modus in Development) gibt es keine Anmeldung – dann übersprungen.
test.use({ storageState: { cookies: [], origins: [] }, expectedConsoleErrors: [/status of 40[13]/] })

const OHNE_ANMELDUNG = 'Gast-Modus ohne Datenbank – keine Anmeldung'

async function anmelden(page: Page, name: string, passwort: string) {
  await page.getByLabel('Anmeldename').fill(name)
  await page.getByRole('textbox', { name: 'Passwort', exact: true }).fill(passwort)
  await page.getByRole('button', { name: /^Anmelden/ }).click()
}

test.beforeEach(async ({ request }) => {
  const system = (await (await request.get('/api/system')).json()) as { anmeldung: string }
  test.skip(system.anmeldung !== 'normal' || !(await mitDatenbank(request)), OHNE_ANMELDUNG)
})

test('Anmelden, falsches Passwort, Abmelden', async ({ page }) => {
  await page.goto('/#/')
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
  await expect(page.getByRole('combobox', { name: 'Transaktionscode' })).toHaveCount(0)

  await anmelden(page, ROLLEN.kalkulator.anmeldename, 'falsch-falsch-falsch')
  await expect(page.getByText(/Anmeldename oder Passwort falsch/)).toBeVisible()
  await expect(page.getByRole('textbox', { name: 'Passwort', exact: true })).toHaveValue('')
  await expect(page.getByRole('textbox', { name: 'Passwort', exact: true })).toBeFocused()

  await anmelden(page, ROLLEN.kalkulator.anmeldename, ROLLEN.kalkulator.passwort)
  await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
  const menue = page.locator('.tw-shell-user')
  await expect(menue).toContainText('Kalkulator')
  await expect(funktion(page, 'SU01')).toHaveCount(0) // ohne Berechtigung nicht auf der Startseite

  await menue.locator('summary').click()
  await page.getByRole('button', { name: 'Abmelden' }).click()
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
  expect((await page.request.get('/api/system/ich')).status()).toBe(401)
})

test('Direktlink öffnet nach der Anmeldung die Anwendung', async ({ page }) => {
  await page.goto('/?t=KA03')
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
  await anmelden(page, ROLLEN.kalkulator.anmeldename, ROLLEN.kalkulator.passwort)
  await expect(page.getByRole('table', { name: 'Kalkulationsliste' })).toBeVisible()
  await expect(page).toHaveURL(/#\/kalkulationen$/)
})

test('/nEX meldet ab', async ({ page }) => {
  await page.goto('/#/')
  await anmelden(page, ROLLEN.lesen.anmeldename, ROLLEN.lesen.passwort)
  const tcode = page.getByRole('combobox', { name: 'Transaktionscode' })
  await tcode.fill('/nEX')
  await tcode.press('Enter')
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
})

test('Nächster Benutzer am selben Gerät: Startseite statt Beleg des Vorgängers, „Zuletzt“ und „Einrichten“ sind seine eigenen', async ({ page }) => {
  const zuletzt = page.getByRole('navigation', { name: 'Zuletzt bearbeitet' })
  const ab = async () => { await page.locator('.tw-shell-user summary').click(); await page.getByRole('button', { name: 'Abmelden' }).click(); await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible() }
  await page.goto('/#/')
  await anmelden(page, ROLLEN.av.anmeldename, ROLLEN.av.passwort)
  await page.getByRole('region', { name: 'Material', exact: true }).getByText('Einrichten').click()
  await page.goto('/#/artikel/50000005')
  await expect(page.locator('h1')).toContainText('50000005')

  // Ausdrücklich abgemeldet; derselbe Benutzer wäre danach wieder auf seinem Beleg.
  await ab()
  await anmelden(page, ROLLEN.werker.anmeldename, ROLLEN.werker.passwort)
  await expect(page).toHaveURL(/#\/$/)
  await expect(zuletzt).toContainText('Hier steht, was Sie zuletzt geöffnet haben.')
  await expect(page.locator('.tw-verz details[open]')).toHaveCount(0)

  // Sitzung abgelaufen, ein anderer meldet sich an: Die verdeckte Seite erscheint nicht mehr.
  await page.goto('/#/arbeitsplaetze/2101')
  await expect(page.locator('h1')).toContainText('2101')
  await page.context().clearCookies()
  await page.evaluate(() => { window.dispatchEvent(new Event('tw-erp:aufgaben')) })
  await page.getByRole('link', { name: 'TW-ERP, Startseite' }).click()
  await page.goBack()
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
  await anmelden(page, ROLLEN.av.anmeldename, ROLLEN.av.passwort)
  await expect(page).toHaveURL(/#\/$/)
  await expect(zuletzt.getByRole('link')).toHaveText([/50000005/])
  await expect(funktion(page, 'MW02')).toBeVisible()

  await page.goto('/#/artikel/50000005')
  await expect(page.locator('h1')).toContainText('50000005')
  await ab()
  await anmelden(page, ROLLEN.av.anmeldename, ROLLEN.av.passwort)
  await expect(page.locator('h1')).toContainText('50000005')
})

test('SU01: Benutzer anlegen und damit anmelden (Startpasswort ändern)', async ({ page, browser }, info) => {
  const name = `e2e.${Date.now().toString(36)}${info.workerIndex}${info.retry}`
  await page.goto('/#/benutzer')
  await anmelden(page, ROLLEN.admin.anmeldename, ROLLEN.admin.passwort)
  await expect(page.getByRole('heading', { level: 1, name: 'Benutzer' })).toBeVisible()
  await page.getByRole('button', { name: 'Benutzer anlegen' }).click()
  await expect(page.getByRole('checkbox', { name: /Mandant 900/ })).toBeVisible() // Mandanten und Rollen geladen
  await page.getByLabel('Anmeldename').fill(name)
  await page.getByRole('textbox', { name: 'Name', exact: true }).fill('E2E Kalkulator')
  await page.getByLabel('Startpasswort').fill('Start-Passwort-2027')
  await page.getByRole('group', { name: 'Rollen im Mandanten 900' }).getByLabel('Kalkulator', { exact: true }).check()
  await page.getByRole('button', { name: 'Sichern' }).click()
  await expect(page.getByRole('heading', { level: 1, name: `Benutzer ${name}` })).toBeVisible()
  await expect(page.getByText('Startpasswort', { exact: true })).toBeVisible()

  const ctx = await browser.newContext({ storageState: { cookies: [], origins: [] } })
  const neu = await ctx.newPage()
  await neu.goto('/#/')
  await anmelden(neu, name, 'Start-Passwort-2027')
  await expect(neu.getByRole('heading', { name: 'Passwort ändern' })).toBeVisible()
  await neu.getByLabel('Bisheriges Passwort').fill('Start-Passwort-2027')
  await neu.getByRole('textbox', { name: 'Neues Passwort', exact: true }).fill('mein eigenes Passwort 2027')
  await neu.getByLabel('Neues Passwort wiederholen').fill('mein eigenes Passwort 2027')
  await neu.getByRole('button', { name: 'Passwort ändern' }).click()
  await expect(neu.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
  await ctx.close()

  // Aufräumen: angemeldete Benutzer werden nicht gelöscht, sondern deaktiviert.
  await page.getByRole('link', { name: 'Zur Liste' }).click()
  await page.getByRole('link', { name }).click()
  await page.getByLabel('Aktiv').uncheck()
  await page.getByRole('button', { name: 'Sichern' }).click()
  await expect(page.getByText('Deaktiviert', { exact: true })).toBeVisible()
})

test('PFCG: mitgelieferte Rolle kopieren', async ({ page }, info) => {
  await page.goto('/#/rollen')
  await anmelden(page, ROLLEN.admin.anmeldename, ROLLEN.admin.passwort)
  await page.getByRole('link', { name: 'Kalkulator', exact: true }).click()
  await expect(page.getByText('Mitgelieferte Rollen sind nicht änderbar')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Sichern' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Kopieren' }).click()
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toHaveValue('Kopie von Kalkulator')
  const name = `Kalkulator E2E ${Date.now().toString(36)}${info.workerIndex}${info.retry}`
  await page.getByRole('textbox', { name: 'Name', exact: true }).fill(name)
  await page.getByLabel('Arbeitsplätze ändern').check() // nimmt „Arbeitsplätze anzeigen“ mit (schon gesetzt)
  await page.getByRole('button', { name: 'Sichern' }).click()
  await expect(page.getByRole('heading', { level: 1, name: `Rolle ${name}` })).toBeVisible()
  await expect(page.getByLabel('Arbeitsplätze ändern')).toBeChecked()

  // Aufräumen über die Oberfläche (dieser Test hat keine gespeicherte Sitzung, `request` wäre abgemeldet).
  await page.getByRole('button', { name: 'Löschen' }).click()
  await bestaetige(page, `Rolle ${name} löschen?`)
  await expect(page.getByRole('heading', { level: 1, name: 'Rollen' })).toBeVisible()
  await expect(page.getByRole('link', { name })).toHaveCount(0)
})

test('Ablauf der Sitzung: Anmeldeseite, Eingaben bleiben erhalten', async ({ page }) => {
  await page.goto('/#/kalkulation/beispiel')
  await anmelden(page, ROLLEN.kalkulator.anmeldename, ROLLEN.kalkulator.passwort)
  const los = page.getByRole('textbox', { name: 'Losgröße' })
  await expect(verkaufspreis(page)).toContainText('25,03 €') // Beispiel geladen
  await los.fill('77')
  await page.context().clearCookies()
  await page.getByRole('button', { name: /^Sichern/ }).click() // → 401
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
  await expect(page.getByText('Sitzung beendet')).toBeVisible()
  await anmelden(page, ROLLEN.kalkulator.anmeldename, ROLLEN.kalkulator.passwort)
  await expect(los).toHaveValue('77')
})
