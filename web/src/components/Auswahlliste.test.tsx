// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useEffect, useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Auswahlliste, filtereEintraege, gruppiere, naechsterEintrag, type Auswahleintrag, type Auswahltreffer } from './Auswahlliste'
import { Field, fieldAria } from './Field'
import { klappenlage } from './Klappe'
import { Menueknopf } from './Menueknopf'

afterEach(() => cleanup())

const PLAETZE: Auswahleintrag[] = [
  { wert: '2101', text: '2101', zellen: ['2101', 'Drehen CNC', 'Zerspanung', '123,00'] },
  { wert: '2201', text: '2201', zellen: ['2201', 'Fräsen 5-Achs', 'Zerspanung', '138,00'] },
  { wert: '3101', text: '3101', zellen: ['3101', 'Laser 3030', 'Blech', '145,00'] },
]
const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Gruppe' }, { kopf: 'Satz €/h', ende: true }]
const FORMEN: Auswahleintrag[] = [{ wert: 'P', text: 'Platte' }, { wert: 'B', text: 'Blech', gesperrt: true }, { wert: 'R', text: 'Rohr' }]

/** Feld mit eigenem Zustand wie in einer Seite; `aussen` sieht jede Änderung, `taste` jede durchgereichte Taste. */
function Feld({ start = '', aussen, taste, ...rest }: { start?: string; aussen?: (w: string) => void; taste?: (k: string) => void } & Partial<Parameters<typeof Auswahlliste>[0]>) {
  const [wert, setWert] = useState(start)
  return (
    <div onKeyDown={(e) => taste?.(e.key)}>
      <Auswahlliste aria-label="Feld" eintraege={PLAETZE} {...rest} value={wert} onChange={(e) => { setWert(e.target.value); aussen?.(e.target.value) }} />
    </div>
  )
}
const feld = () => screen.getByRole('combobox', { name: 'Feld' })
const optionen = () => screen.queryAllByRole('option').map((o) => o.getAttribute('data-wert'))
const aktiv = () => document.getElementById(feld().getAttribute('aria-activedescendant') ?? '')?.getAttribute('data-wert') ?? null

describe('Auswahlliste mit Suche am Server', () => {
  /** Server, der erst auf Zuruf antwortet: `antworte` löst die jüngste Suche auf. */
  const server = () => {
    const fragen: { suche: string; signal: AbortSignal; antworte: (werte: string[], treffer?: number) => Promise<void> }[] = []
    const lade = (suche: string, signal: AbortSignal) => new Promise<Auswahltreffer>((ok) => {
      fragen.push({ suche, signal, antworte: (werte, treffer = werte.length) => act(async () => { ok({ eintraege: werte.map((w) => ({ wert: w, text: w, zellen: [w, `Artikel ${w}`] })), treffer }); await Promise.resolve() }) })
    })
    return { fragen, lade }
  }
  const warte = () => act(() => vi.advanceTimersByTimeAsync(250))
  const SP = [{ kopf: 'Nr.' }, { kopf: 'Bezeichnung' }]

  beforeEach(() => { vi.useFakeTimers() })
  afterEach(() => { vi.useRealTimers() })

  it('fragt erst beim Öffnen, sucht nach der Tipppause, zeigt die ersten Treffer und die Gesamtzahl', async () => {
    const { fragen, lade } = server()
    render(<Feld freitext lade={lade} spalten={SP} keineTreffer="Nichts." />)
    await warte()
    expect(fragen).toHaveLength(0)
    fireEvent.click(feld())
    await warte()
    expect(screen.getByRole('status').textContent).toBe('wird gesucht …')
    await fragen[0]?.antworte(['100', '101'], 5000)
    expect(optionen()).toEqual(['100', '101'])
    expect(aktiv()).toBeNull()
    expect(screen.getByRole('status').textContent).toBe('2 von 5.000, weiter tippen grenzt ein')
    fireEvent.change(feld(), { target: { value: 'pl' } })
    fireEvent.change(feld(), { target: { value: 'platte 20' } })
    await warte()
    expect(fragen.map((f) => f.suche)).toEqual(['', 'platte 20'])
    await fragen[1]?.antworte(['200'])
    expect(aktiv()).toBe('200')
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(feld()).toHaveProperty('value', '200')
  })

  it('Enter vor der Antwort übernimmt den ersten neuen Treffer, eine überholte Antwort zählt nicht', async () => {
    const { fragen, lade } = server()
    const onUebernommen = vi.fn()
    render(<Feld freitext lade={lade} spalten={SP} onUebernommen={onUebernommen} />)
    fireEvent.change(feld(), { target: { value: 'a' } })
    await warte()
    fireEvent.change(feld(), { target: { value: 'ab' } })
    expect(fragen[0]?.signal.aborted).toBe(true)
    await fragen[0]?.antworte(['falsch'])
    expect(optionen()).toEqual([])
    fireEvent.keyDown(feld(), { key: 'Enter' })
    await warte()
    await fragen[1]?.antworte(['300', '301'])
    expect(feld()).toHaveProperty('value', '300')
    expect(onUebernommen).toHaveBeenCalledExactlyOnceWith('300')
    // Tab übernimmt nur ins Feld.
    fireEvent.change(feld(), { target: { value: '30' } })
    await warte()
    await fragen[2]?.antworte(['301'])
    fireEvent.keyDown(feld(), { key: 'Tab' })
    expect(feld()).toHaveProperty('value', '301')
    expect(onUebernommen).toHaveBeenCalledOnce()
  })

  it('kein Treffer oder keine Antwort: der Text bleibt stehen', async () => {
    const onUebernommen = vi.fn()
    render(<Feld freitext lade={() => Promise.reject(new Error('403'))} keineTreffer="Nichts." onUebernommen={onUebernommen} />)
    fireEvent.change(feld(), { target: { value: 'x9' } })
    await warte()
    expect(screen.getByRole('status').textContent).toBe('Nichts.')
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(feld()).toHaveProperty('value', 'x9')
    expect(onUebernommen).toHaveBeenCalledWith('x9')
  })
})

describe('Suche am Server, langsamer als die Hand', () => {
  const STAMM: Auswahleintrag[] = [['100001', 'Muster Nord'], ['100002', 'Muster Süd'], ['100011', 'Beispiel'], ['100012', 'Beispiel']].map(([wert = '', name = '']) => ({ wert, text: wert, zellen: [wert, name] }))
  /** Antwortet nach `ms` und hört wie fetch auf den Abbruch. */
  const nach = (ms: number) => (suche: string, signal: AbortSignal) => new Promise<Auswahltreffer>((ok, nein) => {
    const t = setTimeout(() => { const e = filtereEintraege(STAMM, suche); ok({ eintraege: e, treffer: e.length }) }, ms)
    signal.addEventListener('abort', () => { clearTimeout(t); nein(new Error('abgebrochen')) })
  })
  const text = () => (feld() as HTMLInputElement).value
  const vergehe = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms))
  beforeEach(() => { vi.useFakeTimers() })
  afterEach(() => { vi.useRealTimers() })

  const faelle = [
    ['Tab', 'muster süd', '100002'], ['Tab', 'süd', '100002'], ['Tab', '100001', '100001'], ['Klick daneben', 'Muster Süd', '100002'],
    // Mehrdeutig oder ungesehen nur ein Teil: nichts raten.
    ['Tab', 'muster', 'muster'], ['Tab', 'Beispiel', 'Beispiel'], ['Klick daneben', 'süd', 'süd'], ['Tab', 'gibt es nicht', 'gibt es nicht'],
  ] as const
  it.each([50, 300, 1000].flatMap((ms) => faelle.map((f) => [ms, ...f] as const)))('nach %i ms, verlassen mit %s: „%s“ wird „%s“', async (ms, wie, eingabe, erwartet) => {
    const onSucht = vi.fn()
    const onGefunden = vi.fn()
    render(<Feld freitext lade={nach(ms)} onSucht={onSucht} onGefunden={onGefunden} />)
    act(() => feld().focus())
    fireEvent.change(feld(), { target: { value: eingabe } })
    if (wie === 'Tab') fireEvent.keyDown(feld(), { key: 'Tab' })
    else fireEvent.pointerDown(document.body)
    fireEvent.blur(feld())
    expect(text()).toBe(eingabe)
    expect(onSucht.mock.calls).toEqual([[true]])
    await vergehe(ms + 400)
    expect(text()).toBe(erwartet)
    expect(onSucht.mock.calls).toEqual([[true], [false]])
    expect(onGefunden.mock.calls).toEqual(eingabe === '100001' ? [['100001']] : [])
  })

  it('wer inzwischen neu tippt oder das Feld anders belegt bekommt, behält das Neue', async () => {
    const aussen = vi.fn()
    const liste = (value: string) => <Auswahlliste freitext aria-label="Feld" lade={LANGSAM} value={value} onChange={aussen} />
    const LANGSAM = nach(300)
    const { rerender } = render(liste(''))
    fireEvent.change(feld(), { target: { value: 'süd' } })
    rerender(liste('süd'))
    fireEvent.keyDown(feld(), { key: 'Tab' })
    rerender(liste('100011'))
    await vergehe(1000)
    expect(aussen.mock.calls).toEqual([['süd']].map(([value]) => [{ target: { value } }]))
  })

  it.each(['Strg+S', 'Knopf', 'Absenden'])('%s wartet auf die Antwort und sichert dann genau einmal mit der Nummer', async (wie) => {
    const gesichert = vi.fn()
    function Seite() {
      const [wert, setWert] = useState('')
      useEffect(() => {
        const taste = (e: KeyboardEvent) => { if (e.ctrlKey && e.key === 's') gesichert(wert) }
        window.addEventListener('keydown', taste)
        return () => window.removeEventListener('keydown', taste)
      })
      return (
        <form onSubmit={(e) => { e.preventDefault(); gesichert(wert) }}>
          <Auswahlliste freitext aria-label="Feld" lade={LANGSAM} value={wert} onChange={(e) => setWert(e.target.value)} />
          <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => gesichert(wert)}>Sichern</button>
        </form>
      )
    }
    const LANGSAM = nach(600)
    render(<Seite />)
    act(() => feld().focus())
    fireEvent.change(feld(), { target: { value: 'Muster Süd' } })
    const loese = () => {
      if (wie === 'Strg+S') fireEvent.keyDown(feld(), { key: 's', ctrlKey: true })
      else if (wie === 'Knopf') fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
      else fireEvent.submit(document.querySelector('form') as HTMLFormElement)
    }
    loese()
    loese()
    await vergehe(500)
    expect(gesichert).not.toHaveBeenCalled()
    await vergehe(500)
    await vergehe(1)
    expect(gesichert.mock.calls).toEqual([['100002']])
  })

  it('antwortet niemand, geht das Sichern nach fünf Sekunden mit dem Text weiter', async () => {
    const klick = vi.fn()
    const STUMM = () => new Promise<Auswahltreffer>(() => undefined)
    render(<><Feld freitext lade={STUMM} /><button type="button" className="tw-btn tw-btn-emphasized" onClick={klick}>Sichern</button></>)
    fireEvent.change(feld(), { target: { value: 'Muster' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    await vergehe(4900)
    expect(klick).not.toHaveBeenCalled()
    await vergehe(200)
    await vergehe(1)
    expect(klick).toHaveBeenCalledOnce()
    expect(text()).toBe('Muster')
  })
})

describe('Auswahlliste mit Filter', () => {
  it('öffnet per Klick mit Spaltenköpfen, tippen filtert mit der gemeinsamen Suchlogik, Enter übernimmt', () => {
    const aussen = vi.fn()
    render(<Feld filter spalten={SPALTEN} aussen={aussen} />)
    expect(feld().getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(feld())
    expect(feld().getAttribute('aria-expanded')).toBe('true')
    expect(optionen()).toEqual(['2101', '2201', '3101'])
    expect(screen.getByText('Satz €/h')).toBeTruthy()
    // Mehrere Wörter in verschiedenen Spalten, Groß-/Kleinschreibung egal.
    fireEvent.change(feld(), { target: { value: 'zerspanung FRÄS' } })
    expect(optionen()).toEqual(['2201'])
    expect(aussen).not.toHaveBeenCalled()
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(aussen).toHaveBeenCalledWith('2201')
    expect(feld()).toHaveProperty('value', '2201')
    expect(optionen()).toEqual([])
  })

  it('Pfeile, Pos1 und Ende bewegen, gesperrte Einträge werden übersprungen', () => {
    render(<Feld filter eintraege={FORMEN} start="P" />)
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: 'Home' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'End' })
    expect(aktiv()).toBe('R')
    fireEvent.click(screen.getByRole('option', { name: 'Blech' }))
    expect(feld()).toHaveProperty('value', 'Platte')
  })

  it('Esc schließt nur die Liste und stellt die Auswahl wieder her; erst das nächste Esc geht an die Seite', () => {
    const taste = vi.fn()
    render(<Feld filter eintraege={FORMEN} start="P" taste={taste} />)
    fireEvent.change(feld(), { target: { value: 'roh' } })
    fireEvent.keyDown(feld(), { key: 'Escape' })
    expect(feld()).toHaveProperty('value', 'Platte')
    expect(optionen()).toEqual([])
    expect(taste).not.toHaveBeenCalled()
    fireEvent.keyDown(feld(), { key: 'Escape' })
    expect(taste).toHaveBeenCalledWith('Escape')
  })

  it('Tab übernimmt den markierten Eintrag und hält den Fokuswechsel nicht auf', () => {
    render(<Feld filter eintraege={FORMEN} />)
    fireEvent.change(feld(), { target: { value: 'roh' } })
    expect(fireEvent.keyDown(feld(), { key: 'Tab' })).toBe(true)
    expect(feld()).toHaveProperty('value', 'Rohr')
  })

  it('Filter, der sofort wirkt: Verlassen lässt unvollständigen Text verfallen, vollständiger gilt', () => {
    render(<Feld filter wirktSofort eintraege={FORMEN} start="P" />)
    fireEvent.change(feld(), { target: { value: 'ro' } })
    fireEvent.blur(feld())
    expect(feld()).toHaveProperty('value', 'Platte')
    fireEvent.change(feld(), { target: { value: 'rohr' } })
    fireEvent.blur(feld())
    expect(feld()).toHaveProperty('value', 'Rohr')
  })

  it('ohne Treffer steht der Hinweis statt einer leeren Liste; leere Auswahl ist ein Eintrag', () => {
    const aussen = vi.fn()
    render(<Feld filter eintraege={FORMEN} start="P" leer="Alle Formen" keineTreffer="Keine Form gefunden." aussen={aussen} />)
    fireEvent.change(feld(), { target: { value: 'xyz' } })
    expect(screen.getByRole('status').textContent).toBe('Keine Form gefunden.')
    expect(feld().getAttribute('aria-expanded')).toBe('false')
    fireEvent.change(feld(), { target: { value: '' } })
    fireEvent.click(screen.getByRole('option', { name: 'Alle Formen' }))
    expect(aussen).toHaveBeenCalledWith('')
  })
})

describe('Auswahlliste mit freiem Text (Nummernfeld)', () => {
  it('jede Eingabe ist der Wert, die genaue Nummer ist vorgewählt', () => {
    const aussen = vi.fn()
    render(<Feld freitext spalten={SPALTEN} aussen={aussen} eintraege={[...PLAETZE, { wert: '21', text: '21', zellen: ['21', 'Bohrwerk', 'Zerspanung', ''] }]} />)
    fireEvent.change(feld(), { target: { value: '21' } })
    expect(aussen).toHaveBeenLastCalledWith('21')
    expect(optionen()).toEqual(['2101', '21'])
    expect(aktiv()).toBe('21')
    fireEvent.change(feld(), { target: { value: 'laser' } })
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(aussen).toHaveBeenLastCalledWith('3101')
  })

  it('geleertes Feld bleibt leer: Tab übernimmt dann nichts', () => {
    const aussen = vi.fn()
    render(<Feld freitext start="3101" aussen={aussen} />)
    fireEvent.change(feld(), { target: { value: '' } })
    fireEvent.keyDown(feld(), { key: 'Tab' })
    expect(aussen.mock.calls).toEqual([['']])
  })
})

describe('Auswahlliste ohne Filter', () => {
  it('Knopf öffnet mit Leertaste, Buchstaben springen, Leertaste übernimmt', () => {
    const aussen = vi.fn()
    render(<Feld eintraege={FORMEN} start="P" aussen={aussen} />)
    expect(feld().tagName).toBe('BUTTON')
    fireEvent.keyDown(feld(), { key: ' ' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'r' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: ' ' })
    expect(aussen).toHaveBeenCalledWith('R')
    expect(feld().textContent).toBe('Rohr')
  })

  it('gesperrt und ungültig wie jedes Feld', () => {
    render(<fieldset disabled><Feld eintraege={FORMEN} aria-invalid /></fieldset>)
    expect(feld().matches(':disabled')).toBe(true)
    expect(feld().getAttribute('aria-invalid')).toBe('true')
    fireEvent.click(feld())
    expect(optionen()).toEqual([])
  })

  it('Gruppen als role=group mit Überschrift', () => {
    render(<Feld eintraege={[{ wert: 'a', text: 'Alu', gruppe: 'Metall' }, { wert: 's', text: 'Stahl', gruppe: 'Metall' }, { wert: 'p', text: 'PE', gruppe: 'Kunststoff' }]} />)
    fireEvent.click(feld())
    expect(screen.getByRole('group', { name: 'Metall' }).querySelectorAll('[role="option"]')).toHaveLength(2)
    expect(screen.getByRole('group', { name: 'Kunststoff' })).toBeTruthy()
  })
})

describe('Menueknopf', () => {
  const eintraege = [
    { wert: 'plan', text: 'Plandrehen', kuerzel: 'PD', gruppe: 'Drehen' },
    { wert: 'laengs', text: 'Längsdrehen', kuerzel: 'LD', gruppe: 'Drehen' },
    { wert: 'bohren', text: 'Bohren', kuerzel: 'BO', gruppe: 'Bohren' },
  ]
  const fokus = () => document.activeElement?.getAttribute('data-wert')

  it('Fokus im Menü, Kürzel springt, Klick führt aus und gibt den Fokus zurück, Esc schließt nur das Menü', () => {
    const onWahl = vi.fn()
    const taste = vi.fn()
    render(<div onKeyDown={(e) => taste(e.key)}><Menueknopf text="Element hinzufügen" taste="Einfg" eintraege={eintraege} onWahl={onWahl} /></div>)
    const knopf = screen.getByRole('button', { name: 'Element hinzufügen' })
    fireEvent.click(knopf)
    expect(fokus()).toBe('plan')
    fireEvent.keyDown(screen.getByRole('menuitem', { name: /Plandrehen/ }), { key: 'b' })
    expect(fokus()).toBe('bohren')
    fireEvent.keyDown(screen.getByRole('menuitem', { name: /Bohren/ }), { key: 'Escape' })
    expect(screen.queryByRole('menu')).toBeNull()
    expect(document.activeElement).toBe(knopf)
    expect(taste).not.toHaveBeenCalledWith('Escape')
    fireEvent.click(knopf)
    fireEvent.click(screen.getByRole('menuitem', { name: /Längsdrehen/ }))
    expect(onWahl).toHaveBeenCalledExactlyOnceWith('laengs')
    expect(document.activeElement).toBe(knopf)
  })
})

describe('Rechnungen', () => {
  it('filtereEintraege: wie getippt vor anderer Schreibweise, Gruppen bleiben beisammen', () => {
    const e = [{ wert: '1', text: 'Maße' }, { wert: '2', text: 'Masse' }, { wert: '3', text: 'Maske' }]
    expect(filtereEintraege(e, 'masse').map((x) => x.wert)).toEqual(['2', '1'])
    expect(filtereEintraege(e, 'maße').map((x) => x.wert)).toEqual(['1', '2'])
    expect(filtereEintraege(e.map((x) => ({ ...x, gruppe: x.wert })), 'masse').map((x) => x.wert)).toEqual(['1', '2'])
  })
  it('filtereEintraege sucht auch in versteckten Begriffen', () => {
    expect(filtereEintraege([{ wert: 'PA6', text: 'PA6', suche: 'Handelsname' }, { wert: 'POM', text: 'POM' }], 'handelsname').map((e) => e.wert)).toEqual(['PA6'])
  })

  it('naechsterEintrag und gruppiere', () => {
    expect(naechsterEintrag(FORMEN, 1, 1)).toBe(2)
    expect(naechsterEintrag(FORMEN, 1, -1)).toBe(0)
    expect(naechsterEintrag([{ wert: 'x', text: 'x', gesperrt: true }], 0, 1)).toBe(-1)
    expect(gruppiere([{ gruppe: 'a' }, { gruppe: 'a' }, {}, { gruppe: 'a' }]).map((g) => [g.gruppe, g.start, g.eintraege.length])).toEqual([['a', 0, 2], [undefined, 2, 1], ['a', 3, 1]])
  })

  it('klappenlage: unter dem Feld, am unteren Rand darüber, nie aus dem Fenster', () => {
    const fenster = { width: 1280, height: 800 }
    expect(klappenlage({ left: 100, top: 100, bottom: 128, width: 64 }, { width: 460, height: 300 }, fenster)).toEqual({ left: 100, top: 130, bottom: null, maxHeight: 380 })
    expect(klappenlage({ left: 1200, top: 700, bottom: 728, width: 64 }, { width: 460, height: 300 }, fenster)).toEqual({ left: 1280 - 460 - 8, top: null, bottom: 102, maxHeight: 380 })
    // Schmales Handy: volle Breite mit Rand, Höhe auf den Platz begrenzt.
    expect(klappenlage({ left: 20, top: 300, bottom: 330, width: 200 }, { width: 460, height: 900 }, { width: 360, height: 640 })).toEqual({ left: 8, top: 332, bottom: null, maxHeight: 300 })
  })
})

describe('Tippen, bevor die Einträge geladen sind', () => {
  const STOFFE: Auswahleintrag[] = [{ wert: 'PE500', text: 'PE500', suche: 'PE 500' }, { wert: 'PE1000', text: 'PE1000', suche: 'PE 1000' }]
  const tippe = (text: string) => { fireEvent.focus(feld()); fireEvent.change(feld(), { target: { value: text } }) }
  const text = () => (feld() as HTMLInputElement).value

  it.each([
    ['Tab', 'PE 10', 'PE1000'], ['Enter', 'PE 10', 'PE1000'], ['Tab', 'pe500', 'PE500'],
    // Ohne Taste verlassen gilt wie sonst nur ein vollständiger Wert.
    [null, 'pe1000', 'PE1000'], [null, 'PE 10', 'PE 10'],
  ])('mit %s verlassen: „%s“ wird nachträglich zu „%s“', (taste, eingabe, erwartet) => {
    const aussen = vi.fn()
    const { rerender } = render(<Feld filter eintraege={[]} aussen={aussen} />)
    tippe(eingabe)
    if (taste) fireEvent.keyDown(feld(), { key: taste })
    fireEvent.blur(feld())
    expect(text()).toBe(eingabe)
    expect(aussen).not.toHaveBeenCalled()
    rerender(<Feld filter eintraege={STOFFE} aussen={aussen} />)
    expect(text()).toBe(erwartet)
    expect(aussen.mock.calls).toEqual(erwartet === eingabe ? [] : [[erwartet]])
  })

  it.each([['PE 1000', ['PE1000']], ['Unbekannt', []]])('Strg+S mit „%s“, bevor die Einträge da sind, wird nachgeholt', async (eingabe, erwartet) => {
    vi.useFakeTimers()
    try {
      const gesichert = vi.fn()
      function Seite({ eintraege }: { eintraege: Auswahleintrag[] }) {
        const [wert, setWert] = useState('')
        useEffect(() => {
          const taste = (e: KeyboardEvent) => { if (e.ctrlKey && e.key === 's') gesichert(wert) }
          window.addEventListener('keydown', taste)
          return () => window.removeEventListener('keydown', taste)
        })
        return <Auswahlliste filter aria-label="Feld" eintraege={eintraege} value={wert} onChange={(e) => setWert(e.target.value)} />
      }
      const eintraege = STOFFE.map((s) => ({ ...s, text: s.suche ?? '' }))
      const { rerender } = render(<Seite eintraege={[]} />)
      tippe(eingabe)
      fireEvent.keyDown(feld(), { key: 's', ctrlKey: true })
      await act(() => vi.advanceTimersByTimeAsync(800))
      expect(gesichert).not.toHaveBeenCalled()
      expect(screen.queryByRole('alert')).toBeNull()
      rerender(<Seite eintraege={eintraege} />)
      await act(() => vi.advanceTimersByTimeAsync(10))
      expect(gesichert.mock.calls.flat()).toEqual(erwartet)
      expect(screen.queryAllByRole('alert')).toHaveLength(erwartet.length ? 0 : 1)
    } finally { vi.useRealTimers() }
  })

  it.each(['ohnePE1000', 'PE1000ohne'])('steht „ohne“ da, ersetzt Tippen es: „%s“ sucht PE1000', (eingabe) => {
    const aussen = vi.fn()
    render(<Feld filter leer="ohne" eintraege={STOFFE} aussen={aussen} />)
    expect(text()).toBe('ohne')
    tippe(eingabe)
    expect(text()).toBe('PE1000')
    fireEvent.keyDown(feld(), { key: 'Tab' })
    expect(aussen).toHaveBeenCalledExactlyOnceWith('PE1000')
  })

  it('noch im Feld: Die Liste erscheint mit Vorwahl, Tab übernimmt sie', () => {
    const aussen = vi.fn()
    const { rerender } = render(<Feld filter eintraege={[]} aussen={aussen} />)
    tippe('PE 10')
    rerender(<Feld filter eintraege={STOFFE} aussen={aussen} />)
    expect(aktiv()).toBe('PE1000')
    fireEvent.keyDown(feld(), { key: 'Tab' })
    expect(aussen).toHaveBeenCalledWith('PE1000')
  })

  it('neu getippt oder von außen belegt: Der alte Text gilt nicht mehr', () => {
    const aussen = vi.fn()
    const liste = (value: string, eintraege: Auswahleintrag[]) => <Auswahlliste filter aria-label="Feld" eintraege={eintraege} value={value} onChange={aussen} />
    const { rerender } = render(liste('', []))
    tippe('PE 10')
    fireEvent.keyDown(feld(), { key: 'Tab' })
    rerender(liste('PE500', []))
    rerender(liste('PE500', STOFFE))
    expect(text()).toBe('PE500')
    expect(aussen).not.toHaveBeenCalled()
  })
})

describe('Markierter Text im Feld', () => {
  const auswahl = () => { const f = feld() as HTMLInputElement; return f.value.slice(f.selectionStart ?? 0, f.selectionEnd ?? 0) }
  const mit = (eintraege: Auswahleintrag[]) => <Auswahlliste aria-label="Feld" filter eintraege={eintraege} value="2101" onChange={() => undefined} />
  const benannt = [{ wert: '2101', text: '2101 · Drehen CNC' }, { wert: '2201', text: '2201 · Fräsen' }]

  it('kommt der Name erst nach dem Sprung ins Feld, bleibt alles markiert', () => {
    const { rerender } = render(mit([]))
    act(() => feld().focus())
    expect(auswahl()).toBe('2101')
    rerender(mit(benannt))
    expect(auswahl()).toBe('2101 · Drehen CNC')
  })

  it('wer schon selbst ins Feld geklickt hat, behält seine Schreibmarke', () => {
    const { rerender } = render(mit([]))
    act(() => feld().focus())
    fireEvent.click(feld())
    ;(feld() as HTMLInputElement).setSelectionRange(2, 2)
    rerender(mit(benannt))
    expect(auswahl()).toBe('')
  })
})

describe('Text, der zu keinem Eintrag gehört', () => {
  const PERSONEN: Auswahleintrag[] = [{ wert: 'u1', text: 'Demo Kalkulator' }, { wert: 'u2', text: 'Demo Vertrieb' }]
  /** Formular mit Strg+S und Knopf wie eine Seite; `sichern` sieht den Wert, mit dem gesichert würde. */
  function Seite({ sichern, wirktSofort, start = '' }: { sichern: (w: string) => void; wirktSofort?: boolean; start?: string }) {
    const [wert, setWert] = useState(start)
    useEffect(() => {
      const taste = (e: KeyboardEvent) => { if (e.ctrlKey && e.key === 's') sichern(wert) }
      window.addEventListener('keydown', taste)
      return () => window.removeEventListener('keydown', taste)
    })
    return (
      <>
        <Field id="p" label="Feld"><Auswahlliste id="p" filter wirktSofort={wirktSofort} leer="Niemand" eintraege={PERSONEN} value={wert} onChange={(e) => setWert(e.target.value)} {...fieldAria('p')} /></Field>
        <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => sichern(wert)}>Sichern</button>
      </>
    )
  }
  const tippe = (text: string) => { act(() => feld().focus()); fireEvent.change(feld(), { target: { value: text } }) }
  const strgS = () => fireEvent.keyDown(feld(), { key: 's', ctrlKey: true })
  const text = () => (feld() as HTMLInputElement).value

  it('Strg+S sichert nicht, der Text bleibt mit Meldung am Feld stehen', () => {
    const sichern = vi.fn()
    render(<Seite sichern={sichern} />)
    tippe('Kalkulator, Demo-Team')
    strgS()
    expect(sichern).not.toHaveBeenCalled()
    expect(text()).toBe('Kalkulator, Demo-Team')
    expect(screen.getByRole('alert').textContent).toContain('„Kalkulator, Demo-Team“ gehört zu keinem Eintrag')
    expect(feld().getAttribute('aria-invalid')).toBe('true')
    expect(feld().getAttribute('aria-describedby')).toBe('p-msg')
    strgS()
    expect(sichern).not.toHaveBeenCalled()
    // Berichtigt: Meldung weg, das Sichern geht.
    tippe('Demo Kalkulator')
    expect(screen.queryByRole('alert')).toBeNull()
    strgS()
    expect(sichern).toHaveBeenCalledExactlyOnceWith('u1')
  })

  it('verlassen und dann der Knopf: ebenso', () => {
    const sichern = vi.fn()
    render(<Seite sichern={sichern} start="u2" />)
    tippe('Dem')
    fireEvent.blur(feld())
    expect(text()).toBe('Dem')
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    expect(sichern).not.toHaveBeenCalled()
    expect(document.activeElement).toBe(feld())
    // Geleert und verlassen: die leere Auswahl.
    tippe('')
    fireEvent.blur(feld())
    expect(text()).toBe('Niemand')
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    expect(sichern).toHaveBeenCalledExactlyOnceWith('')
  })

  it.each([['Sichern und Vorschau', false], ['Neu rechnen und sichern', false], ['Gleich anlegen Strg+Enter', false], ['Verlassen ohne Sichern', true], ['Schließen', true]])('Knopf ohne Hervorhebung „%s“: geht durch %s', (name, durch) => {
    const klick = vi.fn()
    render(<><Seite sichern={() => undefined} /><button type="button" className="tw-btn" onClick={klick}>{name}</button></>)
    tippe('Unbekannt')
    fireEvent.click(screen.getByRole('button', { name }))
    expect(klick).toHaveBeenCalledTimes(durch ? 1 : 0)
  })

  it('Esc verwirft den Text ausdrücklich', () => {
    const sichern = vi.fn()
    render(<Seite sichern={sichern} />)
    tippe('Unbekannt')
    fireEvent.keyDown(feld(), { key: 'Escape' })
    strgS()
    expect(sichern).toHaveBeenCalledExactlyOnceWith('')
  })

  it('ein Filter, der sofort wirkt, hält nichts an', () => {
    const sichern = vi.fn()
    render(<Seite sichern={sichern} wirktSofort />)
    tippe('Unbekannt')
    strgS()
    expect(sichern).toHaveBeenCalledOnce()
  })
})
