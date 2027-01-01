import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { QUALITAETSANSICHTEN } from '../qualitaet-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { verdecke } from './verdecken'

// Visuelle Regression Qualität in Hell und Dunkel, dazu 1366×768 und auf dem Tablet hochkant das Melden und Entscheiden; vorher Demomandant zurücksetzen.
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
// Fristen und Zeitpunkte der Demodaten zählen ab heute, das Protokoll überdauert das Zurücksetzen.
const BEWEGLICH = '#card-aenderungen, [data-tag], .tw-qm-entscheide .tw-caption, [aria-label="Antwort bis"], input[type=date]'
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await verdecke(page, BEWEGLICH)
  // Befunde und Reklamationen zählen je Jahr: QB-2026-00002 hieße ab Neujahr anders.
  await page.evaluate(() => {
    const texte = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    while (texte.nextNode()) if (texte.currentNode.nodeValue) texte.currentNode.nodeValue = texte.currentNode.nodeValue.replace(/\b(QB|QR)-\d{4}-/g, '$1-JJJJ-')
  })
  await expect(page).toHaveScreenshot(`${datei}.png`)
}
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite?: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize(breite)
    await QUALITAETSANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of QUALITAETSANSICHTEN) {
  auf(name, 'light', `qualitaet-${name}-light`)
  auf(name, 'dark', `qualitaet-${name}-dark`)
}
for (const name of ['befunde', 'entscheiden', 'reklamation', 'melden']) auf(name, 'light', `qualitaet-${name}-1366`, { width: 1366, height: 768 })
for (const name of ['melden', 'kunde', 'entscheiden', 'freigeben']) auf(name, 'light', `qualitaet-${name}-hochkant`, { width: 800, height: 1280 })
