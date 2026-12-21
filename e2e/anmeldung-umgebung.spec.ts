import type { Page } from '@playwright/test'
import { ANONYM, DEV_MIT_PARTNER, expect, openAnmeldung, openLaunchpad, test } from './fixtures'

// Anmeldeseite je Umgebung (Entwurf Variante A): Badge, gewählte Umgebung, Kante und Linie in Dev, Fehlertext mit
// Umgebung und Fokus ins Passwort. /api/system und die Anmeldung sind vorgetäuscht, damit es ohne Prod/Dev-Installation läuft.

const PROD_MIT_PARTNER = {
  version: '2026.12.1',
  umgebung: 'prod',
  umgebungName: 'PROD',
  partner: { kennung: 'dev', name: 'DEV', adresse: 'http://dev.twerp.localhost:5200/' },
}
const FALSCH = 'Anmeldename oder Passwort falsch, oder das Konto ist gesperrt bzw. deaktiviert.'

const warnfarbe = (page: Page) => page.evaluate(() => {
  const probe = document.createElement('span')
  probe.style.color = 'var(--warning)'
  document.body.appendChild(probe)
  const farbe = getComputedStyle(probe).color
  probe.remove()
  return farbe
})

test.describe('ohne Anmeldung', () => {
  test.use({ storageState: ANONYM, expectedConsoleErrors: [/status of 401/] })

  test('Prod: Badge „Produktiv“, keine Dev-Linie, kein Demohinweis', async ({ page }) => {
    await openAnmeldung(page, 'light', PROD_MIT_PARTNER)
    await expect(page.locator('.tw-login-badge')).toHaveText('Umgebung: Produktiv')
    const wahl = page.getByRole('navigation', { name: 'Umgebung' })
    await expect(wahl.locator('[aria-current="page"]')).toHaveText('Produktiv')
    await expect(wahl.getByRole('link', { name: 'Entwicklung' })).toHaveAttribute('href', 'http://dev.twerp.localhost:5200/')
    await expect(page.locator('.tw-shell-linie')).toHaveCount(0)
    await expect(page.getByText('Zugang vergessen? Systemverwalter fragen.')).toBeVisible()
    await expect(page.getByText(/Demobenutzer/)).toHaveCount(0)
    await expect(page.getByText(/2026\.12\.1/)).toHaveCount(1) // Version nur in der Fußzeile
  })

  test('Dev: Badge, Kartenkante und Linie unter der Kopfleiste in der Warnfarbe, Demohinweis', async ({ page }) => {
    await openAnmeldung(page, 'light', DEV_MIT_PARTNER)
    await expect(page.locator('.tw-login-badge')).toHaveText('Umgebung: Entwicklung')
    await expect(page.getByRole('navigation', { name: 'Umgebung' }).locator('[aria-current="page"]')).toHaveText('Entwicklung')
    const farbe = await warnfarbe(page)
    const linie = page.locator('.tw-shell-linie')
    await expect(linie).toBeVisible()
    await expect(linie).toHaveCSS('height', '3px')
    await expect(linie).toHaveCSS('background-color', farbe)
    await expect(page.locator('.tw-login-card')).toHaveCSS('border-top-color', farbe)
    await expect(page.getByText(/Demobenutzer je Rolle/)).toBeVisible()
    await expect(page.getByText(/LIESMICH/)).toHaveCount(0)
    await expect(page.locator('[data-umgebung="dev"][role="note"]')).toHaveText('Entwicklung · Version 2026.12.1')
  })

  test('Fehlerfall: Meldung nennt die Umgebung, Passwort leer, Fokus im Passwort; Tastenkappe nicht im Knopfnamen', async ({ page }) => {
    await page.route('**/api/system/anmeldung', (r) => r.fulfill({ status: 401, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Anmeldung nicht möglich', status: 401, detail: FALSCH }) }))
    await openAnmeldung(page, 'light', DEV_MIT_PARTNER)
    await expect(page.getByRole('button', { name: 'Anmelden', exact: true })).toBeVisible()
    await page.getByLabel('Anmeldename').fill('demo.kalkulator')
    const passwort = page.getByRole('textbox', { name: 'Passwort', exact: true })
    await passwort.fill('falsch-falsch-falsch')
    await page.getByRole('button', { name: 'Anzeigen' }).click()
    await expect(passwort).toHaveAttribute('type', 'text')
    await passwort.press('Enter')
    const meldung = page.locator('#login-fehler').getByRole('alert')
    await expect(meldung).toContainText(FALSCH)
    await expect(meldung).toContainText('Anmeldedaten gelten nur in der Umgebung Entwicklung.')
    await expect(passwort).toHaveValue('')
    await expect(passwort).toHaveAttribute('type', 'password')
    await expect(passwort).toBeFocused()
    await expect(page.getByLabel('Anmeldename')).toHaveValue('demo.kalkulator')
  })
})

test('Dev: Linie unter der Kopfleiste bleibt nach der Anmeldung; „Dunkle Darstellung“ meldet ihren Zustand', async ({ page }) => {
  await page.route('**/api/system', (r) => r.fulfill({ json: { produkt: 'TW-ERP', anmeldung: 'normal', einrichtungNoetig: false, ...DEV_MIT_PARTNER } }))
  await openLaunchpad(page)
  await expect(page.locator('.tw-shell-linie')).toBeVisible()
  const dunkel = page.getByRole('button', { name: 'Dunkle Darstellung' })
  await expect(dunkel).toHaveAttribute('aria-pressed', 'false')
  await dunkel.click()
  await expect(dunkel).toHaveAttribute('aria-pressed', 'true')
})
