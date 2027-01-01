import { useEffect, useRef, useState } from 'react'
import type { Ich } from '../lib/api'
import { darf, UPDATE_AUSFUEHREN } from '../lib/benutzer'
import { restzeit, sicherungswarnung, useJetzt, useUpdatehinweis, zertifikatwarnung, type Anzeige } from '../lib/update'
import { MessageStrip } from './MessageStrip'
import { Updateschritte } from './Updateschritte'

/** Danach stimmt vermutlich etwas nicht: üblich sind ein bis drei Minuten. */
const LANGE_MS = 10 * 60_000

/**
 * Update-Hinweis für alle Angemeldeten; steht einmal in App.tsx. Vor dem Start ein Streifen mit Restzeit, während des Updates
 * ein Dialog über der Seite (Eingaben bleiben stehen, die Seite verbindet sich selbst wieder), danach Ergebnis und Neuladen.
 * Ohne Update steht hier für Systemverwalter die Warnungen zur nächtlichen Sicherung und zum Zertifikat; auf der Update-Seite selbst stehen sie ausführlich.
 */
export function Updatehinweis({ ich, version, aufUpdateseite = false }: { ich: Ich; version: string; aufUpdateseite?: boolean }) {
  const { anzeige, uhr, sicherung, zertifikat, schliessen } = useUpdatehinweis(version)
  const jetzt = useJetzt(anzeige.art === 'geplant' || anzeige.art === 'gesperrt') + uhr
  switch (anzeige.art) {
    case 'keine': {
      if (aufUpdateseite) return null
      return (
        <>
          <Warnstreifen warnung={sicherungswarnung(sicherung)} fall={`${sicherung?.warnung} ${sicherung?.zuletzt}`} />
          <Warnstreifen warnung={zertifikatwarnung(zertifikat)} fall={`${zertifikat?.warnung} ${zertifikat?.gueltigBis}`} />
        </>
      )
    }
    case 'geplant': return (
      <Streifen>
        <MessageStrip tone="warning" title={`Update ${restzeit(anzeige.lauf.faelligAm, jetzt)}, bitte sichern.`}
          actions={darf(ich, UPDATE_AUSFUEHREN) ? <a className="tw-link" href="#/update">Zum Update</a> : undefined}>
          TW-ERP wird auf Version {anzeige.lauf.auf} aktualisiert und ist dann einige Minuten nicht erreichbar.
        </MessageStrip>
      </Streifen>
    )
    case 'beginnt': return (
      <Streifen>
        <MessageStrip tone="warning" title="Update beginnt, bitte jetzt sichern.">Das Paket für Version {anzeige.lauf.auf} wird geladen. Gleich danach hält TW-ERP an.</MessageStrip>
      </Streifen>
    )
    case 'gesperrt': return <Sperre anzeige={anzeige} lange={jetzt - uhr - anzeige.seit > LANGE_MS} />
    case 'neu': return (
      <Streifen>
        <MessageStrip tone="positive" title={`TW-ERP läuft jetzt mit Version ${anzeige.version}.`}
          actions={<button type="button" className="tw-btn" onClick={() => window.location.reload()}>Neu laden</button>}>
          Diese Seite stammt noch von der vorigen Version. Offene Eingaben erst sichern, dann neu laden.
        </MessageStrip>
      </Streifen>
    )
    case 'zurueck': return (
      <Streifen>
        <MessageStrip tone="information" title={`Das Update auf ${anzeige.auf} wurde nicht eingespielt.`} onClose={schliessen}
          actions={darf(ich, UPDATE_AUSFUEHREN) ? <a className="tw-link" href="#/update">Grund ansehen</a> : undefined}>
          TW-ERP läuft weiter mit Version {version}. Ihre Eingaben auf dieser Seite sind noch da.
        </MessageStrip>
      </Streifen>
    )
  }
}

/** Warnung für Systemverwalter. Weggeklickt bleibt sie weg, bis ein anderer Fall eintritt oder die Seite neu lädt. */
function Warnstreifen({ warnung, fall }: { warnung: { titel: string; text: string } | null; fall: string }) {
  const [gesehen, setGesehen] = useState('')
  if (!warnung || fall === gesehen) return null
  return (
    <Streifen>
      <MessageStrip tone="warning" title={warnung.titel} onClose={() => setGesehen(fall)} actions={<a className="tw-link" href="#/update">Zum Update</a>}>
        {warnung.text} Was jetzt zu tun ist, steht auf der Seite „Update“.
      </MessageStrip>
    </Streifen>
  )
}

const Streifen = ({ children }: { children: React.ReactNode }) => <div className="tw-updatehinweis">{children}</div>

function Sperre({ anzeige, lange }: { anzeige: Extract<Anzeige, { art: 'gesperrt' }>; lange: boolean }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = dialog.current
    const vorher = document.activeElement
    if (d && !d.open) d.showModal()
    return () => {
      d?.close()
      if (vorher instanceof HTMLElement && vorher.isConnected) vorher.focus({ preventScroll: true })
    }
  }, [])
  const { lauf, getrennt } = anzeige
  const zurueck = lauf.schritt === 'rueckfall'
  return (
    <dialog ref={dialog} className="tw-dialog tw-frage tw-updatesperre" aria-labelledby="updatesperre-titel" aria-describedby="updatesperre-text"
      onCancel={(e) => e.preventDefault()} onKeyDown={(e) => { e.stopPropagation(); if (e.key === 'Escape' || e.key === 'F3') e.preventDefault() }}>
      {/* Fokus auf den Titel: es gibt nichts zu bedienen, und der Titel wird so vorgelesen. */}
      <h2 id="updatesperre-titel" className="tw-frage-titel" tabIndex={-1} autoFocus>TW-ERP wird aktualisiert</h2>
      <p id="updatesperre-text">
        {zurueck ? 'Das Update ist gescheitert, die vorige Version wird wiederhergestellt.' : `Version ${lauf.auf} wird eingespielt. Das dauert meist ein bis drei Minuten.`}
        {' '}Diese Seite bitte offen lassen: Ihre Eingaben bleiben stehen, und sie verbindet sich von selbst wieder.
      </p>
      <Updateschritte schritt={lauf.schritt} />
      <p role="status" className="tw-caption">{getrennt ? 'TW-ERP startet neu, Verbindung wird wiederhergestellt …' : 'Verbunden.'}</p>
      {lange ? <MessageStrip tone="warning" title="Das dauert länger als üblich.">Bitte den Systemverwalter informieren.</MessageStrip> : null}
    </dialog>
  )
}
