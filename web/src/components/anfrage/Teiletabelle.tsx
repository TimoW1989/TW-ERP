import { Fragment, useCallback, useEffect, useEffectEvent, useMemo, useRef, useState, useSyncExternalStore, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import type { Position, Zeilenfeld, Zeilenpruefung } from '../../lib/anfragen'
import { fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { aendereZeilen, istLeer, type Teilaenderungen, type Teilfeld, type Teilzeile } from '../../lib/teile'
import type { AehnlicherArtikel } from '../../lib/vorartikel'
import { angebote, naechstesAngebot, stelleZu, type Zeichnungsdatei } from '../../lib/zeichnungen'
import type { Auswahleintrag, Auswahltreffer } from '../Auswahlliste'
import { Zeichnungsblatt } from '../dokumente/Zeichnungsblatt'
import { feldtext, TeilEntwurf, umgestellt, ZUSATZFELDER } from './TeilEntwurf'
import type { Fragezeichen } from '../../lib/objektfragen'
import { TeilGesichert, type Positionsbefehl } from './TeilGesichert'

/** In die leere letzte Zeile springen. */
export const zurLeerenZeile = (): boolean => fokussiere(document.querySelector<HTMLElement>('.tw-an-teile tr[data-leer] [data-spalte="zeichnungsnummer"]'))
/** Feld einer noch nicht gesicherten Zeile. */
export const teilfeld = (key: number, feld: Zeilenfeld): HTMLElement | null => document.querySelector<HTMLElement>(`.tw-an-teile tr[data-key="${key}"] [data-spalte="${feld}"]`)

/** Unter dieser Breite passt das Blatt nicht mehr neben die Tabelle und steht unter der aktiven Zeile; dieselbe Grenze wie in app.css. */
const SCHMAL = '(max-width: 1400px)'
const beiBreite = (melde: () => void) => {
  const m = window.matchMedia?.(SCHMAL)
  m?.addEventListener('change', melde)
  return () => m?.removeEventListener('change', melde)
}

const nachbar = (zeile: Element, richtung: 1 | -1, spalte: string): HTMLElement | null => {
  for (let z = richtung > 0 ? zeile.nextElementSibling : zeile.previousElementSibling; z; z = richtung > 0 ? z.nextElementSibling : z.previousElementSibling) {
    const feld = z.querySelector<HTMLElement>(`[data-spalte="${spalte}"]`)
    if (feld) return feld
  }
  return null
}

/**
 * Teile der Anfrage: gesicherte Positionen, darunter noch nicht gesicherte Zeilen und immer eine leere. Tab geht ins nächste Feld, Enter ins nächste Teil,
 * ↑ ↓ bleiben in der Spalte, Strg+Entf nimmt die Zeile heraus, F2 öffnet die weiteren Angaben. Mit Zeichnungen steht das Blatt daneben, auf schmalen
 * Bildschirmen unter der aktiven Zeile; der Rahmen folgt dem Feld; F7 springt zum nächsten Feld, das einen Blick braucht, F4 übernimmt dort den nächsten angebotenen Wert. Kästchen: ↑/↓ von Zeile zu Zeile,
 * Umschalt+↑/↓ wählt weiter, Strg+A alle.
 */
export function Teiletabelle({ anfrage, positionen, verfahrenstexte, ich, kalkulieren, pflegen, gesperrt, gewaehlt, onWahl, onOeffne, onBefehl, aenderungen, onAendere, teilfehler, fragen, zeichen,
  bearbeitbar, zeilen, setZeilen, ersteNr, pruefung, gemahnt, gesendet, verfahren, werkstoffe, sucheZeichnung, kopfmengen, zeichnungen, onDatei, onWeitere }: {
  /** Nummer der Anfrage; 0, solange es sie noch nicht gibt. */
  anfrage: number
  positionen: readonly Position[]
  verfahrenstexte: ReadonlyMap<string, string>
  ich: string | undefined
  kalkulieren: boolean
  pflegen: boolean
  gesperrt: boolean
  gewaehlt: ReadonlySet<string>
  onWahl: (f: (alt: ReadonlySet<string>) => ReadonlySet<string>) => void
  onOeffne: (p: Position) => void
  onBefehl: (b: Positionsbefehl, p: Position) => void
  /** Recht auf Rückfragen und ihre Zeichen je Schlüssel „Anfrage/Position“. */
  fragen: boolean
  zeichen: ReadonlyMap<string, Fragezeichen>
  aenderungen: Teilaenderungen
  onAendere: (p: Position, feld: Teilfeld, wert: string) => void
  /** Vom Server abgelehnte Zellen je Position. */
  teilfehler: Readonly<Record<string, Partial<Record<Teilfeld, string>>>>
  /** Zeilen lassen sich ändern und dazutippen. */
  bearbeitbar: boolean
  /** Noch nicht gesicherte Zeilen, am Ende die leere. */
  zeilen: readonly Teilzeile[]
  setZeilen: (f: (alt: readonly Teilzeile[]) => readonly Teilzeile[]) => void
  /** Nummer der ersten noch nicht gesicherten Zeile. */
  ersteNr: number
  /** Prüfung des Servers je Schlüssel; während die nächste läuft, bleibt die letzte stehen. */
  pruefung: ReadonlyMap<number, Zeilenpruefung & { ersteNr: number | null }>
  gemahnt: ReadonlySet<number>
  /** Zeilen, die gerade gesichert werden; null = es wird nicht gesichert. */
  gesendet: ReadonlySet<number> | null
  verfahren: readonly { wert: string; text: string }[]
  werkstoffe: readonly Auswahleintrag[]
  sucheZeichnung: (text: string, signal: AbortSignal) => Promise<Auswahltreffer>
  kopfmengen: string
  zeichnungen: readonly Zeichnungsdatei[]
  onDatei: (id: string, was: 'weglassen' | 'zuordnen') => void
  onWeitere: (key: number) => void
}) {
  const region = useRef<HTMLDivElement>(null)
  const aendere = useCallback((f: (volle: readonly Teilzeile[]) => readonly Teilzeile[]) => setZeilen((alle) => aendereZeilen(alle, f)), [setZeilen])
  const setze = useCallback((key: number, feld: Zeilenfeld, wert: string) => setZeilen((alle) => aendereZeilen(alle.map((z) => (z.key !== key ? z : {
    ...z, werte: { ...z.werte, [feld]: wert }, ...(z.dateien || z.text ? { eigene: [...new Set([...(z.eigene ?? []), feld])] } : {}), ...(ZUSATZFELDER.some((f) => f.feld === feld) ? { angefasst: [...new Set([...(z.angefasst ?? []), feld])] } : {}),
  })), (volle) => volle)), [setZeilen])
  const verwende = useCallback((key: number, a: AehnlicherArtikel) => aendere((alle) => alle.map((z) => (z.key === key ? umgestellt(z, a) : z))), [aendere])
  /** Zeile herausnehmen; der Fokus bleibt in der Spalte. */
  const weglassen = useCallback((key: number) => {
    const zeile = region.current?.querySelector(`tr[data-key="${key}"]`)
    const drin = zeile?.contains(document.activeElement) === true
    const spalte = (document.activeElement as HTMLElement | null)?.dataset.spalte ?? 'zeichnungsnummer'
    const ziel = drin && zeile ? nachbar(zeile, 1, spalte) ?? nachbar(zeile, -1, spalte) : null
    aendere((alle) => alle.filter((z) => z.key !== key))
    if (ziel) requestAnimationFrame(() => fokussiere(ziel))
  }, [aendere])
  const waehle = useCallback((id: string, an: boolean) => onWahl((alt) => { const neu = new Set(alt); if (an) neu.add(id); else neu.delete(id); return neu }), [onWahl])

  const mitDateien = zeilen.some((z) => z.dateien?.length)
  /** Feld, in dem gearbeitet wird: Dazu zeigt das Blatt die Fundstelle. */
  const [aktiv, setAktiv] = useState<{ key: number; feld: Zeilenfeld } | null>(null)
  const schmal = useSyncExternalStore(beiBreite, () => window.matchMedia?.(SCHMAL).matches ?? false)
  const [blattAuf, setBlattAuf] = useState(true)
  /** Mit gedrückter Maustaste wandert nichts: Rückte das Blatt schon beim Fokus um, träfe der Klick eine andere Zeile. */
  const zeigerUnten = useRef(false)
  const nachKlick = useRef<(() => void) | null>(null)
  useEffect(() => {
    // Erst nach dem Klick, den das Loslassen auslöst.
    const los = () => { zeigerUnten.current = false; const f = nachKlick.current; nachKlick.current = null; if (f) window.setTimeout(f) }
    window.addEventListener('pointerup', los)
    window.addEventListener('pointercancel', los)
    return () => { window.removeEventListener('pointerup', los); window.removeEventListener('pointercancel', los) }
  }, [])
  const zeile = mitDateien ? zeilen.find((z) => z.key === aktiv?.key && z.dateien?.length) ?? (aktiv && zeilen.some((z) => z.key === aktiv.key && !istLeer(z)) ? null : zeilen.find((z) => z.dateien?.length) ?? null) : null
  /** Zeile mit etwas Gelesenem, auch ohne Zeichnung. */
  const gelesene = aktiv ? zeilen.find((z) => z.key === aktiv.key && z.lage) : undefined
  const lage = aktiv ? gelesene?.lage?.[aktiv.feld] : undefined
  const wert = aktiv && gelesene ? gelesene.werte[aktiv.feld] : null
  const stelle = stelleZu(lage, wert)
  const blatt = zeile ? zeichnungen.find((d) => d.id === (stelle?.datei ?? lage?.datei)) ?? zeichnungen.find((d) => zeile.dateien?.includes(d.id) && !/\.(step|stp)$/i.test(d.datei.name)) ?? zeichnungen.find((d) => zeile.dateien?.includes(d.id)) ?? null : null
  const zurWahl = angebote(lage, wert)

  const springe = () => {
    // Kopf zuerst, dann die Tabelle; im Kopf trägt das Kundenfeld die Marke am Rahmen.
    const felder = [...document.querySelectorAll<HTMLElement>('.tw-an-kopffelder [data-pruefen], .tw-an-mengen [data-pruefen]'), ...(region.current?.querySelectorAll<HTMLElement>('input[data-pruefen], input[data-spalte][aria-invalid="true"]') ?? [])]
      .map((f) => (f instanceof HTMLInputElement ? f : f.querySelector<HTMLInputElement>('input'))).filter((f) => f !== null)
    const hier = document.activeElement
    const ziel = felder.find((f) => f !== hier && (!hier || hier === document.body || (hier.compareDocumentPosition(f) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0)) ?? felder.find((f) => f !== hier) ?? felder[0]
    if (ziel) fokussiere(ziel)
    else document.getElementById('an-sichern')?.focus()
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key !== 'F7' || !bearbeitbar || (zeilen.every(istLeer) && !document.querySelector('#card-an-kopf [data-pruefen]')) || document.querySelector('dialog[open]')) return
    e.preventDefault()
    springe()
  })
  useEffect(() => {
    const taste = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', taste)
    return () => window.removeEventListener('keydown', taste)
  }, [])
  // Alles gelesen: gleich zur ersten Stelle, die einen Blick braucht – aber niemandem den Fokus wegnehmen.
  const lesend = zeichnungen.some((d) => d.stand !== 'fertig' && d.stand !== 'fehler')
  const las = useRef(false)
  const gelesen = useEffectEvent(() => {
    if (document.activeElement !== null && document.activeElement !== document.body) return
    const kunde = document.querySelector<HTMLInputElement>('#an-kunde')
    if (kunde && !kunde.value.trim()) kunde.focus()
    else if (document.querySelector('.tw-an-kopffelder [data-pruefen], .tw-an-mengen [data-pruefen], .tw-an-teile [data-pruefen]')) springe()
  })
  useEffect(() => {
    if (lesend) { las.current = true; return }
    if (!las.current) return
    las.current = false
    gelesen()
  }, [lesend])

  const onKaestchen = (e: ReactKeyboardEvent, feld: HTMLInputElement) => {
    if (e.ctrlKey && e.key.toLowerCase() === 'a') { e.preventDefault(); onWahl(() => new Set(positionen.map((p) => p.id))); return }
    if (e.ctrlKey || (e.key !== 'ArrowDown' && e.key !== 'ArrowUp')) return
    e.preventDefault()
    const i = positionen.findIndex((p) => String(p.position) === feld.closest<HTMLElement>('tr')?.dataset.position)
    const [von, nach] = [positionen[i], positionen[i + (e.key === 'ArrowDown' ? 1 : -1)]]
    if (!von || !nach) return
    region.current?.querySelector<HTMLInputElement>(`tr[data-position="${nach.position}"] input[type="checkbox"]`)?.focus()
    // Wie in Listen üblich: Umschalt+Pfeil nimmt mit, wer zurückgeht, gibt die letzte wieder frei.
    if (e.shiftKey) onWahl((alt) => new Set(alt.has(nach.id) && alt.has(von.id) ? [...alt].filter((id) => id !== von.id) : [...alt, von.id, nach.id]))
  }
  const onTabelle = (e: ReactKeyboardEvent) => {
    if (e.defaultPrevented || e.altKey || e.metaKey || !(e.target instanceof HTMLElement)) return
    const tr = e.target.closest<HTMLElement>('tbody tr')
    if (!tr) return
    const position = positionen.find((p) => String(p.position) === tr.dataset.position)
    const entwurf = zeilen.find((z) => String(z.key) === tr.dataset.key)
    if (e.key === 'F2' && (position || (entwurf && !istLeer(entwurf)))) {
      e.preventDefault()
      if (position) onBefehl('Angaben', position)
      else if (entwurf) onWeitere(entwurf.key)
      return
    }
    if (e.key === 'Delete' && e.ctrlKey && bearbeitbar && !gesendet) {
      e.preventDefault()
      if (position) onBefehl('Entfernen', position)
      else if (entwurf && !istLeer(entwurf)) weglassen(entwurf.key)
      return
    }
    if (!(e.target instanceof HTMLInputElement)) return
    if (e.target.type === 'checkbox') { if (!gesperrt) onKaestchen(e, e.target); return }
    const spalte = e.target.dataset.spalte
    if (!spalte) return
    if (e.key === 'F4' && aktiv && entwurf) {
      const naechstes = naechstesAngebot(lage, wert)
      if (naechstes !== null) { e.preventDefault(); setze(aktiv.key, aktiv.feld, naechstes) }
      return
    }
    const richtung = zeilenrichtung(e.nativeEvent)
    if (!richtung) return
    e.preventDefault()
    // Enter: nächstes Teil von vorn; die Pfeile bleiben in der Spalte.
    fokussiere(e.key === 'Enter' ? nachbar(tr, 1, 'zeichnungsnummer') ?? nachbar(tr, 1, spalte) : nachbar(tr, richtung, spalte))
  }

  const mitWahl = !gesperrt && anfrage > 0
  const ausText = zeilen.some((z) => z.text)
  const feldzeile = aktiv && lage ? (
        <p className="tw-an-blatt-feld" role="status">
          <strong>{feldtext(aktiv.feld)}</strong>{' '}
          {lage.wert !== null && lage.wert === wert ? lage.pruefen ?? lage.quelle ?? 'sicher gelesen' : zurWahl[0] ? `${zurWahl[0].wert}: ${zurWahl[0].hinweis}` : wert ? 'eingetragen' : 'nicht gefunden'}
          {zurWahl.length ? <span className="tw-muted">{` · F4 übernimmt „${naechstesAngebot(lage, wert) ?? ''}“`}</span> : null}
        </p>
    ) : <p className="tw-an-blatt-feld tw-muted">F7 springt zum nächsten Feld, das einen Blick braucht.</p>
  const blattflaeche = mitDateien ? (
    <div className="tw-an-blatt">
      {feldzeile}
      {blatt ? <Zeichnungsblatt key={blatt.id} datei={blatt} stelle={stelle?.fundstelle ?? null} feld={aktiv ? feldtext(aktiv.feld) : null} ruht={gesendet !== null} /> : <p className="tw-blatt-leer tw-muted">Zu dieser Zeile gibt es keine Zeichnung.</p>}
    </div>
  ) : null
  const alleGewaehlt = positionen.length > 0 && positionen.every((p) => gewaehlt.has(p.id))
  const eigeneDateien = useMemo(() => new Map(zeilen.flatMap((z) => (z.dateien?.length ? [[z.key, zeichnungen.filter((d) => z.dateien?.includes(d.id))] as const] : []))), [zeilen, zeichnungen])
  return (
    <div className={mitDateien && !schmal ? 'tw-an-flaeche tw-an-neben' : 'tw-an-flaeche'}>
      <div ref={region} className="tw-tabelle-region tw-an-region" onKeyDown={onTabelle} onPointerDown={() => { zeigerUnten.current = true }} onFocus={(e) => {
        const key = Number(e.target.closest<HTMLElement>('tr')?.dataset.key)
        const neu = { key, feld: ((e.target as HTMLElement).dataset.spalte as Zeilenfeld | undefined) ?? 'zeichnungsnummer' }
        if (!key) return
        if (schmal && mitDateien && zeigerUnten.current && key !== aktiv?.key) nachKlick.current = () => setAktiv(neu)
        else setAktiv(neu)
      }}>
        <table className="tw-table tw-table-form tw-an-teile" aria-labelledby="card-an-teile">
          <thead>
            <tr>
              {mitWahl ? <th scope="col" className="tw-an-wahl"><input type="checkbox" aria-label="Alle auswählen" checked={alleGewaehlt} disabled={positionen.length === 0} onChange={(e) => { const an = e.target.checked; onWahl(() => new Set(an ? positionen.map((p) => p.id) : [])) }} /></th> : null}
              <th scope="col" className="tw-end tw-an-pos">Pos.</th>
              <th scope="col" className="tw-an-zeichnungsnummer">Zeichnung</th>
              <th scope="col" className="tw-an-index">Index</th>
              <th scope="col" className="tw-an-bezeichnung">Bezeichnung</th>
              <th scope="col" className="tw-an-werkstoff">Werkstoff</th>
              <th scope="col" className="tw-an-menge">Mengen</th>
              <th scope="col" className="tw-an-artikel">Artikel</th>
              <th scope="col" className="tw-an-status">Status</th>
              {gesperrt ? null : <th scope="col" className="tw-an-befehle"><span className="tw-visually-hidden">Befehle</span></th>}
            </tr>
          </thead>
          <tbody>
            {positionen.map((p) => (
              <TeilGesichert key={p.id} anfrage={anfrage} position={p} verfahren={verfahrenstexte.get(p.verfahren) ?? p.verfahren} ich={ich} kalkulieren={kalkulieren} pflegen={pflegen} gesperrt={gesperrt} aenderbar={bearbeitbar} ruht={gesendet !== null}
                gewaehlt={gewaehlt.has(p.id)} aenderung={aenderungen[p.id]} fehler={teilfehler[p.id]} kopfmengen={kopfmengen} fragen={fragen} zeichen={zeichen.get(`${anfrage}/${p.position}`)} onWahl={waehle} onAendere={onAendere} onOeffne={onOeffne} onBefehl={onBefehl} />
            ))}
            {bearbeitbar ? zeilen.map((z, i) => (
              <Fragment key={z.key}>
              <TeilEntwurf nr={ersteNr + i} zeile={z} mitWahl={mitWahl} letzte={i === zeilen.length - 1} pruefung={pruefung.get(z.key)} ersteNr={pruefung.get(z.key)?.ersteNr ?? null} mahnen={gemahnt.has(z.key)} verfahren={verfahren} werkstoffe={werkstoffe}
                sucheZeichnung={sucheZeichnung} kopfmengen={kopfmengen} ruht={gesendet?.has(z.key) === true} setze={setze} verwende={verwende} weglassen={weglassen} onWeitere={onWeitere} dateien={eigeneDateien.get(z.key)} onDatei={onDatei} />
              {schmal && blattflaeche && zeile?.key === z.key ? (
                <tr className="tw-an-blattzeile">
                  <td colSpan={gesperrt ? 8 : mitWahl ? 10 : 9}>
                    <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={blattAuf} onClick={() => setBlattAuf(!blattAuf)}>{blattAuf ? 'Zeichnung zuklappen' : 'Zeichnung zeigen'}</button>
                    {blattAuf ? blattflaeche : null}
                  </td>
                </tr>
              ) : null}
              </Fragment>
            )) : null}
          </tbody>
        </table>
      </div>
      {ausText && !mitDateien ? <div className="tw-an-blatt tw-an-blatt-unten">{feldzeile}</div> : null}
      {schmal ? null : blattflaeche}
    </div>
  )
}
