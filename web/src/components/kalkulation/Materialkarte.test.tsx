// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import type { Materialpreis } from '../../lib/api'
import { leereMatZeile, type MatZeile } from '../../lib/materialFormular'
import { Materialkarte } from './Materialkarte'

afterEach(cleanup)

const HINWEIS = 'Der Materialpreis Artikel 30000039 gilt je Stk und lässt sich hier nicht auf kg umrechnen. Es gilt der allgemeinere Preis PE1000.'
const zeige = (teil: Partial<MatZeile>, details = true) => {
  const z: MatZeile = { ...leereMatZeile(), bezeichnung: 'Platte 20 mm', preis: '5,00', herkunft: 'Materialpreis', einheit: 'KG', ...teil }
  const heute = { preisEuro: 5, einheit: 'KG', preisstand: '2026-12-01', gueltigBis: null, preisherkunft: 'Materialpreis', preisstichtag: '2026-12-24', preisnachweis: 'Materialpreis PE1000', meldung: null, hinweis: HINWEIS } as unknown as Materialpreis
  render(<Materialkarte zeilen={[z]} aendern={() => undefined} onMaterial={() => undefined} auswahl={null} bedarf={[]} rohteil={null} onRohteil={() => undefined} feldfehler={{}} details={details} nurLesen={false} preise={{ [z.key]: heute }} materialpreise={false} />)
}

describe('Materialkarte', () => {
  it('warnt vor dem übergangenen Artikelpreis, auch wenn der Preis schon gesichert ist', () => {
    // Nach Neuladen und nach „Übernehmen“ folgt die Zeile dem Stamm nicht mehr; der Hinweis stand bisher nur bis dahin da.
    zeige({ folgt: null })
    expect(screen.getByText(/Der genauere Materialpreis gilt hier nicht/)).toBeTruthy()
    expect(screen.getByText(new RegExp(HINWEIS.slice(0, 60)))).toBeTruthy()
  })
  it('warnt nicht bei einem Preis von Hand, bei Beistellung und ohne Kostenrecht', () => {
    zeige({ folgt: null, herkunft: 'Manuell' })
    zeige({ folgt: null, beigestellt: true })
    zeige({ folgt: null }, false)
    expect(screen.queryByText(/genauere Materialpreis/)).toBeNull()
  })
})
