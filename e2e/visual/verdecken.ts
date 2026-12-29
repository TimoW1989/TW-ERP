import type { Page } from '@playwright/test'

/**
 * Deckt Bewegliches ab, unmittelbar vor dem Bild. Die Maske von Playwright liegt über allem, also auch über einem Dialog oder der festen Kopfleiste
 * davor und verdeckt dort, was der Vergleich prüfen soll. Diese Fläche bleibt an ihrem Platz: Was davor liegt, ist zu sehen, ihr Inhalt nie.
 */
export async function verdecke(page: Page, selektor: string) {
  const alle = `:is(${selektor})`
  await page.addStyleTag({ content: `
    ${alle} { background: #f0f !important; border-color: #f0f !important; color: transparent !important; transition: none !important }
    ${alle} *, ${alle}::before, ${alle}::after, ${alle}::-webkit-datetime-edit, ${alle}::-webkit-calendar-picker-indicator { visibility: hidden !important }` })
}
