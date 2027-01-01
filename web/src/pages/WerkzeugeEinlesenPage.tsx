import { useEffect, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { formatNumber } from '../lib/format'
import { hrefFor, type Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useUngesichert } from '../lib/ungesichert'
import { getEinlesevorschau, getKlassen, uebernimmTabelle, type Einleseeingabe, type Einlesevorschau, type Klasse } from '../lib/werkzeuge'

const IGNORIEREN = ''
const n = (x: number) => formatNumber(x, 0)

/** Werkzeugkomponenten aus einer Tabelle: aus Tabellenprogramm oder Händlerliste einfügen, Spalten prüfen, übernehmen (WZ01). */
export function WerkzeugeEinlesenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const [text, setText] = useState('')
  const [spalten, setSpalten] = useState<string[] | null>(null)
  const [mitKopf, setMitKopf] = useState<boolean | null>(null)
  const [klasse, setKlasse] = useState('')
  const [antworten, setAntworten] = useState<Readonly<Record<string, string>>>({})
  const [auslassen, setAuslassen] = useState(false)
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  const [vorschau, setVorschau] = useState<{ zu: string; v: Einlesevorschau } | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const datei = useRef<HTMLInputElement>(null)
  const freigeben = useUngesichert(text.trim() !== '')
  useEffect(() => {
    const ctrl = new AbortController()
    getKlassen(ctrl.signal).then(setKlassen, () => undefined)
    return () => ctrl.abort()
  }, [])
  const eingabe: Einleseeingabe = { text, spalten, mitKopf, klasse: klasse || null, klassen: antworten, fehlerAuslassen: auslassen }
  const lesart = JSON.stringify([text, spalten, mitKopf, klasse, antworten])
  useEffect(() => {
    if (!text.trim()) return
    const ctrl = new AbortController()
    const uhr = window.setTimeout(() => {
      const [t, s, m, k, a] = JSON.parse(lesart) as [string, string[] | null, boolean | null, string, Record<string, string>]
      getEinlesevorschau({ text: t, spalten: s, mitKopf: m, klasse: k || null, klassen: a, fehlerAuslassen: false }, ctrl.signal).then((v) => { if (!ctrl.signal.aborted) setVorschau({ zu: lesart, v }) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Nicht gelesen.', text: fehlertext(e) }) })
    }, 200)
    return () => { window.clearTimeout(uhr); ctrl.abort() }
  }, [text, lesart])

  const nimm = (neu: string) => { setText(neu); setSpalten(null); setMitKopf(null); setAntworten({}); setAuslassen(false); setMeldung(null) }
  const nimmDatei = async (f: File | undefined) => {
    if (!f) return
    if (f.size > 1_000_000) { setMeldung({ tone: 'negative', title: 'Datei zu groß.', text: 'Höchstens 1 MB und 500 Zeilen auf einmal.' }); return }
    const bytes = await f.arrayBuffer()
    // Tabellenprogramme schreiben CSV oft noch in der Windows-Kodierung; UTF-8 ist daran zu erkennen, dass es sich fehlerfrei lesen lässt.
    try { nimm(new TextDecoder('utf-8', { fatal: true }).decode(bytes)) } catch { nimm(new TextDecoder('windows-1252').decode(bytes)) }
  }
  const v = text.trim() ? vorschau?.v ?? null : null
  const aktuell = v !== null && vorschau?.zu === lesart
  const vorhanden = v?.zeilen.filter((z) => z.vorhanden !== null).length ?? 0
  const mitFehler = v?.zeilen.filter((z) => z.vorhanden === null && z.fehler.length > 0).length ?? 0
  const gut = (v?.zeilen.length ?? 0) - vorhanden - mitFehler
  const hindernis = !v ? null : gut === 0 ? (vorhanden > 0 && mitFehler === 0 ? 'Alle Zeilen gibt es schon.' : 'Noch keine Zeile lässt sich übernehmen.') : mitFehler > 0 && !auslassen ? 'Erst die Fehler berichtigen oder diese Zeilen auslassen.' : null
  const uebernehmen = async () => {
    if (!v || !aktuell || hindernis || laeuft) return
    setLaeuft(true)
    try {
      const e = await uebernimmTabelle(eingabe)
      freigeben()
      meldeNachWechsel(e.nummern.length === 1 ? 'Eine Komponente angelegt.' : `${n(e.nummern.length)} Komponenten angelegt.`, [e.uebersprungen > 0 ? `${n(e.uebersprungen)} gab es schon.` : '', e.ausgelassen > 0 ? `${n(e.ausgelassen)} mit Fehlern ausgelassen.` : ''].filter(Boolean).join(' '))
      onOpen({ page: 'werkzeugbestand' })
    } catch (e) {
      setLaeuft(false)
      setMeldung({ tone: 'negative', title: 'Nichts angelegt.', text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
    }
  }
  const waehlbar = klassen.filter((k) => !k.gesperrt).map((k) => ({ wert: k.schluessel, text: k.bezeichnung }))
  // Zuerst, was Arbeit macht.
  const zeilen = v ? [...v.zeilen].sort((a, b) => Number(b.vorhanden === null && b.fehler.length > 0) - Number(a.vorhanden === null && a.fehler.length > 0) || a.zeile - b.zeile) : []
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Werkzeuge aus einer Tabelle</h1>
          <p className="tw-objhead-sub">Zeilen aus dem Tabellenprogramm oder der Liste des Händlers einfügen; was es schon gibt, bleibt unberührt</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'werkzeugbestand' })}>Werkzeugbestand</a>
          {v ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!aktuell || hindernis !== null || laeuft} onClick={() => void uebernehmen()}>{laeuft ? 'Wird angelegt …' : gut === 1 ? 'Eine Komponente anlegen' : `${n(gut)} Komponenten anlegen`}</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Tabelle" id="card-we-text">
          <div className="tw-form">
            <label htmlFor="we-text" className="tw-label">Hier einfügen (Strg+V)</label>
            <textarea id="we-text" className="tw-input tw-mono tw-wz-einfuegen" rows={v ? 4 : 8} spellCheck={false} placeholder={'Klasse\tBezeichnung\tBestellnummer\tDC\tPreis\tBestand\tLagerort'} value={text} onChange={(e) => (text.trim() ? setText(e.target.value) : nimm(e.target.value))} />
            <div className="tw-wz-knopfzeile">
              <input ref={datei} type="file" hidden accept=".csv,.txt,.tsv,text/csv,text/plain" aria-label="CSV-Datei wählen" data-testid="we-datei" onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; void nimmDatei(f) }} />
              <button type="button" className="tw-btn" onClick={() => datei.current?.click()}>CSV-Datei wählen</button>
              {text ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => nimm('')}>Leeren</button> : null}
              <span className="tw-caption" role="status">{text.trim() ? (aktuell ? `${v.zeilen.length === 1 ? 'Eine Zeile' : `${n(v.zeilen.length)} Zeilen`} gelesen` : 'wird gelesen …') : 'Eine Überschriftenzeile hilft beim Zuordnen, nötig ist sie nicht.'}</span>
            </div>
          </div>
        </Card>
        {v && v.spalten.length > 0 ? (
          <Card title="Was steht wo?" id="card-we-spalten">
            <div className="tw-an-spalten">
              {v.spalten.map((s, i) => (
                <div key={i} className="tw-field">
                  <label htmlFor={`we-sp-${i}`} className="tw-label">{s.titel || `Spalte ${i + 1}`}</label>
                  <div className="tw-control tw-control-select"><Auswahlliste id={`we-sp-${i}`} filter wirktSofort keineTreffer="Kein Feld gefunden." value={s.feld} eintraege={v.felder.map((f) => ({ wert: f.feld, text: f.text }))} onChange={(e) => { const wert = e.target.value; setSpalten(v.spalten.map((x, j) => (j === i ? wert : x.feld === wert ? IGNORIEREN : x.feld))) }} /></div>
                  <span className="tw-caption tw-an-beispiel" title={s.beispiele.join(', ')}>{s.beispiele.join(', ') || 'leer'}</span>
                </div>
              ))}
              {v.spalten.some((s) => s.feld === 'klasse') ? null : (
                <div className="tw-field">
                  <label htmlFor="we-klasse" className="tw-label">Klasse für alle Zeilen</label>
                  <div className="tw-control tw-control-select"><Auswahlliste id="we-klasse" filter wirktSofort leer="Bitte wählen" keineTreffer="Keine Klasse gefunden." value={klasse} onChange={(e) => setKlasse(e.target.value)} eintraege={waehlbar} /></div>
                </div>
              )}
              {v.klassenfragen.map((f, i) => {
                const meint = f.vorschlaege.flatMap((s) => waehlbar.filter((k) => k.wert === s))
                return (
                  <div key={f.text} className="tw-field">
                    <label htmlFor={`we-kl-${i}`} className="tw-label">{`Klasse „${f.text}“ ist`}</label>
                    <div className="tw-control tw-control-select"><Auswahlliste id={`we-kl-${i}`} filter wirktSofort leer="Bitte wählen" keineTreffer="Keine Klasse gefunden." value={antworten[f.text] ?? ''} onChange={(e) => { const wert = e.target.value; setAntworten((a) => ({ ...a, [f.text]: wert })) }} eintraege={[...meint, ...waehlbar.filter((k) => !meint.includes(k))]} /></div>
                    <span className="tw-caption">{meint.length > 0 ? `${meint.map((k) => k.text).join(' oder ')}?` : 'nicht bekannt'}</span>
                  </div>
                )
              })}
            </div>
            <label className="tw-check"><input type="checkbox" checked={v.mitKopf} onChange={(e) => { setMitKopf(e.target.checked); setSpalten(null) }} />Die erste Zeile ist eine Überschrift</label>
            {v.hinweise.map((h) => <p key={h} className="tw-caption tw-caption-start">{h}</p>)}
          </Card>
        ) : null}
        {v && zeilen.length > 0 ? (
          <Card title="Vorschau" id="card-we-vorschau">
            <div className="tw-form-row tw-an-auswahl">
              <span role="status">{hindernis ?? 'Bereit zum Anlegen.'}</span>
              {mitFehler > 0 ? <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={auslassen} onChange={(e) => setAuslassen(e.target.checked)} />{mitFehler === 1 ? 'Zeile mit Fehler auslassen' : `${n(mitFehler)} Zeilen mit Fehlern auslassen`}</label> : null}
            </div>
            <div className="tw-tabelle-region tw-im-region">
              <table className="tw-table tw-table-umbruch" aria-labelledby="card-we-vorschau" aria-busy={!aktuell}>
                <thead><tr><th scope="col" className="tw-end">Zeile</th><th scope="col">Werkzeug</th><th scope="col">Bestellnummer</th><th scope="col">Bestand</th><th scope="col">Meldung</th></tr></thead>
                <tbody>
                  {zeilen.map((z) => (
                    <tr key={z.zeile}>
                      <td className="tw-end">{z.zeile}</td>
                      <td className="tw-cell-wrap">{[z.bezeichnung, z.kurztext].filter(Boolean).join(' ') || '–'}<span className="tw-caption tw-vo-unten">{z.klasse ?? 'ohne Klasse'}</span></td>
                      <td className="tw-cell-wrap">{[z.hersteller, z.bestellnummer].filter(Boolean).join(' ') || '–'}{z.preisEuro ? <span className="tw-caption tw-vo-unten">{`${formatNumber(z.preisEuro)}\u00A0€`}</span> : null}</td>
                      <td className="tw-cell-wrap">{z.bestand ? `${n(z.bestand)} in ${z.lagerort ?? '?'}` : '–'}</td>
                      <td className="tw-cell-wrap">{z.vorhanden ? <StatusBadge tone="neutral">{`Gibt es schon: ${z.vorhanden}`}</StatusBadge> : z.fehler.length > 0 ? <span className="tw-msg tw-msg-error">{z.fehler.join(' ')}</span> : <StatusBadge tone="positive">Neu</StatusBadge>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ) : null}
      </div>
    </div>
  )
}
