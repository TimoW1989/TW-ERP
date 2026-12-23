// @vitest-environment jsdom
import { act, cleanup, renderHook } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { useFremdhilfe } from './fremdhilfe'
import { getFremdleistungen, getFremdvorschlag, type Fremdbedarf } from './fremdleistungen'
import { leererFremdarbeitsgang, leeresKalkulationsFormular } from './kalkulationFormular'

vi.mock('./fremdleistungen', async (original) => ({ ...(await original<object>()), getFremdleistungen: vi.fn(), getFremdvorschlag: vi.fn() }))
beforeEach(() => { vi.useFakeTimers() })
afterEach(() => { cleanup(); vi.useRealTimers(); vi.clearAllMocks() })

const fremd = { basis: 'JeKg' as const, preisEuro: 2.4, mindestpreisEuro: 45, transportEuro: 20, lieferzeitAt: 4, lieferant: 'Demo', art: 'BRUENIEREN', preisquelle: 'p1', preisstand: '2026-12-01', staffel: [{ abMenge: 0, preisEuro: 2.4 }] }
const antwort = (b: Fremdbedarf) => ({ art: 'BRUENIEREN', bezeichnung: 'Brünieren', kostenweg: b.fertiggewichtKg ? 'ok' : 'ohne Fertiggewicht', andereMengen: [], angebote: b.fertiggewichtKg ? [{ fremd }] : [] }) as never
const ruhe = (ms = 0) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })

const start = async () => {
  vi.mocked(getFremdleistungen).mockResolvedValue([{ kennung: 'BRUENIEREN', bezeichnung: 'Brünieren' }] as never)
  const z = leererFremdarbeitsgang('0010')
  const h = renderHook(() => {
    const [form, setForm] = useState({ ...leeresKalkulationsFormular(), losgroesse: '50', arbeitsgaenge: [z] })
    return { form, setForm, ...useFremdhilfe(true, form, setForm) }
  })
  await ruhe()
  return { h, key: z.key, preis: () => h.result.current.form.arbeitsgaenge[0]?.fremd?.preis }
}

it('kommt das Gewicht erst nach der Art, holt sich die Zeile ihren Preis nach', async () => {
  vi.mocked(getFremdvorschlag).mockImplementation((_, b) => Promise.resolve(antwort(b)))
  const { h, key, preis } = await start()
  act(() => h.result.current.hilfe?.onArt(key, 'BRUENIEREN'))
  await ruhe(1000)
  expect(preis()).toBe('')
  act(() => h.result.current.setForm((f) => ({ ...f, fertiggewicht: '0,15' })))
  await ruhe(1000)
  expect(preis()).toBe('2,40')
  // Danach bleibt der Preis stehen, auch wenn bei anderem Gewicht ein anderer günstiger ist; nur die Begründung ist neu.
  vi.mocked(getFremdvorschlag).mockResolvedValue({ ...(antwort({ fertiggewichtKg: 1 } as Fremdbedarf) as object), kostenweg: 'anderer', angebote: [{ fremd: { ...fremd, preisquelle: 'p2', preisEuro: 9 } }] } as never)
  act(() => h.result.current.setForm((f) => ({ ...f, fertiggewicht: '30' })))
  await ruhe(1000)
  expect(preis()).toBe('2,40')
  expect(h.result.current.hilfe?.vorschlaege[key]?.kostenweg).toBe('anderer')
})

it('eine überholte Antwort zählt nicht mehr', async () => {
  let langsam: (v: never) => void = () => undefined
  vi.mocked(getFremdvorschlag).mockImplementation((_, b) => (b.fertiggewichtKg ? Promise.resolve(antwort(b)) : new Promise((r) => { langsam = r })))
  const { h, key, preis } = await start()
  act(() => h.result.current.hilfe?.onArt(key, 'BRUENIEREN'))
  act(() => h.result.current.setForm((f) => ({ ...f, fertiggewicht: '0,15' })))
  await ruhe(1000)
  langsam(antwort({ fertiggewichtKg: null } as Fremdbedarf))
  await ruhe()
  expect(preis()).toBe('2,40')
  expect(h.result.current.hilfe?.vorschlaege[key]?.kostenweg).toBe('ok')
})

it('ohne Gewicht verglichen und eingetragen: Mit dem Gewicht gilt der dann günstigste', async () => {
  vi.mocked(getFremdvorschlag).mockImplementation((_, b) => Promise.resolve({ ...(antwort(b) as object), angebote: [{ fremd: b.fertiggewichtKg ? fremd : { ...fremd, basis: 'JeStueck', preisquelle: 'stueck', preisEuro: 4 } }] } as never))
  const { h, key, preis } = await start()
  act(() => h.result.current.hilfe?.onArt(key, 'BRUENIEREN'))
  await ruhe(1000)
  expect(preis()).toBe('4,00')
  act(() => h.result.current.setForm((f) => ({ ...f, fertiggewicht: '0,15' })))
  await ruhe(1000)
  expect(preis()).toBe('2,40')
})

it('eine eigene Wahl bleibt, auch wenn das Gewicht später kommt', async () => {
  vi.mocked(getFremdvorschlag).mockImplementation((_, b) => Promise.resolve({ ...(antwort(b) as object), angebote: [{ fremd: { ...fremd, preisquelle: 'auto' } }] } as never))
  const { h, key, preis } = await start()
  act(() => h.result.current.hilfe?.onArt(key, 'BRUENIEREN'))
  await ruhe(1000)
  act(() => h.result.current.hilfe?.onAngebot(key, { fremd: { ...fremd, preisquelle: 'eigene', preisEuro: 7 } } as never))
  act(() => h.result.current.setForm((f) => ({ ...f, fertiggewicht: '0,15' })))
  await ruhe(1000)
  expect(preis()).toBe('7,00')
})
