import type { Page } from '@playwright/test'
import { anfrageLoeschen } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg, VA } from './angebot-ansichten'
import { bestaetige, euro, expect, mitDatenbank, OHNE_DB, tcodeFeld, test } from './fixtures'

// Angebote (VA21–VA23) im Browser: aus der Anfrage bis zum PDF. Jeder Test hat eine eigene Anfrage.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const kennung = () => `VA${Date.now().toString(36).toUpperCase()}`
const summe = (page: Page) => page.locator('.tw-vk-preis strong')
/** Die Meldung kann vor dem Wechsel der Adresse stehen; deshalb erst auf die Adresse warten. */
const nummerAus = async (page: Page) => {
  await page.waitForURL(/angebote\/\d{7}/)
  return /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
}
/** Summe der Positionen vor Zuschlägen; ohne Zuschlag steht nur die Summe da. */
const ware = async (page: Page) => {
  const zeile = page.locator('.tw-va-zuschlaege > div').filter({ hasText: 'Summe der Positionen' }).locator('dd')
  return euro(await ((await zeile.count()) > 0 ? zeile : summe(page)).textContent() ?? '')
}
/** Summe der angezeigten Positionswerte. */
const werte = async (page: Page) => {
  const texte = await page.locator('.tw-va-zeilen td:nth-child(9) strong').allTextContents()
  return Math.round(texte.reduce((s, x) => s + euro(x), 0) * 100) / 100
}

test('KA22 → VA22: ein Klick zum Angebot, Nachlass, Ausgeben, PDF; danach unveränderlich, neue Version', async ({ page, request }) => {
  const m = await anfrageZumAnbieten(request, kennung())
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await page.getByRole('button', { name: 'Angebot anlegen' }).click()
    await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
    const nummer = await nummerAus(page)
    // Zwei Teile und die Einmalkosten des ersten. Der Bildschirm zeigt die Summe des Servers; sie ist die Summe der Zeilen.
    await expect(page.getByLabel(/^Bezeichnung, Position/)).toHaveCount(3)
    const vorher = await ware(page)
    expect(await werte(page)).toBe(vorher)

    await page.getByLabel('Nachlass in Prozent, Position 10').fill('3')
    await expect(page.getByText(/1 Zeile mit Nachlass, größter/)).toBeVisible()
    const nachher = await ware(page)
    expect(nachher).toBeLessThan(vorher)
    expect(await werte(page)).toBe(nachher)

    // Strg+Enter sichert mit und fragt einmal.
    await page.keyboard.press('Control+Enter')
    await bestaetige(page, `Angebot ${nummer}/1 ausgeben?`, 'Ausgeben')
    await expect(page.getByText(`Angebot ${nummer}/1 ausgegeben.`)).toBeVisible()
    expect(await ware(page)).toBe(nachher)
    await expect(page.getByLabel(/^Bezeichnung, Position/)).toHaveCount(0)
    await expect(page.getByText(`DEMOBELEG_Angebot_${nummer}.pdf`)).toBeVisible()
    const pdf = await (await request.get(await page.getByRole('link', { name: 'PDF öffnen' }).first().getAttribute('href') ?? '')).body()
    expect(pdf.subarray(0, 5).toString()).toBe('%PDF-')

    await page.getByRole('button', { name: 'Versendet …' }).click()
    await expect(page.getByRole('dialog').getByLabel('Empfänger')).not.toHaveValue('')
    await page.keyboard.press('Enter')
    await expect(page.getByText(`Angebot ${nummer}/1 ist als versendet gemeldet.`)).toBeVisible()

    await page.getByRole('button', { name: 'Neue Version' }).click()
    await page.getByLabel('Was ändert sich?').fill('Kunde wünscht 5 %')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(new RegExp(`${nummer}/2$`))
    await expect(page.getByLabel('Nachlass in Prozent, Position 10')).toHaveValue('3')
    await expect(page.getByText('Kunde wünscht 5 %', { exact: false }).first()).toBeVisible()

    // In der Anfrage steht jetzt das Angebot statt des Knopfs.
    await page.goto(`/#/anfragen/${m.nummer}`)
    await expect(page.getByRole('link', { name: `Angebot ${nummer}` })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Angebot anlegen' })).toHaveCount(0)
  } finally {
    await raeumeAngeboteWeg(request, m.nummer)
    await anfrageLoeschen(request, m.nummer)
  }
})

test.describe('zwei Bearbeiter', () => {
  test.use({ expectedConsoleErrors: [/status of 409/] })

  test('VA22: Der zweite sieht den Konflikt und verliert nichts still; freie Position mit der Tastatur', async ({ page, request }) => {
    const m = await anfrageZumAnbieten(request, kennung(), 1)
    try {
      await page.goto('/#/')
      await tcodeFeld(page).fill('/nVA21')
      await tcodeFeld(page).press('Enter')
      await page.locator('#va-anfrage').fill(String(m.nummer))
      await page.getByRole('button', { name: `Angebot anlegen zu Anfrage ${m.nummer}` }).click()
      await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
      const nummer = await nummerAus(page)

      await page.getByLabel('Bezeichnung, Position 20').focus()
      await page.keyboard.press('Insert')
      await expect(page.getByLabel('Bezeichnung, neue Position 3')).toBeFocused()
      await page.keyboard.type('Prüfzeugnis 3.1')
      await page.getByLabel('Menge, neue Position 3').fill('2')
      await page.getByLabel('Preis, neue Position 3').fill('17,50')
      await page.getByLabel('Preis kommt aus (nur intern), neue Position 3').fill('Preisliste Prüfung')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Entwurf ${nummer}/1 gesichert.`)).toBeVisible()
      await expect(page.locator('.tw-va-zeilen')).toContainText('35,00')
      expect(await werte(page)).toBe(await ware(page))

      const a = (await (await request.get(`${VA}/nummer/${nummer}`)).json()) as { id: string; version: number }
      await request.post(`${VA}/${a.id}/kundendaten`, { data: { version: a.version } })
      await page.getByLabel('Anfragenummer des Kunden').fill('geändert')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Nicht gesichert.')).toBeVisible()
      await expect(page.getByLabel('Anfragenummer des Kunden')).toHaveValue('geändert')
      await page.getByRole('button', { name: 'Neu laden' }).click()
      await expect(page.getByLabel('Anfragenummer des Kunden')).not.toHaveValue('geändert')
    } finally {
      await raeumeAngeboteWeg(request, m.nummer)
      await anfrageLoeschen(request, m.nummer)
    }
  })
})

test.describe('als Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('VA23: sieht Angebote, ändert sie nicht und legt keine an', async ({ page }) => {
    await page.goto('/#/angebote/2000001')
    await expect(page.getByRole('heading', { name: /^Angebot 2000001\/1/ })).toBeVisible()
    await expect(page.getByLabel(/^Preis, Position/)).toHaveCount(0)
    await expect(page.getByRole('button', { name: /Ausgeben|Sichern|Neue Version|Verwerfen/ })).toHaveCount(0)
    await page.goto('/#/angebot-anlegen')
    await expect(page.getByText(/angebot\.angebot\.anlegen|Berechtigung/).first()).toBeVisible()
  })
})

test('VA22: Angebot über die Suche mit Enter öffnen', async ({ page }) => {
  await page.goto('/#/angebote')
  await page.locator('#va-suche').fill('2000002')
  await expect(page.getByRole('row', { name: /2000002\/1/ })).toContainText('bis')
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/angebote\/2000002\/1$/)
})

for (const breite of [1280, 1707]) {
  test(`VA22: Bezeichnung lesbar und Seite ohne Überlauf bei ${breite} px`, async ({ page }) => {
    await page.setViewportSize({ width: breite, height: 800 })
    await page.goto('/#/angebote/2000001')
    const feld = page.getByRole('textbox', { name: /^Bezeichnung/ }).first()
    await expect(feld).toBeVisible()
    // Das × zum Entfernen steht ganz in der Tabelle, neben „Weniger“ wie neben „Mehr“.
    await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    const rand = async () => {
      const [region, kreuz] = [await page.locator('.tw-va-region').boundingBox(), await page.getByRole('button', { name: 'Position 10 entfernen' }).boundingBox()]
      return (region?.x ?? 0) + (region?.width ?? 0) - (kreuz?.x ?? 1e9) - (kreuz?.width ?? 0)
    }
    // 4 px für den Fokusrahmen; der Testbrowser blendet Rollbalken aus, am Arbeitsplatz nehmen sie 17 px.
    expect(await rand()).toBeGreaterThanOrEqual(4)
    await page.locator('.tw-main').evaluate((e) => { e.style.paddingRight = '17px' })
    expect(await rand()).toBeGreaterThanOrEqual(4)
    await page.locator('.tw-main').evaluate((e) => { e.style.paddingRight = '' })
    expect((await feld.boundingBox())?.width).toBeGreaterThanOrEqual(200)
    expect(await page.evaluate(() => { const m = document.querySelector('.tw-main') ?? document.documentElement; return m.scrollWidth - m.clientWidth })).toBeLessThanOrEqual(0)
  })
}
