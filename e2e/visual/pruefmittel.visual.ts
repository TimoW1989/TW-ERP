import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { PRUEFMITTELANSICHTEN } from '../pruefmittel-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { verdecke } from './verdecken'

// Visuelle Regression Prüfmittel in Hell und Dunkel, dazu 1280 px und auf dem Tablet hochkant das Sperren, das Messprotokoll und die Ausgabe; vorher Demomandant zurücksetzen.
// Drei Ansichten zeigen Abgelehntes.
test.use({ expectedConsoleErrors: [/status of 40[09] .*\/api\/pruefmittel\//] })
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
// Die Fristen der Demodaten zählen ab heute, das Protokoll überdauert das Zurücksetzen.
const BEWEGLICH = '#card-aenderungen, [data-tag], .tw-objhead-figures, .tw-objbody .tw-message, input[type=date], #pm-ueber-bis-msg, [aria-labelledby=card-pm-meldungen] .tw-caption'
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await verdecke(page, BEWEGLICH)
  // Kalibrierungen und Sendungen zählen je Jahr: KV-2026-00007 hieße ab Neujahr anders.
  await page.evaluate(() => {
    const texte = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    while (texte.nextNode()) if (texte.currentNode.nodeValue) texte.currentNode.nodeValue = texte.currentNode.nodeValue.replace(/\b(KV|PS)-\d{4}-/g, '$1-JJJJ-')
  })
  await expect(page).toHaveScreenshot(`${datei}.png`)
}
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite?: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize(breite)
    await PRUEFMITTELANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of PRUEFMITTELANSICHTEN) {
  auf(name, 'light', `pruefmittel-${name}-light`)
  auf(name, 'dark', `pruefmittel-${name}-dark`)
  auf(name, 'light', `pruefmittel-${name}-1280`, { width: 1280, height: 800 })
}
for (const name of ['sperren', 'vorbereiten', 'messen', 'ausgabe']) auf(name, 'light', `pruefmittel-${name}-hochkant`, { width: 800, height: 1280 })
