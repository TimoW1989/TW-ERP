// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import { leereRolle, type RolleFormular } from '../../lib/partner'
import { mitRechten } from '../../testdaten/ich'
import { Rollenkarte } from './Rollenkarte'

afterEach(cleanup)

function Karte({ start, nurLesen = false }: { start: Partial<RolleFormular>; nurLesen?: boolean }) {
  const [form, setForm] = useState<RolleFormular>({ ...leereRolle('Kunde'), ...start })
  return (
    <>
      <Rollenkarte index={0} form={form} rolle={undefined} stamm={null} bedingungen={[]} mindestwertStandard={250} fehler={{}} ungesichert={false} nurLesen={nurLesen} onAendern={(t) => setForm((f) => ({ ...f, ...t }))} onEntfernen={() => undefined} onAktivieren={() => undefined} />
      <output>{form.mindestauftragswertEuro}</output>
    </>
  )
}
const zeige = (start: Partial<RolleFormular> = {}, rechte = ['partner.stamm.sehen', 'partner.konditionen.sehen'], nurLesen = false) => render(mitRechten(rechte, <Karte start={start} nurLesen={nurLesen} />))
const feld = () => screen.getByRole<HTMLInputElement>('textbox', { name: 'Mindestauftragswert (netto)' })

describe('Mindestauftragswert am Kunden', () => {
  it('ist mit dem Standard gefüllt, ohne ihn als eigenen Wert zu speichern', () => {
    zeige()
    expect(feld().value).toBe('250,00')
    expect(screen.getByText('Standard')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Auf Standard zurücksetzen' })).toBeNull()
    expect(screen.getByRole('status').textContent).toBe('')
  })
  it('wird beim Tippen ein eigener Wert und lässt sich zurücksetzen', () => {
    zeige()
    fireEvent.change(feld(), { target: { value: '180' } })
    expect(screen.getByText('eigener Wert · Standard 250,00 €')).toBeTruthy()
    expect(screen.getByRole('status').textContent).toBe('180')
    fireEvent.click(screen.getByRole('button', { name: 'Auf Standard zurücksetzen' }))
    expect(feld().value).toBe('250,00')
    expect(screen.getByRole('status').textContent).toBe('')
  })
  it('bleibt beim Leeren leer, bis man das Feld verlässt', () => {
    zeige({ mindestauftragswertEuro: '180,00' })
    fireEvent.change(feld(), { target: { value: '' } })
    expect(feld().value).toBe('')
    fireEvent.blur(feld())
    expect(feld().value).toBe('250,00')
  })
  it('sagt bei 0, dass es keinen gibt', () => {
    zeige({ mindestauftragswertEuro: '0' })
    expect(screen.getByText('eigener Wert · kein Mindestauftragswert')).toBeTruthy()
  })
  it('fehlt ohne das Feldrecht und ist beim Anzeigen nicht zurücksetzbar', () => {
    zeige({}, ['partner.stamm.sehen'])
    expect(screen.queryByText('Mindestauftragswert (netto)')).toBeNull()
    cleanup()
    zeige({ mindestauftragswertEuro: '180' }, undefined, true)
    expect(screen.queryByRole('button', { name: 'Auf Standard zurücksetzen' })).toBeNull()
  })
})
