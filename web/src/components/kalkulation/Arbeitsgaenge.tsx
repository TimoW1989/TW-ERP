import { useEffect, useEffectEvent, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { ArbeitsplatzAuswahl, Kalkulation } from '../../lib/api'
import { formatNumber } from '../../lib/format'
import {
  abweichendeNebenwerte,
  agHinweis,
  detailPasstNicht,
  fuegeAgEin,
  istLeereZeile,
  leereAgZeile,
  leererFremdarbeitsgang,
  uebernimmStammsatz,
  verschiebeAg,
  type AgHinweis,
  type AgZeile,
  type Feldfehler,
  type Stamm,
} from '../../lib/kalkulationFormular'
import { bestaetige } from '../../lib/rueckfrage'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'
import { Arbeitsgangzeile, arbeitsplatzwahl, NEBENFELDER, type Bausteinhilfe, type Fremdhilfe } from './Arbeitsgangzeile'

/** Spalte Arbeitsplatz: Startpunkt jeder neuen Zeile. */
const START = 'platz'

type Aendern = (f: (zeilen: AgZeile[]) => AgZeile[]) => void

/**
 * Arbeitsgänge einer Kalkulation, je Arbeitsgang eine Zeile. Nebenwerte (Bedienanteil, Rüstlohn, Energie, Verbrauch; beim Fremdbezug
 * Transport, Lieferzeit, Lieferant) klappen darunter auf, von selbst bei abweichenden Werten und bei Fehlern.
 *
 * Tasten: Enter/↓/↑ gleiche Spalte in der nächsten/vorigen Zeile, Einfg neuer Arbeitsgang hinter der Zeile (Fokus auf den
 * Arbeitsplatz), Strg+↑/↓ verschiebt den Arbeitsgang, Strg+Entf entfernt die Zeile nach Rückfrage, F2 klappt die Nebenwerte auf
 * (Fokus darin) und wieder zu (Fokus zurück). Entf allein löscht nur Text.
 *
 * Kennt weder Seite noch Server: Zeilen und Ergebnis kommen herein, Änderungen gehen über `aendern` hinaus. Die Spalten richten
 * sich nach der Breite der Karte (Container), nicht nach dem Fenster.
 */
export function Arbeitsgaenge({ zeilen, aendern, stamm, auswahl, ergebnis, feldfehler, details, nurLesen, tasten, onZeile, onDetail, fremdhilfe, bausteinhilfe, verweise, folge = false, actions, vorspann }: {
  zeilen: readonly AgZeile[]
  aendern: Aendern
  stamm: Stamm
  auswahl: readonly ArbeitsplatzAuswahl[]
  ergebnis: Kalkulation | null
  feldfehler: Feldfehler
  /** Recht auf Sätze und Kosten; ohne fehlen die Spalten ganz. */
  details: boolean
  nurLesen: boolean
  /** Einfg gilt auf der ganzen Seite, außer ein Dialog liegt darüber oder die Seite lädt. */
  tasten: boolean
  /** Zeile, in der gerade gearbeitet wird (für F6). */
  onZeile: (key: number) => void
  onDetail: (key: number) => void
  /** Stammdaten zu dieser Karte, soweit der Benutzer sie öffnen darf. */
  verweise?: readonly { page: 'fremdleistungen' | 'arbeitsgangfolgen'; text: string }[]
  /** Preise aus KA12 für Fremdarbeitsgänge. */
  fremdhilfe?: Fremdhilfe
  /** Kostenbausteine für eigene Arbeitsgänge. */
  bausteinhilfe?: Bausteinhilfe
  /** Arbeitsgangfolge (KA14): nur Arbeitsplatz, Bezeichnung und Zeiten. */
  folge?: boolean
  /** Kopf der Karte (Arbeitsgangfolge, Ähnlichteile) und was darunter über der Tabelle steht. */
  actions?: ReactNode
  vorspann?: ReactNode
}) {
  const bereich = useRef<HTMLDivElement>(null)
  const hinzufuegen = useRef<HTMLButtonElement>(null)
  /** Von Hand auf- oder zugeklappte Zeilen; alle anderen folgen ihren Werten. */
  const [geklappt, setGeklappt] = useState<Readonly<Record<number, boolean>>>({})
  /** Nach dem Einfügen, Entfernen oder Aufklappen: Feld, das den Fokus bekommt, sobald die Zeile steht; key null = Knopf „hinzufügen“. */
  const ziel = useRef<{ key: number | null; spalte: string } | null>(null)
  const zuletzt = useRef<number | null>(null)
  /** Spalte, aus der F2 in die Nebenwerte führte. */
  const herkunft = useRef(START)
  const platzwahl = useMemo(() => arbeitsplatzwahl(auswahl), [auswahl])

  useLayoutEffect(() => {
    const z = ziel.current
    if (!z || !bereich.current) return
    ziel.current = null
    if (z.key === null || !fokussiere(feldInZeile(bereich.current, String(z.key), z.spalte))) hinzufuegen.current?.focus()
  }, [zeilen, geklappt])

  const aendere = (key: number, f: (z: AgZeile) => AgZeile) => aendern((alle) => alle.map((z) => (z.key === key ? f(z) : z)))
  const klappe = (key: number, offen: boolean) => setGeklappt((g) => (g[key] === offen ? g : { ...g, [key]: offen }))
  const fuegeEin = (hinter: number | null, bauer: (nummer: string) => AgZeile) => {
    const { zeilen: neu, neu: zeile } = fuegeAgEin(zeilen, hinter, bauer)
    ziel.current = { key: zeile.key, spalte: START }
    aendern(() => neu)
  }
  const entferne = async (z: AgZeile, spalte: string) => {
    const frage = { titel: `Arbeitsgang ${z.nummer} entfernen?`, text: `${z.bezeichnung.trim() ? `${z.bezeichnung.trim()}. ` : ''}Endgültig erst mit dem Sichern der Kalkulation.`, aktion: 'Entfernen' }
    if (!istLeereZeile(z) && !(await bestaetige(frage))) return
    const i = zeilen.findIndex((x) => x.key === z.key)
    ziel.current = { key: (zeilen[i + 1] ?? zeilen[i - 1])?.key ?? null, spalte }
    aendern((alle) => alle.filter((x) => x.key !== z.key))
  }

  /** Die Zeile behält ihren Schlüssel und damit Fokus und Aufklappung; nur die Nummern bleiben am Platz. */
  const verschiebe = (key: number, richtung: -1 | 1, spalte: string | null) => {
    if (spalte) ziel.current = { key, spalte }
    aendern((alle) => verschiebeAg(alle, key, richtung))
  }

  const infos = zeilen.map((z, i) => {
    const hinweis = agHinweis(z, stamm)
    // Ohne Recht auf Kosten hat nur der Fremdbezug Nebenwerte (Lieferzeit, Lieferant).
    const hatNebenwerte = folge ? z.fremd === null : details || z.fremd !== null
    const abweichend = hatNebenwerte ? abweichendeNebenwerte(z, hinweis) : []
    const fehler = NEBENFELDER.some((f) => feldfehler[`ag-${z.key}-${f}`])
    return { z, hinweis, hatNebenwerte, abweichend, offen: hatNebenwerte && (fehler || (geklappt[z.key] ?? abweichend.length > 0)), k: ergebnis?.arbeitsgaenge[i] }
  })
  const mitKlappe = infos.some((x) => x.hatNebenwerte)
  /** Beim Bearbeiten immer; nur lesend, wenn ein Arbeitsgang eine Detailkalkulation hat. */
  const mitDetail = !folge && (!nurLesen || zeilen.some((z) => z.detail))
  const nachKosten = (mitDetail ? 1 : 0) + (nurLesen ? 0 : 1)
  const spalten = (mitKlappe ? 1 : 0) + 5 + (folge ? 0 : 1) + (details ? 5 : 0) + nachKosten

  const onTaste = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || nurLesen) return
    const feld = e.target as HTMLElement
    const key = feld.closest<HTMLElement>('[data-zeile]')?.dataset.zeile
    const i = infos.findIndex((x) => String(x.z.key) === key)
    const zeile = infos[i]
    if (!zeile) return
    const spalte = feld.dataset.spalte?.split(' ')[0] ?? START
    if (e.key === 'F2') {
      e.preventDefault()
      if (!zeile.hatNebenwerte) return
      const innen = feld.closest('.tw-row-sub') !== null
      if (zeile.offen && innen) {
        fokussiere(feldInZeile(e.currentTarget, String(zeile.z.key), herkunft.current))
        klappe(zeile.z.key, false)
        return
      }
      herkunft.current = spalte
      const erstes = zeile.z.fremd ? (details ? 'transport' : 'lieferzeit') : NEBENFELDER[0]
      // Schon offen (abweichende Werte): nur hinein, zuklappen erst von innen.
      if (zeile.offen) fokussiere(feldInZeile(e.currentTarget, String(zeile.z.key), erstes))
      else {
        ziel.current = { key: zeile.z.key, spalte: erstes }
        klappe(zeile.z.key, true)
      }
      return
    }
    if (e.key === 'Delete' && e.ctrlKey) {
      e.preventDefault()
      void entferne(zeile.z, spalte)
      return
    }
    if (e.ctrlKey && !e.shiftKey && !e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) {
      e.preventDefault()
      const r = e.key === 'ArrowUp' ? -1 : 1
      if (zeilen[i + r]) verschiebe(zeile.z.key, r, spalte)
      return
    }
    const richtung = zeilenrichtung(e)
    if (richtung === null) return
    e.preventDefault()
    const naechste = infos[i + richtung]
    if (naechste) fokussiere(feldInZeile(e.currentTarget, String(naechste.z.key), spalte))
    else if (richtung === 1 && e.key === 'Enter') hinzufuegen.current?.focus()
  }

  // Einfg gilt auch im Kopf und in den übrigen Karten; mitten in der Tabelle kommt der neue Arbeitsgang hinter die Zeile.
  const onEinfg = useEffectEvent((e: globalThis.KeyboardEvent) => {
    if (e.key !== 'Insert' || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey || e.defaultPrevented || !tasten || nurLesen) return
    if (document.querySelector('dialog[open]')) return
    e.preventDefault()
    const i = bereich.current?.contains(document.activeElement) ? zeilen.findIndex((z) => z.key === zuletzt.current) : -1
    fuegeEin(i >= 0 ? i : null, leereAgZeile)
  })
  useEffect(() => {
    const h = (e: globalThis.KeyboardEvent) => onEinfg(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const fremdkosten = ergebnis?.arbeitsgaenge.reduce((n, a) => n + (a.fremdkosten ?? 0), 0) ?? 0
  const summe = (text: string, wert: number | undefined) => (
    <tr>
      <td colSpan={spalten - 2 - nachKosten}>{text}</td>
      <td className="tw-end" colSpan={2}>{wert === undefined ? '–' : formatNumber(wert)}</td>
      {nachKosten > 0 ? <td colSpan={nachKosten} /> : null}
    </tr>
  )

  return (
    <Card title="Arbeitsgänge" id="card-ag" className="tw-ag" actions={actions}>
      {vorspann}
      <div ref={bereich} className="tw-tabelle-region" onKeyDown={onTaste}>
        <table className={details ? 'tw-table tw-table-form tw-ag-tabelle' : 'tw-table tw-table-form tw-ag-tabelle tw-ag-kurz'} aria-labelledby="card-ag">
          <colgroup>
            {mitKlappe ? <col className="tw-ag-klapp" /> : null}
            <col className="tw-ag-nr" />
            <col className="tw-ag-platz" />
            <col />
            <col className="tw-ag-zeit" />
            <col className="tw-ag-zeit" />
            {folge ? null : <col className="tw-ag-herkunft" />}
            {details ? (
              <>
                <col className="tw-ag-satz" />
                <col className="tw-ag-satz" />
                <col className="tw-ag-laufsatz" />
                <col className="tw-ag-kosten tw-ag-ruestkosten" />
                <col className="tw-ag-kosten" />
              </>
            ) : null}
            {mitDetail ? <col className="tw-ag-detail" /> : null}
            {nurLesen ? null : <col className="tw-ag-weg" />}
          </colgroup>
          <thead>
            <tr>
              {mitKlappe ? <th scope="col"><span className="tw-visually-hidden">Nebenwerte</span></th> : null}
              <th scope="col">AG</th>
              <th scope="col">Arbeitsplatz</th>
              <th scope="col">Arbeitsgang</th>
              <th scope="col" className="tw-end tw-th-eingabe">tr min</th>
              <th scope="col" className="tw-end tw-th-eingabe">te min</th>
              {folge ? null : <th scope="col" title="eingetippt = geschätzt, aus der Detailkalkulation = gerechnet">Zeit ist</th>}
              {details ? (
                <>
                  <th scope="col" className="tw-end tw-th-eingabe">Maschine €/h</th>
                  <th scope="col" className="tw-end tw-th-eingabe">Lohn €/h</th>
                  <th scope="col" className="tw-end" title="Maschine + Energie + Lohn × Bedienanteil">Laufsatz €/h</th>
                  <th scope="col" className="tw-end">Rüsten €</th>
                  <th scope="col" className="tw-end" title="einschließlich Verbrauchsmaterial">Laufen €</th>
                </>
              ) : null}
              {mitDetail ? <th scope="col"><span className="tw-visually-hidden">Detailkalkulation</span></th> : null}
              {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
            </tr>
          </thead>
          <tbody>
            {infos.map((x, i) => (
              <Arbeitsgangzeile
                key={x.z.key}
                {...x}
                {...{ stamm, platzwahl, details, nurLesen, mitKlappe, mitDetail, spalten, fremdhilfe, bausteinhilfe, folge }}
                index={i}
                fehler={(feld) => (feldfehler[`ag-${x.z.key}-${feld}`] ? true : undefined)}
                aendere={(f) => aendere(x.z.key, f)}
                onKlappe={(offen) => klappe(x.z.key, offen)}
                onFokus={() => { zuletzt.current = x.z.key; onZeile(x.z.key) }}
                onDetail={() => onDetail(x.z.key)}
                onEntfernen={() => void entferne(x.z, START)}
                onVerschieben={{ hoch: i > 0 ? () => verschiebe(x.z.key, -1, null) : null, runter: i < zeilen.length - 1 ? () => verschiebe(x.z.key, 1, null) : null }}
              />
            ))}
            {zeilen.length === 0 ? <tr><td colSpan={spalten} className="tw-muted">Keine Arbeitsgänge.</td></tr> : null}
          </tbody>
          {details ? (
            <tfoot>
              {summe('Fertigungskosten', ergebnis?.fertigungskosten)}
              {fremdkosten > 0 ? summe('Fremdleistungen', fremdkosten) : null}
            </tfoot>
          ) : null}
        </table>
      </div>
      {nurLesen ? null : (
        <div className="tw-card-note tw-ag-fuss">
          <button ref={hinzufuegen} type="button" className="tw-btn" onClick={() => fuegeEin(null, leereAgZeile)}>
            Arbeitsgang hinzufügen <span className="tw-btn-key" aria-hidden="true">Einfg</span>
          </button>
          <button type="button" className="tw-btn" onClick={() => fuegeEin(null, leererFremdarbeitsgang)}>Fremdarbeitsgang hinzufügen</button>
          {verweise?.map((v) => <a key={v.page} className="tw-link" href={hrefFor({ page: v.page })}>{v.text}</a>)}
          <p className="tw-caption tw-tasten">
            <kbd>Enter</kbd> <kbd>↓</kbd> <kbd>↑</kbd> Zeile · <kbd>F2</kbd> Nebenwerte · {folge ? null : <><kbd>F6</kbd> Detail · </>} <kbd>Strg+↑↓</kbd> verschieben · <kbd>Strg+Entf</kbd> entfernen
          </p>
        </div>
      )}
    </Card>
  )
}

/** Meldungen zu den Arbeitsgängen über der Tabelle: geänderte Stammsätze, ungeteilter Altbestand, gesperrte Arbeitsplätze, unpassendes Detail. */
export function Arbeitsgangmeldungen({ zeilen, aendern, stamm, auswahl, details, nurLesen }: { zeilen: readonly AgZeile[]; aendern: Aendern; stamm: Stamm; auswahl: readonly ArbeitsplatzAuswahl[]; details: boolean; nurLesen: boolean }) {
  const mit = (art: AgHinweis['art']) => zeilen.filter((z) => agHinweis(z, stamm).art === art)
  const uebernimm = (art: AgHinweis['art']) => aendern((alle) => alle.map((z) => (agHinweis(z, stamm).art === art ? uebernimmStammsatz(z, stamm) : z)))
  const nummern = (l: readonly AgZeile[]) => l.map((z) => z.nummer).join(', ')
  const abweichend = mit('abweichung')
  const ungeteilt = mit('ungeteilt')
  const gesperrt = mit('gesperrt')
  const unpassend = zeilen.filter((z) => detailPasstNicht(z, auswahl))
  return (
    <>
      {abweichend.length > 0 ? (
        <MessageStrip tone="warning" title="Stammsatz geändert." actions={nurLesen ? undefined : <button type="button" className="tw-btn" onClick={() => uebernimm('abweichung')}>Stammsätze übernehmen</button>}>
          {`Arbeitsgang ${nummern(abweichend)}: Die Sätze im Arbeitsplatzstamm haben sich seit dem Anlegen geändert.`}
        </MessageStrip>
      ) : null}
      {ungeteilt.length > 0 && details && !nurLesen ? (
        <MessageStrip tone="information" title="Satz ungeteilt aus dem Altbestand." actions={<button type="button" className="tw-btn" onClick={() => uebernimm('ungeteilt')}>Nach Stamm aufteilen</button>}>
          {`Arbeitsgang ${nummern(ungeteilt)}: Der alte Gesamtsatz steht im Maschinensatz. „Nach Stamm aufteilen“ übernimmt Maschinen- und Lohnsatz aus dem Arbeitsplatz.`}
        </MessageStrip>
      ) : null}
      {unpassend.length > 0 ? (
        <MessageStrip tone="warning" title="Detailkalkulation passt nicht zum Arbeitsplatz.">
          {`Arbeitsgang ${nummern(unpassend)}: Das Detail rechnet eine Technologie, die der Arbeitsplatz nicht hat. Es bleibt unverändert, bis es im Detail (F6) neu gerechnet oder entfernt wird.`}
        </MessageStrip>
      ) : null}
      {gesperrt.length > 0 ? (
        <MessageStrip tone="warning" title="Arbeitsplatz gesperrt.">
          {`Arbeitsgang ${gesperrt.map((z) => `${z.nummer} (${z.arbeitsplatz})`).join(', ')}: Der Arbeitsplatz ist gesperrt. Die Kalkulation bleibt gültig; für neue Arbeitsgänge einen anderen wählen.`}
        </MessageStrip>
      ) : null}
    </>
  )
}
