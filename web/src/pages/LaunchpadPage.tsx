import { useMemo } from 'react'
import { Aufgabenvorrat } from '../components/start/Aufgabenvorrat'
import { Funktionsverzeichnis } from '../components/start/Funktionsverzeichnis'
import { Haeufig } from '../components/start/Haeufig'
import { Leitungsuebersicht } from '../components/start/Leitungsuebersicht'
import { useZaehler } from '../components/start/zaehlerstand'
import { Zuletzt } from '../components/start/Zuletzt'
import type { Ich } from '../lib/api'
import { hatAufgaben } from '../lib/aufgaben'
import { erlaubteFunktionen, haeufigeFunktionen, istWerkstatt } from '../lib/funktionen'
import { hatLeitung } from '../lib/leitung'

/**
 * Startseite in drei Bereichen: „Heute“ (was drängt, was offen war), „Häufig“ (Kacheln der Rolle) und „Alle Funktionen“ (Verzeichnis aus
 * lib/funktionen). In der Werkstatt stehen die Kacheln zuerst, „Rückmelden“ groß.
 */
export function LaunchpadPage({ ich }: { ich: Ich }) {
  const funktionen = useMemo(() => erlaubteFunktionen(ich), [ich])
  const haeufige = useMemo(() => haeufigeFunktionen(ich, funktionen), [ich, funktionen])
  const zaehler = useZaehler(ich, funktionen)
  const werkstatt = haeufige[0]?.tcode === 'CO11' && istWerkstatt(ich)
  const heute = (
    <section className="tw-heute" aria-label="Heute">
      {hatAufgaben(ich) ? <Aufgabenvorrat ich={ich} /> : null}
      {hatLeitung(ich) ? <Leitungsuebersicht ich={ich} /> : null}
      <Zuletzt ich={ich} />
    </section>
  )
  return (
    <div className={werkstatt ? 'tw-start tw-start-werkstatt' : 'tw-start'}>
      <h1 className="tw-visually-hidden">Startseite</h1>
      {werkstatt ? null : heute}
      {haeufige.length > 0 ? <Haeufig funktionen={haeufige} zaehler={zaehler} /> : null}
      {werkstatt ? heute : null}
      <Funktionsverzeichnis key={`${ich.benutzer.id} ${ich.mandant.nummer}`} ich={ich} funktionen={funktionen} zaehler={zaehler} />
    </div>
  )
}
