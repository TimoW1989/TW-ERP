// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { leereAgZeile, leererFremdarbeitsgang, stammAus, waehleArbeitsplatz, type AgZeile, type Feldfehler } from '../../lib/kalkulationFormular'
import { RueckfrageDialog } from '../RueckfrageDialog'
import { Arbeitsgaenge } from './Arbeitsgaenge'

// jsdom kennt showModal nicht.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true }
HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false }
afterEach(cleanup)

const auswahl = [
  { nummer: '3101', bezeichnung: 'Laser', gruppe: 'BLE', technologien: [{ kennung: 'lasern', bezeichnung: 'Lasern' }], maschinenstundensatzEuro: 110, lohnstundensatzEuro: 35, energieGetrennt: false, gesperrt: false },
  { nummer: '3201', bezeichnung: 'Kanten', gruppe: 'BLE', technologien: [{ kennung: 'kanten', bezeichnung: 'Kanten' }], maschinenstundensatzEuro: 58, lohnstundensatzEuro: 37, energieGetrennt: false, gesperrt: false },
]
const stamm = stammAus(auswahl)
const zeile = (nr: string, platz: string, mehr: Partial<AgZeile> = {}): AgZeile => ({ ...waehleArbeitsplatz(leereAgZeile(nr), platz, stamm), te: '1', ...mehr })

function Tabelle({ start, details = true, nurLesen = false, feldfehler = {}, onDetail = vi.fn() }: { start: AgZeile[]; details?: boolean; nurLesen?: boolean; feldfehler?: Feldfehler; onDetail?: (key: number) => void }) {
  const [zeilen, setZeilen] = useState(start)
  return (
    <form>
      <fieldset disabled={nurLesen}>
        <Arbeitsgaenge zeilen={zeilen} aendern={(f) => setZeilen((z) => f([...z]))} stamm={stamm} auswahl={auswahl} ergebnis={null} feldfehler={feldfehler} details={details} nurLesen={nurLesen} tasten onZeile={vi.fn()} onDetail={onDetail} />
      </fieldset>
      <RueckfrageDialog />
    </form>
  )
}
const feld = (name: string) => screen.getByLabelText(name)
const taste = (key: string, mehr: object = {}) => fireEvent.keyDown(document.activeElement ?? document.body, { key, bubbles: true, ...mehr })
const nummern = () => screen.getAllByLabelText(/^AG-Nummer Zeile/).map((e) => (e as HTMLInputElement).value)

describe('Arbeitsgänge: Tastatur', () => {
  it('Enter und Pfeile bleiben in der Spalte, markieren den Wert; am Ende führt Enter zum Knopf', () => {
    render(<Tabelle start={[zeile('0010', '3101'), zeile('0020', '3201'), zeile('0030', '3201')]} />)
    feld('Stückzeit 0010').focus()
    taste('Enter')
    expect(document.activeElement).toBe(feld('Stückzeit 0020'))
    const f = document.activeElement as HTMLInputElement
    expect([f.selectionStart, f.selectionEnd]).toEqual([0, 1])
    taste('ArrowDown')
    expect(document.activeElement).toBe(feld('Stückzeit 0030'))
    taste('ArrowDown')
    expect(document.activeElement).toBe(feld('Stückzeit 0030'))
    taste('ArrowUp')
    expect(document.activeElement).toBe(feld('Stückzeit 0020'))
    taste('Enter')
    taste('Enter')
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Arbeitsgang hinzufügen' }))
  })

  it('Fremdarbeitsgang: Preis springt für die Zeiten ein', () => {
    render(<Tabelle start={[zeile('0010', '3101'), leererFremdarbeitsgang('0020'), zeile('0030', '3201')]} />)
    feld('Rüstzeit 0010').focus()
    taste('Enter')
    expect(document.activeElement).toBe(feld('Preis 0020 je Stk'))
    feld('Lohnsatz 0010').focus()
    taste('ArrowDown')
    expect(document.activeElement).toBe(feld('Mindestpreis 0020'))
  })

  it('Einfg: hinter der Zeile mit Fokus, sonst am Ende; Fokus auf dem Arbeitsplatz', () => {
    render(<Tabelle start={[zeile('0010', '3101'), zeile('0020', '3201')]} />)
    feld('Stückzeit 0010').focus()
    taste('Insert')
    expect(nummern()).toEqual(['0010', '0015', '0020'])
    expect(document.activeElement).toBe(feld('Arbeitsplatz 0015'))
    ;(document.activeElement as HTMLElement).blur()
    taste('Insert')
    expect(nummern()).toEqual(['0010', '0015', '0020', '0030'])
    expect(document.activeElement).toBe(feld('Arbeitsplatz 0030'))
    // Umschalt+Einfg fügt aus der Zwischenablage ein, Strg+Einfg kopiert.
    taste('Insert', { shiftKey: true })
    taste('Insert', { ctrlKey: true })
    expect(nummern()).toHaveLength(4)
  })

  it('Entf löscht keine Zeile; Strg+Entf fragt, eine leere Zeile geht ohne Rückfrage', async () => {
    render(<Tabelle start={[zeile('0010', '3101'), zeile('0020', '3201')]} />)
    feld('Stückzeit 0010').focus()
    taste('Delete')
    expect(nummern()).toHaveLength(2)
    taste('Delete', { ctrlKey: true })
    const frage = screen.getByRole('alertdialog', { name: 'Arbeitsgang 0010 entfernen?' })
    expect(nummern()).toHaveLength(2)
    fireEvent.click(within(frage).getByRole('button', { name: 'Entfernen' }))
    await vi.waitFor(() => expect(nummern()).toEqual(['0020']))
    expect(document.activeElement).toBe(feld('Stückzeit 0020'))
    taste('Insert')
    taste('Delete', { ctrlKey: true })
    expect(screen.queryByRole('alertdialog')).toBeNull()
    expect(nummern()).toEqual(['0020'])
  })

  it('F2 führt in die Nebenwerte und zurück in die Spalte', () => {
    render(<Tabelle start={[zeile('0010', '3101')]} />)
    expect(screen.queryByLabelText('Bedienanteil 0010')).toBeNull()
    feld('Stückzeit 0010').focus()
    taste('F2')
    expect(screen.getByRole('button', { name: 'Nebenwerte 0010' }).getAttribute('aria-expanded')).toBe('true')
    expect(document.activeElement).toBe(feld('Bedienanteil 0010'))
    taste('F2')
    expect(screen.queryByLabelText('Bedienanteil 0010')).toBeNull()
    expect(document.activeElement).toBe(feld('Stückzeit 0010'))
  })
})

describe('Arbeitsgänge: Nebenwerte und Rechte', () => {
  it('abweichende Werte klappen auf und bleiben zugeklappt als Text stehen', () => {
    render(<Tabelle start={[zeile('0010', '3101'), zeile('0020', '3201', { bed: '0,5' })]} />)
    expect(screen.queryByLabelText('Bedienanteil 0010')).toBeNull()
    expect((feld('Bedienanteil 0020') as HTMLInputElement).value).toBe('0,5')
    // Zurück auf den Standard: die Zeile bleibt offen, solange man darin arbeitet.
    feld('Bedienanteil 0020').focus()
    fireEvent.change(feld('Bedienanteil 0020'), { target: { value: '1' } })
    expect(feld('Bedienanteil 0020')).toBeTruthy()
    fireEvent.change(feld('Bedienanteil 0020'), { target: { value: '0,25' } })
    fireEvent.click(screen.getByRole('button', { name: 'Nebenwerte 0020' }))
    expect(screen.queryByLabelText('Bedienanteil 0020')).toBeNull()
    expect(screen.getByText('Bedienanteil 0,25')).toBeTruthy()
  })

  it('ein Fehler in den Nebenwerten klappt die Zeile auf', () => {
    const z = zeile('0010', '3101')
    render(<Tabelle start={[z]} feldfehler={{ [`ag-${z.key}-verbrauch`]: 'keine Zahl' }} />)
    expect(feld('Verbrauch je Stück 0010').getAttribute('aria-invalid')).toBe('true')
  })

  it('ohne Recht auf Kosten fehlen die Spalten ganz; Fremdbezug zeigt Lieferzeit, keinen Preis', () => {
    const fremd = leererFremdarbeitsgang('0020')
    render(<Tabelle start={[zeile('0010', '3101'), { ...fremd, fremd: { ...fremd.fremd!, lieferzeit: '5' } }]} details={false} nurLesen />)
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Nebenwerte', 'AG', 'Arbeitsplatz', 'Arbeitsgang', 'tr min', 'te min', 'Zeit ist'])
    expect((feld('Lieferzeit 0020') as HTMLInputElement).value).toBe('5')
    expect(screen.queryByLabelText(/^(Preis|Mindestpreis|Transport)/)).toBeNull()
    expect(screen.queryByRole('button', { name: 'Nebenwerte 0010' })).toBeNull()
  })

  it('nur lesen: Aufklappen und Detail gehen trotz gesperrtem Formular, auch mit der Tastatur', () => {
    const onDetail = vi.fn()
    render(<Tabelle start={[zeile('0010', '3101', { detail: { kopf: {}, aufspannungen: [] } as never })]} nurLesen onDetail={onDetail} />)
    fireEvent.keyDown(screen.getByRole('button', { name: 'Nebenwerte 0010' }), { key: 'Enter' })
    expect((feld('Bedienanteil 0010') as HTMLInputElement).matches(':disabled')).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: /Detail\s*Arbeitsgang 0010/ }))
    expect(onDetail).toHaveBeenCalledOnce()
    taste('Insert')
    expect(nummern()).toHaveLength(1)
  })

  it('Bezeichnung nimmt keine Zeilenumbrüche an', () => {
    render(<Tabelle start={[zeile('0010', '3101')]} />)
    fireEvent.change(feld('Bezeichnung 0010'), { target: { value: 'Fräsen\r\n  2. Seite' } })
    expect((feld('Bezeichnung 0010') as HTMLTextAreaElement).value).toBe('Fräsen 2. Seite')
  })
})
