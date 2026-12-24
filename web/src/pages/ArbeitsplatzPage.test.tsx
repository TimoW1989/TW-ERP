// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, type Arbeitsplatz } from '../lib/api'
import { ArbeitsplatzPage } from './ArbeitsplatzPage'

const GRUPPE = '0190a000-0000-7000-8000-000000000001'
const MODELL = '0190a000-0000-7000-8000-000000000002'
const platz = {
  id: 'p1', nummer: '2101', bezeichnung: 'CNC-Drehmaschine', gruppeId: GRUPPE, gruppeNummer: '2100', gruppeBezeichnung: 'Drehen', plaetze: 1, nutzungsgradProzent: 85,
  schichtmodellId: MODELL, schichtmodellName: 'Zweischicht', kapazitaetStundenJeWoche: 64, geaendertAm: '2026-12-01T08:00:00Z', technologien: ['drehen'], technologienAusGruppe: true, gesperrt: false, version: 3,
} as unknown as Arbeitsplatz

const mock = vi.hoisted(() => ({ rechte: [] as string[], getGruppen: vi.fn(), getSchichtmodelle: vi.fn() }))
vi.mock('../lib/berechtigungen', () => ({ useDarf: () => (s: string) => mock.rechte.includes(s) }))
vi.mock('../lib/api', async (original) => ({
  ...(await original<typeof import('../lib/api')>()),
  getGruppen: mock.getGruppen, getSchichtmodelle: mock.getSchichtmodelle,
  getTechnologien: () => Promise.resolve([{ kennung: 'drehen', bezeichnung: 'Drehen' }]),
  findArbeitsplatz: () => Promise.resolve(platz),
  getKapazitaet: () => Promise.resolve({ von: '', bis: '', tage: [], wochen: [], summe: 0 }),
  getArbeitsplatzAenderungen: () => Promise.resolve([]),
}))
afterEach(cleanup)

describe('Arbeitsplatz ohne Recht auf Gruppen und Schichtmodelle (Werker)', () => {
  it('zeigt Gruppe und Schichtmodell mit Namen, ohne Fehlermeldung und ohne interne IDs', async () => {
    mock.rechte = ['ressourcen.arbeitsplatz.sehen']
    const verboten = () => Promise.reject(new ApiError(403, 'Keine Berechtigung'))
    mock.getGruppen.mockImplementation(verboten)
    mock.getSchichtmodelle.mockImplementation(verboten)
    const { container } = render(<ArbeitsplatzPage nummer="2101" onOpen={vi.fn()} />)

    expect(await screen.findByText('2100 · Drehen')).toBeTruthy()
    expect(screen.getByText('Zweischicht')).toBeTruthy()
    expect(screen.queryByText(/Stammdaten nicht geladen/)).toBeNull()
    expect(screen.queryByText(/OP4A/)).toBeNull()
    expect(container.innerHTML).not.toContain(GRUPPE)
    expect(container.innerHTML).not.toContain(MODELL)
  })
})
