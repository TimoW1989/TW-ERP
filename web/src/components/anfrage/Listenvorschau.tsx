import { memo, useCallback, useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { bekanntText, eindeutigVorhanden, folgeText, mitVorhandenem, pruefeZeilen, SPALTEN, type Anfragespalte, type Listenpruefung, type Positionszeile, type Tabelle, type Zeilenfeld, type Zeilenpruefung } from '../../lib/anfragen'
import { zeilenrichtung, fokussiere } from '../../lib/tabellentasten'
import { angebote, naechstesAngebot, stelleZu, zuPruefen, type Zeichnungsdatei, type Zeilenzusatz } from '../../lib/zeichnungen'
import type { AehnlicherArtikel } from '../../lib/vorartikel'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Zeichnungsblatt } from '../dokumente/Zeichnungsblatt'
import { Menueknopf } from '../Menueknopf'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge, type BadgeTone } from '../StatusBadge'

/** Zeile mit stabilem Schlüssel; `quelle` ist die Zeile der eingefügten Tabelle. Mit Dateien trägt sie, was auf der Zeichnung steht. */
export interface Vorschauzeile extends Zeilenzusatz { key: number; quelle: number | null; werte: Positionszeile }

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
const DATEISTAND = { wartet: 'wartet', laedt: 'wird übertragen …', liest: 'wird gelesen …', fertig: 'gelesen', fehler: 'nicht angenommen' } as const
const KEINE: readonly Zeichnungsdatei[] = []

/**
 * Vorschau einer Teileliste: Spaltenzuordnung, Zeilen zum Berichtigen, Fehler je Zeile. Der Server prüft bei jeder Änderung; übernommen wird nur alles
 * zusammen. Strg+Enter übernimmt, Enter und ↓ ↑ wechseln die Zeile. Mit Zeichnungen steht das Blatt daneben, der Rahmen folgt dem Feld; F7 springt zum
 * nächsten Feld, das einen Blick braucht, F4 übernimmt dort den nächsten angebotenen Wert.
 */
export function Listenvorschau({ tabelle, zeilen, setZeilen, anfrage, kunde, partner = null, verfahren, sichert, zeichnungen = KEINE, onDatei, onZuordnung, onUebernehmen, onBereit, onVerwerfen }: {
  /** Erkannte Spalten einer eingefügten Tabelle; null bei Zeilen aus Dateien oder Einzelerfassung. */
  tabelle: Tabelle | null
  zeilen: Vorschauzeile[]
  setZeilen: (f: (alt: Vorschauzeile[]) => Vorschauzeile[]) => void
  anfrage: string | null
  kunde: string
  /** Partnernummer zum Kunden, wenn er aus dem Stamm gewählt ist. */
  partner?: string | null
  /** Kennung und Bezeichnung der Verfahren. */
  verfahren: readonly { wert: string; text: string }[]
  sichert: boolean
  /** Dateien, die gerade gelesen werden oder zu Zeilen gehören. */
  zeichnungen?: readonly Zeichnungsdatei[]
  /** Datei weglassen oder von Hand zuordnen (andere Position, allgemein zur Anfrage). */
  onDatei?: (id: string, was: 'weglassen' | 'zuordnen') => void
  onZuordnung: (felder: Anfragespalte[], mitKopf: boolean) => void
  /** Zeilen in die bestehende Anfrage übernehmen. Fehlt beim Anlegen: Dort legt der Knopf im Seitenkopf (`#an-uebernehmen`) alles zusammen an. */
  onUebernehmen?: () => void
  /** Meldet, ob nichts mehr fehlt: Zeilen geprüft und ohne Fehler, keine Datei wird noch gelesen. */
  onBereit?: (bereit: boolean) => void
  onVerwerfen: () => void
}) {
  const [stand, setStand] = useState<{ zu: Vorschauzeile[]; kunde: string; partner: string | null; pruefung: Listenpruefung } | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    if (zeilen.length === 0) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      pruefeZeilen(anfrage, kunde, partner, zeilen.map((z) => z.werte), ctrl.signal).then(
        (pruefung) => { if (!ctrl.signal.aborted) { setStand({ zu: zeilen, kunde, partner, pruefung }); setFehler(null) } },
        (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) },
      )
    }, stand === null ? 0 : PRUEFPAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
    // stand steuert nur die Wartezeit der ersten Prüfung.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [anfrage, kunde, partner, zeilen])

  const aktuell = stand?.zu === zeilen && stand.kunde === kunde && stand.partner === partner
  const p = stand?.pruefung ?? null
  /** Prüfung je Zeile über den Schlüssel: Während die nächste läuft, behält jede Zeile ihre letzte Meldung. */
  const je = useMemo(() => new Map(stand?.zu.map((z, i) => [z.key, stand.pruefung.zeilen[i]]) ?? []), [stand])
  const setze = useCallback((key: number, feld: Zeilenfeld, wert: string) => setZeilen((alle) => alle.map((z) => (z.key === key ? { ...z, werte: { ...z.werte, [feld]: wert }, ...(z.dateien ? { eigene: [...new Set([...(z.eigene ?? []), feld])] } : {}) } : z))), [setZeilen])
  const weglassen = useCallback((key: number) => setZeilen((alle) => alle.filter((z) => z.key !== key)), [setZeilen])
  const verwende = useCallback((key: number, a: AehnlicherArtikel) => setZeilen((alle) => alle.map((z) => (z.key === key ? umgestellt(z, a) : z))), [setZeilen])
  const unterwegs = zeichnungen.filter((d) => d.stand !== 'fertig')
  const lesend = unterwegs.filter((d) => d.stand !== 'fehler').length
  const mitDateien = zeilen.some((z) => z.dateien?.length)
  // Neben dem Blatt ist es eng, und Mengen stehen auf keiner Zeichnung: Es gelten die der Anfrage, übersteuert wird an der Position.
  const felder = FELDER.filter((f) => (IMMER.includes(f.feld) && !(mitDateien && f.feld === 'menge')) || zeilen.some((z) => z.werte[f.feld]))
  /** Aus einer Zeichnung ohne Index wird nur mit einer Entscheidung „Index offen“, nie nebenbei. */
  const ohneIndex = zeilen.filter((z) => z.dateien?.length && !z.werte.index?.trim()).length
  const uebernehmbar = aktuell && p !== null && p.fehler === 0 && lesend === 0 && ohneIndex === 0 && (p.neu + p.nachgereicht > 0 || mitDateien)

  const bereit = zeilen.length === 0 ? lesend === 0 : uebernehmbar
  useEffect(() => { onBereit?.(bereit) }, [bereit, onBereit])

  /** Feld, in dem gearbeitet wird: Dazu zeigt das Blatt die Fundstelle. */
  const [aktiv, setAktiv] = useState<{ key: number; feld: Zeilenfeld } | null>(null)
  const zeile = mitDateien ? zeilen.find((z) => z.key === aktiv?.key && z.dateien?.length) ?? (aktiv && zeilen.some((z) => z.key === aktiv.key) ? null : zeilen.find((z) => z.dateien?.length) ?? null) : null
  const lage = aktiv && zeile?.key === aktiv.key ? zeile.lage?.[aktiv.feld] : undefined
  const wert = aktiv && zeile ? zeile.werte[aktiv.feld] : null
  const stelle = stelleZu(lage, wert)
  const blatt = zeile ? zeichnungen.find((d) => d.id === (stelle?.datei ?? lage?.datei)) ?? zeichnungen.find((d) => zeile.dateien?.includes(d.id) && !/\.(step|stp)$/i.test(d.datei.name)) ?? zeichnungen.find((d) => zeile.dateien?.includes(d.id)) ?? null : null
  const zurWahl = angebote(lage, wert)
  const region = useRef<HTMLDivElement>(null)
  const springe = () => {
    const felder = [...(region.current?.querySelectorAll<HTMLInputElement>('input[data-spalte]') ?? [])]
    const hier = felder.indexOf(document.activeElement as HTMLInputElement)
    const ziel = [...felder.slice(hier + 1), ...felder.slice(0, hier + 1)].find((f) => f.matches('[data-pruefen], [aria-invalid="true"]'))
    if (ziel) fokussiere(ziel)
    else document.getElementById('an-uebernehmen')?.focus()
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key !== 'F7' || !mitDateien || document.querySelector('dialog[open]')) return
    e.preventDefault()
    springe()
  })
  useEffect(() => {
    const taste = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', taste)
    return () => window.removeEventListener('keydown', taste)
  }, [])
  // Alles gelesen: gleich zur ersten Stelle, die einen Blick braucht – aber niemandem den Fokus wegnehmen.
  const las = useRef(false)
  useEffect(() => {
    if (lesend > 0) { las.current = true; return }
    if (!las.current) return
    las.current = false
    if (document.activeElement !== null && document.activeElement !== document.body) return
    const ohneKunde = kunde ? null : document.getElementById('an-kunde')
    if (ohneKunde) ohneKunde.focus()
    else if (region.current?.querySelector('[data-pruefen]')) springe()
  }, [lesend, kunde])
  // Der Sammelknopf verschwindet mit dem Umstellen: Danach steht der Fokus auf dem Übernehmen statt nirgends.
  const stelltUm = useRef(false)
  const alleVerwenden = () => {
    stelltUm.current = true
    setZeilen((alle) => alle.map((z) => { const a = eindeutigVorhanden(je.get(z.key)); return a ? umgestellt(z, a) : z }))
  }
  useEffect(() => {
    if (!stelltUm.current || !uebernehmbar) return
    stelltUm.current = false
    // Beim Anlegen steht der Knopf im Seitenkopf und wird erst mit dessen nächstem Bild frei.
    requestAnimationFrame(() => { if (document.activeElement === null || document.activeElement === document.body) document.getElementById('an-uebernehmen')?.focus() })
  }, [uebernehmbar])
  const vorhandene = aktuell ? zeilen.filter((z) => eindeutigVorhanden(je.get(z.key)) !== null).length : 0
  const offeneSpalten = tabelle?.spalten.filter((s) => s.feld === 'Ignorieren').length ?? 0
  const folge = p && aktuell ? folgeText(p.zeilen, zeilen) : null
  const neuePositionen = p && aktuell ? p.zeilen.filter((z) => z.befund === 'Neu').length : 0
  const bilanz = p ? [
    p.neu > 0 ? `${p.neu} neu` : null, p.nachgereicht > 0 ? `${p.nachgereicht} mit nachgereichtem Index` : null, p.uebersprungen > 0 ? `${p.uebersprungen} übersprungen` : null,
    p.fehler > 0 ? `${p.fehler} mit Fehler` : null,
  ].filter(Boolean).join(', ') : 'wird geprüft …'

  return (
    <Card title={zeilen.length === 0 ? 'Zeichnungen auslesen' : `Vorschau: ${zeilen.length} ${zeilen.length === 1 ? 'Zeile' : 'Zeilen'}`} id="card-an-vorschau" className="tw-an-vorschau" actions={(
      <span className="tw-form-row">
        <span className="tw-caption" role="status">{lesend > 0 ? `${zeichnungen.length - lesend} von ${zeichnungen.length} Dateien gelesen …` : aktuell ? [bilanz, ohneIndex > 0 ? `${ohneIndex} ohne Index` : null].filter(Boolean).join(', ') : zeilen.length === 0 ? '' : 'wird geprüft …'}</span>
        {p && p.fehler > 0 ? <button type="button" className="tw-btn" onClick={() => setZeilen((alle) => alle.filter((z) => je.get(z.key)?.befund !== 'Fehler'))}>Fehlerhafte weglassen</button> : null}
        {onUebernehmen ? <button type="button" id="an-uebernehmen" className="tw-btn tw-btn-emphasized" disabled={!uebernehmbar || sichert} aria-describedby={folge ? 'an-folge' : undefined} onClick={onUebernehmen}>{neuePositionen > 0 ? `${neuePositionen} ${neuePositionen === 1 ? 'Position' : 'Positionen'} übernehmen` : 'Übernehmen'} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button> : null}
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onVerwerfen}>Verwerfen</button>
      </span>
    )}>
      <div className="tw-an-vorschau-kopf">
        {folge ? <p id="an-folge">{folge}</p> : null}
        {fehler ? <MessageStrip tone="negative" title="Nicht geprüft.">{fehler}</MessageStrip> : null}
        {tabelle?.hinweise.map((h) => <MessageStrip key={h} tone="warning">{h}</MessageStrip>)}
        {p && p.fehler > 0 ? <MessageStrip tone="warning" title="Noch nicht übernehmbar.">Fehler in den Zeilen berichtigen oder die Zeilen weglassen. Bis dahin ist nichts angelegt.</MessageStrip> : null}
        {vorhandene > 0 ? (
          <MessageStrip tone="warning" title={vorhandene === 1 ? 'Ein Teil gibt es vermutlich schon.' : `${vorhandene} Teile gibt es vermutlich schon.`}
            actions={<button type="button" className="tw-btn" onClick={alleVerwenden}>{vorhandene === 1 ? 'Vorhandenen Artikel verwenden' : `Alle ${vorhandene} vorhandenen verwenden`}</button>}>
            Nur die Zeichnungsnummer ist anders geschrieben. Ohne Umstellung entsteht je Zeile ein neuer Artikel.
          </MessageStrip>
        ) : null}
        {p?.zeilen.some((z) => z.verfahrenVorgeschlagen) ? <p className="tw-caption">Das Verfahren ist aus der Bezeichnung vorgeschlagen; es lässt sich hier und bis zur Freigabe am Vorartikel ändern.</p> : null}
        {unterwegs.length ? (
          <ul className="tw-an-dateien" aria-label="Dateien in Arbeit">
            {unterwegs.map((d) => (
              <li key={d.id}>
                <span className="tw-an-dateiname">{d.datei.name}</span>
                <span className={d.stand === 'fehler' ? 'tw-an-ablehnung' : 'tw-muted'}>{d.stand === 'fehler' ? d.meldung : DATEISTAND[d.stand]}</span>
                <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${d.datei.name} weglassen`} onClick={() => onDatei?.(d.id, 'weglassen')}>×</button>
              </li>
            ))}
          </ul>
        ) : null}
        {ohneIndex > 0 && lesend === 0 ? <MessageStrip tone="warning" title={ohneIndex === 1 ? 'Ein Teil hat keinen Index.' : `${ohneIndex} Teile haben keinen Index.`}>Index eintragen oder mit F4 „offen“ bestätigen; dann entsteht eine Rückfrage an den Kunden.</MessageStrip> : null}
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
      {zeilen.length === 0 ? null : <div className={mitDateien ? 'tw-an-flaeche tw-an-neben' : 'tw-an-flaeche'}>
      <div ref={region} className="tw-tabelle-region tw-an-region" onFocus={(e) => {
        const spalte = e.target instanceof HTMLInputElement ? e.target.dataset.spalte : undefined
        const key = Number(e.target.closest('tr')?.dataset.key)
        if (mitDateien && key) setAktiv({ key, feld: (spalte as Zeilenfeld | undefined) ?? 'zeichnungsnummer' })
      }} onKeyDown={(e) => {
        const richtung = zeilenrichtung(e.nativeEvent)
        const feld = e.target instanceof HTMLInputElement ? e.target : null
        if (e.key === 'F4' && feld?.dataset.spalte && aktiv) {
          const naechstes = naechstesAngebot(lage, wert)
          if (naechstes !== null) { e.preventDefault(); setze(aktiv.key, aktiv.feld, naechstes) }
          return
        }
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
              <th scope="col" className="tw-an-ergebnis">Ergebnis</th>
              <th scope="col"><span className="tw-visually-hidden">Weglassen</span></th>
            </tr>
          </thead>
          <tbody>
            {zeilen.map((z, i) => <Zeile key={z.key} nr={i + 1} zeile={z} felder={felder} pruefung={je.get(z.key)} ersteNr={ersteNr(je.get(z.key))} verfahren={verfahren} setze={setze} verwende={verwende} weglassen={weglassen} dateien={z.dateien?.length ? zeichnungen : KEINE} onDatei={onDatei} />)}
          </tbody>
        </table>
      </div>
      {mitDateien ? (
        <div className="tw-an-blatt">
          {aktiv && lage ? (
            <p className="tw-an-blatt-feld" role="status">
              <strong>{FELDER.find((f) => f.feld === aktiv.feld)?.text}</strong>{' '}
              {lage.wert !== null && lage.wert === wert ? lage.pruefen ?? 'sicher gelesen' : zurWahl[0] ? `${zurWahl[0].wert}: ${zurWahl[0].hinweis}` : wert ? 'eingetragen' : 'nicht gefunden'}
              {zurWahl.length ? <span className="tw-muted">{` · F4 übernimmt „${naechstesAngebot(lage, wert) ?? ''}“`}</span> : null}
            </p>
          ) : <p className="tw-an-blatt-feld tw-muted">F7 springt zum nächsten Feld, das einen Blick braucht.</p>}
          {blatt ? <Zeichnungsblatt key={blatt.id} datei={blatt} stelle={stelle?.fundstelle ?? null} feld={FELDER.find((f) => f.feld === aktiv?.feld)?.text ?? null} ruht={sichert} /> : <p className="tw-blatt-leer tw-muted">Zu dieser Zeile gibt es keine Zeichnung.</p>}
        </div>
      ) : null}
      </div>}
    </Card>
  )
}

/** Zeile mit der Schreibweise des vorhandenen Artikels; aus Dateien gelesene Werte gelten danach als eingetragen. */
const umgestellt = (z: Vorschauzeile, a: AehnlicherArtikel): Vorschauzeile =>
  ({ ...z, werte: mitVorhandenem(z.werte, a), ...(z.dateien ? { eigene: [...new Set([...(z.eigene ?? []), 'zeichnungsnummer' as const, ...(a.index && !z.werte.index?.trim() ? ['index' as const] : [])])] } : {}) })
const ersteNr = (p: Zeilenpruefung | undefined) => (p?.erste === null || p?.erste === undefined ? null : p.erste + 1)

/** Eine Zeile; bei 500 Zeilen darf ein Tastendruck nur sie neu zeichnen. */
const Zeile = memo(function Zeile({ nr, zeile, felder, pruefung: p, ersteNr: erste, verfahren, setze, verwende, weglassen, dateien, onDatei }: {
  nr: number
  zeile: Vorschauzeile
  felder: readonly (typeof FELDER)[number][]
  pruefung: Zeilenpruefung | undefined
  ersteNr: number | null
  verfahren: readonly { wert: string; text: string }[]
  setze: (key: number, feld: Zeilenfeld, wert: string) => void
  verwende: (key: number, a: AehnlicherArtikel) => void
  weglassen: (key: number) => void
  dateien: readonly Zeichnungsdatei[]
  onDatei: ((id: string, was: 'weglassen' | 'zuordnen') => void) | undefined
}) {
  const anfang = `an-z${zeile.key}`
  const meldungen = p ? [...p.hinweise, ...(p.bekannt ? [bekanntText(p.bekannt, p.index)] : [])] : []
  return (
    <tr data-key={zeile.key}>
      <td className="tw-end tw-muted">{nr}</td>
      {felder.map((f) => {
        const fehler = p?.fehler[f.feld] ?? (f.feld === 'menge' ? p?.fehler.staffel : undefined)
        const id = `${anfang}-${f.feld}`
        const wert = zeile.werte[f.feld]
        const lage = zeile.lage?.[f.feld]
        const pruefen = zuPruefen(lage, wert)
        const zurWahl = angebote(lage, wert)
        // Vorschlag und Bekanntes stehen als Platzhalter: sichtbar, aber nicht als Eingabe des Benutzers.
        const platzhalter = f.feld === 'bezeichnung' ? (p?.bezeichnung ?? '') : f.feld === 'index' && p?.indexOffen && !zeile.dateien?.length ? 'offen' : undefined
        return (
          <td key={f.feld}>
            {f.feld === 'verfahren' ? (
              <Auswahlliste zelle className="tw-an-wahl" aria-label={`Verfahren, Zeile ${nr}`} value={(zeile.werte.verfahren && verfahren.some((v) => v.wert === zeile.werte.verfahren) ? zeile.werte.verfahren : p?.verfahren) ?? ''} eintraege={verfahren} placeholder="–"
                onChange={(e) => setze(zeile.key, 'verfahren', e.target.value)} />
            ) : (
              <input id={id} data-spalte={f.feld} className={`tw-input-cell${f.mono ? ' tw-mono' : ''}${pruefen ? ' tw-an-pruefen' : ''}`} aria-label={`${f.text}, Zeile ${nr}`} maxLength={f.max} autoComplete="off" value={wert ?? ''} placeholder={platzhalter}
                data-pruefen={pruefen || undefined} aria-invalid={fehler ? true : undefined} aria-describedby={[fehler ? `${id}-msg` : null, lage && (pruefen || zurWahl.length) ? `${id}-lage` : null].filter(Boolean).join(' ') || undefined} onChange={(e) => setze(zeile.key, f.feld, e.target.value)} />
            )}
            {fehler ? <span id={`${id}-msg`} className="tw-cell-msg">{fehler}</span> : null}
            {lage && (pruefen || zurWahl.length) ? (
              <span id={`${id}-lage`} className="tw-an-lage">
                {pruefen && wert ? <span className="tw-an-warnung" title={lage.pruefen ?? undefined}>bitte prüfen</span> : null}
                {zurWahl.slice(0, 3).map((a) => (
                  // Mit der Tastatur übernimmt F4 im Feld; ein Halt je Angebot verlängerte den Weg durch die Zeile.
                  <button key={a.wert} type="button" tabIndex={-1} className="tw-an-angebot" title={a.hinweis} aria-label={`${f.text}, Zeile ${nr}: ${a.wert} übernehmen`} onClick={() => setze(zeile.key, f.feld, a.wert)}>{a.wert}?</button>
                ))}
              </span>
            ) : null}
          </td>
        )
      })}
      <td className="tw-cell-wrap">
        {p ? <StatusBadge tone={BEFUND[p.befund].ton}>{p.befund === 'Doppelt' && erste ? `doppelt, wie Zeile ${erste}` : BEFUND[p.befund].text}</StatusBadge> : <span className="tw-muted">…</span>}
        {p?.artikel ? <span className="tw-caption">{` Artikel ${p.artikel}`}</span> : null}
        {p?.indexOffen && p.befund === 'Neu' && (zeile.werte.index?.trim() || !zeile.dateien?.length) ? <span className="tw-an-zusatz">Index offen: wird als Rückfrage angelegt</span> : null}
        {p?.aehnliche?.map((a) => (
          <span key={a.artikel} className="tw-an-zusatz">
            <span className="tw-an-warnung">Vielleicht vorhanden:</span>{` ${a.artikel} ${a.bezeichnung} (${a.grund})`}
            {a.zeichnungsnummer !== null ? <> <button type="button" className="tw-link" aria-label={`Artikel ${a.artikel} verwenden, Zeile ${nr}`} onClick={() => verwende(zeile.key, a)}>verwenden</button></> : null}
          </span>
        ))}
        {meldungen.map((m) => <span key={m} className="tw-an-zusatz">{m}</span>)}
        {dateien.filter((d) => zeile.dateien?.includes(d.id)).map((d) => (
          <span key={d.id} className="tw-an-zeilendatei">
            <Menueknopf text={d.datei.name} label={`Datei ${d.datei.name}, Zeile ${nr}`} className="tw-btn-transparent" onWahl={(w) => onDatei?.(d.id, w as 'weglassen' | 'zuordnen')}
              eintraege={[{ wert: 'zuordnen', text: 'Gehört nicht zu diesem Teil: von Hand zuordnen' }, { wert: 'weglassen', text: 'Weglassen' }]} />
            {d.meldung ? <span className="tw-an-zusatz tw-an-warnung">{d.meldung}</span> : null}
          </span>
        ))}
      </td>
      <td><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${nr} weglassen`} onClick={() => weglassen(zeile.key)}>×</button></td>
    </tr>
  )
})
