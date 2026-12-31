import type { APIRequestContext, Page } from '@playwright/test'
import { bestaetige, expect, listenzeilen, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle } from './fixtures'

// Geschäftspartner (BP01–BP03, OBB8) auf den erfundenen Demopartnern 100001–100008 des Mandanten 900. Tests legen eigene Partner an und
// räumen sie weg; aktive lassen sich nicht löschen und bleiben bis zum nächsten Zurücksetzen gesperrt.
const P = '/api/partner'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

/** Buchstaben statt Ziffern: Namen verschiedener Läufe sollen einander nicht ähnlich sehen. */
const eigen = () => Array.from({ length: 12 }, () => String.fromCharCode(97 + Math.floor(Math.random() * 26))).join('')
const titel = (page: Page, name: string) => expect(page.getByRole('heading', { level: 1, name: new RegExp(`^1\\d{5} ${name}`) })).toBeVisible()
const nummerAus = (page: Page) => /partner\/(\d{6})/.exec(page.url())?.[1] ?? ''
async function neu(request: APIRequestContext, daten: Record<string, unknown>) {
  const res = await request.post(P, { data: daten })
  expect(res.status(), await res.text()).toBe(201)
  return (await res.json()) as { id: string; nummer: string; version: number }
}
async function loesche(request: APIRequestContext, nummer: string) {
  const [p] = await listenzeilen<{ id: string }>(request, `${P}?nummern=${nummer}`)
  if (p) await request.delete(`${P}/${p.id}`)
}

// Nacheinander: Der zweite Test ändert den Standard, den der erste erwartet.
test.describe('Mindestauftragswert', () => {
  test.describe.configure({ mode: 'default' })
  test.describe('als Vertrieb', () => {
    test.use({ rolle: 'vertrieb' })
    test('mit dem Standard gefüllt, eigener Wert bleibt, Zurücksetzen folgt wieder dem Standard', async ({ page, request }) => {
      const { nummer } = await neu(request, { name: `Mindest ${eigen()} GmbH` })
      try {
        await page.goto(`/#/partner/${nummer}`)
        const kunde = page.getByRole('region', { name: 'Kunde', exact: true })
        const feld = kunde.getByLabel('Mindestauftragswert (netto)')
        await expect(feld).toHaveValue('250,00')
        await expect(kunde.getByText('Standard', { exact: true })).toBeVisible()
        await feld.fill('180')
        await page.keyboard.press('Control+s')
        await expect(page.getByText(`Partner ${nummer} gesichert.`)).toBeVisible()
        await page.reload()
        await expect(feld).toHaveValue('180,00')
        await expect(kunde.getByText('eigener Wert · Standard 250,00 €')).toBeVisible()
        await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Mindestauftragswert')
        await kunde.getByRole('button', { name: 'Auf Standard zurücksetzen' }).click()
        await expect(feld).toHaveValue('250,00')
        await page.keyboard.press('Control+s')
        await expect(page.getByText(`Partner ${nummer} gesichert.`)).toBeVisible()
        // Den Standard selbst sieht der Vertrieb, ändern kann ihn nur der Administrator.
        await page.goto('/#/bedingungen')
        await expect(page.getByText(/Standard für Kunden: 250,00\s€ netto/)).toBeVisible()
        await expect(page.getByRole('button', { name: 'Standard sichern' })).toHaveCount(0)
      } finally {
        await loesche(request, nummer)
      }
    })
  })

  test('OBB8: Administrator ändert den Standard, Kunden ohne eigenen Wert folgen sofort, der eigene Wert bleibt', async ({ page, request }) => {
    const [ohne, mit] = [await neu(request, { name: `Mindest ${eigen()} GmbH` }), await neu(request, { name: `Mindest ${eigen()} GmbH` })]
    const feld = page.getByLabel('Standard für Kunden (netto)')
    const kundenfeld = page.getByRole('region', { name: 'Kunde', exact: true }).getByLabel('Mindestauftragswert (netto)')
    try {
      await page.goto(`/#/partner/${mit.nummer}`)
      await kundenfeld.fill('250')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Partner ${mit.nummer} gesichert.`)).toBeVisible()
      await page.goto('/#/bedingungen')
      await expect(feld).toHaveValue('250,00')
      const sichern = page.getByRole('button', { name: 'Standard sichern' })
      await expect(sichern).toBeDisabled()
      await feld.fill('abc')
      await sichern.click()
      await expect(feld).toBeFocused()
      await expect(feld).toHaveAttribute('aria-invalid', 'true')
      await feld.fill('300,5')
      await page.keyboard.press('Enter')
      await expect(page.getByText('Standard gesichert.')).toBeVisible()
      await expect(feld).toHaveValue('300,50')
      await page.getByRole('button', { name: 'Änderungen Mindestauftragswert' }).click()
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('300,5')
      for (const [p, wert] of [[ohne, '300,50'], [mit, '250,00']] as const) {
        await page.goto(`/#/partner/${p.nummer}`)
        await expect(kundenfeld).toHaveValue(wert)
      }
    } finally {
      const e = (await (await request.get(`${P}/einstellung`)).json()) as { version: number }
      await request.put(`${P}/einstellung`, { data: { mindestauftragswertEuro: 250, version: e.version } })
      for (const p of [ohne, mit]) await loesche(request, p.nummer)
    }
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('BP01: Interessent aus drei Angaben, mit Adresse zum Kunden, Regenerat mit einem Klick gesperrt und geprüft', async ({ page }) => {
    const name = `Muster ${eigen()}`
    await page.goto('/#/')
    await tcodeFeld(page).fill('/nBP01')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('#bn-name')).toBeFocused()
    // Nur Tastatur: Name, Ort, Telefon, Sichern.
    await page.keyboard.type(`${name} GmbH`)
    await page.keyboard.press('Tab')
    await page.keyboard.type('00001 Musterstadt')
    await page.keyboard.press('Tab')
    await page.keyboard.type('+49 000 4711-0')
    await page.keyboard.press('Control+s')
    await expect(page).toHaveURL(/#\/partner\/1\d{5}$/)
    await titel(page, name)
    const nummer = nummerAus(page)
    const kunde = page.getByRole('region', { name: 'Kunde', exact: true })
    await expect(kunde).toContainText('Interessent')
    await expect(kunde).toContainText('Zum Kunden fehlt noch: Rechnungsadresse mit Straße, PLZ und Ort (die Hauptadresse genügt).')
    await expect(kunde.getByLabel('Zahlungsbedingung')).toContainText('N30')

    // Später: Straße ergänzen, zum Kunden machen. Nichts wird neu erfasst, die Nummer bleibt.
    await page.getByRole('button', { name: 'Adresse 1 ändern' }).click()
    const dialog = page.getByRole('dialog', { name: 'Adresse 1 ändern' })
    await expect(dialog.getByLabel('Straße und Hausnummer')).toBeFocused()
    await page.keyboard.type('Musterweg 1')
    await page.keyboard.press('Enter')
    await expect(dialog).toBeHidden()
    await kunde.getByRole('button', { name: 'Zum Kunden machen' }).click()
    await expect(page.getByText(`${name} ist jetzt Kunde.`)).toBeVisible()
    await expect(page).toHaveURL(new RegExp(`${nummer}$`))
    await expect(page.locator('.tw-objhead-sub')).toContainText('· Kunde ·')

    const vorgaben = page.getByRole('region', { name: 'Kundenvorgaben' })
    const pruefen = async (charge: string) => {
      await vorgaben.getByLabel('Charge für diesen Kunden prüfen').fill(charge)
      await page.keyboard.press('Enter')
    }
    await pruefen('26-000006')
    await expect(vorgaben.getByText('Darf an diesen Kunden.')).toBeVisible()
    await vorgaben.getByRole('button', { name: 'Regenerat sperren' }).click()
    await expect(vorgaben.getByText('Regenerat: kein Regenerat')).toBeVisible()
    await expect(vorgaben.getByText('wird geprüft')).toBeVisible()
    await pruefen('26-000006')
    await expect(vorgaben.getByRole('alert')).toContainText('Darf nicht an diesen Kunden.')
    await expect(vorgaben.getByRole('alert')).toContainText(`${nummer} ${name}`)
    await expect(page.locator('.tw-objhead-titlerow')).toContainText('kein Regenerat')
    // Sperren und Löschen sind Sache des Administrators.
    await expect(page.getByRole('region', { name: 'Sperren' }).getByRole('button')).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Löschen' })).toHaveCount(0)
  })

  test('Dublettenhinweis beim Tippen führt zum vorhandenen Satz; dort kommt die Rolle dazu', async ({ page, request }) => {
    const name = `Beispiel ${eigen()}`
    const { nummer } = await neu(request, { name: `${name} GmbH`, ort: '00002 Beispielhausen', rollen: ['Lieferant'] })
    await page.goto('/#/partner-anlegen')
    await page.locator('#bn-name').fill(name.toUpperCase())
    const hinweis = page.getByRole('status').filter({ hasText: 'Gibt es schon?' })
    await expect(hinweis).toContainText('gleicher Name')
    await expect(hinweis).toContainText('Lieferant (angefragt)')
    await hinweis.getByRole('link', { name: new RegExp(nummer) }).click()
    await page.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' }).getByRole('button', { name: /verwerfen|verlassen/i }).click()
    await titel(page, name)
    await page.getByRole('button', { name: 'Rolle hinzufügen' }).click()
    await page.getByRole('menuitem', { name: 'Kunde' }).click()
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Partner ${nummer} gesichert.`)).toBeVisible()
    await expect(page.locator('.tw-objhead-sub')).toContainText('Interessent · Lieferant (angefragt)')
    await expect(page).toHaveURL(new RegExp(`${nummer}$`))
  })

  test('Liste: Umlaute, Person und Rolle; Enter öffnet den einzigen Treffer', async ({ page }) => {
    await page.goto('/#/partner')
    const liste = page.getByRole('table', { name: 'Partnerliste' })
    await page.getByLabel('Suche').fill('foerdertechnik')
    await expect(liste.getByRole('row', { name: /Beispiel Fördertechnik/ })).toContainText('Interessent')
    await page.getByLabel('Suche').fill('Kim Muster')
    await expect(liste.getByRole('row')).toHaveCount(2)
    await expect(liste.getByRole('row', { name: /100002/ })).toContainText('Auftragssperre')
    await page.getByLabel('Suche').fill('Verzinkerei Süd Zinkweg')
    await expect(page.getByText('Kein Partner passt zu Suche und Filter.')).toBeVisible()
    await page.getByLabel('Suche').fill('Demo Verzinkerei 00007')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(/#\/partner\/100005$/)
  })

  test('Vorgabe je Artikel, Vorschlag Chargenpflicht, Entfernen nur mit Grund', async ({ page, request }) => {
    const { nummer } = await neu(request, { name: `Muster ${eigen()}` })
    await page.goto(`/#/partner/${nummer}`)
    const vorgaben = page.getByRole('region', { name: 'Kundenvorgaben' })
    await vorgaben.getByRole('button', { name: 'Vorgabe hinzufügen' }).click()
    const dialog = page.getByRole('dialog', { name: 'Vorgabe hinzufügen' })
    await waehle(dialog.locator('#vg-art'), 'Zeugnis')
    await expect(dialog).toContainText('Wirkt noch nicht automatisch')
    await waehle(dialog.locator('#vg-wert'), 'A31Charge')
    await waehle(dialog.locator('#vg-geltung'), 'Artikel')
    await dialog.locator('#vg-artikel').fill('60000001')
    await page.getByRole('option', { name: /60000001/ }).click()
    await dialog.getByRole('button', { name: 'Sichern' }).click()
    await expect(vorgaben).toContainText('Werkstoffzeugnis: 3.1 je Charge')
    await expect(vorgaben).toContainText('für Artikel 60000001')
    await expect(vorgaben).toContainText('am Artikel „chargenpflichtig“ einschalten')
    await vorgaben.getByRole('button', { name: /^Werkstoffzeugnis .* entfernen$/ }).click()
    const frage = page.getByRole('alertdialog')
    await frage.getByRole('button', { name: 'Entfernen' }).click()
    await expect(frage.getByRole('alert')).toHaveText('Grund fehlt.')
    await frage.getByLabel('Grund').fill('Kunde verzichtet')
    await frage.getByRole('button', { name: 'Entfernen' }).click()
    await expect(vorgaben).toContainText('Keine Vorgaben hinterlegt.')
    await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Kunde verzichtet')
  })

  test('Charge (MSC3): für einen Kunden prüfen, gesucht mit der Partnerwahl', async ({ page }) => {
    await page.goto('/#/charge-anzeigen/26-000006')
    const karte = page.getByRole('region', { name: 'Regeneratanteil' })
    await karte.getByLabel('Für Kunden prüfen').fill('demokunde 10001')
    await page.getByRole('option', { name: /100001/ }).click()
    await expect(karte.getByLabel('Für Kunden prüfen')).toHaveValue('100001 Demokunde 10001')
    await expect(karte.getByRole('alert')).toContainText('Vorgabe „kein Regenerat“ vom Kunden.')
    await karte.getByLabel('Für Kunden prüfen').fill('100002')
    await page.getByRole('option', { name: /100002/ }).click()
    await expect(karte.getByText(/Kein Regenerat gilt für Lieferadresse 2 Lager Nord/)).toBeVisible()
  })

  test.describe('abgewiesen', () => {
    test.use({ expectedConsoleErrors: [/status of 400/] })

    test('falsche Prüfziffer am Feld, gleiche USt-IdNr. verlangt einen Grund', async ({ page }) => {
      await page.goto('/#/partner-anlegen')
      await page.locator('#bn-name').fill(`Muster ${eigen()}`)
      await page.locator('#bn-ustIdNr').fill('DE123456789')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#bn-ustIdNr')).toBeFocused()
      await expect(page.locator('#bn-ustIdNr-msg')).toContainText('Die Prüfziffer der USt-IdNr. stimmt nicht.')
      await page.locator('#bn-ustIdNr').fill('DE000000100')
      await expect(page.getByRole('status').filter({ hasText: 'Gibt es schon?' })).toContainText('gleiche USt-IdNr.')
      await page.keyboard.press('Control+s')
      await expect(page.locator('#bn-dublettengrund')).toBeFocused()
      await expect(page.locator('#bn-dublettengrund-msg')).toContainText('100001 Demokunde 10001')
    })
  })
})

test.describe('als Administrator', () => {
  test('Sperre setzen, Wirkung lesen, aufheben; Ansprechpartner anonymisieren; löschen', async ({ page, request }) => {
    const name = `Muster ${eigen()}`
    const { nummer } = await neu(request, { name, ansprechpartner: 'Jo Beispiel', telefon: '+49 000 815' })
    await page.goto(`/#/partner/${nummer}`)
    const sperren = page.getByRole('region', { name: 'Sperren' })
    await sperren.getByRole('button', { name: 'Sperren' }).click()
    const dialog = page.getByRole('dialog', { name: `${name} sperren` })
    await waehle(dialog.locator('#sp-sperrgrund'), 'Zahlungsverzug')
    await dialog.getByRole('button', { name: 'Sperren' }).click()
    await expect(page.getByRole('list', { name: 'Wirkung der Sperren' })).toContainText('Ein Angebot ist möglich, ein Auftrag nicht.')
    await expect(page.locator('.tw-objhead-titlerow')).toContainText('Auftragssperre')
    await sperren.getByRole('button', { name: 'Auftragssperre aufheben' }).click()
    await page.getByRole('alertdialog').getByLabel('Grund').fill('bezahlt')
    await page.keyboard.press('Enter')
    await expect(sperren).toContainText('Nicht gesperrt.')

    // Erst inaktiv setzen, dann anonymisieren: kein Versehen mit einem Klick.
    await expect(page.getByRole('button', { name: 'Jo Beispiel anonymisieren' })).toHaveCount(0)
    await page.getByRole('button', { name: 'Jo Beispiel ändern' }).click()
    await page.getByRole('checkbox', { name: /^inaktiv/ }).check()
    await page.getByRole('dialog').getByRole('button', { name: 'Sichern' }).click()
    await page.getByRole('button', { name: 'Jo Beispiel anonymisieren' }).click()
    await bestaetige(page, 'Jo Beispiel anonymisieren?', 'Anonymisieren')
    const personen = page.getByRole('table', { name: 'Ansprechpartner' })
    await expect(personen).toContainText('Anonymisiert')
    await expect(page.locator('main')).not.toContainText('Jo Beispiel')

    await page.getByRole('button', { name: 'Löschen' }).click()
    await bestaetige(page, `Partner ${nummer} löschen?`)
    await expect(page.getByRole('status').filter({ hasText: `Partner ${nummer} gelöscht.` })).toBeVisible()
  })

  test('Schnellanlage aus der Partnerwahl: neuer Spediteur ohne Seitenwechsel', async ({ page, request }) => {
    const { nummer } = await neu(request, { name: `Muster ${eigen()}` })
    const spediteur = `Demo ${eigen()}`
    await page.goto(`/#/partner/${nummer}`)
    await waehle(page.locator('#bp-Kunde-versandart'), 'Spedition')
    await page.getByLabel('Regelspediteur').fill(spediteur)
    await page.getByRole('button', { name: `„${spediteur}“ als Spediteur anlegen` }).click()
    const dialog = page.getByRole('dialog', { name: 'Spediteur anlegen' })
    await expect(dialog.getByLabel('PLZ und Ort')).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(page.getByLabel('Regelspediteur')).toHaveValue(new RegExp(`^1\\d{5} ${spediteur}$`))
    // Das Formular dahinter ist nicht abgeschickt worden.
    await expect(page.getByText('gesichert.')).toHaveCount(0)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Partner ${nummer} gesichert.`)).toBeVisible()
    const neue = (await page.getByLabel('Regelspediteur').inputValue()).slice(0, 6)
    await loesche(request, nummer)
    await loesche(request, neue)
  })

  test('OBB8: Zahlungsbedingung anlegen, prüfen und löschen', async ({ page }) => {
    const schluessel = eigen().slice(0, 6).toUpperCase()
    await page.goto('/#/t/OBB8')
    await page.getByRole('button', { name: 'Zahlungsbedingung hinzufügen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Schlüssel').fill(schluessel)
    await dialog.getByLabel('Bezeichnung').fill('10 Tage 3 %')
    await dialog.getByLabel('Zahlungsziel').fill('10')
    await dialog.getByLabel('Skonto', { exact: true }).fill('3')
    await dialog.getByLabel('Skontofrist').fill('5')
    await page.keyboard.press('Enter')
    await expect(page.getByRole('row', { name: new RegExp(schluessel) })).toContainText('10 Tage, 3,00 % in 5 Tagen')
    await page.getByRole('button', { name: `${schluessel} löschen` }).click()
    await bestaetige(page, `Bedingung ${schluessel} löschen?`)
    await expect(page.getByRole('row', { name: new RegExp(schluessel) })).toHaveCount(0)
  })
})

for (const [rolle, kontakte, konditionen] of [['kalkulator', true, true], ['av', true, false], ['werker', false, false], ['lesen', false, false]] as const) {
  test.describe(`nur lesen: ${rolle}`, () => {
    test.use({ rolle })
    test('sieht Firma und Vorgaben, Kontakte und Konditionen nach Feldrecht, nichts zum Ändern', async ({ page }) => {
      await page.goto('/#/partner/100002')
      await titel(page, 'Demokunde 10002')
      await expect(page.getByText('Nur Anzeige.')).toBeVisible()
      await expect(page.getByRole('region', { name: 'Kundenvorgaben' })).toContainText('kein Regenerat')
      await expect(page.getByRole('region', { name: 'Sperren' })).toContainText('Auftragssperre')
      await expect(page.getByText('Kim Muster')).toHaveCount(kontakte ? 1 : 0)
      await expect(page.getByLabel('Zahlungsbedingung')).toHaveCount(konditionen ? 1 : 0)
      await expect(page.getByText('Zwei Rechnungen über 60 Tage offen')).toHaveCount(konditionen ? 1 : 0)
      await expect(page.getByRole('region', { name: 'Dokumente' })).toHaveCount(konditionen ? 1 : 0)
      await expect(page.getByRole('button', { name: /Sichern|hinzufügen|entfernen|aufheben|Löschen/ })).toHaveCount(0)
    })
  })
}
