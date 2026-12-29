import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge, type BadgeTone } from '../components/StatusBadge'
import { fehlertext } from '../lib/api'
import { formatTag } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { PARTNERROLLEN, type Partnerrolle } from '../lib/partner'
import { hrefFor } from '../lib/router'
import {
  anzulegen, base64, fuehreImportAus, getImportlaeufe, getImportstamm, getImportvorschau, importhindernis, IMPORTVORLAGE, LEERE_WAHL,
  type Importbefund, type Importdatei, type Importlauf, type Importstamm, type Importvorschau, type Importwahl, type Importzeile,
} from '../lib/ueberfuehrung'
import { useUngesichert } from '../lib/ungesichert'

const BEFUND: Readonly<Record<Importbefund, { text: string; ton: BadgeTone }>> = {
  Neu: { text: 'neu', ton: 'positive' }, Vorhanden: { text: 'schon vorhanden', ton: 'neutral' }, Pruefen: { text: 'prüfen', ton: 'warning' }, Fehler: { text: 'Fehler', ton: 'negative' },
}
const REIHENFOLGE: readonly Importbefund[] = ['Fehler', 'Pruefen', 'Neu', 'Vorhanden']
const MAX_BYTES = 10 * 1024 * 1024
const n = (x: number) => formatNumber(x, 0)

/**
 * Kunden und Lieferanten aus einer CSV-Datei anlegen (BP08): Datei wählen, Spalten prüfen, Vorschau ansehen, anlegen. Der Server liest und prüft
 * bei jeder Änderung neu; angelegt wird alles Angekündigte zusammen oder nichts. Strg+Enter legt an.
 */
export function PartnerEinlesenPage() {
  const [stamm, setStamm] = useState<Importstamm | null>(null)
  const [laeufe, setLaeufe] = useState<Importlauf[]>([])
  const [stand, setStand] = useState(0)
  const [datei, setDatei] = useState<Importdatei | null>(null)
  const [wahl, setWahl] = useState<Importwahl>(LEERE_WAHL)
  /** Vorschau zu genau dieser Datei und Lesart; Entscheidungen je Zeile brauchen keine neue. */
  const [vorschau, setVorschau] = useState<{ zu: string; v: Importvorschau } | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [zieht, setZieht] = useState(false)
  const [legtAn, setLegtAn] = useState(false)
  const eingabe = useRef<HTMLInputElement>(null)
  useUngesichert(datei !== null)

  useEffect(() => { getImportstamm().then(setStamm, (e: unknown) => setMeldung({ tone: 'negative', title: 'Seite nicht geladen.', text: fehlertext(e) })) }, [])
  useEffect(() => { getImportlaeufe().then(setLaeufe, () => undefined) }, [stand])

  const lesart = datei ? JSON.stringify([wahl.zeichensatz, wahl.mitKopf, wahl.spalten, wahl.rolle, wahl.aktivWennVollstaendig, stand]) : null
  useEffect(() => {
    if (!datei || lesart === null) return
    const ctrl = new AbortController()
    getImportvorschau(datei, wahl, ctrl.signal).then(
      (v) => { if (!ctrl.signal.aborted) setVorschau({ zu: lesart, v }) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Datei nicht gelesen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
    // Die Entscheidungen je Zeile (anlegen, auslassen) ändern die Auswertung nicht.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [datei, lesart])

  const nimm = async (dateien: readonly File[]) => {
    const f = dateien[0]
    if (!f) return
    setMeldung(null)
    if (f.size > MAX_BYTES) { setMeldung({ tone: 'negative', title: 'Datei zu groß.', text: 'Höchstens 10 MB. In mehrere Dateien teilen.' }); return }
    try {
      const inhalt = base64(new Uint8Array(await f.arrayBuffer()))
      setVorschau(null)
      setWahl((w) => ({ ...LEERE_WAHL, rolle: w.rolle, aktivWennVollstaendig: w.aktivWennVollstaendig }))
      setDatei({ dateiname: f.name, inhalt })
    } catch { setMeldung({ tone: 'negative', title: 'Datei nicht gelesen.', text: 'Ist sie noch in einem anderen Programm geöffnet? Dort schließen und noch einmal wählen.' }) }
  }
  const verwerfen = () => { setDatei(null); setVorschau(null); setWahl(LEERE_WAHL) }
  const v = vorschau?.v ?? null
  const aktuell = v !== null && vorschau?.zu === lesart
  const hindernis = v ? importhindernis(v, wahl) : null
  const zahl = v ? anzulegen(v, wahl) : 0
  const bereit = aktuell && hindernis === null && !legtAn

  const anlegen = async () => {
    if (!datei || !v || !bereit) return
    setLegtAn(true)
    try {
      const r = await fuehreImportAus(datei, wahl, v)
      verwerfen()
      setMeldung({ tone: 'positive', title: `${n(r.angelegt)} Partner angelegt.`, text: `Nummern ${r.ersteNummer ?? ''} bis ${r.letzteNummer ?? ''}${r.vorhanden > 0 ? `, ${n(r.vorhanden)} gab es schon` : ''}${r.ausgelassen > 0 ? `, ${n(r.ausgelassen)} ausgelassen` : ''}.` })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nichts angelegt.', text: fehlertext(e) })
    } finally {
      setLegtAn(false)
      setStand((s) => s + 1)
    }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key !== 'Enter' || !(e.ctrlKey || e.metaKey) || document.querySelector('dialog[open]')) return
    e.preventDefault()
    void anlegen()
  })
  useEffect(() => {
    const taste = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', taste)
    return () => window.removeEventListener('keydown', taste)
  }, [])

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Partner einlesen</h1>
          <p className="tw-objhead-sub">Kunden und Lieferanten aus einer CSV-Datei anlegen; vorhandene Partner ändern sich nicht</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={IMPORTVORLAGE} download>Vorlage herunterladen</a>
          {datei ? <button type="button" className="tw-btn tw-btn-transparent" onClick={verwerfen}>Verwerfen</button> : null}
          {datei ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!bereit} onClick={() => void anlegen()}>{legtAn ? 'Wird angelegt …' : `${n(zahl)} Partner anlegen`} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Datei" id="card-im-datei">
          <div className="tw-card-note">
            <div className="tw-im-datei tw-im-ziel" data-ziehen={zieht || undefined} data-testid="im-ziel"
              onDragOver={(e) => { e.preventDefault(); setZieht(true) }} onDragLeave={() => setZieht(false)} onDrop={(e) => { e.preventDefault(); setZieht(false); void nimm([...e.dataTransfer.files]) }}>
              <input ref={eingabe} type="file" hidden accept=".csv,.txt,text/csv,text/plain" aria-label="CSV-Datei wählen" data-testid="im-datei" onChange={(e) => { const f = [...(e.target.files ?? [])]; e.target.value = ''; void nimm(f) }} />
              <button type="button" className={`tw-btn${datei ? '' : ' tw-btn-emphasized'}`} onClick={() => eingabe.current?.click()}>{datei ? 'Andere Datei wählen' : 'CSV-Datei wählen'}</button>
              {datei ? <strong>{datei.dateiname}</strong> : null}
              <span className="tw-caption" role="status">{datei ? (aktuell ? `${n(v.gesamt)} Zeilen gelesen` : 'wird gelesen …') : `oder hierher ziehen. Bis ${n(stamm?.maxZeilen ?? 10000)} Zeilen; die Datei selbst wird nicht gespeichert.`}</span>
            </div>
          </div>
          {datei && v ? (
            <div className="tw-filterbar">
              <div className="tw-field">
                <label htmlFor="im-rolle" className="tw-label">Rolle ohne eigene Angabe</label>
                <div className="tw-control tw-control-select"><Auswahlliste id="im-rolle" value={wahl.rolle} onChange={(e) => { const wert = e.target.value; setWahl((w) => ({ ...w, rolle: wert as Partnerrolle })) }} eintraege={PARTNERROLLEN.map((r) => ({ wert: r, text: r }))} /></div>
              </div>
              <div className="tw-field">
                <label htmlFor="im-satz" className="tw-label">Zeichensatz</label>
                <div className="tw-control tw-control-select"><Auswahlliste id="im-satz" value={wahl.zeichensatz ?? v.zeichensatz} onChange={(e) => { const wert = e.target.value; setWahl((w) => ({ ...w, zeichensatz: wert })) }} eintraege={stamm?.zeichensaetze ?? []} /></div>
              </div>
              <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={v.mitKopf} onChange={(e) => { const angehakt = e.target.checked; setWahl((w) => ({ ...w, mitKopf: angehakt, spalten: null })) }} />erste Zeile sind Überschriften</label>
              <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={wahl.aktivWennVollstaendig} onChange={(e) => { const angehakt = e.target.checked; setWahl((w) => ({ ...w, aktivWennVollstaendig: angehakt })) }} />vollständige gleich aktiv anlegen (Bestandskunden)</label>
            </div>
          ) : null}
          {datei && v?.hinweise.map((h) => <p key={h} className="tw-card-note tw-caption">{h}</p>)}
        </Card>
        {datei && v && v.spalten.length > 0 ? <Spalten v={v} stamm={stamm} onFeld={(i, feld) => setWahl((w) => ({ ...w, spalten: v.spalten.map((s, j) => (j === i ? feld : s.feld)) }))} /> : null}
        {datei && v?.problem ? <MessageStrip tone="warning" title="So lässt sich die Datei noch nicht einlesen.">{v.problem}</MessageStrip> : null}
        {datei && v && !v.problem ? <Zeilen v={v} wahl={wahl} setWahl={setWahl} hindernis={hindernis} zeilenJeArt={stamm?.zeilenJeArt ?? 500} /> : null}
        {!datei && stamm ? <Felderhilfe stamm={stamm} /> : null}
        {laeufe.length > 0 ? <Letzte laeufe={laeufe} /> : null}
      </div>
    </div>
  )
}

function Spalten({ v, stamm, onFeld }: { v: Importvorschau; stamm: Importstamm | null; onFeld: (i: number, feld: string) => void }) {
  const personen = v.spalten.filter((s) => s.person && s.feld === 'Ignorieren').map((s) => `„${s.kopf}“`)
  return (
    <Card title="Spalten" id="card-im-spalten" actions={v.gemerkt ? <span className="tw-caption">Zuordnung vom letzten Import übernommen</span> : undefined}>
      <div className="tw-card-note">
        {personen.length > 0 ? <p className="tw-caption">{`${personen.join(', ')}: personenbezogen, wird nicht gelesen. Nur zuordnen, wenn die Angaben gebraucht werden.`}</p> : null}
        <div className="tw-an-spalten">
          {v.spalten.map((s, i) => (
            <div key={`${i}-${s.kopf}`} className="tw-field">
              <label htmlFor={`im-sp-${i}`} className="tw-label">{s.kopf}</label>
              <div className="tw-control tw-control-select">
                <Auswahlliste id={`im-sp-${i}`} value={s.feld === 'Ignorieren' ? '' : s.feld} leer="nicht einlesen" onChange={(e) => onFeld(i, e.target.value || 'Ignorieren')} eintraege={stamm?.felder.map((f) => ({ wert: f.wert, text: f.text })) ?? []} />
              </div>
              <span className="tw-caption tw-an-beispiel" title={s.beispiele.join(', ')}>{s.beispiele.join(', ') || 'leer'}</span>
            </div>
          ))}
        </div>
      </div>
    </Card>
  )
}

function Zeilen({ v, wahl, setWahl, hindernis, zeilenJeArt }: { v: Importvorschau; wahl: Importwahl; setWahl: (f: (w: Importwahl) => Importwahl) => void; hindernis: string | null; zeilenJeArt: number }) {
  const anzahl: Readonly<Record<Importbefund, number>> = { Fehler: v.fehler, Pruefen: v.pruefen, Neu: v.neu, Vorhanden: v.vorhanden }
  const [gewaehlt, setAnsicht] = useState<Importbefund | null>(null)
  // Zuerst, was eine Entscheidung braucht.
  const ansicht = gewaehlt && anzahl[gewaehlt] > 0 ? gewaehlt : (REIHENFOLGE.find((b) => anzahl[b] > 0) ?? 'Neu')
  const zeilen = v.zeilen.filter((z) => z.befund === ansicht)
  const schalte = (z: Importzeile) => setWahl((w) => ({ ...w, anlegen: w.anlegen.includes(z.zeile) ? w.anlegen.filter((x) => x !== z.zeile) : [...w.anlegen, z.zeile] }))
  return (
    <Card title={`Vorschau: ${n(v.gesamt)} ${v.gesamt === 1 ? 'Zeile' : 'Zeilen'}`} id="card-im-vorschau">
      <div className="tw-form-row tw-an-auswahl">
        <div className="tw-form-row" role="group" aria-label="Zeilen anzeigen">
          {REIHENFOLGE.map((b) => <button key={b} type="button" className="tw-btn" aria-pressed={ansicht === b} disabled={anzahl[b] === 0} onClick={() => setAnsicht(b)}>{`${BEFUND[b].text} (${n(anzahl[b])})`}</button>)}
        </div>
        {v.fehler > 0 ? <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={wahl.fehlerAuslassen} onChange={(e) => { const angehakt = e.target.checked; setWahl((w) => ({ ...w, fehlerAuslassen: angehakt })) }} />Fehlerhafte Zeilen auslassen</label> : null}
        {v.pruefen > 0 ? <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={wahl.alleAnlegen} onChange={(e) => { const angehakt = e.target.checked; setWahl((w) => ({ ...w, alleAnlegen: angehakt })) }} />alle Prüffälle anlegen</label> : null}
      </div>
      <p className="tw-card-note tw-caption" role="status">{hindernis ?? (v.pruefen > 0 && !wahl.alleAnlegen ? 'Prüffälle ohne Haken bleiben aus; gibt es die Firma schon, ist das richtig.' : 'Bereit zum Anlegen.')}</p>
      <div className="tw-tabelle-region tw-im-region">
        <table className="tw-table" aria-labelledby="card-im-vorschau">
          <thead><tr><th scope="col" className="tw-end">Zeile</th><th scope="col">Name</th><th scope="col">Ort</th><th scope="col">Rolle</th><th scope="col">Befund</th><th scope="col">Bemerkung</th></tr></thead>
          <tbody>
            {zeilen.map((z) => (
              <tr key={z.zeile}>
                <td className="tw-end">{z.zeile}</td>
                <td className="tw-cell-wrap">{z.name ?? '–'}</td>
                <td className="tw-cell-wrap">{z.ort ?? '–'}</td>
                <td>{z.rollen.join(', ')}{z.aktiv ? ' (aktiv)' : ''}</td>
                <td>
                  {z.befund === 'Pruefen'
                    ? <label className="tw-check"><input type="checkbox" aria-label={`Zeile ${z.zeile} trotzdem anlegen`} checked={wahl.alleAnlegen || wahl.anlegen.includes(z.zeile)} disabled={wahl.alleAnlegen} onChange={() => schalte(z)} />trotzdem anlegen</label>
                    : <StatusBadge tone={BEFUND[z.befund].ton}>{BEFUND[z.befund].text}</StatusBadge>}
                </td>
                <td className="tw-cell-wrap">
                  {[...z.meldungen, z.grund, ...z.hinweise].filter(Boolean).join(' · ') || '–'}
                  {z.partner ? <> <a className="tw-link" href={hrefFor({ page: 'partner', nummer: z.partner, nurAnzeigen: true })} target="_blank" rel="noreferrer" aria-label={`Partner ${z.partner} öffnen`}>öffnen</a></> : null}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {zeilen.length < anzahl[ansicht] ? <p className="tw-card-note tw-caption">{`Gezeigt sind die ersten ${n(zeilen.length)} von ${n(anzahl[ansicht])}${ansicht === 'Neu' ? '; die übrigen sind ebenso geprüft' : ansicht === 'Pruefen' ? `. Mehr als ${n(zeilenJeArt)} lassen sich nur gemeinsam entscheiden` : ''}.`}</p> : null}
    </Card>
  )
}

function Felderhilfe({ stamm }: { stamm: Importstamm }) {
  return (
    <Card title="Was eingelesen wird" id="card-im-felder">
      <p className="tw-card-note tw-caption">Pflicht ist nur der Name. Übliche Überschriften erkennt das System; was es nicht erkennt, lässt sich nach dem Wählen der Datei zuordnen.</p>
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby="card-im-felder">
          <thead><tr><th scope="col">Spalte</th><th scope="col">Inhalt</th></tr></thead>
          <tbody>{stamm.felder.map((f) => <tr key={f.wert}><td>{f.text}</td><td className="tw-cell-wrap">{[f.hilfe, f.person ? 'personenbezogen, nur auf ausdrücklichen Wunsch' : ''].filter(Boolean).join('; ') || '–'}</td></tr>)}</tbody>
        </table>
      </div>
    </Card>
  )
}

function Letzte({ laeufe }: { laeufe: Importlauf[] }) {
  return (
    <Card title="Letzte Importe" id="card-im-laeufe">
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby="card-im-laeufe">
          <thead><tr><th scope="col">Eingelesen</th><th scope="col">Datei</th><th scope="col" className="tw-end">Zeilen</th><th scope="col" className="tw-end">Angelegt</th><th scope="col" className="tw-end">Schon vorhanden</th><th scope="col" className="tw-end">Ausgelassen</th><th scope="col">Nummern</th></tr></thead>
          <tbody>
            {laeufe.map((l) => (
              <tr key={l.id}>
                <td data-geaendert>{`${formatTag(l.ausgefuehrtAm)} ${l.ausgefuehrtVon}`}</td>
                <td className="tw-cell-wrap">{l.dateiname}</td>
                <td className="tw-end">{n(l.zeilen)}</td>
                <td className="tw-end">{n(l.angelegt)}</td>
                <td className="tw-end">{n(l.vorhanden)}</td>
                <td className="tw-end">{n(l.ausgelassen)}</td>
                <td className="tw-mono">{l.ersteNummer ? `${l.ersteNummer}–${l.letzteNummer ?? ''}` : '–'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}
