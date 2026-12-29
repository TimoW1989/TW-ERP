// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { StrictMode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Zeichnungsdatei } from '../../lib/zeichnungen'
import { Blattbild, Zeichnungsblatt } from './Zeichnungsblatt'

afterEach(cleanup)

const bild = () => screen.getByRole<HTMLImageElement>('img')
const props = { name: 'a.pdf', seite: 1, zoom: 1, stelle: null, onFehlt: vi.fn() }

describe('Bild einer Zeichnung', () => {
  it('bricht den Abruf ab, wenn das Bild verschwindet oder ein anderes kommt', () => {
    const { rerender, unmount } = render(<StrictMode><Blattbild {...props} url="/a" /></StrictMode>)
    const a = bild()
    expect(a.getAttribute('src')).toBe('/a')
    rerender(<StrictMode><Blattbild {...props} url="/b" /></StrictMode>)
    const b = bild()
    expect([a.getAttribute('src'), b.getAttribute('src')]).toEqual([null, '/b'])
    unmount()
    expect(b.getAttribute('src')).toBeNull()
  })

  it('zieht die Datei um, bleibt ein geladenes Bild stehen; ein fehlendes kommt danach und meldet nichts', () => {
    const datei: Zeichnungsdatei = { id: '1', datei: new File(['x'], 'a.pdf'), stand: 'fertig', verweis: { id: 'd', version: 1 }, ergebnis: null, meldung: null }
    const blatt = (ruht: boolean) => <Zeichnungsblatt datei={datei} stelle={null} feld={null} ruht={ruht} />
    const { rerender } = render(blatt(false))
    rerender(blatt(true))
    expect(bild().getAttribute('src')).toBeNull()
    expect(screen.queryByText(/gibt es kein Bild/)).toBeNull()
    rerender(blatt(false))
    expect(bild().getAttribute('src')).toContain('/dokumente/d/')
    fireEvent.load(bild())
    rerender(blatt(true))
    expect(bild().getAttribute('src')).toContain('/dokumente/d/')
  })

  it('holt die Fundstelle nach der Tastatur ins Bild, unter dem Mauszeiger rückt nichts weg', () => {
    const blaettern = vi.fn()
    Element.prototype.scrollIntoView = blaettern
    const stelle = { seite: 1, x: 0.5, y: 0.5, breite: 0.1, hoehe: 0.1 }
    fireEvent.keyDown(document.body, { key: 'F7' })
    // Das Blatt entsteht erst nach dem Tastendruck.
    const { unmount } = render(<Blattbild {...props} url="/a" stelle={stelle} />)
    fireEvent.load(bild())
    expect(blaettern).toHaveBeenCalledOnce()
    unmount()
    fireEvent.pointerDown(document.body)
    render(<Blattbild {...props} url="/b" stelle={stelle} />)
    fireEvent.load(bild())
    expect(blaettern).toHaveBeenCalledOnce()
    Reflect.deleteProperty(Element.prototype, 'scrollIntoView')
  })
})
