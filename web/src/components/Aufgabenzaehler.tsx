import type { Ich } from '../lib/api'
import { hatAufgaben, useAufgabenzaehler } from '../lib/aufgaben'
import { IconAufgaben } from './Symbole'

/** Kopfleiste: Weg zum Arbeitsvorrat mit der Zahl der offenen Aufgaben; steht einmal in App.tsx. */
export function Aufgabenzaehler({ ich, seite }: { ich: Ich; seite: string }) {
  const aktiv = hatAufgaben(ich)
  const zahl = useAufgabenzaehler(aktiv, seite)
  if (!aktiv) return null
  const stand = !zahl || zahl.offen === 0 ? '' : `, ${zahl.offen} offen${zahl.ueberfaellig > 0 ? `, davon ${zahl.ueberfaellig} überfällig` : ''}`
  return (
    <a className="tw-shell-btn" href="#/aufgaben" aria-label={`Meine Aufgaben${stand}`} title={`Meine Aufgaben${stand} (SBWP)`}>
      <IconAufgaben />
      {zahl && zahl.offen > 0 ? <span className={zahl.ueberfaellig > 0 ? 'tw-shell-zahl tw-shell-zahl-faellig' : 'tw-shell-zahl'} aria-hidden="true">{zahl.offen > 99 ? '99+' : zahl.offen}</span> : null}
    </a>
  )
}
