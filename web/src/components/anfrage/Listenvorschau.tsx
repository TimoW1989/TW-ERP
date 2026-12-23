import { memo, useCallback, useEffect, useMemo, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { bekanntText, pruefeZeilen, SPALTEN, type Anfragespalte, type Listenpruefung, type Positionszeile, type Tabelle, type Zeilenfeld, type Zeilenpruefung } from '../../lib/anfragen'
import { zeilenrichtung, fokussiere } from '../../lib/tabellentasten'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge, type BadgeTone } from '../StatusBadge'

/** Zeile mit stabilem Schlüssel; `quelle` ist die Zeile der eingefügten Tabelle. */
export interface Vorschauzeile { key: number; quelle: number | null; werte: Positionszeile }

let naechster = 1
export const vorschauzeilen = (zeilen: readonly Positionszeile[], quellen: readonly number[] = []): Vorschauzeile[] => zeilen.map((werte, i) => ({ key: naechster++, quelle: quellen[i] ?? null, werte }))

const IMMER: readonly Zeilenfeld[] = ['zeichnungsnummer', 'index', 'bezeichnung', 'werkstoff', 'verfahren', 'menge']
const FELDER: readonly { feld: Zeilenfeld; text: string; max: number; mono?: boolean }[] = [
  { feld: 'zeichnungsnummer', text: 'Zeichnung', max: 60, mono: true },
  { feld: 'index', text: 'Index', max: 20, mono: true },
  { feld: 'bezeichnung', text: 'Bezeichnung', max: 200 },
  { feld: 'werkstoff', text: 'Werkstoff', max: 200 },
  { feld: 'verfahren', text: 'Verfahren', max: 40 },
  { feld: 'menge', text: 'Menge / Staffel', max: 100 },
  { feld: 'gewicht', text: 'Gewicht', max: 40 },
  { feld: 'oberflaeche', text: 'Oberfläche', max: 200 },
  { feld: 'wunschtermin', text: 'Wunschtermin', max: 40 },
  { feld: 'kundenSachnummer', text: 'Kunden-Sachnr.', max: 60, mono: true },
  { feld: 'bemerkung', text: 'Bemerkung', max: 300 },
]
const BEFUND: Readonly<Record<Zeilenpruefung['befund'], { text: string; ton: BadgeTone }>> = {
  Neu: { text: 'neu', ton: 'positive' }, IndexNachgereicht: { text: 'Index nachgereicht', ton: 'information' }, SchonInAnfrage: { text: 'schon in der Anfrage', ton: 'neutral' },
  Doppelt: { text: 'doppelt', ton: 'neutral' }, Fehler: { text: 'Fehler', ton: 'negative' },
}
const PRUEFPAUSE_MS = 300

/**
 * Vorschau einer Teileliste: Spaltenzuordnung, Zeilen zum Berichtigen, Fehler je Zeile. Der Server prüft bei jeder Änderung; übernommen wird nur alles
 * zusammen. Strg+Enter übernimmt, Enter und ↓ ↑ wechseln die Zeile.
 */
export function Listenvorschau({ tabelle, zeilen, setZeilen, anfrage, kunde, verfahren, sichert, onZuordnung, onUebernehmen, onVerwerfen, aktion }: {
  /** Erkannte Spalten einer eingefügten Tabelle; null bei Zeilen aus Dateien oder Einzelerfassung. */
  tabelle: Tabelle | null
  zeilen: Vorschauzeile[]
  setZeilen: (f: (alt: Vorschauzeile[]) => Vorschauzeile[]) => void
  anfrage: string | null
  kunde: string
  /** Kennung und Bezeichnung der Verfahren. */
  verfahren: readonly { wert: string; text: string }[]
  sichert: boolean
  onZuordnung: (felder: Anfragespalte[], mitKopf: boolean) => void
  onUebernehmen: () => void
  onVerwerfen: () => void
  /** Beschriftung ohne Zahl, z. B. „Anlegen und übernehmen“. */
  aktion: string
}) {
  const [stand, setStand] = useState<{ zu: Vorschauzeile[]; kunde: string; pruefung: Listenpruefung } | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      pruefeZeilen(anfrage, kunde, zeilen.map((z) => z.werte), ctrl.signal).then(
        (pruefung) => { if (!ctrl.signal.aborted) { setStand({ zu: zeilen, kunde, pruefung }); setFehler(null) } },
        (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) },
      )
    }, stand === null ? 0 : PRUEFPAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
    // stand steuert nur die Wartezeit der ersten Prüfung.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [anfrage, kunde, zeilen])

  const aktuell = stand?.zu === zeilen && stand.kunde === kunde
  const p = stand?.pruefung ?? null
  /** Prüfung je Zeile über den Schlüssel: Während die nächste läuft, behält jede Zeile ihre letzte Meldung. */
  const je = useMemo(() => new Map(stand?.zu.map((z, i) => [z.key, stand.pruefung.zeilen[i]]) ?? []), [stand])
  const felder = FELDER.filter((f) => IMMER.includes(f.feld) || zeilen.some((z) => z.werte[f.feld]))
  const setze = useCallback((key: number, feld: Zeilenfeld, wert: string) => setZeilen((alle) => alle.map((z) => (z.key === key ? { ...z, werte: { ...z.werte, [feld]: wert } } : z))), [setZeilen])
  const weglassen = useCallback((key: number) => setZeilen((alle) => alle.filter((z) => z.key !== key)), [setZeilen])
  const uebernehmbar = aktuell && p !== null && p.fehler === 0 && p.neu + p.nachgereicht > 0
  const offeneSpalten = tabelle?.spalten.filter((s) => s.feld === 'Ignorieren').length ?? 0
  const bilanz = p ? [
    p.neu > 0 ? `${p.neu} neu` : null, p.nachgereicht > 0 ? `${p.nachgereicht} mit nachgereichtem Index` : null, p.uebersprungen > 0 ? `${p.uebersprungen} übersprungen` : null,
    p.fehler > 0 ? `${p.fehler} mit Fehler` : null,
  ].filter(Boolean).join(', ') : 'wird geprüft …'

  return (
    <Card title={`Vorschau: ${zeilen.length} ${zeilen.length === 1 ? 'Zeile' : 'Zeilen'}`} id="card-an-vorschau" className="tw-an-vorschau" actions={(
      <span className="tw-form-row">
        <span className="tw-caption" role="status">{aktuell ? bilanz : 'wird geprüft …'}</span>
        {p && p.fehler > 0 ? <button type="button" className="tw-btn" onClick={() => setZeilen((alle) => alle.filter((z) => je.get(z.key)?.befund !== 'Fehler'))}>Fehlerhafte weglassen</button> : null}
        <button type="button" id="an-uebernehmen" className="tw-btn tw-btn-emphasized" disabled={!uebernehmbar || sichert} onClick={onUebernehmen}>{aktion} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onVerwerfen}>Verwerfen</button>
      </span>
    )}>
      <div className="tw-an-vorschau-kopf">
        {fehler ? <MessageStrip tone="negative" title="Nicht geprüft.">{fehler}</MessageStrip> : null}
        {tabelle?.hinweise.map((h) => <MessageStrip key={h} tone="warning">{h}</MessageStrip>)}
        {p && p.fehler > 0 ? <MessageStrip tone="warning" title="Noch nicht übernehmbar.">Fehler in den Zeilen berichtigen oder die Zeilen weglassen. Bis dahin ist nichts angelegt.</MessageStrip> : null}
        {p?.zeilen.some((z) => z.verfahrenVorgeschlagen) ? <p className="tw-caption">Das Verfahren ist aus der Bezeichnung vorgeschlagen; es lässt sich hier und bis zur Freigabe am Vorartikel ändern.</p> : null}
        {tabelle ? (
          <details open={!tabelle.spalten.some((s) => s.feld === 'Zeichnungsnummer') || (tabelle.mitKopf ? false : offeneSpalten > 1)}>
            <summary>{`Spalten: ${tabelle.spalten.length - offeneSpalten} von ${tabelle.spalten.length} zugeordnet (${tabelle.trennung}${tabelle.mitKopf ? ', mit Überschriften' : ', ohne Überschriften'})`}</summary>
            <div className="tw-an-spalten">
              {tabelle.spalten.map((s, i) => (
                <div key={i} className="tw-field">
                  <label className="tw-label" htmlFor={`an-spalte-${i}`}>{s.titel ?? `Spalte ${i + 1}`}</label>
                  <div className="tw-control">
                    <Auswahlliste id={`an-spalte-${i}`} value={s.feld} eintraege={Object.entries(SPALTEN).map(([wert, text]) => ({ wert, text }))}
                      onChange={(e) => onZuordnung(tabelle.spalten.map((x, j) => (j === i ? e.target.value as Anfragespalte : x.feld === e.target.value && x.feld !== 'Menge' ? 'Ignorieren' : x.feld)), tabelle.mitKopf)} />
                  </div>
                  <p className="tw-msg tw-an-beispiel">{s.beispiele.length ? s.beispiele.join(' · ') : 'leer'}</p>
                </div>
              ))}
              <label className="tw-check"><input type="checkbox" checked={tabelle.mitKopf} onChange={(e) => onZuordnung(tabelle.spalten.map((s) => s.feld), e.target.checked)} />Erste Zeile sind Überschriften</label>
            </div>
          </details>
        ) : null}
      </div>
      <div className="tw-tabelle-region tw-an-region" onKeyDown={(e) => {
        const richtung = zeilenrichtung(e.nativeEvent)
        const feld = e.target instanceof HTMLInputElement ? e.target : null
        const zeile = feld?.closest('tr')
        if (!richtung || !feld?.dataset.spalte || !zeile) return
        const ziel = (richtung > 0 ? zeile.nextElementSibling : zeile.previousElementSibling)?.querySelector<HTMLInputElement>(`[data-spalte="${feld.dataset.spalte}"]`)
        if (ziel) { e.preventDefault(); fokussiere(ziel) }
      }}>
        <table className="tw-table tw-table-form tw-an-tabelle" aria-labelledby="card-an-vorschau">
          <thead>
            <tr>
              <th scope="col" className="tw-end">Zeile</th>
              {felder.map((f) => <th key={f.feld} scope="col" className={`tw-an-${f.feld}`}>{f.text}</th>)}
              <th scope="col">Ergebnis</th>
              <th scope="col"><span className="tw-visually-hidden">Weglassen</span></th>
            </tr>
          </thead>
          <tbody>
            {zeilen.map((z, i) => <Zeile key={z.key} nr={i + 1} zeile={z} felder={felder} pruefung={je.get(z.key)} ersteNr={ersteNr(je.get(z.key))} verfahren={verfahren} setze={setze} weglassen={weglassen} />)}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

const ersteNr = (p: Zeilenpruefung | undefined) => (p?.erste === null || p?.erste === undefined ? null : p.erste + 1)

/** Eine Zeile; bei 500 Zeilen darf ein Tastendruck nur sie neu zeichnen. */
const Zeile = memo(function Zeile({ nr, zeile, felder, pruefung: p, ersteNr: erste, verfahren, setze, weglassen }: {
  nr: number
  zeile: Vorschauzeile
  felder: readonly (typeof FELDER)[number][]
  pruefung: Zeilenpruefung | undefined
  ersteNr: number | null
  verfahren: readonly { wert: string; text: string }[]
  setze: (key: number, feld: Zeilenfeld, wert: string) => void
  weglassen: (key: number) => void
}) {
  const anfang = `an-z${zeile.key}`
  const meldungen = p ? [...p.hinweise, ...(p.bekannt ? [bekanntText(p.bekannt, p.index)] : [])] : []
  return (
    <tr>
      <td className="tw-end tw-muted">{nr}</td>
      {felder.map((f) => {
        const fehler = p?.fehler[f.feld] ?? (f.feld === 'menge' ? p?.fehler.staffel : undefined)
        const id = `${anfang}-${f.feld}`
        // Vorschlag und Bekanntes stehen als Platzhalter: sichtbar, aber nicht als Eingabe des Benutzers.
        const platzhalter = f.feld === 'bezeichnung' ? (p?.bezeichnung ?? '') : f.feld === 'index' && p?.indexOffen ? 'offen' : undefined
        return (
          <td key={f.feld}>
            {f.feld === 'verfahren' ? (
              <Auswahlliste zelle className="tw-an-wahl" aria-label={`Verfahren, Zeile ${nr}`} value={(zeile.werte.verfahren && verfahren.some((v) => v.wert === zeile.werte.verfahren) ? zeile.werte.verfahren : p?.verfahren) ?? ''} eintraege={verfahren} placeholder="–"
                onChange={(e) => setze(zeile.key, 'verfahren', e.target.value)} />
            ) : (
              <input id={id} data-spalte={f.feld} className={`tw-input-cell${f.mono ? ' tw-mono' : ''}`} aria-label={`${f.text}, Zeile ${nr}`} maxLength={f.max} autoComplete="off" value={zeile.werte[f.feld] ?? ''} placeholder={platzhalter}
                aria-invalid={fehler ? true : undefined} aria-describedby={fehler ? `${id}-msg` : undefined} onChange={(e) => setze(zeile.key, f.feld, e.target.value)} />
            )}
            {fehler ? <span id={`${id}-msg`} className="tw-cell-msg">{fehler}</span> : null}
          </td>
        )
      })}
      <td className="tw-cell-wrap">
        {p ? <StatusBadge tone={BEFUND[p.befund].ton}>{p.befund === 'Doppelt' && erste ? `doppelt, wie Zeile ${erste}` : BEFUND[p.befund].text}</StatusBadge> : <span className="tw-muted">…</span>}
        {p?.artikel ? <span className="tw-caption">{` Artikel ${p.artikel}`}</span> : null}
        {p?.indexOffen && p.befund === 'Neu' ? <span className="tw-an-zusatz">Index offen: wird als Rückfrage angelegt</span> : null}
        {meldungen.map((m) => <span key={m} className="tw-an-zusatz">{m}</span>)}
      </td>
      <td><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${nr} weglassen`} onClick={() => weglassen(zeile.key)}>×</button></td>
    </tr>
  )
})
