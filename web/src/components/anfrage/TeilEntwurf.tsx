import { memo } from 'react'
import { artikelfolge, bekanntText, eindeutigVorhanden, mitVorhandenem, type Zeilenfeld, type Zeilenpruefung } from '../../lib/anfragen'
import { istLeer, nurZahlen, type Teilzeile } from '../../lib/teile'
import type { AehnlicherArtikel } from '../../lib/vorartikel'
import { angebote, zuPruefen, type Zeichnungsdatei } from '../../lib/zeichnungen'
import { Auswahlliste, type Auswahleintrag, type Auswahltreffer } from '../Auswahlliste'
import { Menueknopf } from '../Menueknopf'
import { StatusBadge, type BadgeTone } from '../StatusBadge'

export interface Zeilenangabe { feld: Zeilenfeld; text: string; max: number; mono?: boolean }
/** Eigene Spalten der Tabelle. */
export const SPALTENFELDER = {
  zeichnungsnummer: { feld: 'zeichnungsnummer', text: 'Zeichnung', max: 60, mono: true },
  index: { feld: 'index', text: 'Index', max: 20, mono: true },
  bezeichnung: { feld: 'bezeichnung', text: 'Bezeichnung', max: 200 },
  werkstoff: { feld: 'werkstoff', text: 'Werkstoff', max: 200 },
  menge: { feld: 'menge', text: 'Mengen', max: 100 },
} as const satisfies Partial<Record<Zeilenfeld, Zeilenangabe>>
/** Weitere Angaben: unter der Bezeichnung, sobald etwas dasteht, sonst im Dialog (F2). */
export const ZUSATZFELDER: readonly Zeilenangabe[] = [
  { feld: 'oberflaeche', text: 'Oberfläche', max: 200 },
  { feld: 'gewicht', text: 'Gewicht', max: 40 },
  { feld: 'wunschtermin', text: 'Wunschtermin', max: 40 },
  { feld: 'kundenSachnummer', text: 'Kunden-Sachnr.', max: 60, mono: true },
  { feld: 'staffel', text: 'Staffel', max: 100 },
  { feld: 'bemerkung', text: 'Bemerkung', max: 300 },
]
export const feldtext = (feld: Zeilenfeld): string => [...Object.values(SPALTENFELDER), ...ZUSATZFELDER].find((f) => f.feld === feld)?.text ?? 'Verfahren'

const BEFUND: Readonly<Record<Zeilenpruefung['befund'], { text: string; ton: BadgeTone }>> = {
  Neu: { text: 'neu', ton: 'positive' }, IndexNachgereicht: { text: 'Index nachgereicht', ton: 'information' }, SchonInAnfrage: { text: 'schon in der Anfrage', ton: 'neutral' },
  Doppelt: { text: 'doppelt', ton: 'neutral' }, Fehler: { text: 'Fehler', ton: 'negative' },
}
const KEINE_DATEIEN: readonly Zeichnungsdatei[] = []

/** Zeile mit der Schreibweise des vorhandenen Artikels; aus Dateien gelesene Werte gelten danach als eingetragen. */
export const umgestellt = (z: Teilzeile, a: AehnlicherArtikel): Teilzeile =>
  ({ ...z, werte: mitVorhandenem(z.werte, a), ...(z.dateien || z.text ? { eigene: [...new Set([...(z.eigene ?? []), 'zeichnungsnummer' as const, ...(a.index && !z.werte.index?.trim() ? ['index' as const] : [])])] } : {}) })
export { eindeutigVorhanden }

/** Noch nicht gesicherte Zeile oder die leere letzte. Mit 500 Zeilen darf ein Tastendruck nur sie neu zeichnen. */
export const TeilEntwurf = memo(function TeilEntwurf({ nr, zeile, mitWahl, letzte, pruefung: p, ersteNr, mahnen, verfahren, werkstoffe, sucheZeichnung, kopfmengen, ruht, setze, verwende, weglassen, onWeitere, dateien = KEINE_DATEIEN, onDatei }: {
  nr: number
  zeile: Teilzeile
  /** Die Tabelle hat vorn eine Spalte zum Auswählen. */
  mitWahl: boolean
  letzte: boolean
  pruefung: Zeilenpruefung | undefined
  /** Zeile, die bei „doppelt“ zählt. */
  ersteNr: number | null
  /** Fehlende Angaben anmahnen; beim Tippen noch nicht. */
  mahnen: boolean
  verfahren: readonly { wert: string; text: string }[]
  werkstoffe: readonly Auswahleintrag[]
  sucheZeichnung: (text: string, signal: AbortSignal) => Promise<Auswahltreffer>
  kopfmengen: string
  ruht: boolean
  setze: (key: number, feld: Zeilenfeld, wert: string) => void
  verwende: (key: number, a: AehnlicherArtikel) => void
  weglassen: (key: number) => void
  onWeitere: (key: number) => void
  dateien?: readonly Zeichnungsdatei[]
  onDatei: (id: string, was: 'weglassen' | 'zuordnen') => void
}) {
  const leer = istLeer(zeile)
  const getippt = zeile.schub === null
  const eingabe = ({ feld, text, max, mono }: Zeilenangabe, zusatz = false) => {
    const wert = zeile.werte[feld] ?? ''
    const gemeldet = p?.fehler[feld] ?? (feld === 'menge' ? p?.fehler.staffel : undefined)
    const fehler = gemeldet && (wert.trim() || mahnen || !getippt) ? gemeldet : undefined
    const id = `an-z${zeile.key}-${feld}`
    const lage = zeile.lage?.[feld]
    const pruefen = zuPruefen(lage, wert)
    const zurWahl = angebote(lage, wert)
    // Vorschlag und Bekanntes stehen als Platzhalter: sichtbar, aber nicht als Eingabe des Benutzers.
    const platzhalter = feld === 'bezeichnung' ? (p?.bezeichnung || undefined) : feld === 'index' ? (p?.indexOffen && !zeile.dateien?.length && !leer ? 'offen' : undefined) : feld === 'menge' ? (leer ? undefined : kopfmengen) : undefined
    const gemeinsam = {
      id, 'data-spalte': feld, 'data-pruefen': pruefen || undefined, 'aria-label': `${text}, Zeile ${nr}`, maxLength: max, value: wert, placeholder: platzhalter,
      'aria-invalid': fehler ? true : undefined, 'aria-describedby': [fehler ? `${id}-msg` : null, lage && (pruefen || zurWahl.length) ? `${id}-lage` : null].filter(Boolean).join(' ') || undefined,
      onChange: (e: { target: { value: string } }) => setze(zeile.key, feld, e.target.value),
    }
    return (
      <>
        {/* Vorschläge bekommt nur, wer tippt: Eingefügte Zeilen stehen schon fertig da, und bei 500 wäre es zu viel. */}
        {getippt && (feld === 'zeichnungsnummer' || feld === 'werkstoff')
          ? <Auswahlliste zelle freitext nurVorschlag zeilentasten className={`tw-an-vorschlag${pruefen ? ' tw-an-pruefen' : ''}${mono ? ' tw-auswahl-mono' : ''}`} {...(feld === 'werkstoff' ? { eintraege: werkstoffe, spalten: WERKSTOFFSPALTEN } : { lade: sucheZeichnung, spalten: ZEICHNUNGSSPALTEN })} {...gemeinsam} readOnly={ruht} />
          : <input {...gemeinsam} className={`tw-input-cell${mono ? ' tw-mono' : ''}${pruefen ? ' tw-an-pruefen' : ''}`} autoComplete="off" readOnly={ruht} tabIndex={zusatz && !fehler && !pruefen ? -1 : undefined} />}
        {fehler ? <span id={`${id}-msg`} className="tw-cell-msg">{fehler}</span> : null}
        {lage && (pruefen || zurWahl.length) ? (
          <span id={`${id}-lage`} className="tw-an-lage">
            {pruefen && wert ? <span className="tw-an-warnung" title={lage?.pruefen ?? undefined}>bitte prüfen</span> : null}
            {zurWahl.slice(0, 3).map((a) => (
              // Mit der Tastatur übernimmt F4 im Feld; ein Halt je Angebot verlängerte den Weg durch die Zeile.
              <button key={a.wert} type="button" tabIndex={-1} className="tw-an-angebot" title={a.hinweis} aria-label={`${text}, Zeile ${nr}: ${a.wert} übernehmen`} onClick={() => setze(zeile.key, feld, a.wert)}>{a.wert}?</button>
            ))}
          </span>
        ) : null}
      </>
    )
  }
  const meldungen = [...(p?.hinweise ?? []), ...(p?.bekannt ? [bekanntText(p.bekannt, p.index)] : []), ...(getippt && nurZahlen(zeile.werte) ? ['Die Zeile besteht nur aus Zahlen. Stehen sie in den richtigen Spalten?'] : [])]
  const folge = p && !leer ? artikelfolge(p) : null
  const gewaehltesVerfahren = (zeile.werte.verfahren && verfahren.some((v) => v.wert === zeile.werte.verfahren) ? zeile.werte.verfahren : p?.verfahren) ?? ''
  const zusatz = ZUSATZFELDER.filter(({ feld }) => zeile.werte[feld]?.trim() || zeile.angefasst?.includes(feld) || zuPruefen(zeile.lage?.[feld], zeile.werte[feld]) || p?.fehler[feld])
  return (
    <tr data-key={zeile.key} data-leer={letzte || undefined} className={letzte ? 'tw-an-leerzeile' : 'tw-an-neu'}>
      {mitWahl ? <td /> : null}
      <td className="tw-end tw-muted">{letzte ? <><span aria-hidden="true">+</span><span className="tw-visually-hidden">neue Zeile</span></> : nr}</td>
      <td>{eingabe(SPALTENFELDER.zeichnungsnummer)}</td>
      <td>{eingabe(SPALTENFELDER.index)}</td>
      <td>
        {eingabe(SPALTENFELDER.bezeichnung)}
        {leer ? null : (
          <span className="tw-an-mehr">
            {gewaehltesVerfahren ? (
              <Menueknopf ohneTab disabled={ruht} className="tw-btn-transparent" text={verfahren.find((v) => v.wert === gewaehltesVerfahren)?.text ?? gewaehltesVerfahren} label={`Verfahren, Zeile ${nr}: ${verfahren.find((v) => v.wert === gewaehltesVerfahren)?.text ?? gewaehltesVerfahren}${p?.verfahrenVorgeschlagen ? ', aus der Bezeichnung vorgeschlagen' : ''}`}
                eintraege={verfahren} onWahl={(w) => setze(zeile.key, 'verfahren', w)} />
            ) : null}
            {zusatz.map((f) => <span key={f.feld} className="tw-an-angabe"><span aria-hidden="true">{f.text}</span><span>{eingabe(f, true)}</span></span>)}
          </span>
        )}
      </td>
      <td>{eingabe(SPALTENFELDER.werkstoff)}</td>
      <td>{eingabe(SPALTENFELDER.menge)}{zeile.werte.menge?.trim() ? <span className="tw-an-zusatz">(eigene)</span> : null}</td>
      <td className="tw-cell-wrap">
        {folge ? <span>{folge.text}{folge.artikel ? <>{' '}<span className="tw-mono">{folge.artikel}</span></> : null}</span> : null}
        {leer ? null : p?.aehnliche?.map((a) => (
          <span key={a.artikel} className="tw-an-zusatz">
            <span className="tw-an-warnung">Vielleicht vorhanden:</span>{` ${a.artikel} ${a.bezeichnung} (${a.grund})`}
            {a.zeichnungsnummer !== null ? <> <button type="button" className="tw-link" aria-label={`Artikel ${a.artikel} verwenden, Zeile ${nr}`} onClick={() => verwende(zeile.key, a)}>verwenden</button></> : null}
          </span>
        ))}
      </td>
      <td className="tw-cell-wrap">
        {leer ? null : (
          <>
            {p && (p.befund !== 'Fehler' || !getippt || mahnen || Object.keys(p.fehler).some((f) => zeile.werte[f as Zeilenfeld]?.trim())) ? <StatusBadge tone={BEFUND[p.befund].ton}>{p.befund === 'Doppelt' && ersteNr !== null ? `doppelt, wie Zeile ${ersteNr}` : BEFUND[p.befund].text}</StatusBadge> : null}
            <span className="tw-an-zusatz tw-an-warnung">nicht gesichert</span>
            {p?.indexOffen && p.befund === 'Neu' && (zeile.werte.index?.trim() || !zeile.dateien?.length) ? <span className="tw-an-zusatz">Index offen: wird als Rückfrage angelegt</span> : null}
            {meldungen.map((m) => <span key={m} className="tw-an-zusatz">{m}</span>)}
            {zeile.text ? <span className="tw-an-zusatz">{`aus: ${Object.values(zeile.text).find((l) => l.quelle)?.quelle?.replace(/: „.*$/s, '') ?? 'Text'}`}</span> : null}
            {dateien.filter((d) => zeile.dateien?.includes(d.id)).map((d) => (
              <span key={d.id} className="tw-an-zeilendatei">
                <Menueknopf text={d.datei.name} label={`Datei ${d.datei.name}, Zeile ${nr}`} className="tw-btn-transparent" onWahl={(w) => onDatei(d.id, w as 'weglassen' | 'zuordnen')}
                  eintraege={[{ wert: 'zuordnen', text: 'Gehört nicht zu diesem Teil: von Hand zuordnen' }, { wert: 'weglassen', text: 'Weglassen' }]} />
                {d.meldung ? <span className="tw-an-zusatz tw-an-warnung">{d.meldung}</span> : null}
              </span>
            ))}
          </>
        )}
      </td>
      <td className="tw-end">
        {leer ? null : (
          <span className="tw-an-knoepfe">
            <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Weitere Angaben, Zeile ${nr}`} title="Weitere Angaben (F2)" disabled={ruht} onClick={() => onWeitere(zeile.key)}>…</button>
            <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${nr} herausnehmen`} title="Zeile herausnehmen (Strg+Entf)" disabled={ruht} onClick={() => weglassen(zeile.key)}>×</button>
          </span>
        )}
      </td>
    </tr>
  )
})
const ZEICHNUNGSSPALTEN = [{ kopf: 'Zeichnung', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Artikel', mono: true, gedaempft: true }]
const WERKSTOFFSPALTEN = [{ kopf: 'Werkstoff' }, { kopf: 'Kurzname' }, { kopf: 'Nummer', mono: true, gedaempft: true }]
