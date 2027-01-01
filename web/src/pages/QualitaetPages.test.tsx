// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { BERICHT, EINSTELLEN, ENTSCHEIDEN, ERTEILEN, KOSTEN, PARTNER, REKLAMATION, reklamationseingabe, LEERE_REKLAMATION, auftragsnummer, fehlerschluessel, SEHEN, stueckzahl } from '../lib/qualitaet'
import { mitRechten } from '../testdaten/ich'
import { befund, entscheid, FEHLERWAHL, massnahme, reklamation } from '../testdaten/qualitaet'
import { BefundPage } from './BefundPage'
import { QualitaetAnlegenPage } from './QualitaetAnlegenPage'
import { QualitaetseinstellungPage } from './QualitaetseinstellungPage'
import { QualitaetslistePage } from './QualitaetslistePage'
import { ReklamationPage } from './ReklamationPage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })
const MELDEN = 'qualitaet.befund.melden'
const MEISTER = [SEHEN, MELDEN, ENTSCHEIDEN]

function server(antwort: (url: string, methode: string) => unknown) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const a = await antwort(url, methode)
    return a instanceof Response ? a : new Response(JSON.stringify(a ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return rufe
}
const ablehnung = (status: number, inhalt: object) => new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/problem+json' } })
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const geschickt = (rufe: { methode: string; url: string; inhalt: unknown }[], ende: string) => rufe.filter((r) => r.methode !== 'GET' && r.url.endsWith(ende))

describe('Befund (QM02)', () => {
  const satz = (b = befund()) => (u: string, m: string) => (m !== 'GET' ? befund({ version: 4, status: 'Entschieden', offen: 0 }) : /\/befunde\/QB-2027-00001$/.test(u) ? b : [])

  it('„In Ordnung“ ist ein Klick, für alle offenen Stück', async () => {
    const rufe = server(satz())
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.click(await screen.findByRole('button', { name: 'In Ordnung' }))
    await screen.findByText('6 St: In Ordnung.')
    expect(geschickt(rufe, '/entscheide')[0]?.inhalt).toMatchObject({ version: 3, art: 'InOrdnung', menge: 6 })
  })

  it('Ausschuss sind zwei Klicks; der gemeldete Fehler steht als Grund vorn', async () => {
    const rufe = server(satz())
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.click(await screen.findByRole('button', { name: 'Ausschuss' }))
    const gruende = within(screen.getByRole('group', { name: 'Ausschuss: Grund antippen' })).getAllByRole('button')
    expect(gruende.map((g) => g.textContent)).toEqual(['Oberfläche beschädigt', 'Maß nicht eingehalten'])
    fireEvent.click(gruende[0]!)
    await screen.findByText('6 St: Ausschuss.')
    expect(geschickt(rufe, '/entscheide')[0]?.inhalt).toMatchObject({ art: 'Ausschuss', menge: 6, grund: 'OBERFLAECHE' })
  })

  it('mehr als offen geht nicht hinaus', async () => {
    const rufe = server(satz())
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.change(await screen.findByLabelText('Stück'), { target: { value: '7' } })
    fireEvent.click(screen.getByRole('button', { name: 'In Ordnung' }))
    expect(await screen.findByText('Von 1 bis 6 Stück.')).toBeTruthy()
    expect(geschickt(rufe, '/entscheide')).toEqual([])
  })

  it('ohne Antwort noch einmal gesendet: derselbe Schlüssel, also keine zweite Buchung', async () => {
    let tot = true
    const rufe = server((u, m) => { if (m === 'POST' && tot) { tot = false; throw new TypeError('Netz') } return satz()(u, m) })
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.click(await screen.findByRole('button', { name: 'In Ordnung' }))
    await screen.findByText('Keine Antwort vom Server.')
    fireEvent.click(screen.getByRole('button', { name: 'In Ordnung' }))
    await screen.findByText('6 St: In Ordnung.')
    const [eins, zwei] = geschickt(rufe, '/entscheide').map((r) => (r.inhalt as { schluessel: string }).schluessel)
    expect(eins).toBeTruthy()
    expect(zwei).toBe(eins)
  })

  it('Sonderfreigabe ohne das Recht wird beantragt, nicht erteilt; ohne Auflage nicht', async () => {
    const rufe = server(satz())
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.click(await screen.findByRole('button', { name: 'Sonderfreigabe' }))
    fireEvent.click(screen.getByRole('button', { name: 'Freigabe beantragen' }))
    expect(await screen.findByText(/Bitte schreiben, was abweicht/)).toBeTruthy()
    fireEvent.change(screen.getByLabelText(/Abweichung und Auflage/), { target: { value: 'Nur für Ersatzteile' } })
    fireEvent.click(screen.getByRole('button', { name: 'Freigabe beantragen' }))
    await screen.findByText('6 St: Sonderfreigabe ist beantragt.')
    expect(geschickt(rufe, '/entscheide').map((r) => r.inhalt)).toEqual([expect.objectContaining({ art: 'Sonderfreigabe', auflage: 'Nur für Ersatzteile' })])
  })

  it('Freigeben sieht nur, wer es darf; wer selbst beantragt hat, zieht höchstens zurück', async () => {
    const antrag = (darfErteilen: boolean) => befund({ status: 'Beantragt', offen: 0, entscheide: [entscheid({ darfErteilen })] })
    server(satz(antrag(true)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    await screen.findByText('4 St Sonderfreigabe')
    expect(screen.queryByRole('button', { name: 'Freigeben' })).toBeNull()
    cleanup()
    server(satz(antrag(true)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, [...MEISTER, ERTEILEN])
    expect(await screen.findByRole('button', { name: 'Freigeben' })).toBeTruthy()
    cleanup()
    server(satz(antrag(false)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, [...MEISTER, ERTEILEN])
    expect(await screen.findByRole('button', { name: 'Zurückziehen' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Freigeben' })).toBeNull()
  })

  it('offene Eingaben gehen vor dem Entscheid mit; der Entscheid trägt die neue Version', async () => {
    const rufe = server((u, m) => (m === 'PUT' ? befund({ version: 9, beschreibung: 'Kratzer' }) : satz()(u, m)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.change(await screen.findByLabelText('Beschreibung'), { target: { value: 'Kratzer' } })
    fireEvent.click(screen.getByRole('button', { name: 'In Ordnung' }))
    await screen.findByText('6 St: In Ordnung.')
    expect(rufe.filter((r) => r.methode !== 'GET').map((r) => [r.methode, (r.inhalt as { version: number }).version])).toEqual([['PUT', 3], ['POST', 9]])
  })

  it('nur Lesen und nur Anzeigen: keine Aktion', async () => {
    for (const [rechte, nurAnzeigen] of [[[SEHEN], undefined], [[...MEISTER, ERTEILEN, REKLAMATION], true]] as const) {
      server(satz(befund({ charge: 'CH-1' })))
      zeige(<BefundPage nummer="QB-2027-00001" nurAnzeigen={nurAnzeigen} onOpen={vi.fn()} />, [...rechte])
      await screen.findByText('Oberfläche beschädigt · Lagerbuchse · 50000001/A', { exact: false }).catch(() => screen.findByText(/Lagerbuchse/))
      for (const name of ['In Ordnung', 'Auftrag anhalten', 'Charge CH-1 sperren', 'Reklamieren']) expect(screen.queryByRole('button', { name }), name).toBeNull()
      cleanup()
    }
  })

  it('zurückgenommener Befund: Eine gesperrte Charge lässt sich noch freigeben, sonst nichts', async () => {
    const weg = { status: 'Zurueckgenommen', menge: 0, offen: 0, fertigungsauftrag: '4000001', charge: 'CH-1' } as const
    server(satz(befund({ ...weg, chargeGesperrt: true })))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    expect(await screen.findByRole('button', { name: 'Charge freigeben' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Auftrag anhalten' })).toBeNull()
    cleanup()
    server(satz(befund(weg)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    await screen.findByText('Zurückgenommen')
    expect(screen.queryByRole('button', { name: 'Charge CH-1 sperren' })).toBeNull()
  })

  it('Konflikt bietet „Neu laden“', async () => {
    server((u, m) => (m === 'POST' ? ablehnung(409, { title: 'Geändert', detail: 'Inzwischen von anderer Seite geändert.', aktuelleVersion: 4 }) : satz()(u, m)))
    zeige(<BefundPage nummer="QB-2027-00001" onOpen={vi.fn()} />, MEISTER)
    fireEvent.click(await screen.findByRole('button', { name: 'In Ordnung' }))
    expect(await screen.findByRole('button', { name: 'Neu laden' })).toBeTruthy()
  })
})

describe('Reklamation (QM02)', () => {
  const ALLES = [SEHEN, REKLAMATION, BERICHT, PARTNER, KOSTEN]
  const satz = (r = reklamation()) => (u: string, m: string) => (m !== 'GET' ? { ...r, version: r.version + 1 } : /\/reklamationen\/QR-2027-00001$/.test(u) ? r : [])

  it('Kosten und die andere Seite stehen nur da, wo das Recht ist', async () => {
    // Der Server lässt beides weg; die Seite zeigt dann auch keine leeren Felder dafür.
    server(satz(reklamation({ kostenEuro: undefined, partnername: undefined, partner: undefined, fremdreferenz: undefined, auftrag: undefined })))
    zeige(<ReklamationPage nummer="QR-2027-00001" onOpen={vi.fn()} />, [SEHEN, REKLAMATION])
    await screen.findByLabelText('Ursache')
    for (const label of ['Kosten', 'Reklamationsnummer des Kunden', 'Kundenauftrag']) expect(screen.queryByLabelText(label), label).toBeNull()
    expect(screen.queryByText(/€/)).toBeNull()
  })

  it('Sichern ohne Kostenrecht schickt keine Kosten', () => {
    expect(reklamationseingabe({ ...LEERE_REKLAMATION, ursache: 'x' }, false).eingabe).not.toHaveProperty('kostenEuro')
    expect(reklamationseingabe({ ...LEERE_REKLAMATION, kosten: '86,40' }, true).eingabe).toMatchObject({ kostenEuro: 86.4 })
    expect(Object.keys(reklamationseingabe({ ...LEERE_REKLAMATION, kosten: 'viel' }, true).fehler)).toEqual(['kostenEuro'])
  })

  it('Abschließen nennt, was fehlt; nicht berechtigt geht, sobald keine Maßnahme offen ist', async () => {
    const r = reklamation({ massnahmen: [], hindernisse: ['Die Ursache fehlt.', 'Es gibt noch keine Abstellmaßnahme.'] })
    const rufe = server(satz(r))
    zeige(<ReklamationPage nummer="QR-2027-00001" onOpen={vi.fn()} />, ALLES)
    fireEvent.click(await screen.findByRole('button', { name: /Abschließen/ }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Reklamation abschließen' }))
    expect(dialog.getByText('Die Ursache fehlt.')).toBeTruthy()
    fireEvent.change(dialog.getByLabelText(/^Antwort/), { target: { value: 'Ersatz kommt' } })
    expect(dialog.getByRole<HTMLButtonElement>('button', { name: 'Abschließen' }).disabled).toBe(true)
    fireEvent.click(dialog.getByRole('radio', { name: 'Nein' }))
    fireEvent.click(dialog.getByRole('button', { name: 'Abschließen' }))
    await screen.findByText('Die Reklamation ist abgeschlossen.')
    expect(geschickt(rufe, '/abschluss')[0]?.inhalt).toEqual({ version: 5, berechtigt: false, abschluss: 'Ersatz kommt' })
  })

  it('wer eine Maßnahme hat, meldet sie mit einem Klick erledigt, auch ohne das Recht zu bearbeiten', async () => {
    const rufe = server(satz(reklamation({ massnahmen: [massnahme({ mir: true }), massnahme({ nr: 2, text: 'Fremde' })] })))
    zeige(<ReklamationPage nummer="QR-2027-00001" onOpen={vi.fn()} />, [SEHEN])
    fireEvent.click(await screen.findByRole('button', { name: 'Maßnahme 1 erledigt' }))
    await screen.findByText('Maßnahme 1 ist erledigt.')
    expect(screen.queryByRole('button', { name: 'Maßnahme 2 erledigt' })).toBeNull()
    expect(geschickt(rufe, '/massnahmen/1/erledigt')).toHaveLength(1)
  })

  it('neue Maßnahme: die Frist schlägt den Tag der Wirksamkeitsprüfung vor', async () => {
    const rufe = server((u, m) => (u.endsWith('/personen') ? [{ id: 'p1', name: 'Demo Qualität' }] : satz()(u, m)))
    zeige(<ReklamationPage nummer="QR-2027-00001" onOpen={vi.fn()} />, ALLES)
    fireEvent.click(await screen.findByRole('button', { name: 'Maßnahme hinzufügen' }))
    fireEvent.change(screen.getByLabelText(/Was ist zu tun/), { target: { value: 'Spannmittel tauschen' } })
    fireEvent.change(screen.getByLabelText(/^Bis/, { selector: 'input' }), { target: { value: '2027-03-10' } })
    // 30 Tage nach dem 10. März ist der 9. April.
    expect(screen.getByLabelText<HTMLInputElement>('Wirkung prüfen ab').value).toBe('2027-04-09')
    fireEvent.click(within(screen.getByRole('form', { name: 'Maßnahme' })).getByRole('button', { name: 'Sichern' }))
    await screen.findByText('Maßnahme angelegt.')
    expect(geschickt(rufe, '/massnahmen')[0]?.inhalt).toEqual({ version: 5, art: 'Abstellen', text: 'Spannmittel tauschen', person: null, frist: '2027-03-10', pruefenAm: '2027-04-09' })
  })
})

describe('Erfassen (QM01)', () => {
  const auftrag = { nummer: '4000001', artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', arbeitsgaenge: [{ id: 'g1', nummer: '0010', bezeichnung: 'Drehen', gut: 20 }, { id: 'g2', nummer: '0020', bezeichnung: 'Fräsen', gut: 12 }] }
  const antwort = (u: string, m: string) => (m === 'POST' ? { nummer: 'QB-2027-00009', hinweis: null } : u.endsWith('/fehlerwahl') ? FEHLERWAHL : u.includes('/fertigungsauftraege/') ? auftrag : [])

  it('am Gerät: Karte, Grund, melden; danach ist die Seite wieder leer', async () => {
    const rufe = server(antwort)
    const auf = vi.fn()
    zeige(<QualitaetAnlegenPage onOpen={auf} />, [MELDEN])
    fireEvent.change(await screen.findByLabelText('Auftragskarte scannen oder Nummer tippen'), { target: { value: 'FA4000001-02' } })
    fireEvent.submit(document.getElementById('qm-code')!.closest('form')!)
    await screen.findByText('Lagerbuchse')
    expect(rufe.at(-1)?.url).toMatch(/\/fertigungsauftraege\/4000001$/)
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht eingehalten' }))
    fireEvent.click(screen.getByRole('button', { name: 'Melden' }))
    await screen.findByText('Befund QB-2027-00009 ist gemeldet.')
    expect(auf).not.toHaveBeenCalled()
    expect(geschickt(rufe, '/befunde')[0]?.inhalt).toEqual({ schluessel: expect.any(String) as string, fehlerart: 'MASS', fertigungsauftrag: '4000001' })
    expect(document.getElementById('qm-code')).toHaveProperty('value', '')
  })

  it('mit Stückzahl kommen die Teile am letzten Arbeitsgang mit guten Stück in Klärung', async () => {
    const rufe = server(antwort)
    const auf = vi.fn()
    zeige(<QualitaetAnlegenPage auftrag="4000001" onOpen={auf} />, MEISTER)
    await screen.findByText('Lagerbuchse')
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht eingehalten' }))
    fireEvent.change(screen.getByLabelText(/^Stück/), { target: { value: '3' } })
    fireEvent.click(screen.getByRole('button', { name: 'Melden' }))
    await waitFor(() => expect(auf).toHaveBeenCalledWith({ page: 'befund', nummer: 'QB-2027-00009' }))
    expect(geschickt(rufe, '/befunde')[0]?.inhalt).toMatchObject({ menge: 3, arbeitsgang: 'g2' })
  })

  it('ohne Grund geht nichts hinaus', async () => {
    const rufe = server(antwort)
    zeige(<QualitaetAnlegenPage onOpen={vi.fn()} />, [MELDEN])
    await screen.findByRole('button', { name: 'Entgraten' })
    fireEvent.click(screen.getByRole('button', { name: 'Melden' }))
    expect(await screen.findByText('Bitte antippen, was nicht in Ordnung ist.')).toBeTruthy()
    expect(geschickt(rufe, '/befunde')).toEqual([])
  })

  it('Reklamation des Kunden: nur wer Reklamationen führt, und nicht ohne Kunden', async () => {
    server(antwort)
    zeige(<QualitaetAnlegenPage onOpen={vi.fn()} />, [MELDEN])
    await screen.findByRole('button', { name: 'Melden' })
    expect(screen.queryByRole('radio', { name: 'Kunde beanstandet' })).toBeNull()
    cleanup()
    server(antwort)
    zeige(<QualitaetAnlegenPage onOpen={vi.fn()} />, [...MEISTER, REKLAMATION, PARTNER])
    fireEvent.click(await screen.findByRole('radio', { name: 'Kunde beanstandet' }))
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht eingehalten' }))
    fireEvent.click(screen.getByRole('button', { name: 'Reklamation anlegen' }))
    expect(await screen.findByText('Bitte den Kunden wählen.')).toBeTruthy()
  })
})

describe('Liste (QM05) und Einstellen (OQM1)', () => {
  const zeile = { nummer: 'QB-2027-00002', version: 1, herkunft: 'Intern', status: 'Offen', fehler: 'Oberfläche beschädigt', menge: 6, offen: 6, fertigungsauftrag: null, arbeitsgang: null, arbeitsplatz: null, artikel: '50000001', index: 'A', charge: null, gesperrt: true, reklamation: null, gemeldetAm: '2027-01-12T08:00:00Z' }
  const seite = { zeilen: [zeile], treffer: 1, gesamt: 4, seite: 1, groesse: 50, aehnlich: false, zahlen: { Offen: 1 } }

  it('beginnt mit dem, was zu entscheiden ist; ein Schalter genügt für den Rest', async () => {
    const rufe = server(() => seite)
    zeige(<QualitaetslistePage onOpen={vi.fn()} />, [SEHEN])
    expect((await screen.findByRole('link', { name: 'QB-2027-00002' })).getAttribute('href')).toBe('#/befunde/QB-2027-00002')
    expect(screen.getByRole('button', { name: /Zu entscheiden/ }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.queryByRole('link', { name: 'Erfassen' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Alle' }))
    await waitFor(() => expect(rufe.at(-1)?.url).toContain('zustand=Alle'))
  })

  it('Reklamationen ohne Rechte: keine Spalte für Kosten und Firma', async () => {
    server(() => ({ ...seite, zeilen: [{ nummer: 'QR-2027-00001', version: 1, richtung: 'Kunde', status: 'Offen', artikel: '50000001', index: 'A', fehler: 'Maß', eingang: '2027-01-12', frist: '2027-01-26', ueberfaellig: false, offeneMassnahmen: 1, berechtigt: null }] }))
    zeige(<QualitaetslistePage bereich="reklamationen" onOpen={vi.fn()} />, [SEHEN])
    await screen.findByRole('link', { name: 'QR-2027-00001' })
    expect(screen.queryByRole('columnheader', { name: 'Kosten' })).toBeNull()
    expect(screen.queryByRole('columnheader', { name: 'Von oder an' })).toBeNull()
  })

  it('Fehlerkatalog: sperren statt löschen, neuer Grund mit eigenem Schlüssel', async () => {
    const arten = [{ schluessel: 'MASS', art: 'Ausschuss', bezeichnung: 'Maß nicht eingehalten', gesperrt: false, mitBefund: true, abWerk: true, version: 0 }]
    const rufe = server((u) => (u.includes('/fehlerarten') ? arten : { version: 1, alleinFreigeben: false, fristTage: 14, wirksamkeitTage: 30 }))
    zeige(<QualitaetseinstellungPage />, [SEHEN, EINSTELLEN])
    fireEvent.click(await screen.findByRole('button', { name: 'Maß nicht eingehalten sperren' }))
    await screen.findByText('Der Grund ist gesperrt.')
    expect(rufe.at(-1)).toMatchObject({ methode: 'PUT', inhalt: { version: 0, art: 'Ausschuss', bezeichnung: 'Maß nicht eingehalten', gesperrt: true, mitBefund: true } })
    expect(screen.queryByRole('button', { name: /löschen/i })).toBeNull()
    fireEvent.change(screen.getByLabelText('Neuer Grund'), { target: { value: 'Späne in der Bohrung' } })
    fireEvent.click(screen.getByRole('button', { name: 'Hinzufügen' }))
    await screen.findByText('„Späne in der Bohrung“ steht jetzt zur Wahl.')
    expect(rufe.at(-1)?.url).toMatch(/\/fehlerarten\/E_SPAENE_IN_DER_BOHRUNG$/)
  })
})

describe('Eingaben', () => {
  it('Karte, Nummer und Stückzahl', () => {
    expect(['FA4000001-02', 'fa4000001', ' 4000001 ', '4000001/3', 'QB-1'].map(auftragsnummer)).toEqual(['4000001', '4000001', '4000001', '4000001', 'QB-1'])
    expect(['12', '1.200', '0', '-3', '2,5', 'x', ''].map(stueckzahl)).toEqual([12, 1200, null, null, null, null, null])
  })
  it('Schlüssel neuer Gründe bleiben eindeutig und höchstens 40 Zeichen lang', () => {
    expect(fehlerschluessel('Maß', [{ schluessel: 'E_MASS' }])).toBe('E_MASS_2')
    expect(fehlerschluessel('ä'.repeat(80), []).length).toBeLessThanOrEqual(40)
  })
})
