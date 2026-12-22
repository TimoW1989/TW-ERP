// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Arbeitsplatz } from '../lib/api'
import { filterArbeitsplaetze } from '../pages/ArbeitsplaetzePage'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'
import { ArbeitsplatzStatus } from './StatusBadge'

afterEach(cleanup)

describe('MessageStrip', () => {
  it('negative meldet sich sofort, mit Titel und Schließen', () => {
    const zu = vi.fn()
    render(<MessageStrip tone="negative" title="Nicht gesichert." onClose={zu}>Nutzungsgrad prüfen.</MessageStrip>)
    const strip = screen.getByRole('alert')
    expect(strip.className).toBe('tw-message tw-message-negative')
    expect(strip.textContent).toContain('Nicht gesichert.Nutzungsgrad prüfen.')
    fireEvent.click(screen.getByRole('button', { name: 'Meldung schließen' }))
    expect(zu).toHaveBeenCalledOnce()
  })
  it('positive ist ein Status ohne Schließen-Knopf', () => {
    render(<MessageStrip tone="positive">Gesichert.</MessageStrip>)
    expect(screen.getByRole('status').className).toContain('tw-message-positive')
    expect(screen.queryByRole('button')).toBeNull()
  })
})

describe('ArbeitsplatzStatus', () => {
  it('zeigt Gesperrt rot und Freigegeben grün, immer mit Text', () => {
    render(<><ArbeitsplatzStatus gesperrt /><ArbeitsplatzStatus gesperrt={false} /></>)
    expect(screen.getByText('Gesperrt').className).toBe('tw-badge tw-badge-negative')
    expect(screen.getByText('Freigegeben').className).toBe('tw-badge tw-badge-positive')
  })
})

describe('Field', () => {
  it('Einheit im Feld, Fehler darunter und am Steuerelement verknüpft', () => {
    render(
      <Field id="ng" label="Nutzungsgrad" unit="%" number required error="Der Nutzungsgrad muss zwischen 1 und 100 % liegen.">
        <input id="ng" {...fieldAria('ng', 'x')} />
      </Field>,
    )
    const input = screen.getByRole('textbox', { name: /Nutzungsgrad/ })
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(input.getAttribute('aria-describedby')).toBe('ng-msg')
    expect(screen.getByRole('alert').textContent).toBe('Der Nutzungsgrad muss zwischen 1 und 100 % liegen.')
    expect(screen.getByText('%').className).toBe('tw-unit')
    expect(input.closest('.tw-field')?.className).toBe('tw-field tw-field-number tw-field-error')
  })
  it('Hinweis ohne Fehler ist kein Alarm', () => {
    render(<Field id="p" label="Plätze" hint="Gleichartige Plätze"><input id="p" {...fieldAria('p', null, 'h')} /></Field>)
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.getByRole('textbox').getAttribute('aria-describedby')).toBe('p-msg')
  })
})

describe('filterArbeitsplaetze', () => {
  const ap = (nummer: string, bezeichnung: string, gruppeId: string, gesperrt = false) => ({ nummer, bezeichnung, gruppeId, gesperrt }) as Arbeitsplatz
  const liste = [ap('3101', 'Laser TruLaser 3030', 'ble'), ap('3201', 'Kantpresse', 'ble'), ap('2101', 'Drehen CNC', 'zer'), ap('3102', 'Laser alt', 'ble', true)]
  it('sucht in Nummer und Bezeichnung, ohne Groß-/Kleinschreibung', () => {
    expect(filterArbeitsplaetze(liste, 'laser', '', false).map((a) => a.nummer)).toEqual(['3101'])
    expect(filterArbeitsplaetze(liste, '3101 LASER', '', false).map((a) => a.nummer)).toEqual(['3101'])
    expect(filterArbeitsplaetze(liste, ' 32 ', '').map((a) => a.nummer)).toEqual(['3201'])
  })
  it('filtert nach Gruppe und kombiniert mit der Suche', () => {
    expect(filterArbeitsplaetze(liste, '', 'ble', false)).toHaveLength(2)
    expect(filterArbeitsplaetze(liste, 'dreh', 'ble')).toHaveLength(0)
  })
  it('gesperrte nur mit Schalter', () => {
    expect(filterArbeitsplaetze(liste, 'laser', '', true).map((a) => a.nummer)).toEqual(['3101', '3102'])
    expect(filterArbeitsplaetze(liste, '', 'ble')).toHaveLength(3)
    expect(filterArbeitsplaetze(liste, '', '', false).some((a) => a.gesperrt)).toBe(false)
  })
})
