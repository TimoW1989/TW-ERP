// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Nachkalkulationsvergleich } from '../../lib/anfragen'
import { Nachkalkulationskarte } from './Nachkalkulationskarte'

afterEach(cleanup)

const VERGLEICH: Nachkalkulationsvergleich = {
  version: 3, stand: 'Angefragt', aenderungen: [{ was: 'Mengen', alt: '10 / 50 Stk', neu: '80 Stk' }], von: 'Vera Vertrieb', am: '2026-12-23T09:00:00Z', bis: '2026-12-28', offen: true,
  grundlage: { id: 'k', nummer: 12, versionsnummer: 1, zeilenversion: 2, status: 'Freigegeben' }, altVersion: 1, altPreiseinheit: 1, neuPreiseinheit: 100,
  preise: [{ menge: 50, alt: 3.52, neu: null }, { menge: 80, alt: null, neu: 323 }], nurMengen: true, pruefen: [], hindernis: null,
}
const zeige = (mehr: Partial<Nachkalkulationsvergleich> = {}, { sperre = null, frei = true }: { sperre?: string | null; frei?: boolean } = {}) => {
  const onUebernehmen = vi.fn()
  render(<Nachkalkulationskarte vergleich={{ ...VERGLEICH, ...mehr }} sperre={sperre} darfFreigeben={frei} onUebernehmen={onUebernehmen} />)
  return onUebernehmen
}

describe('Nachkalkulationskarte', () => {
  it('stellt Preise je Stück nebeneinander, auch bei verschiedenen Preiseinheiten', () => {
    zeige()
    const zeilen = within(screen.getByRole('table', { name: 'Preise bisher und neu' })).getAllByRole('row').map((z) => z.textContent?.replace(/\s/g, ' '))
    expect(zeilen.slice(1)).toEqual(['503,52 €–', '80–3,23 €'])
  })
  it('bietet bei reinen Mengen die Freigabe gleich mit an', () => {
    const onUebernehmen = zeige()
    fireEvent.click(screen.getByRole('button', { name: 'Übernehmen und freigeben …' }))
    expect(onUebernehmen).toHaveBeenCalledWith(expect.objectContaining({ version: 3 }), true)
  })
  it('nicht, wenn etwas zu prüfen ist oder das Recht fehlt', () => {
    zeige({ pruefen: ['Werkstoff nicht im Stamm.'] })
    expect(screen.queryByRole('button', { name: 'Übernehmen und freigeben …' })).toBeNull()
    expect(screen.getByRole('list', { name: 'Zu prüfen' }).textContent).toBe('Werkstoff nicht im Stamm.')
    cleanup()
    zeige({}, { frei: false })
    expect(screen.queryByRole('button', { name: 'Übernehmen und freigeben …' })).toBeNull()
  })
  it('gesperrt mit Grund; nach der Übernahme bleibt nur der Vergleich', () => {
    zeige({}, { sperre: 'Bearbeitet jemand anderes.' })
    expect(screen.getByRole('button', { name: 'Neue Fassung anlegen' })).toHaveProperty('disabled', true)
    expect(screen.getByText('Bearbeitet jemand anderes.')).toBeTruthy()
    cleanup()
    zeige({ offen: false, grundlage: { ...VERGLEICH.grundlage, versionsnummer: 2, status: 'InArbeit' } })
    expect(screen.getByRole('link', { name: 'Version 12/1' })).toBeTruthy()
    expect(screen.queryAllByRole('button')).toHaveLength(0)
  })
})
