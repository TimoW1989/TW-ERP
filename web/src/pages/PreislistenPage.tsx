import { useCallback, useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { ABLAUF_TEXT, BASISWAHL, getPreiseinstellung, preislistenUrl, STAND, updatePreiseinstellung, type Ablaufverhalten, type Listenstand, type Preisbasis, type Preiseinstellung, type PreislisteZeile } from '../lib/preise'
import { hrefFor, type Route } from '../lib/router'

const STAENDE = (Object.keys(STAND) as Listenstand[]).map((s) => ({ wert: s, text: STAND[s].text }))
const GELTUNG = [{ wert: 'true', text: 'Standardlisten' }, { wert: 'false', text: 'Kundenpreisblätter' }]

/** Preislisten finden (VK12, VK13): eine Zeile je Version; Abgelöstes und Zurückgezogenes nur auf Wunsch. */
export function PreislistenPage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', stand: '', standard: '' }, 'nummer')
  const { liste, aktuell, fehler } = useListe<Listenseite<PreislisteZeile>>(preislistenUrl({ ...filter, sortierung, seite }), blaettere)
  const [einstellung, setEinstellung] = useState(false)
  const oeffne = useCallback((l: PreislisteZeile): Route => ({ page: 'preisliste', nummer: l.nummer, version: l.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) }), [nurAnzeigen])
  const zeilen = liste?.zeilen ?? []
  const auswahl = (id: string, label: string, wert: string, leer: string, eintraege: { wert: string; text: string }[], onWahl: (w: string) => void) => (
    <div className="tw-field">
      <label htmlFor={id} className="tw-label">{label}</label>
      <div className="tw-control tw-control-select"><Auswahlliste id={id} leer={leer} value={wert} onChange={(e) => onWahl(e.target.value)} eintraege={eintraege} /></div>
    </div>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Preislisten</h1>
          <p className="tw-objhead-sub">Standardpreise und Kundenpreisblätter; der Preis des Kunden geht immer vor</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('preise.regel.aendern') ? <button type="button" className="tw-btn" onClick={() => setEinstellung(true)}>Einstellungen</button> : null}
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'preisauskunft' })}>Preisauskunft</button>
          {darf('preise.liste.aendern') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'preisliste-anlegen' })}>Preisliste anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Preislisten nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="vk-suche" placeholder="Nummer, Bezeichnung oder Kunde" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(l) => onOpen(oeffne(l))} />
          {auswahl('vk-geltung', 'Gilt für', filter.standard, 'Alle', GELTUNG, (standard) => setze({ standard }))}
          {auswahl('vk-stand', 'Stand', filter.stand, 'Aktuelle', STAENDE, (stand) => setze({ stand }))}
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Versionen" einzahl="Version" />
        </div>
        <section className="tw-card" aria-labelledby="vk-liste-titel">
          <h2 id="vk-liste-titel" className="tw-visually-hidden">Preislisten</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="vk-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Bezeichnung</Sortierkopf>
                  <Sortierkopf feld="kundenname" sortierung={sortierung} onSortiere={sortiere}>Gilt für</Sortierkopf>
                  <Sortierkopf feld="gueltigAb" sortierung={sortierung} onSortiere={sortiere}>Gültig ab</Sortierkopf>
                  <Sortierkopf feld="gueltigBis" sortierung={sortierung} onSortiere={sortiere}>Gültig bis</Sortierkopf>
                  <th scope="col">Stand</th>
                  <th scope="col" className="tw-end">Zeilen</th>
                  <Sortierkopf feld="geaendertAm" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Geändert am</Sortierkopf>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((l) => (
                  <tr key={l.id} className="tw-row-link" onClick={() => onOpen(oeffne(l))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(l))} onClick={(e) => e.stopPropagation()}>{l.nummer}/{l.versionsnummer}</a></td>
                    <td className="tw-cell-wrap">{l.bezeichnung}</td>
                    <td className="tw-cell-wrap">{l.kunde ? `${l.kunde} ${l.kundenname ?? ''}` : 'alle Kunden'}</td>
                    <td>{formatDate(l.gueltigAb)}</td>
                    <td>{l.gueltigBis ? formatDate(l.gueltigBis) : 'offen'}</td>
                    <td className="tw-nowrap"><StatusBadge tone={STAND[l.stand].tone}>{STAND[l.stand].text}</StatusBadge></td>
                    <td className="tw-end">{l.zeilen}</td>
                    <td className="tw-end" data-geaendert>{formatTag(l.geaendertAm)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={8} leer={liste.gesamt === 0} leerText="Noch keine Preisliste. Mit einer Standardliste beginnen; sie gilt für alle Kunden ohne eigene Preise." text="Keine Preisliste passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} />
                ) : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
      {einstellung ? <Einstellungsdialog onFertig={() => setEinstellung(false)} /> : null}
    </div>
  )
}

/** Regeln der Preisfindung, die der Betrieb wählt. */
function Einstellungsdialog({ onFertig }: { onFertig: () => void }) {
  const [e, setE] = useState<Preiseinstellung | null>(null)
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getPreiseinstellung(ctrl.signal).then(setE, (x: unknown) => { if (!ctrl.signal.aborted) setMeldung(fehlertext(x)) })
    return () => ctrl.abort()
  }, [])
  const sichern = async () => {
    if (!e || laeuft) return
    setLaeuft(true)
    try {
      await updatePreiseinstellung(e)
      onFertig()
    } catch (x) {
      setLaeuft(false)
      setMeldung(x instanceof ApiError && x.status === 409 ? `${fehlertext(x)} Bitte den Dialog neu öffnen.` : fehlertext(x))
    }
  }
  return (
    <Dialog id="vk-einstellung" formular titel="Einstellungen der Preisfindung" onAbbruch={onFertig}>
      <form className="tw-form" noValidate onSubmit={(x) => { x.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        {e ? (
          <>
            <Field id="vk-ablauf" label="Wenn das Preisblatt eines Kunden abgelaufen ist" hint="Die Preisauskunft warnt in jedem Fall">
              <Auswahlliste id="vk-ablauf" value={e.abgelaufenesKundenblatt} onChange={(x) => setE({ ...e, abgelaufenesKundenblatt: x.target.value as Ablaufverhalten })} eintraege={(Object.keys(ABLAUF_TEXT) as Ablaufverhalten[]).map((w) => ({ wert: w, text: ABLAUF_TEXT[w] }))} {...fieldAria('vk-ablauf', null, 'h')} />
            </Field>
            <Field id="vk-basis" label="Neue Preisgruppen rechnen je" hint="Vorbelegung, je Zeile änderbar">
              <Auswahlliste id="vk-basis" value={e.basisvorgabe} onChange={(x) => setE({ ...e, basisvorgabe: x.target.value as Preisbasis })} eintraege={BASISWAHL} {...fieldAria('vk-basis', null, 'h')} />
            </Field>
            <label className="tw-check"><input type="checkbox" checked={e.freigabeDurchAndere} onChange={(x) => setE({ ...e, freigabeDurchAndere: x.target.checked })} />Freigeben muss jemand anderes als wer die Version bearbeitet hat</label>
          </>
        ) : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" data-startfokus onClick={onFertig}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={!e || laeuft}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}
