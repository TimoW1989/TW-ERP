import type { Page } from '@playwright/test'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, test } from './fixtures'
import { RUESTANSICHTEN } from './ruesten-ansichten'

// Rüsten (WZ25), Werkzeugmagazin (WZ27) und Werkzeugausgabe (WZ31) aus Sicht von Werkstatt, Meister und Werkzeugverwalter. Jeder Test hat seine eigene Maschine, die Demodaten bleiben, wie sie sind.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const W = '/api/werkzeuge'
interface Satz { maschine: string; futter: string; fraeser: string; typ: string; andererTyp: string; liste: string; fach: string }
interface Halter { kennzeichen: string; version: number; zustand: string; platz: number | null }
const kennung = () => `RT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 900 + 100)}`

/** Maschine mit drei Plätzen, je fünf Futter und Fräser im Fach, zwei gleiche Komplettwerkzeuge und eine freigegebene Werkzeugliste mit 2,4 min je Teil. */
const aufbau = (mitMagazin = true) => alsAdmin(async (r) => {
  const post = async <T,>(url: string, data: object): Promise<T> => { const a = await r.post(url, { data }); expect(a.ok(), `${url}: ${await a.text()}`).toBe(true); return (await a.json()) as T }
  const holen = async <T,>(url: string): Promise<T> => (await (await r.get(url)).json()) as T
  const name = kennung()
  const maschine = name.slice(-8)
  const erste = async (url: string) => (await holen<{ id: string }[]>(url))[0]?.id
  await post('/api/ressourcen/arbeitsplaetze', { nummer: maschine, bezeichnung: `Prüfplatz ${name}`, gruppeId: await erste('/api/ressourcen/gruppen'), maschinenstundensatzEuro: 50, lohnstundensatzEuro: 30, plaetze: 1, nutzungsgradProzent: 80, schichtmodellId: await erste('/api/ressourcen/schichtmodelle') })
  if (mitMagazin) expect((await r.put(`${W}/magazine/${maschine}`, { data: { version: 0, plaetze: 3 } })).ok()).toBe(true)
  const orte = await post<{ id: string; pfad: string }[]>(`${W}/lagerorte`, { version: 0, art: 'Fach', bezeichnung: name })
  const fach = orte.find((o) => o.pfad.startsWith(name))
  const teil = async (klasse: string, bezeichnung: string) => (await post<{ nummer: string }>(`${W}/komponenten`, { bezeichnung, klasse, bestellnummer: `${klasse}-${name}`, packung: 1, preisEuro: 77.31, lieferant: 'Geheimer Händler', bestand: 5, lagerortId: fach?.id, merkmale: klasse === 'HALTER' ? [] : [{ kuerzel: 'DC', zahl: 12, text: null }] })).nummer
  const [futter, fraeser] = [await teil('HALTER', `Futter ${name}`), await teil('SCHAFTFRAESER', `Fräser ${name}`)]
  const typ = async (bezeichnung: string) => (await post<{ nummer: string }>(`${W}/komplettwerkzeuge`, { version: 0, bezeichnung, klasse: 'SCHAFTFRAESER', laengeMm: 125, laengeToleranzMm: 0.5, durchmesserMm: 12, durchmesserToleranzMm: 0.02, gesperrt: false, stueckliste: [{ komponente: futter, menge: 1 }, { komponente: fraeser, menge: 1 }], maschinen: [], schnittwerte: [] })).nummer
  const [t1, t2] = [await typ(`Schaftfräser ${name}`), await typ(`Ersatzfräser ${name}`)]
  const liste = await post<{ nummer: string; version: number }>(`${W}/listen`, { version: 0, arbeitsplatz: maschine, programm: name, zeilen: [{ platz: '1', komplettwerkzeug: t1, eingriffJeTeil: 2.4 }] })
  await post(`${W}/listen/${liste.nummer}/1/freigeben`, { version: liste.version })
  return { maschine, futter, fraeser, typ: t1, andererTyp: t2, liste: liste.nummer, fach: fach?.id ?? '' } satisfies Satz
})
const baue = (s: Satz, typ = s.typ) => alsAdmin(async (r) => {
  const a = await r.post(`${W}/exemplare`, { data: { schluessel: crypto.randomUUID(), komplettwerkzeug: typ, teile: [s.futter, s.fraeser].map((komponente) => ({ komponente, lagerortId: s.fach, zustand: 'Neu' })), lagerortId: s.fach, laengeMm: 125.012, radiusMm: 6.003, messquelle: 'Voreinstellgeraet' } })
  expect(a.ok(), await a.text()).toBe(true)
  return (await a.json()) as Halter
})
const halter = (kennzeichen: string) => alsAdmin(async (r) => (await (await r.get(`${W}/exemplare/${kennzeichen}`)).json()) as Halter)
const bestand = (nummer: string) => alsAdmin(async (r) => ((await (await r.get(`${W}/komponenten/${nummer}`)).json()) as { bestand: { zustand: string; menge: number }[] }).bestand.map((b) => `${b.menge} ${b.zustand}`).sort())
const auf = async (page: Page, hash: string) => { await page.goto(`/#/${hash}`); await expect(page.locator('.tw-rm-scan input')).toBeFocused() }
const anMaschine = async (page: Page, maschine: string, hash: string) => { await page.addInitScript((m) => window.localStorage.setItem('tw-erp.rueckmelden.arbeitsplatz', m), maschine); await auf(page, hash) }
const scanne = async (page: Page, code: string) => { await page.keyboard.type(code); await page.keyboard.press('Enter') }
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}
const oeffneListe = async (page: Page, s: Satz, stueck: string) => {
  await page.getByText('Ohne Karte: nach Werkzeugliste').click()
  await page.getByLabel('Werkzeugliste', { exact: true }).fill(s.liste)
  await page.getByLabel('Stück', { exact: true }).fill(stueck)
  await page.getByRole('button', { name: 'Zeigen' }).click()
}

test.describe('Werkstatt am Tablet', () => {
  test.use({ rolle: 'werker', viewport: { width: 800, height: 1280 } })

  test('rüsten, verbrauchen, zurückgeben, vertan: Der Bestand stimmt nach jedem Schritt', async ({ page }) => {
    const s = await aufbau()
    await anMaschine(page, s.maschine, 'ruesten')
    // 50 × 2,4 = 120 min, eines hält 60: zwei Stück.
    await oeffneListe(page, s, '50')
    await expect(page.getByText('2 Werkzeuge fehlen, 3 Plätze sind frei.')).toBeVisible()

    const bauen = await klickzaehler(page)
    await page.getByRole('button', { name: `${s.typ} zusammenbauen` }).click()
    await expect(page.locator('#rz-laenge')).toBeFocused()
    await page.keyboard.type('125,012')
    await page.locator('#rz-radius').fill('6,003')
    const knopf = page.getByRole('button', { name: 'Zusammengebaut' })
    expect((await knopf.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    await knopf.click()
    await expect(page.getByText(/^H-\d+ ist zusammengebaut\.$/)).toBeVisible()
    const kennzeichen = /H-\d+/.exec(await page.locator('.tw-rm-kopf').innerText())?.[0] ?? ''
    expect([await bestand(s.futter), await bestand(s.fraeser)]).toEqual([['4 Neu'], ['4 Neu']])
    await expect(page.locator('#rz-platz')).toHaveValue('1')
    // Der Halter ist neu: Sein Etikett gibt es hier, ohne den Umweg über die Werkzeugausgabe.
    expect((await (await page.request.get((await page.getByRole('link', { name: 'Etikett drucken' }).getAttribute('href')) ?? '')).body()).subarray(0, 4).toString()).toBe('%PDF')
    await page.getByRole('button', { name: 'Eingesetzt und in Steuerung eingetragen' }).click()
    await expect(page.getByText(`${kennzeichen} steckt in ${s.maschine}, Platz 1.`)).toBeVisible()
    await expect(page.getByText('1 Werkzeug fehlt, 2 Plätze sind frei.')).toBeVisible()
    await expect(page.locator('#rz-code')).toBeFocused()
    expect(await bauen()).toBe(3)

    // Gebrochen: am Magazin gemeldet, der Fräser ist weg, das Futter kommt gebraucht zurück.
    await page.goto(`/#/werkzeugmagazin/${s.maschine}`)
    await expect(page.getByText('2 von 3 Plätzen frei:')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Platzzahl ändern' })).toHaveCount(0)
    const melden = await klickzaehler(page)
    await page.getByRole('button', { name: new RegExp(kennzeichen) }).click()
    await page.getByRole('button', { name: 'Verschleiß oder Bruch' }).click()
    await page.getByRole('button', { name: 'Gebrochen' }).click()
    await expect(page.getByText('Kein gleiches Werkzeug bereit.')).toBeVisible()
    expect(await melden()).toBe(3)
    const entladen = await klickzaehler(page)
    await page.getByRole('button', { name: 'Entladen', exact: true }).click()
    await page.getByRole('button', { name: 'Zerlegt und weggelegt' }).click()
    await expect(page.getByText(`${kennzeichen} ist entladen und leer.`)).toBeVisible()
    expect(await entladen()).toBe(2)
    expect([await bestand(s.futter), await bestand(s.fraeser)]).toEqual([['1 Gebraucht', '4 Neu'], ['4 Neu']])

    await page.getByRole('button', { name: 'Zurücknehmen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Zurücknehmen' }).click()
    await expect(page.getByText(/zurückgenommen\.$/).first()).toBeVisible()
    expect(await halter(kennzeichen)).toMatchObject({ zustand: 'Verschlissen', platz: 1 })
    expect([await bestand(s.futter), await bestand(s.fraeser)]).toEqual([['4 Neu'], ['4 Neu']])
    await expect(page.locator('main')).not.toContainText('Geheimer Händler')
    await expect(page.locator('main')).not.toContainText('€')
  })

  test('ein Scan auf einem Knopf bucht nichts, sondern öffnet den gescannten Halter', async ({ page }) => {
    const s = await aufbau()
    const [a, b] = [await baue(s), await baue(s)]
    await auf(page, 'werkzeugausgabe')
    await scanne(page, `WH${a.kennzeichen}`)
    await expect(page.getByRole('button', { name: 'In die Maschine einsetzen' })).toBeFocused()
    await scanne(page, `WH${b.kennzeichen}`)
    await expect(page.locator('.tw-rm-kopf')).toContainText(b.kennzeichen)
    // Ein fremder Code löst den Knopf mit dem Fokus auch nicht aus.
    await scanne(page, 'CH26-999999')
    await expect(page.getByText('Kein Halter gefunden.', { exact: false })).toBeVisible()
    expect([(await halter(a.kennzeichen)).version, (await halter(b.kennzeichen)).version]).toEqual([a.version, b.version])
  })

  test('Auftragskarte, dann Fach gescannt: Der Bruch steht am Fach mit Auftrag', async ({ page }) => {
    const s = await aufbau()
    await auf(page, 'werkzeugausgabe')
    await scanne(page, '4000003/0010')
    await expect(page.getByText(/^Gebucht wird für 4000003\/0010/)).toBeVisible()
    expect(await page.getByRole('link', { name: 'Rüstliste' }).getAttribute('href')).toBe('#/ruesten/4000003%2F0010')
    await scanne(page, `WK${s.fraeser}`)
    await page.getByRole('button', { name: 'Gebrochen' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Bruch melden' }).click()
    await expect(page.getByText(`${s.fraeser}: 1 Stück als gebrochen gemeldet.`)).toBeVisible()
    await page.getByRole('link', { name: 'Alle Angaben' }).click()
    await expect(page.getByRole('region', { name: 'Buchungen' })).toContainText('für 4000003, Arbeitsgang 0010')
  })
})

test.describe('Meister', () => {
  test.use({ rolle: 'meister', expectedConsoleErrors: [/status of 409 .*\/api\/werkzeuge\//] })

  test('Ersatzwerkzeug: fragt, welches es ersetzt, und am Ende einmal, ob es so bleibt', async ({ page }) => {
    const s = await aufbau()
    const ersatz = await baue(s, s.andererTyp)
    await anMaschine(page, s.maschine, 'ruesten')
    await oeffneListe(page, s, '10')
    await expect(page.getByText('1 Werkzeug fehlt, 3 Plätze sind frei.')).toBeVisible()
    await scanne(page, `WH${ersatz.kennzeichen}`)
    const einsetzen = page.getByRole('button', { name: 'Eingesetzt und in Steuerung eingetragen' })
    await einsetzen.click()
    await expect(page.getByText('Bitte antippen, welches es ersetzt.')).toBeVisible()
    await page.getByRole('radio', { name: new RegExp(s.typ) }).check()
    await einsetzen.click()
    await expect(page.getByText('Alles da.')).toBeVisible()
    await page.getByRole('button', { name: 'Liste abschließen' }).click()
    await expect(page.getByText(`${s.andererTyp} statt ${s.typ}, Platz 1`)).toBeVisible()
    await page.getByRole('button', { name: 'Der Arbeitsvorbereitung vorschlagen' }).click()
    await expect(page.getByText('Liste abgeschlossen.', { exact: true })).toBeVisible()
  })

  test('zwei am selben Platz: Der zweite bekommt eine Meldung, doppelt belegt ist nichts', async ({ page }) => {
    const s = await aufbau()
    const [a, b] = [await baue(s), await baue(s)]
    await anMaschine(page, s.maschine, 'werkzeugausgabe')
    await scanne(page, `WH${a.kennzeichen}`)
    await page.getByRole('button', { name: 'In die Maschine einsetzen' }).click()
    await expect(page.locator('#rz-platz')).toHaveValue('1')
    await alsAdmin(async (r) => { expect((await r.post(`${W}/exemplare/${b.kennzeichen}/laden`, { data: { schluessel: crypto.randomUUID(), version: b.version, arbeitsplatz: s.maschine, platz: 1, eingetragen: true } })).ok()).toBe(true) })
    await page.getByRole('button', { name: 'Eingesetzt und in Steuerung eingetragen' }).click()
    await expect(page.getByText('Nicht eingesetzt.')).toBeVisible()
    expect([await halter(a.kennzeichen), await halter(b.kennzeichen)]).toMatchObject([{ zustand: 'Bereit', platz: null }, { zustand: 'InMaschine', platz: 1 }])
  })
})

test.describe('Werkzeugverwalter', () => {
  test.use({ rolle: 'werkzeug' })

  test('richtet ein Magazin ein, findet Halter ohne Scanner und druckt das Etikett', async ({ page, request }) => {
    const s = await aufbau(false)
    const h = await baue(s)
    await page.goto('/#/werkzeugmagazin')
    await page.getByRole('button', { name: 'Weiteres Magazin einrichten' }).click()
    await page.locator('#rz-ap').click()
    await page.getByRole('option', { name: new RegExp(`^${s.maschine}`) }).click()
    await page.locator('#rz-plaetze').fill('24')
    await page.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText(`${s.maschine}: Magazin mit 24 Plätzen gesichert.`)).toBeVisible()
    await expect(page.getByRole('button', { name: new RegExp(`^${s.maschine}`) })).toContainText('0 von 24 Plätzen belegt')

    await auf(page, 'werkzeugausgabe')
    await page.locator('#rz-code').fill(s.typ)
    await page.keyboard.press('Enter')
    await page.getByRole('button', { name: new RegExp(h.kennzeichen) }).click()
    await expect(page.getByText('125,012')).toBeVisible()
    const adresse = await page.getByRole('link', { name: 'Etikett drucken' }).getAttribute('href')
    expect((await (await request.get(adresse ?? '')).body()).subarray(0, 4).toString()).toBe('%PDF')
  })
})

test('vom Rückmelden zur Rüstliste und zurück', async ({ page }) => {
  await anMaschine(page, '2101', 'rueckmelden')
  await scanne(page, '4000003')
  await page.getByRole('link', { name: 'Werkzeuge rüsten' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Rüsten' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Fehlt oder reicht nicht' })).toBeVisible()
  await page.getByRole('button', { name: 'Liste abschließen' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Trotzdem abschließen' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Rückmelden' })).toBeVisible()
  await expect(page.locator('.tw-rm-kopf')).toContainText('4000003')
})

test.describe('Rüstzeit', () => {
  test.use({ rolle: 'werker' })
  test('Liste abschließen beendet auf Wunsch auch die Rüstzeit: nicht mehr Klicks als vorher', async ({ page }) => {
    const F = '/api/fertigung'
    const satz = await aufbau()
    type Auftrag = { nummer: string; version: number; arbeitsgaenge: { id: string; version: number; phase: string | null }[] }
    const nummer = await alsAdmin(async (r) => {
      const a = (await (await r.post(`${F}/auftraege`, { data: { art: 'Lager', bezeichnung: 'Rüstteil', menge: 10 } })).json()) as Auftrag
      const gang = { bezeichnung: 'Drehen', arbeitsplatz: satz.maschine, ruestzeitMin: 30, stueckzeitMin: 2, teileJeEinheit: 1, bedienanteil: 1, werkzeugliste: satz.liste }
      const s = (await (await r.put(`${F}/auftraege/${a.nummer}`, { data: { version: a.version, menge: 10, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: [gang] } })).json()) as Auftrag
      expect((await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer: a.nummer, version: s.version }] } })).ok()).toBe(true)
      const g = ((await (await r.get(`${F}/auftraege/${a.nummer}`)).json()) as Auftrag).arbeitsgaenge[0]
      expect((await r.post(`${F}/rueckmeldungen`, { data: { schluessel: crypto.randomUUID(), arbeitsgang: g?.id, stand: g?.version, art: 'Start' } })).ok()).toBe(true)
      return a.nummer
    })
    await anMaschine(page, satz.maschine, 'ruesten')
    await scanne(page, `${nummer}/0010`)
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'Liste abschließen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Trotzdem abschließen' }).click()
    await expect(page.getByText(new RegExp(`^${nummer}, Arbeitsgang 0010 Drehen: Rüsten seit `))).toBeVisible()
    // Rückfrage wegen fehlender Werkzeuge mitgezählt; bisher kam der dritte Klick in CO11 und wurde leicht vergessen.
    await page.getByRole('button', { name: 'Rüstzeit beenden' }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'Rückmelden' })).toBeVisible()
    await expect(page.getByText(/^Fertigen seit /)).toBeVisible()
    expect(await klicks()).toBe(3)
  })
})

test.describe('Breiten', () => {
  for (const { titel, open } of RUESTANSICHTEN) for (const width of [400, 800, 1280]) {
    test(`${titel}: bei ${width} px ragt nichts seitlich heraus`, async ({ page }) => {
      await page.setViewportSize({ width, height: width === 1280 ? 800 : 1280 })
      await open(page, 'light')
      await page.waitForLoadState('networkidle')
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)
    })
  }
})
