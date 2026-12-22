import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import type { ArbeitsplatzAuswahl, Detailauftrag, Detailergebnis, Technologiebeschreibung } from '../lib/api'
import { detailFormularAus, mitVorgabe, technologielage, type DetailFormular } from '../lib/detailFormular'
import type { Detailvorgabe } from '../lib/materialFormular'
import { SONSTIGE } from '../lib/technologie'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { DetailEditor } from './DetailEditor'
import { MessageStrip } from './MessageStrip'

/**
 * Detailkalkulation eines Arbeitsgangs (KA02, F6). Die Technologie kommt vom Arbeitsplatz; hat er mehrere, ist die
 * Haupttechnologie vorgeschlagen. Ohne Arbeitsplatz wird sie zuerst gewählt, vorher gibt es keine Angaben und keine Vorbelegung.
 * Kopf, Elemente und Tabellen zeichnet DetailEditor aus der Beschreibung der Technologie; ohne Baustein steht hier ein Hinweis und
 * die Zeiten kommen von Hand. Eingaben bleiben je Technologie erhalten, solange der Dialog offen ist.
 * Mit `nurLesen` (Recht zum Ändern fehlt) zeigt er dasselbe ohne Eingaben und ohne Übernehmen.
 */
export function DetailDialog({ ag, arbeitsplatz, platz, detail, vorgabe = null, technologien, nurLesen = false, onUebernehmen, onAbbrechen, onVonHand, onArbeitsplatz }: {
  ag: string
  /** Nummer im Arbeitsgang; `platz` ist der Stammsatz dazu (fehlt bei unbekannter oder gesperrter Nummer). */
  arbeitsplatz: string | null
  platz: ArbeitsplatzAuswahl | null
  detail: Detailauftrag | null
  /** Schon bekannt aus Artikel und Material: füllt ein neues Detail vor, ein gespeichertes bleibt, wie es ist. */
  vorgabe?: Detailvorgabe | null
  technologien: readonly Technologiebeschreibung[]
  nurLesen?: boolean
  onUebernehmen: (detail: Detailauftrag, ergebnis: Detailergebnis) => void
  onAbbrechen: () => void
  /** Zeiten im Arbeitsgang eintragen; mit `verwerfen` entfällt das vorhandene Detail. */
  onVonHand: (verwerfen: boolean) => void
  onArbeitsplatz: () => void
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const finde = (kennung: string | null) => technologien.find((t) => t.kennung === kennung) ?? null
  const lage = useMemo(() => technologielage(detail, (platz?.technologien ?? []).map((t) => t.kennung), technologien.map((t) => t.kennung)), [detail, platz, technologien])
  const [kennung, setKennung] = useState(lage.start)
  /** Formular je Technologie und sein Stand beim Öffnen: Wechseln und Zurückwechseln verliert nichts. */
  const [formen, setFormen] = useState<Readonly<Record<string, DetailFormular>>>(() => {
    const t = finde(lage.start)
    return t?.baustein ? { [t.kennung]: mitVorgabe(detailFormularAus(detail, t), detail ? null : vorgabe, t) } : {}
  })
  const [geoeffnet, setGeoeffnet] = useState<Readonly<Record<string, string>>>(() => Object.fromEntries(Object.entries(formen).map(([k, f]) => [k, formularstand(f)])))
  useUngesichert(!nurLesen && Object.entries(formen).some(([k, f]) => formularstand(f) !== geoeffnet[k]))

  useEffect(() => {
    const d = dialog.current
    if (d && !d.open) d.showModal()
  }, [])

  const waehle = (neu: string) => {
    const t = finde(neu)
    setKennung(neu)
    if (!t?.baustein || formen[neu]) return
    const f = mitVorgabe(detailFormularAus(detail?.technologie === neu ? detail : null, t), detail?.technologie === neu ? null : vorgabe, t)
    setFormen((x) => ({ ...x, [neu]: f }))
    setGeoeffnet((x) => ({ ...x, [neu]: formularstand(f) }))
  }

  const technologie = finde(kennung)
  const form = kennung ? formen[kennung] : undefined
  const name = (k: string) => finde(k)?.bezeichnung ?? platz?.technologien.find((t) => t.kennung === k)?.bezeichnung ?? k
  const titel = `Detailkalkulation Arbeitsgang ${ag}${kennung && kennung !== SONSTIGE ? ` · ${name(kennung)}` : ''}`
  const platztext = arbeitsplatz ? `Arbeitsplatz ${arbeitsplatz}${platz ? ` ${platz.bezeichnung}` : ''}` : 'kein Arbeitsplatz gewählt'
  const ohneTechnologie = arbeitsplatz !== null && (platz?.technologien ?? []).length === 0
  const herkunft = !kennung ? '' : lage.passtNicht && kennung === detail?.technologie ? ' · Technologie aus dem gespeicherten Detail' : (platz?.technologien.length ?? 0) > 0 ? ' · Technologie aus dem Arbeitsplatz' : ' · Technologie von Hand gewählt'

  const wahl = (aktiv: string | null) => (
    <div className="tw-techwahl" role="group" aria-label="Technologie">
      {(lage.wahl.length > 0 ? lage.wahl : technologien.map((t) => t.kennung)).map((k) => (
        <button key={k} type="button" className="tw-btn" aria-pressed={aktiv === null ? undefined : k === aktiv} onClick={() => waehle(k)}>{name(k)}</button>
      ))}
    </div>
  )
  const technologiezeile = !nurLesen && kennung && lage.wahl.length > 0 ? (
    <div className="tw-detail-wahl">
      <span className="tw-label" aria-hidden="true">Technologie</span>
      {wahl(kennung)}
      {lage.passtNicht && kennung === detail?.technologie ? (
        <MessageStrip tone="warning" title="Detail passt nicht zum Arbeitsplatz.">
          {`Es rechnet ${name(detail.technologie)}, der Arbeitsplatz ${arbeitsplatz} kann ${(platz?.technologien ?? []).map((t) => t.bezeichnung).join(', ')}. Das Detail bleibt unverändert, bis eine andere Technologie übernommen wird.`}
        </MessageStrip>
      ) : null}
    </div>
  ) : null

  return (
    <dialog ref={dialog} className="tw-dialog tw-detail" aria-labelledby="dk-titel" onCancel={(e) => { e.preventDefault(); onAbbrechen() }}>
      {technologie?.baustein && form ? (
        <DetailEditor
          key={technologie.kennung}
          titel={titel}
          untertitel={platztext + herkunft}
          technologie={technologie}
          technologiezeile={technologiezeile}
          arbeitsplatz={arbeitsplatz}
          form={form}
          setForm={(f) => setFormen((x) => { const alt = x[technologie.kennung]; return alt ? { ...x, [technologie.kennung]: f(alt) } : x })}
          nurLesen={nurLesen}
          onUebernehmen={onUebernehmen}
          onAbbrechen={onAbbrechen}
        />
      ) : (
        <>
          <header className="tw-detail-head">
            <div>
              <h2 id="dk-titel" className="tw-detail-title">{titel}</h2>
              <p className="tw-objhead-sub">{platztext + herkunft}</p>
            </div>
          </header>
          {technologiezeile}
          {kennung === null ? (
            <Leer titel="Technologie wählen">
              <p className="tw-muted">
                {ohneTechnologie ? `Am Arbeitsplatz ${arbeitsplatz} ist keine Technologie hinterlegt.` : 'Der Arbeitsgang hat noch keinen Arbeitsplatz.'}
                {' '}Angaben, Elemente und Richtwerte hängen von der Technologie ab; deshalb erscheinen sie erst nach der Wahl.
              </p>
              {nurLesen ? null : wahl(null)}
              {nurLesen ? null : ohneTechnologie
                ? <p className="tw-caption">Dauerhaft: Technologie am Arbeitsplatz pflegen (CR02).</p>
                : <p className="tw-caption">oder <button type="button" className="tw-link" onClick={onArbeitsplatz}>Arbeitsplatz im Arbeitsgang eintragen</button>, dann kommen Technologie und Vorgaben von dort.</p>}
            </Leer>
          ) : (
            <Leer titel={kennung === SONSTIGE ? 'Keine Detailkalkulation für diesen Arbeitsplatz' : `Für ${name(kennung)} gibt es noch keine Detailkalkulation`}>
              <p className="tw-muted">Rüstzeit tr und Stückzeit te direkt im Arbeitsgang eintragen.</p>
              {nurLesen ? null : (
                <div className="tw-techwahl">
                  <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onVonHand(false)}>Zeiten von Hand eintragen</button>
                  {detail ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => onVonHand(true)}>Vorhandenes Detail entfernen</button> : null}
                </div>
              )}
              {/* Von Hand gewählt: eine andere Technologie bleibt über die Zeile oben erreichbar. */}
            </Leer>
          )}
          <footer className="tw-detail-foot">
            <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>
              {nurLesen ? 'Schließen' : 'Abbrechen'} <span className="tw-btn-key" aria-hidden="true">Esc</span>
            </button>
          </footer>
        </>
      )}
    </dialog>
  )
}

function Leer({ titel, children }: { titel: string; children: ReactNode }) {
  return (
    <div className="tw-detail-leer">
      <div className="tw-leer">
        <h3 className="tw-detail-title">{titel}</h3>
        {children}
      </div>
    </div>
  )
}
