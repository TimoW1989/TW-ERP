import { useEffect, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { Staffeltabelle } from '../components/preise/Staffeltabelle'
import { ApiError, fehlertext } from '../lib/api'
import { formatDate, isoDate } from '../lib/datum'
import { alsBase64 } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { geldText, getPreisliste, type Feldfehler } from '../lib/preise'
import { einlesehindernis, getEinlesevorschau, liesPreislisteEin, PREISSPALTE, type Einleseauftrag, type Einlesevorschau, type Preisspalte, type Punktbedeutung } from '../lib/preispflege'
import type { Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useUngesichert } from '../lib/ungesichert'

const MAX_BYTES = 2 * 1024 * 1024
const GEZEIGT = 200
const SPALTENWAHL = Object.entries(PREISSPALTE).map(([wert, text]) => ({ wert, text }))
const n = (x: number) => formatNumber(x, 0)

/** Preisliste aus einer CSV-Datei: Datei wählen, Spalten und Zahlen klären, Vorschau ansehen, als Entwurf anlegen. Mit `nummer` entsteht eine neue Version dieser Liste. */
export function PreislisteEinlesenPage({ nummer, onOpen }: { nummer?: string; onOpen: (r: Route) => void }) {
  const [datei, setDatei] = useState<{ name: string; inhalt: string } | null>(null)
  const [spalten, setSpalten] = useState<Preisspalte[] | null>(null)
  const [punkt, setPunkt] = useState<Punktbedeutung | null>(null)
  const [auslassen, setAuslassen] = useState(false)
  const [kopf, setKopf] = useState(() => ({ bezeichnung: nummer ? '' : `Preisliste ${new Date().getFullYear()}`, kunde: '', waehrung: '', gueltigAb: nummer ? '' : isoDate(new Date()), gueltigBis: '' }))
  const [bisher, setBisher] = useState<{ version: number; gueltigAb: string; gueltigBis: string | null; waehrung: string } | null>(null)
  const [ziel, setZiel] = useState<string | null>(null)
  const [vorschau, setVorschau] = useState<{ zu: string; v: Einlesevorschau } | null>(null)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [zieht, setZieht] = useState(false)
  const eingabe = useRef<HTMLInputElement>(null)
  const freigeben = useUngesichert(datei !== null)
  useEffect(() => {
    if (!nummer) return
    const ctrl = new AbortController()
    getPreisliste(nummer, undefined, ctrl.signal).then(
      (l) => { setZiel(l.kunde ? `Kunde ${l.kunde} ${l.kundenname ?? ''}` : 'alle Kunden'); setKopf((k) => ({ ...k, bezeichnung: l.bezeichnung })); setBisher({ version: l.versionsnummer, gueltigAb: l.gueltigAb, gueltigBis: l.gueltigBis, waehrung: l.waehrung }) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Preisliste nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer])

  const lesart = datei ? JSON.stringify([datei.name, datei.inhalt.length, spalten, punkt]) : ''
  const t = (x: string) => x.trim() || null
  const auftrag = (): Einleseauftrag => ({ dateiname: datei?.name ?? '', inhalt: datei?.inhalt ?? '', spalten, punkt, fehlerAuslassen: auslassen, nummer: nummer ?? null, bezeichnung: t(kopf.bezeichnung), kunde: t(kopf.kunde), waehrung: t(kopf.waehrung), gueltigAb: t(kopf.gueltigAb), gueltigBis: t(kopf.gueltigBis) })
  useEffect(() => {
    if (!datei) return
    const ctrl = new AbortController()
    getEinlesevorschau({ dateiname: datei.name, inhalt: datei.inhalt, spalten, punkt, fehlerAuslassen: false, nummer: null, bezeichnung: null, kunde: null, waehrung: null, gueltigAb: null, gueltigBis: null }, ctrl.signal).then(
      (v) => { if (!ctrl.signal.aborted) setVorschau({ zu: lesart, v }) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Datei nicht gelesen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [datei, spalten, punkt, lesart])

  const nimm = async (f: File | undefined) => {
    if (!f) return
    setMeldung(null)
    if (f.size > MAX_BYTES) { setMeldung({ tone: 'negative', title: 'Datei zu groß.', text: 'Höchstens 2 MB.' }); return }
    try {
      const inhalt = await alsBase64(f)
      setSpalten(null); setPunkt(null); setAuslassen(false); setVorschau(null)
      setDatei({ name: f.name, inhalt })
    } catch { setMeldung({ tone: 'negative', title: 'Datei nicht gelesen.', text: 'Ist sie noch in einem anderen Programm geöffnet? Dort schließen und noch einmal wählen.' }) }
  }
  const v = datei ? (vorschau?.v ?? null) : null
  const aktuell = v !== null && vorschau?.zu === lesart
  const hindernis = v ? einlesehindernis(v, auslassen) : null
  const anlegen = async () => {
    if (!v || !aktuell || hindernis || laeuft) return
    if (!kopf.gueltigAb) { mitFehlerfokus(() => setFehler({ gueltigAb: 'Ab wann gelten die neuen Preise?' })); return }
    setLaeuft(true)
    try {
      const e = await liesPreislisteEin(auftrag())
      freigeben()
      meldeNachWechsel(`Entwurf ${e.nummer}/${e.versionsnummer} mit ${e.zeilen === 1 ? 'einer Zeile' : `${n(e.zeilen)} Zeilen`} angelegt.`, [e.ausgelassen > 0 ? e.ausgelassen === 1 ? 'Eine Zeile der Datei mit Fehler ausgelassen.' : `${n(e.ausgelassen)} Zeilen der Datei mit Fehlern ausgelassen.` : '', e.hinweis ?? '', 'Er wirkt erst nach der Freigabe.'].filter(Boolean).join(' '))
      onOpen({ page: 'preisliste', nummer: e.nummer, version: e.versionsnummer })
    } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung({ tone: 'negative', title: 'Nichts angelegt.', text: Object.keys(felder).length > 0 ? Object.values(felder).join(' ') : fehlertext(e) })
    }
  }
  const setze = (teil: Partial<typeof kopf>) => { setKopf((k) => ({ ...k, ...teil })); setFehler({}) }
  const feld = (name: 'bezeichnung' | 'gueltigAb' | 'gueltigBis' | 'waehrung', label: string, mehr: { type?: string; max?: number; hint?: string; required?: boolean } = {}) => (
    <Field id={`ve-${name}`} label={label} required={mehr.required} error={fehler[name]} hint={mehr.hint}>
      <input id={`ve-${name}`} className="tw-input" type={mehr.type} maxLength={mehr.max} autoComplete="off" aria-required={mehr.required || undefined} value={kopf[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`ve-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const waehrung = t(kopf.waehrung) ?? bisher?.waehrung ?? 'EUR'
  // Zuerst, was Arbeit macht.
  const zeilen = v ? [...v.zeilen.filter((z) => z.meldungen.length > 0), ...v.zeilen.filter((z) => z.meldungen.length === 0)] : []
  const gut = v ? v.zeilen.length - v.mitFehlern : 0

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{nummer ? `Neue Version von ${nummer} aus CSV` : 'Preisliste aus CSV einlesen'}</h1>
          <p className="tw-objhead-sub">{nummer ? `Gilt für ${ziel ?? '…'}; die Zeilen der Datei ersetzen alle bisherigen` : 'Es entsteht ein Entwurf; die Datei wird bei der Liste abgelegt'}</p>
        </div>
        <div className="tw-objhead-actions">
          {v ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!aktuell || hindernis !== null || laeuft} onClick={() => void anlegen()}>{laeuft ? 'Wird angelegt …' : `Entwurf mit ${gut === 1 ? 'einer Zeile' : `${n(gut)} Zeilen`} anlegen`}</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Datei" id="card-ve-datei">
          <div className="tw-card-note">
            <div className="tw-im-datei tw-im-ziel" data-ziehen={zieht || undefined} onDragOver={(e) => { e.preventDefault(); setZieht(true) }} onDragLeave={() => setZieht(false)} onDrop={(e) => { e.preventDefault(); setZieht(false); void nimm(e.dataTransfer.files[0]) }}>
              <input ref={eingabe} type="file" hidden accept=".csv,.txt,text/csv,text/plain" aria-label="CSV-Datei wählen" data-testid="ve-datei" onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; void nimm(f) }} />
              <button type="button" className={`tw-btn${datei ? '' : ' tw-btn-emphasized'}`} onClick={() => eingabe.current?.click()}>{datei ? 'Andere Datei wählen' : 'CSV-Datei wählen'}</button>
              {datei ? <strong>{datei.name}</strong> : null}
              <span className="tw-caption" role="status">{datei ? (aktuell ? v.zeilen.length === 1 ? 'Ein Preis gelesen' : `${n(v.zeilen.length)} Preise gelesen` : 'wird gelesen …') : 'oder hierher ziehen. Erste Zeile Überschriften; Pflicht sind Preis und Artikel oder Werkstoff. Staffeln je Menge in einer eigenen Zeile.'}</span>
            </div>
          </div>
        </Card>
        {v && v.spalten.length > 0 ? (
          <Card title="Spalten" id="card-ve-spalten" actions={v.gemerkt ? <span className="tw-caption">Zuordnung vom letzten Mal übernommen</span> : undefined}>
            <div className="tw-card-note">
              <div className="tw-an-spalten">
                {v.spalten.map((s, i) => (
                  <div key={`${i}-${s.kopf}`} className="tw-field">
                    <label htmlFor={`ve-sp-${i}`} className="tw-label">{s.kopf || `Spalte ${i + 1}`}</label>
                    <div className="tw-control tw-control-select"><Auswahlliste id={`ve-sp-${i}`} leer="nicht einlesen" value={s.feld === 'Ignorieren' ? '' : s.feld} eintraege={SPALTENWAHL} onChange={(e) => { const wert = e.target.value; setSpalten(v.spalten.map((x, j) => (j === i ? ((wert || 'Ignorieren') as Preisspalte) : x.feld))) }} /></div>
                    <span className="tw-caption tw-an-beispiel" title={s.beispiele.join(', ')}>{s.beispiele.join(', ') || 'leer'}</span>
                  </div>
                ))}
              </div>
              {v.hinweise.map((h) => <p key={h} className="tw-caption">{h}</p>)}
            </div>
          </Card>
        ) : null}
        {v?.fehler ? <MessageStrip tone="warning" title="So lässt sich die Datei noch nicht einlesen.">{v.fehler}</MessageStrip> : null}
        {v && (v.anzahlMehrdeutig > 0 || punkt) ? (
          <Card title="Punkt in den Zahlen" id="card-ve-punkt">
            <div className="tw-card-note">
              <fieldset className="tw-vk-ende">
                <legend>{v.anzahlMehrdeutig > 0 ? `${v.anzahlMehrdeutig === 1 ? 'Eine Zahl kann' : `${n(v.anzahlMehrdeutig)} Zahlen können`} zweierlei heißen. Was bedeutet der Punkt in dieser Datei?` : 'Der Punkt in dieser Datei ist'}</legend>
                <label className="tw-check"><input type="radio" name="ve-punkt" checked={punkt === 'Tausenderpunkt'} onChange={() => setPunkt('Tausenderpunkt')} />Tausenderpunkt: 1.250 ist eintausendzweihundertfünfzig</label>
                <label className="tw-check"><input type="radio" name="ve-punkt" checked={punkt === 'Dezimalpunkt'} onChange={() => setPunkt('Dezimalpunkt')} />Dezimalpunkt: 1.250 ist eins Komma zwei fünf</label>
              </fieldset>
              {v.mehrdeutig.length > 0 ? <ul className="tw-vk-einstellungen tw-vk-stellen">{v.mehrdeutig.map((m) => <li key={m}>{m}</li>)}</ul> : null}
            </div>
          </Card>
        ) : null}
        {v && !v.fehler ? (
          <Card title="Gültigkeit" id="card-ve-kopf">
            <div className="tw-form-grid tw-vk-sammel">
              {nummer ? null : <Partnerwahl id="ve-kunde" label="Kunde" rolle="Kunde" value={kopf.kunde} onChange={(kunde) => setze({ kunde })} error={fehler.kunde} hint="leer = Standardliste für alle Kunden" />}
              {feld('bezeichnung', 'Bezeichnung', { max: 80, required: true })}
              {feld('gueltigAb', 'Gültig ab', { type: 'date', required: true, hint: bisher ? `Version ${bisher.version} gilt ab ${formatDate(bisher.gueltigAb)}` : undefined })}
              {feld('gueltigBis', 'Gültig bis', { type: 'date', hint: bisher?.gueltigBis ? `leer = unbefristet; Version ${bisher.version} bis ${formatDate(bisher.gueltigBis)}` : 'leer = unbefristet' })}
              {nummer ? null : feld('waehrung', 'Währung', { max: 3, hint: 'leer = wie Kunde, sonst EUR' })}
            </div>
          </Card>
        ) : null}
        {v && !v.fehler ? (
          <Card title={`Vorschau: ${v.zeilen.length === 1 ? 'ein Preis' : `${n(v.zeilen.length)} Preise`}`} id="card-ve-vorschau">
            <div className="tw-form-row tw-an-auswahl">
              <span role="status">{hindernis ?? 'Bereit zum Anlegen.'}</span>
              {v.mitFehlern > 0 ? <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={auslassen} onChange={(e) => setAuslassen(e.target.checked)} />{v.dateizeilenMitFehlern === 1 ? 'Zeile mit Fehler auslassen' : `${n(v.dateizeilenMitFehlern)} Zeilen mit Fehlern auslassen`}</label> : null}
            </div>
            <div className="tw-tabelle-region tw-im-region">
              <table className="tw-table" aria-labelledby="card-ve-vorschau">
                <thead><tr><th scope="col" className="tw-end">Zeile</th><th scope="col">Material oder Artikel</th><th scope="col">Preis</th><th scope="col">Meldung</th></tr></thead>
                <tbody>
                  {zeilen.slice(0, GEZEIGT).map((z) => (
                    <tr key={z.dateizeilen.join()}>
                      <td className="tw-end">{z.dateizeilen.join(', ')}</td>
                      <td className="tw-cell-wrap">{z.text}</td>
                      <td>{z.staffel.length > 0 ? <Staffeltabelle staffel={z.staffel} basis={z.basis} preismenge={z.preismenge} waehrung={waehrung} /> : '–'}{z.mindestpreis === null ? null : <div className="tw-caption tw-nowrap">mindestens {geldText(z.mindestpreis, waehrung)} je Position</div>}</td>
                      <td className="tw-cell-wrap">{z.meldungen.length > 0 ? <span className="tw-msg tw-msg-error">{z.meldungen.join(' ')}</span> : '–'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {zeilen.length > GEZEIGT ? <p className="tw-card-note tw-caption">Gezeigt sind die ersten {GEZEIGT}, Zeilen mit Fehlern zuerst; die übrigen sind ebenso geprüft.</p> : null}
          </Card>
        ) : null}
      </div>
    </div>
  )
}
