import { test as base, expect, type Page } from '@playwright/test'

// Gemeinsames Fixture: jeder Test scheitert bei Konsolenfehlern oder unbehandelten Seitenfehlern.
// Erwartete Meldungen (z. B. der 400 einer absichtlich ungültigen Eingabe) per test.use({ expectedConsoleErrors: [/…/] }).
export const test = base.extend<{ consoleGuard: void; expectedConsoleErrors: RegExp[] }>({
  expectedConsoleErrors: [[], { option: true }],
  consoleGuard: [
    async ({ page, expectedConsoleErrors }, use) => {
      const errors: string[] = []
      page.on('console', (m) => { if (m.type() === 'error') errors.push(`console: ${m.text()}`) })
      page.on('pageerror', (e) => errors.push(`pageerror: ${e.message}`))
      await use()
      expect(errors.filter((e) => !expectedConsoleErrors.some((re) => re.test(e))), 'Konsolenfehler oder Seitenfehler').toEqual([])
    },
    { auto: true },
  ],
})
export { expect }

export async function openLaunchpad(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto('/#/')
  await expect(page.getByRole('heading', { name: 'Installierte Module' })).toBeVisible()
  await expect(page.getByRole('cell', { name: 'Kalkulation', exact: true })).toBeVisible()
}

export async function openKalkulation(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto('/#/kalkulation')
  await expect(verkaufspreis(page)).toContainText('25,03 €')
  await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
}

export const verkaufspreis = (page: Page) => page.getByRole('group', { name: 'Verkaufspreis je Stück' })
export const losgroesse = (page: Page) => page.getByRole('textbox', { name: 'Losgröße' })
export const tcodeFeld = (page: Page) => page.getByRole('textbox', { name: 'Transaktionscode' })

/** Euro-Betrag aus "1.234,56 €" lesen. */
export function euro(text: string): number {
  return Number(text.replace(/[^\d,-]/g, '').replace(',', '.'))
}
