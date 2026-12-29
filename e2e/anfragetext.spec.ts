import type { Page } from '@playwright/test'
import { anfrageLoeschen, fuegeEin, leseMappe, MAILTEXT } from './anfrage-ansichten'
import { expect, mitDatenbank, OHNE_DB, test, testnummer } from './fixtures'
import { brief, datei, schriftfeld } from './zeichnungsdateien'

// Anfrage aus Mail, Anschreiben und eingefügtem Text mit dem echten Leseprozess. Gezählt werden Handgriffe (Datei wählen, Befehlstaste) und getippte Felder
// wie in Abschnitt 11.1 des Konzepts; Tab zählt nicht.
let ohneLeser: string | null = null
test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) { ohneLeser = OHNE_DB; return }
  const r = await request.post('/api/dms/dokumente', { data: { modul: 'dms', objektart: 'Eingang', schluessel: crypto.randomUUID(), dateiname: 'probe.pdf', bloecke: [schriftfeld({ Zeichnungsnummer: 'P-2' }).toString('base64')] } })
  const { id } = (await r.json()) as { id: string }
  const lesung = (await (await request.post(`/api/dms/dokumente/${id}/versionen/1/auslesen`, { data: {} })).json()) as { stand: string; meldung: string }
  if (lesung.stand === 'NichtVerfuegbar') ohneLeser = `Auslesen auf diesem System: ${lesung.meldung}`
})
test.use({ rolle: 'vertrieb' })

const feld = (page: Page, name: string, nr: number) => page.getByLabel(`${name}, Zeile ${nr}`, { exact: true })
const waehleDateien = (page: Page, dateien: { name: string; mimeType: string; buffer: Buffer }[]) => page.getByTestId('an-dateien-dateien').setInputFiles(dateien)

/** Mail mit Anhängen, wie ein Mailprogramm sie speichert. */
function mail(betreff: string, text: string, anhaenge: { name: string; buffer: Buffer }[]): Buffer {
  const teil = (kopf: string, inhalt: string) => `--grenze\r\n${kopf}\r\n\r\n${inhalt}\r\n`
  return Buffer.from([
    `From: Karla Muster <karla.muster@vorrichtung.example>\r\nTo: vertrieb@example.org\r\nSubject: ${betreff}\r\nDate: Mon, 7 Dec 2026 09:12:00 +0100\r\nMIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=grenze\r\n\r\n`,
    teil('Content-Type: text/plain; charset=utf-8', text.replaceAll('\n', '\r\n')),
    ...anhaenge.map((a) => teil(`Content-Type: application/octet-stream\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename="${a.name}"`, a.buffer.toString('base64').replace(/.{76}/g, '$&\r\n'))),
    '--grenze--\r\n',
  ].join(''), 'utf8')
}
const GRUSS = '\n\nMit freundlichen Grüßen\nKarla Muster\nMuster Vorrichtungsbau GmbH'

test('Fall a: Mail mit Zeichnung ablegen und sichern, ohne ein Feld zu tippen', async ({ page, request }, info) => {
  test.skip(ohneLeser !== null, ohneLeser ?? '')
  const kennung = testnummer(info)
  let nummer = 0
  try {
    await page.goto('/#/anfrage-anlegen')
    await expect(page.locator('#an-kunde')).toBeFocused()
    // Handgriff 1
    await waehleDateien(page, [datei('Anfrage.eml', mail(`Anfrage AF-${kennung}`, `Guten Tag,\n\nbitte um Preise für 10, 50 und 100 Stück der beigefügten Zeichnung bis 22.01.2099.${GRUSS}`, [{ name: `ML-${kennung}_B.pdf`, buffer: schriftfeld({ Zeichnungsnummer: `ML-${kennung}`, Index: 'B', Benennung: 'Buchse', Werkstoff: 'C45' }) }]))])
    await expect(page.locator('.tw-an-neu')).toHaveCount(1)
    await expect(feld(page, 'Zeichnung', 1)).toHaveValue(`ML-${kennung}`)
    await expect(feld(page, 'Index', 1)).toHaveValue('B')
    await expect(page.locator('#an-kundenreferenz')).toHaveValue(`AF-${kennung}`)
    await expect(page.locator('#an-angebotsfrist')).toHaveValue('2099-01-22')
    // Die Firma steht nicht im Stamm: Sie wird angeboten, nicht eingetragen. Handgriff 2 übernimmt sie.
    await expect(page.locator('#an-kunde')).toHaveValue('')
    await page.locator('#an-kunde').focus()
    await page.keyboard.press('F4')
    await expect(page.locator('#an-kunde')).toHaveValue('Muster Vorrichtungsbau GmbH')
    // Handgriff 3
    await page.keyboard.press('Control+s')
    await expect(page).toHaveURL(/#\/anfragen\/\d+$/)
    nummer = Number(/\d+$/.exec(page.url())?.[0])
    await expect(page.getByRole('region', { name: 'Unterlagen der Anfrage' })).toContainText('Anfrage.eml')
    const m = await leseMappe(request, nummer)
    expect(m.positionen.map((p) => p.index)).toEqual(['B'])
    expect(JSON.stringify(m)).toContain('Karla Muster')
    // Nichts bleibt im Eingang liegen.
    const dok = (await (await request.get(`/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=${m.positionen[0]?.artikel}/B`)).json()) as { dokumente: { dateiname: string }[] }
    expect(dok.dokumente.map((d) => d.dateiname)).toEqual([`ML-${kennung}_B.pdf`])
  } finally {
    if (nummer) await anfrageLoeschen(request, nummer)
  }
})

test('Fall d: Brief als PDF mit Tabelle wird zu Teilen mit Fundstelle; die Summe wird keins', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  test.skip(ohneLeser !== null, ohneLeser ?? '')
  let nummer = 0
  try {
    await page.goto('/#/anfrage-anlegen')
    await waehleDateien(page, [datei('Brief.pdf', brief(
      ['Muster Vorrichtungsbau GmbH', '', 'Anfrage-Nr.: AF-20417', '', 'Sehr geehrte Damen und Herren,', 'bitte bieten Sie uns bis 25.01.2099 folgende Teile an:'],
      [['Pos', 'Zeichnung', 'Index', 'Benennung', 'Werkstoff', 'Menge'], ['1', `BR-${kennung}-1`, 'B', 'Lagerbock', 'S355J2', '20'], ['2', `BR-${kennung}-2`, 'A', 'Achse', '42CrMo4', '40'], ['3', `BR-${kennung}-3`, 'C', 'Ring', '1.4301', '10/200'], ['', '', '', 'Summe', '', '270']],
    ))])
    await expect(page.locator('.tw-an-neu')).toHaveCount(3)
    await expect(feld(page, 'Bezeichnung', 2)).toHaveValue('Achse')
    await expect(feld(page, 'Mengen', 3)).toHaveValue('10/200')
    await expect(page.locator('#an-kundenreferenz')).toHaveValue('AF-20417')
    await feld(page, 'Mengen', 3).focus()
    await expect(page.locator('.tw-an-blatt-feld')).toContainText('Brief.pdf, Seite 1, Zeile')
    await page.locator('#an-kunde').focus()
    await page.keyboard.press('F4')
    await page.keyboard.press('Control+s')
    await expect(page).toHaveURL(/#\/anfragen\/\d+$/)
    nummer = Number(/\d+$/.exec(page.url())?.[0])
    expect((await leseMappe(request, nummer)).positionen).toHaveLength(3)
    await expect(page.getByRole('region', { name: 'Unterlagen der Anfrage' })).toContainText('Brief.pdf')
  } finally {
    if (nummer) await anfrageLoeschen(request, nummer)
  }
})

test('Mail und Zeichnung widersprechen sich: beide Werte stehen da, keiner gewinnt still', async ({ page }, info) => {
  test.skip(ohneLeser !== null, ohneLeser ?? '')
  const nr = `WS-${testnummer(info)}`
  await page.goto('/#/anfrage-anlegen')
  await waehleDateien(page, [datei('Anfrage.eml', mail('Anfrage', `Guten Tag,\n\nbitte anbieten: Buchse, Zeichnung ${nr}, Index A, Werkstoff C45, 20 Stück.${GRUSS}`, [{ name: `${nr}.pdf`, buffer: schriftfeld({ Zeichnungsnummer: nr, Index: 'B', Benennung: 'Buchse', Werkstoff: 'C45' }) }]))])
  await expect(page.locator('.tw-an-neu')).toHaveCount(1)
  const zeile = page.locator('.tw-an-teile tbody tr[data-key]').first()
  await expect(feld(page, 'Index', 1)).toHaveValue('')
  await expect(zeile.getByRole('button', { name: 'Index, Zeile 1: A übernehmen' })).toBeVisible()
  await expect(zeile.getByRole('button', { name: 'Index, Zeile 1: B übernehmen' })).toBeVisible()
  await expect(feld(page, 'Mengen', 1)).toHaveValue('20')
})

test('Kaputte Mail und Mail ohne Angaben: verständliche Meldung, Datei bleibt Unterlage', async ({ page }) => {
  test.skip(ohneLeser !== null, ohneLeser ?? '')
  await page.goto('/#/anfrage-anlegen')
  await waehleDateien(page, [datei('kaputt.msg', Buffer.concat([Buffer.from([0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1]), Buffer.alloc(700)]))])
  await expect(page.getByText(/kaputt\.msg:/)).toBeVisible()
  await expect(page.getByText(/beschädigt oder unvollständig.*als Unterlage abgelegt/)).toBeVisible()
  await expect(page.locator('.tw-an-neu')).toHaveCount(0)
})

test('Eingefügter Mailtext: Zweideutiges nur zur Wahl, mit F7 angesprungen und F4 übernommen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/anfrage-anlegen')
  await expect(page.locator('#an-kunde')).toBeFocused()
  await fuegeEin(page, MAILTEXT)
  await expect(page.locator('.tw-an-neu')).toHaveCount(2)
  await expect(feld(page, 'Mengen', 1)).toHaveValue('10/50/100')
  await expect(page.locator('#an-angebotsfrist')).toHaveValue('')
  await page.locator('#an-kunde').focus()
  await page.keyboard.press('F4')
  await expect(page.locator('#an-kunde')).toHaveValue('Muster Vorrichtungsbau GmbH')
  await page.keyboard.press('F7')
  await expect(page.locator('#an-kundenreferenz')).toBeFocused()
  await page.keyboard.press('F7')
  await expect(page.locator('#an-angebotsfrist')).toBeFocused()
  await page.keyboard.press('F4')
  await expect(page.locator('#an-angebotsfrist')).toHaveValue(/^2099-0[23]-0[23]$/)
  await page.keyboard.press('F7')
  await expect(page.locator('#an-ansprechpartner')).toBeFocused()
  // Eine Benennung aus fließendem Text ist nie sicher.
  await page.keyboard.press('F7')
  await expect(feld(page, 'Bezeichnung', 1)).toBeFocused()
  await page.keyboard.press('F7')
  await expect(feld(page, 'Index', 2)).toBeFocused()
})
