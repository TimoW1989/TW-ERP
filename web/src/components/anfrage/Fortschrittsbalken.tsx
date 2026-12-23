import type { Fortschritt } from '../../lib/anfragen'

const TEILE = [['freigegeben', 'Freigegeben'], ['kalkuliert', 'Kalkuliert'], ['inArbeit', 'InArbeit'], ['rueckfragen', 'Rueckfrage'], ['nichtMachbar', 'NichtMachbar']] as const

/** „2 freigegeben, 2 kalkuliert, 5 offen“; steht immer neben dem Balken, der allein nur Farbe wäre. */
export function fortschrittText(f: Fortschritt): string {
  const n = (zahl: number, text: string) => (zahl > 0 ? [`${zahl} ${text}`] : [])
  return [...n(f.freigegeben, 'freigegeben'), ...n(f.kalkuliert, 'kalkuliert'), ...n(f.inArbeit, 'in Arbeit'), ...n(f.offen, 'offen'), ...n(f.rueckfragen, f.rueckfragen === 1 ? 'Rückfrage' : 'Rückfragen'), ...n(f.nichtMachbar, 'nicht machbar')].join(', ')
}

/** Balken je Stand der Positionen, in der Reihenfolge vom Fertigen zum Offenen. */
export function Fortschrittsbalken({ fortschritt: f }: { fortschritt: Fortschritt }) {
  if (f.gesamt === 0) return null
  const teile = TEILE.map(([feld, status], i) => ({ status, breite: f[feld], x: TEILE.slice(0, i).reduce((s, [vor]) => s + f[vor], 0) })).filter((t) => t.breite > 0)
  return (
    <svg className="tw-fortschritt" viewBox={`0 0 ${f.gesamt} 1`} preserveAspectRatio="none" aria-hidden="true">
      <rect className="tw-fuellgrad-bahn" width={f.gesamt} height="1" />
      {teile.map((t) => <rect key={t.status} className="tw-fortschritt-teil" data-status={t.status} x={t.x} width={t.breite} height="1" />)}
    </svg>
  )
}
