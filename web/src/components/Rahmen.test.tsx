// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, renderHook, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { mitFehlerfokus, startfeld, useStartfokus } from '../lib/fokus'
import { bestaetige, frageText, verwirfRueckfrage } from '../lib/rueckfrage'
import { meldeNachWechsel, schliesseSeitenmeldung, seiteGewechselt, useSeitenmeldung } from '../lib/seitenmeldung'
import { mitRechten } from '../testdaten/ich'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from './Liste'
import { Pfadanzeige } from './Pfadanzeige'
import { RueckfrageDialog } from './RueckfrageDialog'

beforeAll(() => {
  // jsdom öffnet Dialoge nicht modal.
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => {
  act(() => verwirfRueckfrage())
  cleanup()
  document.body.innerHTML = ''
})

describe('Rückfrage im eigenen Dialog', () => {
  /** Rückfrage stellen und die offene Antwort zurückgeben (in einem Objekt, sonst wartet act darauf). */
  const stelle = <T,>(f: () => Promise<T>) => {
    const offen: { antwort?: Promise<T> } = {}
    act(() => { offen.antwort = f() })
    return offen as { antwort: Promise<T> }
  }

  it('Fokus auf Abbrechen, Löschen bestätigt', async () => {
    render(<RueckfrageDialog />)
    const f = stelle(() => bestaetige({ titel: 'Artikel 1 löschen?', text: 'Endgültig.', aktion: 'Löschen' }))
    const dialog = screen.getByRole('alertdialog', { name: 'Artikel 1 löschen?' })
    expect(document.activeElement?.textContent).toBe('Abbrechen')
    fireEvent.click(screen.getByRole('button', { name: 'Löschen' }))
    expect(await f.antwort).toBe(true)
    expect(dialog.isConnected).toBe(false)
  })

  it('Abbrechen, Esc und Seitenwechsel sind nein; Tasten erreichen die Seite nicht', async () => {
    const seite = vi.fn()
    window.addEventListener('keydown', seite)
    render(<RueckfrageDialog />)
    const a = stelle(() => bestaetige({ titel: 'A?', aktion: 'Ja' }))
    fireEvent.keyDown(screen.getByRole('alertdialog'), { key: 'Escape' })
    fireEvent(screen.getByRole('alertdialog'), new Event('cancel', { cancelable: true }))
    expect(await a.antwort).toBe(false)
    expect(seite).not.toHaveBeenCalled()
    window.removeEventListener('keydown', seite)
    const b = stelle(() => bestaetige({ titel: 'B?', aktion: 'Ja' }))
    act(() => verwirfRueckfrage())
    expect(await b.antwort).toBe(false)
  })

  it('Text ist Pflicht und wird getrimmt', async () => {
    render(<RueckfrageDialog />)
    const f = stelle(() => frageText({ titel: 'Index B sperren?', aktion: 'Sperren', feld: 'Sperrgrund' }))
    const feld = screen.getByRole('textbox', { name: /Sperrgrund/ })
    expect(document.activeElement).toBe(feld)
    fireEvent.click(screen.getByRole('button', { name: 'Sperren' }))
    expect(screen.getByRole('alert').textContent).toBe('Sperrgrund fehlt.')
    expect(feld.getAttribute('aria-invalid')).toBe('true')
    fireEvent.change(feld, { target: { value: '  neuer Stand ' } })
    fireEvent.submit(feld)
    expect(await f.antwort).toBe('neuer Stand')
  })
})

describe('Pfadanzeige', () => {
  it('nav mit Namen, aktuelle Seite markiert, Startseite als Link', () => {
    render(mitRechten([], <Pfadanzeige route={{ page: 'artikel', nummer: '30000001' }} />))
    const nav = screen.getByRole('navigation', { name: 'Pfad' })
    expect(screen.getByRole('link', { name: 'Startseite' }).getAttribute('href')).toBe('#/')
    expect(nav.querySelector('[aria-current="page"]')?.textContent).toBe('30000001')
  })
})

describe('Listenrahmen', () => {
  it('Enter im Suchfeld öffnet nur bei genau einem Treffer und mit Eingabe', () => {
    const onOeffne = vi.fn()
    const suchfeld = (value: string, treffer: string[]) => <Suchfeld id="s" value={value} onChange={vi.fn()} placeholder="" treffer={treffer} onOeffne={onOeffne} />
    const { rerender } = render(suchfeld('x', ['a', 'b']))
    const enter = () => fireEvent.keyDown(screen.getByLabelText('Suche'), { key: 'Enter' })
    enter()
    rerender(suchfeld('', ['a']))
    enter()
    expect(onOeffne).not.toHaveBeenCalled()
    rerender(suchfeld('x', ['a']))
    enter()
    expect(onOeffne).toHaveBeenCalledExactlyOnceWith('a')
  })

  it('Enter vor der Antwort des Servers gilt für das Ergebnis, nie für die alten Zeilen; Weitertippen hebt es auf', () => {
    const onOeffne = vi.fn()
    const suchfeld = (value: string, treffer: string[], aktuell: boolean) => <Suchfeld id="s" value={value} onChange={vi.fn()} placeholder="" treffer={treffer} aktuell={aktuell} onOeffne={onOeffne} />
    const { rerender } = render(suchfeld('neu', ['alt'], false))
    const feld = () => screen.getByLabelText('Suche')
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(onOeffne).not.toHaveBeenCalled()
    rerender(suchfeld('neu', ['neu'], true))
    expect(onOeffne).toHaveBeenCalledExactlyOnceWith('neu')
    rerender(suchfeld('neu', ['neu'], false))
    fireEvent.keyDown(feld(), { key: 'Enter' })
    fireEvent.change(feld(), { target: { value: 'neuer' } })
    rerender(suchfeld('neuer', ['neuer'], true))
    expect(onOeffne).toHaveBeenCalledOnce()
  })

  it('Spaltenkopf sortiert auf- und absteigend und sagt es an', () => {
    const onSortiere = vi.fn()
    const kopf = (sortierung: string) => <table><thead><tr><Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={onSortiere}>Artikel</Sortierkopf></tr></thead></table>
    const { rerender } = render(kopf('bezeichnung'))
    const th = () => screen.getByRole('columnheader', { name: 'Artikel' })
    expect(th().getAttribute('aria-sort')).toBeNull()
    for (const [vorher, nachher, richtung] of [['bezeichnung', 'nummer', null], ['nummer', '-nummer', 'ascending'], ['-nummer', 'nummer', 'descending']] as const) {
      rerender(kopf(vorher))
      expect(th().getAttribute('aria-sort')).toBe(richtung)
      fireEvent.click(screen.getByRole('button', { name: 'Artikel' }))
      expect(onSortiere).toHaveBeenLastCalledWith(nachher)
    }
  })

  it('Seitenwahl nur bei mehreren Seiten, mit Zeilenbereich; Alt+Bild blättert, am Rand geschieht nichts', () => {
    const onSeite = vi.fn()
    const liste = (seite: number, treffer: number) => ({ zeilen: Array.from({ length: Math.min(100, treffer - (seite - 1) * 100) }), treffer, gesamt: treffer, seite, groesse: 100 })
    const { rerender } = render(<Seitenwahl liste={liste(1, 100)} onSeite={onSeite} />)
    expect(screen.queryByRole('navigation', { name: 'Seiten' })).toBeNull()
    rerender(<Seitenwahl liste={liste(3, 50_026)} onSeite={onSeite} />)
    expect(screen.getByRole('status').textContent).toBe('Seite 3 von 501 · Zeile 201 bis 300')
    fireEvent.click(screen.getByRole('button', { name: 'Letzte' }))
    fireEvent.keyDown(window, { key: 'PageDown', altKey: true })
    fireEvent.keyDown(window, { key: 'PageUp', altKey: true })
    fireEvent.keyDown(window, { key: 'PageDown' })
    expect(onSeite.mock.calls).toEqual([[501], [4], [2]])
    rerender(<Seitenwahl liste={liste(501, 50_026)} onSeite={onSeite} />)
    expect(screen.getByRole('status').textContent).toBe('Seite 501 von 501 · Zeile 50.001 bis 50.026')
    fireEvent.click(screen.getByRole('button', { name: 'Weiter' }))
    fireEvent.keyDown(window, { key: 'PageDown', altKey: true })
    expect(onSeite).toHaveBeenCalledTimes(3)
    expect(screen.getByRole('button', { name: 'Weiter' }).getAttribute('aria-disabled')).toBe('true')
  })

  it('Trefferzahl und Filter zurücksetzen', () => {
    const zurueck = vi.fn()
    render(
      <>
        <Trefferzahl sichtbar={1} gesamt={16} mehrzahl="Artikeln" einzahl="Artikel" />
        <Trefferzahl sichtbar={1} gesamt={1} mehrzahl="Artikeln" einzahl="Artikel" zusatz="2 gesperrte ausgeblendet" />
        <table><tbody><KeineTreffer spalten={3} leer={false} leerText="leer" text="Nichts passt." onZuruecksetzen={zurueck} /></tbody></table>
      </>,
    )
    expect(screen.getByText('1 von 16 Artikeln')).toBeTruthy()
    expect(screen.getByText('1 von 1 Artikel · 2 gesperrte ausgeblendet')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Filter zurücksetzen' }))
    expect(zurueck).toHaveBeenCalled()
  })
})

describe('Fokus', () => {
  const seite = (html: string): HTMLElement => {
    document.body.innerHTML = `<main>${html}</main>`
    return document.querySelector('main') ?? document.body
  }

  it('Suchfeld vor allem anderen, sonst das erste freie Feld im Formular', () => {
    expect(startfeld(seite('<form><input id="a"></form><div role="search"><input id="s"></div>'))?.id).toBe('s')
    expect(startfeld(seite('<input id="x"><form><input id="r" readonly><input type="checkbox" id="c"><input id="b"></form>'))?.id).toBe('b')
    expect(startfeld(seite('<form><fieldset disabled><input id="b"></fieldset></form>'))).toBeNull()
  })

  it('wartet, bis das Formular geladen ist, und stört den Benutzer nicht', async () => {
    const main = seite('<form><fieldset disabled><input id="b"></fieldset></form><button id="anderes">x</button>')
    const h = renderHook(({ s }) => useStartfokus(s, true), { initialProps: { s: '#/a' } })
    expect(document.activeElement).toBe(document.body)
    main.querySelector('fieldset')?.removeAttribute('disabled')
    await waitFor(() => expect(document.activeElement?.id).toBe('b'))
    // Neue Seite, aber der Benutzer ist schon woanders.
    document.getElementById('anderes')?.focus()
    h.rerender({ s: '#/b' })
    expect(document.activeElement?.id).toBe('anderes')
  })

  it('nach einem Fehler ins erste fehlerhafte Feld, sobald die Markierung steht', () => {
    seite('<input id="gut"><input id="r" readonly aria-invalid="true"><input id="f1"><input id="f2">')
    mitFehlerfokus(() => ['f1', 'f2'].forEach((id) => document.getElementById(id)?.setAttribute('aria-invalid', 'true')))
    expect(document.activeElement?.id).toBe('f1')
  })
})

describe('Erfolgsmeldung über den Seitenwechsel', () => {
  it('steht auf der Zielseite und verschwindet beim nächsten Wechsel', () => {
    const { result } = renderHook(() => useSeitenmeldung())
    act(() => meldeNachWechsel('Artikel 1 gelöscht.'))
    act(() => seiteGewechselt())
    expect(result.current?.titel).toBe('Artikel 1 gelöscht.')
    act(() => seiteGewechselt())
    expect(result.current).toBeNull()
    act(() => { meldeNachWechsel('x'); schliesseSeitenmeldung() })
    expect(result.current).toBeNull()
  })
})
