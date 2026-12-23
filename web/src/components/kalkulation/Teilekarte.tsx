import { Fragment, useCallback, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { fehlertext, type Unterteil, type Unterteilabgleich, type Unterteilkosten } from '../../lib/api'
import { formatNumber } from '../../lib/format'
import { feldwert, leereUtZeile, type Feldfehler, type UtZeile } from '../../lib/kalkulationFormular'
import { VERSIONSSTATUS, VERSIONSTON } from '../../lib/kalkulationsteil'
import { hrefFor } from '../../lib/router'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { abgleichZu, findeUnterteil, getUnterteilauswahl, holeStand, teilegewicht, unterteilkennung } from '../../lib/unterteile'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'

const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Teil' }, { kopf: 'Artikel', gedaempft: true }, { kopf: 'Status', gedaempft: true }]
/** Nach der letzten Taste so lange warten, bis die Nummer gesucht wird. */
const SUCHE_MS = 150

/**
 * Teile einer Baugruppe: je Zeile eine schon vorhandene Kalkulation mit Menge je Baugruppe. Geändert wird ein Teil nur in seiner eigenen Kalkulation; hier
 * steht der übernommene Stand. Weicht der heutige davon ab, sagt die Zeile es, übernommen wird er auf Knopfdruck (Leitplanke B7).
 * Tasten wie im Material: Enter/↓/↑ gleiche Spalte in der nächsten Zeile, Strg+Entf entfernt die Zeile.
 */
export function Teilekarte({ zeilen, aendern, kosten, baugruppe, gesichert, abgleich, fertiggewicht, onFertiggewicht, feldfehler, details, nurLesen, onLeer }: {
  zeilen: readonly UtZeile[]
  aendern: (f: (zeilen: UtZeile[]) => UtZeile[]) => void
  /** Ergebnis je Zeile; leer, solange nichts gerechnet ist. */
  kosten: readonly Unterteilkosten[]
  /** Eigene Kalkulationsnummer; null vor dem ersten Sichern. */
  baugruppe: number | null
  gesichert: readonly Unterteil[]
  abgleich: readonly Unterteilabgleich[]
  /** Fertiggewicht im Kopf, wie eingegeben. */
  fertiggewicht: string
  onFertiggewicht: (kg: string) => void
  feldfehler: Feldfehler
  details: boolean
  nurLesen: boolean
  /** Das letzte Teil ist entfernt, die Karte verschwindet. */
  onLeer: () => void
}) {
  const bereich = useRef<HTMLDivElement>(null)
  const knopf = useRef<HTMLButtonElement>(null)
  /** Zeile, die nach dem Rendern den Fokus bekommt; eine erste leere Zeile beim Öffnen der Karte ebenso. */
  const ziel = useRef<number | null>(!nurLesen && zeilen.length === 1 && zeilen[0]?.teil === null && !zeilen[0].nummer ? zeilen[0].key : null)
  const suchen = useRef(new Map<number, AbortController>())
  const [offen, setOffen] = useState<Readonly<Record<number, boolean>>>({})
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)

  useLayoutEffect(() => {
    if (ziel.current === null || !bereich.current) return
    fokussiere(feldInZeile(bereich.current, String(ziel.current), 'teil'))
    ziel.current = null
  }, [zeilen])

  const setze = (key: number, neu: Partial<UtZeile>) => aendern((alle) => alle.map((z) => (z.key === key ? { ...z, ...neu } : z)))
  const lade = useCallback(async (text: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const teile = await getUnterteilauswahl(text, baugruppe, signal)
    return { eintraege: teile.map((u) => ({ wert: unterteilkennung(u), text: unterteilkennung(u), zellen: [unterteilkennung(u), u.bezeichnung, u.artikel ? `${u.artikel}${u.index ? ` ${u.index}` : ''}` : '–', VERSIONSSTATUS[u.status]] })), treffer: teile.length }
  }, [baugruppe])

  const waehle = (key: number, text: string) => {
    suchen.current.get(key)?.abort()
    setze(key, { nummer: text, teil: null })
    if (!/^\d+(\/\d+)?$/.test(text.trim())) return
    const ctrl = new AbortController()
    suchen.current.set(key, ctrl)
    window.setTimeout(() => {
      if (ctrl.signal.aborted) return
      findeUnterteil(text, baugruppe, ctrl.signal).then((teil) => {
        if (ctrl.signal.aborted || !teil) return
        setFehler(null)
        // Die Zeile kann inzwischen weg oder anders beschriftet sein.
        aendern((alle) => alle.map((z) => (z.key === key && z.nummer === text ? { ...z, teil, nummer: unterteilkennung(teil) } : z)))
      }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    }, SUCHE_MS)
  }
  const hinzu = () => {
    const neu = leereUtZeile()
    ziel.current = neu.key
    aendern((alle) => [...alle, neu])
  }
  const entferne = (key: number) => {
    const i = zeilen.findIndex((z) => z.key === key)
    suchen.current.get(key)?.abort()
    const naechste = zeilen[i + 1] ?? zeilen[i - 1]
    ziel.current = naechste?.key ?? null
    aendern((alle) => alle.filter((z) => z.key !== key))
    if (!naechste) onLeer()
  }

  const stand = zeilen.map((z) => ({ z, a: abgleichZu(z, gesichert, abgleich) }))
  const neuere = stand.filter((x) => x.a?.uebernehmbar)
  const uebernimm = async (welche: typeof stand) => {
    setLaeuft(true)
    setFehler(null)
    try {
      const neu = await Promise.all(welche.flatMap(({ z, a }) => (a ? [holeStand(z, a)] : [])))
      aendern((alle) => alle.map((z) => { const n = neu.find((x) => x.key === z.key); return n ? { ...z, teil: n.teil, nummer: n.nummer } : z }))
    } catch (e) {
      setFehler(fehlertext(e))
    }
    setLaeuft(false)
  }

  const onTaste = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || nurLesen) return
    const feld = e.target as HTMLElement
    const i = zeilen.findIndex((z) => String(z.key) === feld.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
    const zeile = zeilen[i]
    if (!zeile) return
    if (e.key === 'Delete' && e.ctrlKey) {
      e.preventDefault()
      entferne(zeile.key)
      return
    }
    const richtung = zeilenrichtung(e)
    if (richtung === null) return
    e.preventDefault()
    const naechste = zeilen[i + richtung]
    if (naechste) fokussiere(feldInZeile(e.currentTarget, String(naechste.key), feld.dataset.spalte ?? 'teil'))
    else if (richtung === 1 && e.key === 'Enter') knopf.current?.focus()
  }

  const spalten = 5 + (details ? 2 : 0) + (nurLesen ? 0 : 1)
  const summe = kosten.reduce((n, k) => n + (k.herstellkosten ?? 0), 0)
  const gewicht = nurLesen ? null : teilegewicht(zeilen)
  const gewichtNeu = gewicht !== null && gewicht > 0 && feldwert(gewicht) !== fertiggewicht.trim() ? feldwert(gewicht) : null
  return (
    <Card title="Teile der Baugruppe" id="card-teile" className="tw-material">
      {neuere.length > 0 ? (
        <MessageStrip tone="warning" title={neuere.length === 1 ? 'Ein Teil hat einen neuen Stand.' : `${neuere.length} Teile haben einen neuen Stand.`}
          actions={nurLesen ? undefined : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void uebernimm(neuere)}>{neuere.length === 1 ? 'Neuen Stand übernehmen' : 'Alle neuen Stände übernehmen'}</button>}>
          {`${neuere.map(({ z }) => `${z.nummer} ${z.teil?.auftrag?.bezeichnung ?? ''}`.trim()).join(', ')}. Gerechnet wird mit dem übernommenen Stand.`}
        </MessageStrip>
      ) : null}
      {fehler ? <MessageStrip tone="negative" title="Teil nicht übernommen." onClose={() => setFehler(null)}>{fehler}</MessageStrip> : null}
      <div ref={bereich} className="tw-tabelle-region" onKeyDown={onTaste}>
        <table className="tw-table tw-table-form tw-ag-tabelle tw-mat-tabelle tw-ut-tabelle" aria-labelledby="card-teile">
          <colgroup>
            <col className="tw-mat-nr" />
            <col className="tw-ut-menge" />
            <col />
            <col className="tw-ut-status" />
            <col className="tw-ag-kosten" />
            {details ? <><col className="tw-ut-kosten" /><col className="tw-ut-kosten" /></> : null}
            {nurLesen ? null : <col className="tw-ag-weg" />}
          </colgroup>
          <thead>
            <tr>
              <th scope="col">Kalkulation</th>
              <th scope="col" className="tw-end tw-th-eingabe" title="Stück je Baugruppe">Menge je BG</th>
              <th scope="col">Teil</th>
              <th scope="col">Status</th>
              <th scope="col" className="tw-end" title="Gute Teile für alle Baugruppen einschließlich deren Mehrmenge">Bedarf</th>
              {details ? <><th scope="col" className="tw-end" title="Herstellkosten je benötigtem Teil">HK je Stk €</th><th scope="col" className="tw-end" title="Herstellkosten für den ganzen Bedarf">HK €</th></> : null}
              {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
            </tr>
          </thead>
          <tbody>
            {stand.map(({ z, a }, i) => {
              const k = kosten[i]
              const t = z.teil
              const hinweise = a?.hinweise ?? (t?.status === 'InArbeit' ? ['Arbeitsstand, noch nicht freigegeben.'] : [])
              const auf = offen[z.key] ?? false
              const name = t?.auftrag?.bezeichnung ?? k?.bezeichnung ?? ''
              return (
                <Fragment key={z.key}>
                  <tr data-zeile={z.key} className="tw-row-main">
                    <td>
                      <Auswahlliste zelle freitext className="tw-auswahl-mono" data-spalte="teil" aria-label={`Kalkulation, Teil ${i + 1}`} placeholder="Suche" keineTreffer="Keine Kalkulation gefunden; neue Teile zuerst in KA01 kalkulieren." maxLength={40}
                        value={z.nummer} onChange={(e) => waehle(z.key, e.target.value)} spalten={SPALTEN} lade={lade} aria-invalid={feldfehler[`ut-${z.key}-teil`] ? true : undefined} />
                    </td>
                    <td>
                      <input className="tw-input-cell tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" data-spalte="menge" aria-label={`Menge je Baugruppe, Teil ${i + 1}`} value={z.menge} aria-invalid={feldfehler[`ut-${z.key}-menge`] ? true : undefined} onChange={(e) => setze(z.key, { menge: e.target.value })} />
                    </td>
                    <td className="tw-cell-wrap tw-ut-name">
                      {t ? <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: t.nummer, version: t.versionsnummer })} target="_blank" rel="noreferrer" title="Kalkulation des Teils in neuem Tab">{name}</a> : <span className="tw-muted">Kalkulation wählen</span>}
                    </td>
                    <td>{t ? <StatusBadge tone={VERSIONSTON[a?.status ?? t.status]}>{a && a.status === null ? 'gelöscht' : VERSIONSSTATUS[a?.status ?? t.status]}</StatusBadge> : null}</td>
                    <td className="tw-end">{k ? formatNumber(k.bedarf, 0) : '–'}</td>
                    {details ? <><td className="tw-end">{k?.herstellkostenJeStueck === undefined ? '–' : formatNumber(k.herstellkostenJeStueck)}</td><td className="tw-end">{k?.herstellkosten === undefined ? '–' : formatNumber(k.herstellkosten)}</td></> : null}
                    {nurLesen ? null : <td><button type="button" tabIndex={-1} className="tw-btn tw-btn-transparent" title="Entfernen (Strg+Entf)" aria-label={`Teil ${i + 1} entfernen`} onClick={() => entferne(z.key)}>×</button></td>}
                  </tr>
                  <tr data-zeile={z.key} className="tw-row-sub">
                    <td colSpan={spalten}>
                      <p className="tw-caption tw-cell-wrap" aria-label={`Angaben zu Teil ${i + 1}`}>
                        {[
                          t?.auftrag?.teil?.artikel ? `Artikel ${t.auftrag.teil.artikel}${t.auftrag.teil.index ? ` Index ${t.auftrag.teil.index}` : ''}` : null,
                          k && k.fertigungsmenge !== k.bedarf ? `gefertigt ${formatNumber(k.fertigungsmenge, 0)} Stk` : null,
                          k?.materialkosten === undefined ? null : `Material ${formatNumber(k.materialkosten)} · Fertigung ${formatNumber(k.fertigungskosten ?? 0)}${k.fremdkosten ? ` · Fremd ${formatNumber(k.fremdkosten)}` : ''} €`,
                          k && k.unterteile.length > 0 ? k.unterteile.length === 1 ? 'ein eigenes Teil' : `${k.unterteile.length} eigene Teile` : null,
                          ...hinweise,
                        ].filter(Boolean).join(' · ') || 'Nummer der Kalkulation oder ein Wort aus der Bezeichnung eingeben.'}
                        {a?.uebernehmbar && !nurLesen && neuere.length > 1 ? <>{' '}<button type="button" className="tw-link" disabled={laeuft} onClick={() => void uebernimm([{ z, a }])}>Neuen Stand übernehmen<span className="tw-visually-hidden">{`, Teil ${i + 1}`}</span></button></> : null}
                        {k && k.unterteile.length > 0 ? <>{' '}<button type="button" className="tw-link" aria-expanded={auf} onClick={() => setOffen((x) => ({ ...x, [z.key]: !auf }))}>{auf ? 'weniger' : 'mehr'}<span className="tw-visually-hidden">{` zu Teil ${i + 1}`}</span></button></> : null}
                      </p>
                      {auf && k ? <Teilbaum teile={k.unterteile} /> : null}
                    </td>
                  </tr>
                </Fragment>
              )
            })}
          </tbody>
          {details && zeilen.length > 1 ? <tfoot><tr><td colSpan={6}>Teile gesamt</td><td className="tw-end">{kosten.length === 0 ? '–' : formatNumber(summe)}</td>{nurLesen ? null : <td />}</tr></tfoot> : null}
        </table>
      </div>
      {nurLesen ? null : (
        <div className="tw-card-note tw-ag-fuss">
          <button ref={knopf} type="button" className="tw-btn" onClick={hinzu}>Teil hinzufügen</button>
          <a className="tw-link" href={hrefFor({ page: 'kalkulation' })} target="_blank" rel="noreferrer">Neues Teil kalkulieren</a>
          {gewichtNeu ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onFertiggewicht(gewichtNeu)}>{`Gewicht der Teile übernehmen: ${gewichtNeu} kg`}</button> : null}
          <p className="tw-caption">Teile gehen mit ihren Herstellkosten ein; Verwaltung, Vertrieb und Gewinn rechnet nur die Baugruppe. Kaufteile stehen im Material.</p>
        </div>
      )}
    </Card>
  )
}

function Teilbaum({ teile }: { teile: readonly Unterteilkosten[] }) {
  return (
    <ul className="tw-caption tw-ut-baum">
      {teile.map((t) => (
        <li key={`${t.nummer}/${t.versionsnummer}`}>
          {`${formatNumber(t.menge, 0)} × ${t.nummer}/${t.versionsnummer} ${t.bezeichnung} · Bedarf ${formatNumber(t.bedarf, 0)} Stk${t.herstellkosten === undefined ? '' : ` · ${formatNumber(t.herstellkosten)} €`}`}
          {t.unterteile.length > 0 ? <Teilbaum teile={t.unterteile} /> : null}
        </li>
      ))}
    </ul>
  )
}

/** „Verwendet in“ am Teil: in welchen Baugruppen diese Kalkulation steckt. */
export function Verwendungskarte({ verwendung }: { verwendung: readonly { id: string; nummer: number; versionsnummer: number; status: keyof typeof VERSIONSSTATUS; bezeichnung: string; menge: number; teilversion: number }[] }) {
  return (
    <Card title="Verwendet in Baugruppen" id="card-verwendung">
      <table className="tw-table" aria-labelledby="card-verwendung">
        <thead><tr><th scope="col">Baugruppe</th><th scope="col">Status</th><th scope="col" className="tw-end">Menge</th><th scope="col" className="tw-end">mit Version</th></tr></thead>
        <tbody>
          {verwendung.map((v) => (
            <tr key={`${v.id}-${v.teilversion}`}>
              <td className="tw-cell-wrap"><a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: v.nummer, version: v.versionsnummer })}>{`${v.nummer}/${v.versionsnummer} ${v.bezeichnung}`}</a></td>
              <td><StatusBadge tone={VERSIONSTON[v.status]}>{VERSIONSSTATUS[v.status]}</StatusBadge></td>
              <td className="tw-end">{formatNumber(v.menge, 0)}</td>
              <td className="tw-end">{v.teilversion}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  )
}
