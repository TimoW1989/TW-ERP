import type { APIRequestContext, Page } from '@playwright/test'
import { bestaetige, expect, listenzeilen, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'
import { waehleDatei } from './ueberfuehrung-ansichten'

// Überführung (BP08 einlesen, BP09 zuordnen) im Demomandanten 900. Jeder Test arbeitet mit eigenen Namen und Zeichnungen; die Demokunden
// bleiben, wie sie sind. Eine Zuordnung läuft je Mandant nur einmal gleichzeitig, deshalb nacheinander.
test.describe.configure({ mode: 'serial' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

/** Buchstaben statt Ziffern: Namen verschiedener Läufe sollen einander nicht ähnlich sehen. */
const eigen = () => Array.from({ length: 12 }, () => String.fromCharCode(97 + Math.floor(Math.random() * 26))).join('')
async function vorartikel(request: APIRequestContext, kunde: string, zeichnungsnummer: string) {
  const r = await request.post('/api/material/vorartikel', { data: { kunde, zeichnungsnummer, index: 'A', bezeichnung: 'E2E Buchse', vorlage: 'drehteil', partner: '' } })
  expect(r.status(), await r.text()).toBe(201)
  return ((await r.json()) as { artikel: string }).artikel
}
const artikel = async (request: APIRequestContext, nummer: string) =>
  (await listenzeilen<{ partner: string | null; kunde: string; gesperrt: boolean; ersetztDurch: string | null }>(request, `/api/material/artikel?nummer=${nummer}`))[0]
const gruppe = (page: Page, text: string) => page.getByRole('region', { name: 'Schreibweisen' }).getByRole('listitem').filter({ has: page.getByRole('list', { name: 'Schreibweisen' }) }).filter({ hasText: text })

test.describe('Partner einlesen', () => {
  test('BP08: Kundenliste aus dem Tabellenprogramm einlesen, zweites Mal ohne Doppel; Personen bleiben draußen', async ({ page, request }) => {
    const kennung = eigen()
    // Windows-1252 mit verlorener Null in der PLZ, wie es deutsche Tabellenprogramme speichern.
    const datei = Buffer.from(`Kundennr.;Firma;Straße;PLZ;Ort;Ansprechpartner\r\n${kennung};Größe ${kennung} GmbH;Mühlweg 1;1067;Musterstadt;Erika Beispiel\r\n;Zweite ${eigen()} KG;;00002;Beispielhausen;\r\n`, 'latin1')
    await page.goto('/#/t/BP08')
    await expect(page.getByRole('heading', { level: 1, name: 'Partner einlesen' })).toBeVisible()
    await waehleDatei(page, datei)
    await expect(page.getByText('2 Zeilen gelesen')).toBeVisible()
    await expect(page.getByText(/„Ansprechpartner“: personenbezogen, wird nicht gelesen/)).toBeVisible()
    await expect(page.getByRole('row', { name: new RegExp(`Größe ${kennung} GmbH 01067 Musterstadt .*PLZ 1067 zu 01067 ergänzt`) })).toBeVisible()
    await page.getByRole('checkbox', { name: /gleich aktiv anlegen/ }).check()
    await expect(page.getByRole('row', { name: new RegExp(kennung) })).toContainText('Kunde (aktiv)')
    await page.keyboard.press('Control+Enter')
    await expect(page.getByText('2 Partner angelegt.')).toBeVisible()
    const [p] = await listenzeilen<{ nummer: string; rollen: { status: string }[] }>(request, `/api/partner?suche=${kennung}`)
    expect(p?.rollen).toEqual([{ rolle: 'Kunde', status: 'Aktiv' }])
    const voll = (await (await request.get(`/api/partner/nummer/${p?.nummer}`)).json()) as { ansprechpartner: unknown[]; debitorennummer: string }
    expect(voll).toMatchObject({ ansprechpartner: [], debitorennummer: kennung })

    await waehleDatei(page, datei)
    await expect(page.getByRole('button', { name: 'schon vorhanden (2)' })).toHaveAttribute('aria-pressed', 'true')
    await expect(page.getByRole('button', { name: /^0 Partner anlegen/ })).toBeDisabled()
    await expect(page.getByText('Zuordnung vom letzten Import übernommen')).toBeVisible()
    await page.getByRole('button', { name: 'Verwerfen' }).click()
    await expect(page.getByRole('table', { name: 'Letzte Importe' }).getByRole('row', { name: /kunden\.csv/ }).first()).toBeVisible()
  })

  test('BP08: falsche Zeile verhindert alles, Prüffall braucht eine Entscheidung, Spalten lassen sich zuordnen', async ({ page, request }) => {
    const kennung = eigen()
    await page.goto('/#/partner-einlesen')
    // Eigene Überschrift: Eine bekannte brächte die gemerkte Zuordnung des letzten Laufs mit.
    await waehleDatei(page, `Bez ${kennung};Stadt\nMuster ${kennung};Musterstadt\nDemo Verzinkerei Süd GmbH;Woanders\n;Leerstadt\n`)
    await expect(page.getByText('Der Name fehlt: Ordnen Sie der Spalte')).toBeVisible()
    await waehle(page.getByRole('combobox', { name: `Bez ${kennung}` }), 'Name')
    await expect(page.getByText('Eine Zeile ist fehlerhaft')).toBeVisible()
    await expect(page.getByRole('button', { name: /Partner anlegen/ })).toBeDisabled()
    await page.getByRole('checkbox', { name: 'Fehlerhafte Zeilen auslassen' }).check()
    await page.getByRole('button', { name: 'prüfen (1)' }).click()
    await expect(page.getByRole('row', { name: /Demo Verzinkerei Süd/ })).toContainText('gleicher Name, anderer Ort: 100005')
    await page.getByRole('button', { name: /^1 Partner anlegen/ }).click()
    await expect(page.getByText('1 Partner angelegt.')).toBeVisible()
    await expect(page.getByText(/2 ausgelassen/)).toBeVisible()
    expect(await listenzeilen(request, '/api/partner?suche=Verzinkerei')).toHaveLength(1)
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('BP08 und BP09 sind Sache des Administrators', async ({ page }) => {
    await page.goto('/#/partner-einlesen')
    await expect(page.getByText('partner.import.ausfuehren')).toBeVisible()
    await page.goto('/#/kunden-zuordnen')
    await expect(page.getByText('partner.zuordnung.ausfuehren')).toBeVisible()
    await page.goto('/#/partner')
    await expect(page.getByRole('heading', { level: 1, name: 'Partner' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Einlesen' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Partner zuordnen' })).toHaveCount(0)
  })

  test('MM05: gewählter Kunde bringt die Partnernummer mit, Sperre und Regeneratvorgabe stehen gleich da', async ({ page, request }) => {
    const zeichnung = `UE-${eigen()}`
    await page.goto('/#/vorartikel')
    await page.getByRole('button', { name: /^Vorartikel erfassen/ }).click()
    await page.locator('#ve-kunde').fill('Demokunde 10002')
    await page.getByRole('option', { name: /100002/ }).click()
    const feld = page.locator('.tw-field').filter({ has: page.locator('#ve-kunde') })
    await expect(feld.getByRole('link', { name: 'Partner 100002' })).toBeVisible()
    await expect(feld).toContainText('Auftragssperre: Ein Angebot ist möglich, ein Auftrag nicht.')
    await page.locator('#ve-zeichnungsnummer').fill(zeichnung)
    await page.locator('#ve-index').fill('A')
    await waehle(page.locator('#ve-vorlage'), 'drehteil')
    await page.locator('#ve-bezeichnung').fill('E2E Buchse')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Vorartikel \d+ angelegt/)).toBeVisible()
    const [a] = await listenzeilen<{ partner: string; kunde: string }>(request, `/api/material/vorartikel?suche=${zeichnung}`)
    expect(a).toMatchObject({ partner: '100002', kunde: 'Demokunde 10002' })
  })
})

test('BP09: zwei Schreibweisen, neuer Partner daraus, zuordnen und zurücknehmen', async ({ page, request }) => {
  const name = `Muster ${eigen()}`
  const [a, b] = [await vorartikel(request, `${name} GmbH`, 'UE-1'), await vorartikel(request, name.toUpperCase(), 'UE-2')]
  await page.goto('/#/t/BP09')
  const g = gruppe(page, `${name} GmbH`)
  await expect(g).toContainText(name.toUpperCase())
  await expect(g).toContainText('Kein ähnlicher Partner im Stamm')
  await g.getByRole('button', { name: 'Daraus einen neuen Partner anlegen' }).click()
  const dialog = page.getByRole('dialog', { name: 'Interessent anlegen' })
  await expect(dialog.getByLabel('Name')).toHaveValue(new RegExp(name, 'i'))
  await dialog.getByRole('button', { name: 'Anlegen' }).click()
  await expect(dialog).toBeHidden()
  // Beide Schreibweisen sind gewählt, gesichert ist noch nichts.
  await expect(g.getByRole('checkbox', { checked: true })).toHaveCount(2)
  expect((await artikel(request, a))?.partner).toBeNull()

  await page.getByRole('button', { name: 'Vorschau', exact: true }).click()
  const vorschau = page.getByRole('region', { name: /^Vorschau: 2 Objekte/ })
  await expect(vorschau.getByRole('row', { name: new RegExp(`${name} GmbH .*1 Vorartikel bereit`) })).toBeVisible()
  await vorschau.getByRole('button', { name: '2 Schreibweisen zuordnen' }).click()
  await expect(page.getByText('2 Objekte zugeordnet.')).toBeVisible()
  const nummer = (await artikel(request, a))?.partner ?? ''
  expect(nummer).toMatch(/^1\d{5}$/)
  expect(await artikel(request, b)).toMatchObject({ partner: nummer, kunde: name.toUpperCase() })
  await expect(gruppe(page, name)).toHaveCount(0)

  await page.goto(`/#/artikel-anzeigen/${a}`)
  await expect(page.getByRole('link', { name: `Partner ${nummer}` })).toBeVisible()

  await page.goto('/#/kunden-zuordnen')
  await page.getByRole('table', { name: 'Läufe' }).getByRole('row', { name: new RegExp(nummer) }).getByRole('button', { name: 'Zurücknehmen' }).click()
  await bestaetige(page, 'Zuordnung zurücknehmen?', 'Zurücknehmen')
  await expect(page.getByText('Zuordnung zurückgenommen.')).toBeVisible()
  await expect(gruppe(page, `${name} GmbH`)).toBeVisible()
  expect((await artikel(request, a))?.partner).toBeNull()
})

test('BP09: ein Teil, zwei Artikel – ein Mensch wählt, welcher gilt', async ({ page, request }) => {
  const name = `Beispiel ${eigen()}`
  const zeichnung = `UK-${eigen()}`
  const [alt, neu] = [await vorartikel(request, `${name} GmbH`, zeichnung), await vorartikel(request, `Fa. ${name}`, zeichnung.replace('-', ' '))]
  const partner = ((await (await request.post('/api/partner', { data: { name: `${name} GmbH` } })).json()) as { nummer: string }).nummer
  await page.goto('/#/kunden-zuordnen')
  await gruppe(page, `${name} GmbH`).getByRole('button', { name: new RegExp(`^${partner} `) }).click()
  await page.getByRole('button', { name: 'Vorschau', exact: true }).click()
  await expect(page.getByText('erst klären')).toHaveCount(2)
  await expect(page.getByRole('button', { name: '0 Schreibweisen zuordnen' })).toBeDisabled()
  const konflikt = page.getByRole('region', { name: `Konflikt ${alt} und ${neu}` })
  await konflikt.getByRole('button', { name: `${neu} gilt` }).click()
  await bestaetige(page, `Artikel ${neu} gilt?`, `${alt} sperren`)
  await expect(page.getByText(`Artikel ${alt} ist gesperrt, es gilt ${neu}.`)).toBeVisible()
  await page.getByRole('button', { name: '2 Schreibweisen zuordnen' }).click()
  await expect(page.getByText('2 Objekte zugeordnet.')).toBeVisible()
  expect(await artikel(request, alt)).toMatchObject({ partner, gesperrt: true, ersetztDurch: neu })
  expect(await artikel(request, neu)).toMatchObject({ partner, gesperrt: false, ersetztDurch: null })
})

test('KA01: der gewählte Kunde steht mit Partnernummer an der Kalkulation', async ({ page, request }) => {
  await page.goto('/#/kalkulation/beispiel')
  await page.locator('#ka-kunde').fill('Demokunde 10001')
  await page.getByRole('option', { name: /100001/ }).click()
  await expect(page.getByRole('link', { name: 'Partner 100001' })).toBeVisible()
  await expect(page.getByText('Der Kunde nimmt kein Regenerat (vom Kunden).')).toBeVisible()
  await page.keyboard.press('Control+s')
  await expect(page.getByText(/^Kalkulation \d+ angelegt/)).toBeVisible()
  await expect(page).toHaveURL(/kalkulationen\/\d+/)
  const nummer = /kalkulationen\/(\d+)/.exec(page.url())?.[1] ?? ''
  await page.reload()
  await expect(page.getByRole('link', { name: 'Partner 100001' })).toBeVisible()
  const [k] = await listenzeilen<{ id: string; version: number }>(request, `/api/kalkulation?suche=${nummer}`)
  if (k) await request.delete(`/api/kalkulation/${k.id}?version=${k.version}`)
})
