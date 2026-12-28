import { useEffect, useRef, useState } from 'react'
import { aenderungText, angebotskennung, getKopievorschau, kopiere, type Angebot, type Kopierart, type Kopiemenge, type Kopieposition, type Kopierwunsch, type Kopievorschau } from '../../lib/angebot'
import { fehlertext } from '../../lib/api'
import { formatDate } from '../../lib/datum'
import { feldwert } from '../../lib/format'
import { geldText } from '../../lib/preise'
import type { Route } from '../../lib/router'
import { meldeNachWechsel } from '../../lib/seitenmeldung'
import { Dialog } from '../Dialog'
import { MessageStrip } from '../MessageStrip'
import { Partnerwahl } from '../partner/Partnerwahl'

const PAUSE_MS = 250
const geld = (preis: number | null, preiseinheit: number, waehrung: string) => (preis === null ? '–' : `${geldText(preis, waehrung)}${preiseinheit === 1 ? '' : ` je ${feldwert(preiseinheit)}`}`)

/**
 * Angebot kopieren: Der Server sagt, was mitkommt und was es heute kostet; geändert wird hier nur die Auswahl. Jede Änderung holt die Vorschau neu, angelegt wird erst mit dem Knopf.
 * `art` null: Der Server schlägt die offenen Positionen vor, wenn es welche gibt.
 */
export function Kopierdialog({ a, art, onAbbruch, onFertig }: { a: Pick<Angebot, 'id' | 'nummer' | 'versionsnummer' | 'kunde'>; art: Kopierart | null; onAbbruch: () => void; onFertig: (ziel: Route) => void }) {
  const [wunsch, setWunsch] = useState<Kopierwunsch>({ art, positionen: null, partner: null, kunde: null, handpreise: false })
  const [stand, setStand] = useState<{ wunsch: Kopierwunsch; v: Kopievorschau } | null>(null)
  const [meldung, setMeldung] = useState<{ wunsch: Kopierwunsch; text: string } | null>(null)
  const [sucht, setSucht] = useState(false)
  const [laeuft, setLaeuft] = useState(false)
  /** Aus der ersten Vorschau und dann immer derselbe: Auch ein Klick nach einer verlorenen Antwort legt kein zweites an. */
  const schluessel = useRef<string | null>(null)
  const erste = useRef(true)

  useEffect(() => {
    if (sucht) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => {
      erste.current = false
      getKopievorschau(a.id, wunsch, ctrl.signal).then((v) => { schluessel.current ??= v.schluessel; setStand({ wunsch, v }); setMeldung(null) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ wunsch, text: fehlertext(e) }) })
    }, erste.current ? 0 : PAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [a.id, wunsch, sucht])

  const v = stand?.v ?? null
  const aktuell = stand?.wunsch === wunsch && !sucht
  const gewaehlt = new Set(wunsch.positionen ?? v?.positionen.filter((p) => p.uebernehmen).map((p) => p.nummer) ?? [])
  const kommtMit = (p: Kopieposition) => gewaehlt.has(p.nummer) && (p.teil === null || gewaehlt.has(p.teil))
  const anzahl = v?.positionen.filter(kommtMit).length ?? 0
  const setze = (teil: Partial<Kopierwunsch>) => setWunsch((w) => ({ ...w, ...teil }))
  const waehle = (p: Kopieposition, ja: boolean) => {
    const neu = new Set(gewaehlt)
    if (ja) neu.add(p.nummer)
    else neu.delete(p.nummer)
    setze({ positionen: [...neu] })
  }
  const bereit = !laeuft && v !== null && aktuell && anzahl > 0 && v.sperre === null
  const lege = async () => {
    if (!bereit || !schluessel.current) return
    setLaeuft(true)
    try {
      const neu = await kopiere(a.id, { ...wunsch, art: v.art, positionen: [...gewaehlt] }, v.version, schluessel.current)
      meldeNachWechsel(`Angebot ${neu.nummer} angelegt.`, `Aus ${angebotskennung(a)}, mit den Preisen von heute. Prüfen und ausgeben.`)
      onFertig({ page: 'angebot', nummer: neu.nummer, version: neu.versionsnummer })
    } catch (e) {
      setLaeuft(false)
      setMeldung({ wunsch, text: fehlertext(e) })
    }
  }
  const offene = v?.art === 'Offene'
  return (
    <Dialog id="va-kopie" formular titel={offene ? `Offene Positionen aus ${angebotskennung(a)} in ein neues Angebot` : `Angebot ${angebotskennung(a)} kopieren`} text="Neuer Entwurf mit eigener Nummer und den Preisen von heute. Das alte Angebot bleibt, wie es ist." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void lege() }}>
        {meldung?.wunsch === wunsch ? <MessageStrip tone="negative" title={v && aktuell ? 'Nicht angelegt.' : 'Keine Vorschau.'}>{meldung.text}</MessageStrip> : null}
        {v?.sperre && aktuell ? <MessageStrip tone="negative" title="Für diesen Kunden gibt es kein Angebot.">{v.sperre}</MessageStrip> : null}
        <Partnerwahl id="va-kopie-kunde" label="Für einen anderen Kunden (optional)" rolle="Kunde" value={wunsch.partner ?? ''} hint={`Leer: weiter für „${a.kunde}“`} disabled={laeuft}
          onChange={(nr) => setze({ partner: nr || null, ...(nr ? { kunde: null } : {}) })} onText={(name) => setze({ kunde: name || null })} onSucht={setSucht} />
        {v?.offeneMoeglich ? (
          <label className="tw-check"><input type="checkbox" checked={offene} disabled={laeuft} onChange={(e) => setze({ art: e.target.checked ? 'Offene' : 'Alles', positionen: null })} />Nur, was noch offen ist</label>
        ) : null}
        {v && v.handpreise > 0 ? (
          <label className="tw-check"><input type="checkbox" checked={wunsch.handpreise} disabled={laeuft || !v.darfHandpreise} onChange={(e) => setze({ handpreise: e.target.checked })} />
            {`Nachlässe und Preise von Hand übernehmen (${v.handpreise} ${v.handpreise === 1 ? 'Zeile' : 'Zeilen'})${v.darfHandpreise ? '' : '; dafür fehlt Ihnen das Recht'}`}</label>
        ) : null}
        {v ? (
          <>
            <div className="tw-tabelle-region tw-kopie" tabIndex={0} role="region" aria-label="Was übernommen wird">
              <table className="tw-table" aria-label="Positionen der Kopie" aria-busy={!aktuell || undefined}>
                <thead><tr><th scope="col">Position</th><th scope="col" className="tw-end">Menge</th><th scope="col" className="tw-end">Bisher</th><th scope="col" className="tw-end">Heute</th><th scope="col" className="tw-end">Änderung</th></tr></thead>
                {v.positionen.map((p) => <Zeilen key={p.nummer} p={p} v={v} mit={kommtMit(p)} ohneTeil={p.teil !== null && !gewaehlt.has(p.teil)} gesperrt={laeuft} onWaehle={(ja) => waehle(p, ja)} />)}
              </table>
            </div>
            {v.hinweise.length > 0 ? <ul className="tw-list-plain">{v.hinweise.map((h) => <li key={h} className="tw-caption">{h}</li>)}</ul> : null}
            <p className="tw-caption" role="status">{`${anzahl === 1 ? '1 Position kommt' : `${anzahl} Positionen kommen`} mit; gültig bis ${formatDate(v.gueltigBis)}${v.sprache === 'en' ? ', Beleg auf Englisch' : ''}.`}</p>
          </>
        ) : meldung ? null : <p className="tw-muted" role="status">Vorschau wird geholt …</p>}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" data-startfokus aria-disabled={!bereit || undefined}>Entwurf anlegen</button>
        </div>
      </form>
    </Dialog>
  )
}

function Zeilen({ p, v, mit, ohneTeil, gesperrt, onWaehle }: { p: Kopieposition; v: Kopievorschau; mit: boolean; ohneTeil: boolean; gesperrt: boolean; onWaehle: (ja: boolean) => void }) {
  const artikel = [p.artikel ?? p.zeichnungsnummer, p.index ? `Index ${p.index}` : null].filter(Boolean).join(' ')
  const texte = [p.grund, ohneTeil && p.grund === null ? `kommt nur mit Position ${p.teil ?? ''}` : null, ...(mit || p.grund === null ? p.hinweise : [])].filter((x): x is string => Boolean(x))
  const zeilen: (Kopiemenge | null)[] = p.mengen.length > 0 ? p.mengen : [null]
  return (
    <tbody className={mit ? undefined : 'tw-kopie-ohne'}>
      {zeilen.map((z, i) => (
        <tr key={i}>
          {i > 0 ? null : (
            <td className="tw-cell-wrap" rowSpan={zeilen.length}>
              <label className="tw-check"><input type="checkbox" checked={mit} disabled={gesperrt || ohneTeil} aria-label={`Position ${p.nummer} übernehmen, ${p.bezeichnung}`} onChange={(e) => onWaehle(e.target.checked)} />
                <span>{`${p.nummer} ${p.bezeichnung}`}{artikel ? <span className="tw-caption tw-kopie-text">{artikel}</span> : null}{texte.map((t) => <span key={t} className="tw-caption tw-kopie-text">{t}</span>)}</span></label>
            </td>
          )}
          {z === null ? <td colSpan={4} /> : (
            <>
              <td className="tw-end tw-nowrap">{`${feldwert(z.menge)} ${z.einheitText}`}</td>
              <td className="tw-end tw-nowrap">{geld(z.altpreis, z.altpreiseinheit, v.altwaehrung)}{z.handpreis ? <span className="tw-caption tw-kopie-text">{z.handpreis}</span> : null}</td>
              <td className={z.hinweis ? 'tw-end tw-cell-wrap' : 'tw-end tw-nowrap'}>{z.preis === null && z.hinweis ? <span className="tw-caption">{z.hinweis}</span> : geld(z.preis, z.preiseinheit, v.waehrung)}</td>
              <td className="tw-end tw-nowrap">{aenderungText(z.aenderung) || '–'}</td>
            </>
          )}
        </tr>
      ))}
    </tbody>
  )
}
