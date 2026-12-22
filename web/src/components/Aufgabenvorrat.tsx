import { useEffect, useState } from 'react'
import type { Ich } from '../lib/api'
import { aufgabenziel, fristText, getAufgaben, hatAufgaben, type Aufgabe } from '../lib/aufgaben'
import { formatNumber } from '../lib/format'
import type { Listenseite } from '../lib/listenseite'
import { hrefFor } from '../lib/router'

const HOECHSTENS = 3

/** Startseite: die dringendsten eigenen Aufgaben mit direktem Weg zum Objekt; ohne Aufgaben fehlt die Zeile. */
export function Aufgabenvorrat({ ich }: { ich: Ich }) {
  const [liste, setListe] = useState<Listenseite<Aufgabe> | null>(null)
  useEffect(() => {
    if (!hatAufgaben(ich)) return
    const ctrl = new AbortController()
    getAufgaben({ groesse: HOECHSTENS }, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setListe(l) }, () => undefined)
    return () => ctrl.abort()
  }, [ich])
  if (!liste || liste.treffer === 0) return null
  return (
    <nav className="tw-zuletzt tw-vorrat" aria-labelledby="vorrat-titel">
      <h2 id="vorrat-titel" className="tw-label">Meine Aufgaben</h2>
      <ul>
        {liste.zeilen.map((a) => {
          const ziel = aufgabenziel(a)
          return (
            <li key={a.id}>
              <a className="tw-btn" href={ziel ? hrefFor(ziel) : '#/aufgaben'} title={a.text ?? undefined}>
                <span className={a.ueberfaellig ? 'tw-vorrat-faellig' : 'tw-muted'}>{a.ueberfaellig ? 'überfällig' : fristText(a.frist)}</span>
                <span className="tw-zuletzt-text">{`${a.typBezeichnung}: ${a.objekt ?? a.schluessel}`}</span>
              </a>
            </li>
          )
        })}
        <li><a className="tw-btn" href="#/aufgaben">{liste.treffer > liste.zeilen.length ? `Alle ${formatNumber(liste.treffer, 0)} anzeigen` : 'Zur Liste'}</a></li>
      </ul>
    </nav>
  )
}
