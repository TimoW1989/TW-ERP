import type { Page } from '@playwright/test'
import { authDatei } from './anmeldung-zustand'
import { anfrageLoeschen, leseMappe } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg, VA } from './angebot-ansichten'
import { alsAdmin, bestaetige, expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'

// Angebot nach dem Entwurf: Freigabe durch eine zweite Person, Nachfassen, Bestellung und Absage. Bearbeitet als Vertrieb, freigegeben als Administrator.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const kennung = () => `VF${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
/** Anfrage mit freigegebenen Kalkulationen und Angebot des Vertriebs; danach räumt der Administrator auf. */
async function mitAngebot(page: Page, teile: number, mengen: readonly number[], tun: (nummer: string, anfrage: number) => Promise<void>) {
  const m = await alsAdmin((r) => anfrageZumAnbieten(r, kennung(), teile, mengen))
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await page.getByRole('button', { name: 'Angebot anlegen' }).click()
    await page.waitForURL(/angebote\/\d{7}/)
    await expect(page.getByRole('heading', { level: 1, name: /^Angebot \d{7}\/1/ })).toBeVisible()
    await tun(/angebote\/(\d{7})/.exec(page.url())?.[1] ?? '', m.nummer)
  } finally {
    await alsAdmin(async (r) => { await raeumeAngeboteWeg(r, m.nummer); await anfrageLoeschen(r, m.nummer) })
  }
}
const gibAus = async (page: Page, kennungMitVersion: string) => {
  await page.keyboard.press('Control+Enter')
  await bestaetige(page, `Angebot ${kennungMitVersion} ausgeben?`, 'Ausgeben')
  await expect(page.getByText(`Angebot ${kennungMitVersion} ausgegeben.`)).toBeVisible()
}

test('VA22: Vertrieb fordert an, Freigeber gibt zurück und dann frei, Vertrieb gibt aus', async ({ page, browser }) => {
  test.setTimeout(120_000)
  await mitAngebot(page, 1, [50], async (nummer) => {
    const freigeber = await browser.newContext({ storageState: authDatei('admin'), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
    try {
      await page.getByLabel('Nachlass in Prozent, Position 10').fill('8')
      await expect(page.getByText('Eine zweite Person muss freigeben.')).toBeVisible()
      await page.getByRole('button', { name: 'Freigabe anfordern' }).click()
      await page.getByLabel(/^Was die Person wissen soll/).fill('Rahmenkunde')
      await page.keyboard.press('Enter')
      await expect(page.getByText(`Freigabe für Angebot ${nummer}/1 angefordert.`)).toBeVisible()
      await expect(page.getByRole('button', { name: /^Freigabe anfordern/ })).toBeDisabled()
      await expect(page.getByRole('button', { name: 'Freigeben' })).toHaveCount(0)

      // Der Freigeber findet das Angebot in seinen Aufgaben auf der Startseite.
      const chef = await freigeber.newPage()
      await expect.poll(async () => ((await (await chef.request.get(`/api/vorgang/aufgaben?nummern=${nummer}/1&sicht=Gruppe`)).json()) as { treffer: number }).treffer, { timeout: 20_000 }).toBe(1)
      await chef.goto(`/#/angebote/${nummer}/1`)
      await expect(chef.getByText('Rahmenkunde', { exact: false }).first()).toBeVisible()
      await chef.getByRole('button', { name: 'Zurückgeben …' }).click()
      await chef.getByLabel('Was muss sich ändern?').fill('Höchstens 6 %')
      await chef.keyboard.press('Enter')
      await expect(chef.getByText(`Angebot ${nummer}/1 zurückgegeben.`)).toBeVisible()

      await page.reload()
      await expect(page.getByText(/Höchstens 6 % Grund für die Freigabe/)).toBeVisible()
      await page.getByLabel('Nachlass in Prozent, Position 10').fill('6')
      await page.keyboard.press('Control+Enter')
      await page.getByRole('dialog').getByRole('button', { name: 'Anfordern' }).click()
      await expect(page.getByText(`Freigabe für Angebot ${nummer}/1 angefordert.`)).toBeVisible()
      await chef.reload()
      await chef.getByRole('button', { name: 'Freigeben' }).click()
      await bestaetige(chef, `Angebot ${nummer}/1 freigeben?`, 'Freigeben')
      await expect(chef.getByText(`Angebot ${nummer}/1 freigegeben.`)).toBeVisible()

      await page.reload()
      await expect(page.getByText(/^Freigegeben von /)).toBeVisible()
      // Mehr Nachlass zeigt schon vor dem Sichern, dass die Freigabe dafür nicht gilt.
      await page.getByLabel('Nachlass in Prozent, Position 10').fill('7')
      await expect(page.getByText('Die Freigabe gilt nicht mehr.')).toBeVisible()
      await page.getByLabel('Nachlass in Prozent, Position 10').fill('6')
      await expect(page.getByText(/^Freigegeben von /)).toBeVisible()
      await gibAus(page, `${nummer}/1`)
    } finally {
      await freigeber.close()
    }
  })
})

test('VA22 → VA25: versenden, nachfassen, bestellen mit Staffel, Preis vereinbaren', async ({ page, request }) => {
  await mitAngebot(page, 1, [50, 200], async (nummer, anfrage) => {
    await gibAus(page, `${nummer}/1`)
    await page.getByRole('button', { name: 'Versendet …' }).click()
    await page.keyboard.press('Enter')
    await expect(page.getByText(/Die Anfrage steht jetzt auf „Angeboten“\. Nachfassen am/)).toBeVisible()
    expect((await alsAdmin((r) => leseMappe(r, anfrage))).status).toBe('Angeboten')

    await page.goto(`/#/angebote-nachfassen?suche=${nummer}`)
    await page.getByRole('button', { name: `Nachgefasst, ${nummer}/1` }).click()
    await page.getByLabel(/^Was ist besprochen/).fill('Bestellung kommt morgen')
    await page.getByRole('button', { name: 'Festhalten' }).click()
    await expect(page.getByText(`Notiz zu Angebot ${nummer}/1 festgehalten.`)).toBeVisible()
    await expect(page.getByRole('row', { name: /Bestellung kommt morgen/ })).toBeVisible()

    await page.getByRole('link', { name: `${nummer}/1` }).click()
    await page.getByRole('button', { name: 'Bestellung …' }).click()
    await page.keyboard.type('4500-123')
    await page.getByRole('button', { name: /^200 zu / }).click()
    await page.getByRole('button', { name: 'Bestellt', exact: true }).click()
    await expect(page.getByText(`Bestellung zu Angebot ${nummer}/1 erfasst.`)).toBeVisible()
    await expect(page.locator('#card-va-antwort')).toBeVisible()
    await expect(page.getByText(/^Position 10: 200 /)).toBeVisible()

    await page.getByRole('button', { name: 'Preise vereinbaren …' }).click()
    await page.getByRole('button', { name: 'Vereinbaren', exact: true }).click()
    await expect(page.getByText('Preis vereinbart.')).toBeVisible()
    const a = (await (await request.get(`${VA}/nummer/${nummer}`)).json()) as { status: string; positionen: { artikel: string }[] }
    expect(a.status).toBe('Angenommen')
    const { zeilen } = (await (await request.get(`/api/preise/vereinbarungen?artikel=${encodeURIComponent(a.positionen[0]?.artikel ?? '')}`)).json()) as { zeilen: { id: string; version: number }[] }
    expect(zeilen).toHaveLength(1)
    for (const v of zeilen) await request.post(`/api/preise/vereinbarungen/${v.id}/beenden`, { data: { version: v.version, grund: 'Testende' } })
  })
})

test('Teilbestellung: Rest bleibt offen, zweite Bestellung, je Bestellung ein Auftrag', async ({ page }) => {
  test.setTimeout(120_000)
  await mitAngebot(page, 2, [50], async (nummer) => {
    await gibAus(page, `${nummer}/1`)
    const dialog = page.getByRole('dialog')
    await page.getByRole('button', { name: 'Bestellung …' }).click()
    await page.keyboard.type(`${nummer}-A`)
    const zweite = dialog.getByRole('checkbox').nth(2)
    await zweite.uncheck()
    await expect(dialog.getByRole('radio', { name: 'Rest noch offen' })).toBeChecked()
    await dialog.getByRole('button', { name: 'Bestellt', exact: true }).click()
    await expect(page.getByText(/Der Rest bleibt offen; nachfassen am/)).toBeVisible()
    await page.getByRole('button', { name: 'Auftrag anlegen', exact: true }).click()
    await page.waitForURL(/auftraege\/\d{7}/)
    const erster = /auftraege\/(\d{7})/.exec(page.url())?.[1] ?? ''

    // Der Rest steht weiter im Nachfassen.
    await page.goto(`/#/angebote-nachfassen?suche=${nummer}`)
    await expect(page.getByRole('row', { name: new RegExp(`${nummer}/1.*Rest offen`) })).toBeVisible()
    await page.getByRole('link', { name: `${nummer}/1` }).click()
    await expect(page.getByRole('link', { name: `Auftrag ${erster}` })).toBeVisible()
    await page.getByRole('button', { name: 'Rest bestellt …' }).click()
    await page.keyboard.type(`${nummer}-B`)
    // Bestelltes steht nicht noch einmal zur Wahl: „Am Telefon bestellt“ und die eine offene Position.
    await expect(dialog.getByRole('checkbox')).toHaveCount(2)
    await dialog.getByRole('button', { name: 'Bestellt', exact: true }).click()
    await expect(page.getByText(`Bestellung 2: ${nummer}-B`)).toBeVisible()
    await page.getByRole('button', { name: `Auftrag anlegen zu ${nummer}-B` }).click()
    await page.waitForURL((u) => /auftraege\/\d{7}/.test(u.href) && !u.href.includes(erster))

    // Beide Aufträge über die Bestellnummer ohne Bindestrich; das ganz bestellte Angebot fehlt im Nachfassen und taucht erst auf Klick auf.
    await page.goto(`/#/auftraege?suche=${nummer}B`)
    await expect(page.getByRole('row', { name: new RegExp(`${nummer}-B`) })).toBeVisible()
    await expect(page.getByRole('row', { name: new RegExp(`${nummer}-A`) })).toHaveCount(0)
    await page.goto(`/#/angebote-nachfassen?suche=${nummer}`)
    await page.getByRole('button', { name: '1 Treffer in anderen Ständen anzeigen' }).click()
    await expect(page.getByRole('link', { name: `${nummer}/1` })).toBeVisible()
  })
})

test('VA22: eine Position absagen, dann alles; die Anfrage ist verloren; wieder öffnen', async ({ page }) => {
  await mitAngebot(page, 2, [50], async (nummer, anfrage) => {
    await gibAus(page, `${nummer}/1`)
    const dialog = page.getByRole('dialog')
    await page.getByRole('button', { name: 'Absage …' }).click()
    await waehle(dialog.getByLabel(/Warum bestellt der Kunde nicht/), 'Preis')
    await dialog.getByRole('checkbox', { name: /^10 / }).uncheck()
    // Der Spanndorn (Einmalkosten) steht nicht zur Wahl, er gehört zu Position 10.
    await expect(dialog.getByRole('checkbox')).toHaveCount(2)
    await dialog.getByRole('button', { name: 'Positionen absagen' }).click()
    await expect(page.getByText('Absage festgehalten; der Rest des Angebots bleibt offen.')).toBeVisible()
    // Die Summe bleibt, daneben steht der offene Rest; ein Klick hebt die Absage auf.
    const summe = page.getByRole('region', { name: 'Summe' })
    await expect(summe.getByText(/^Noch offen .* ohne die abgesagte Position \d+/)).toBeVisible()
    await page.getByRole('button', { name: /^Absage zu Position \d+ zurücknehmen/ }).click()
    await expect(page.getByText(/^Position \d+ ist wieder offen/)).toBeVisible()
    await expect(summe.getByText(/^Noch offen/)).toHaveCount(0)

    await page.getByRole('button', { name: 'Absage …' }).click()
    await waehle(dialog.getByLabel(/Warum bestellt der Kunde nicht/), 'Sonstiges')
    await dialog.getByLabel(/^Was genau/).fill('Baut selbst')
    await dialog.getByRole('button', { name: 'Ganz abgesagt' }).click()
    await expect(page.getByText(`Angebot ${nummer}/1 ist abgesagt.`)).toBeVisible()
    expect((await alsAdmin((r) => leseMappe(r, anfrage))).status).toBe('Verloren')

    await page.getByRole('button', { name: 'Wieder öffnen …' }).click()
    await page.getByLabel('Grund').fill('Kunde ruft wieder an')
    await page.keyboard.press('Enter')
    await expect(page.getByText(`Angebot ${nummer}/1 ist wieder offen.`)).toBeVisible()
  })
})

test.describe('OVA2', () => {
  test('Vertrieb liest nur', async ({ page }) => {
    await page.goto('/#/angebote-einstellen')
    await expect(page.getByLabel('Nachlass über')).toHaveValue('5')
    await expect(page.getByLabel('Nachlass über')).not.toBeEditable()
    await expect(page.getByRole('button', { name: 'Einstellungen sichern' })).toHaveCount(0)
  })
})
