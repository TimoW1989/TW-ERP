import { Fragment, useCallback, useEffect, useEffectEvent, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { formatNumber } from '../lib/format'
import { TIPPPAUSE_MS as SUCHPAUSE_MS } from '../lib/listen'
import { normalisiere, sucher } from '../lib/suche'
import { Klappe, zeigeZeile } from './Klappe'

export interface Auswahleintrag {
  wert: string
  /** Anzeige im geschlossenen Feld und – ohne Spalten – in der Liste. */
  text: string
  /** Werte der Spalten (gleiche Reihenfolge wie `spalten`); ohne Spalten nicht nötig. */
  zellen?: readonly string[]
  /** Zusätzliche Suchbegriffe, die nicht angezeigt werden (z. B. Kurzname). */
  suche?: string
  /** Überschrift, unter der der Eintrag steht; gleiche Gruppen stehen hintereinander. */
  gruppe?: string
  gesperrt?: boolean
}

export interface Auswahlspalte { kopf: string; ende?: boolean; mono?: boolean; gedaempft?: boolean }

/** Ergebnis einer Suche am Server: die ersten Einträge und die Zahl aller Treffer. */
export interface Auswahltreffer { eintraege: readonly Auswahleintrag[]; treffer: number }

interface Eigenschaften {
  id?: string
  value: string
  /** Wie bei input: `e.target.value` ist der neue Wert (bei `freitext` auch jede Eingabe). */
  onChange: (e: { target: { value: string } }) => void
  eintraege?: readonly Auswahleintrag[]
  /**
   * Großer Bestand: statt `eintraege` sucht der Server bei jedem Öffnen und Tippen (nur mit `freitext`). Muss stabil sein
   * (Modulebene oder useCallback).
   */
  lade?: (eingabe: string, signal: AbortSignal) => Promise<Auswahltreffer>
  /** Eintrag übernommen (Klick, Enter); ohne passenden Eintrag mit dem getippten Text. Für Felder, die sofort etwas öffnen. */
  onUebernommen?: (wert: string) => void
  spalten?: readonly Auswahlspalte[]
  /** Leere Auswahl als erster Eintrag, z. B. „Alle Formen“. */
  leer?: string
  /** Eingabefeld, in dem Tippen filtert; ohne filter öffnet ein Knopf die Liste (kurze Listen). */
  filter?: boolean
  /** Wie filter, das Getippte ist aber selbst der Wert (Nummernfeld mit Vorschlägen, z. B. Arbeitsplatz). */
  freitext?: boolean
  /** Mit freitext: Teiltreffer sind nur Vorschläge, Enter und Tab lassen den getippten Text stehen (↓ wählt). Für Namen, die auch neu sein dürfen. */
  nurVorschlag?: boolean
  placeholder?: string
  /** Text ohne Treffer, z. B. „Kein Arbeitsplatz gefunden.“ */
  keineTreffer?: string
  disabled?: boolean
  maxLength?: number
  /** Steuerelement in einer Tabellenzelle (eigener Rahmen) statt im Rahmen eines Field. */
  zelle?: boolean
  className?: string
  'aria-label'?: string
  'aria-required'?: boolean | 'true'
  'aria-invalid'?: boolean
  'aria-describedby'?: string
  /** Spalte in einer Eingabetabelle (lib/tabellentasten). */
  'data-spalte'?: string
}

/** Treffer der Eingabe mit der gemeinsamen Suchlogik (lib/suche) über Wert, Text, Spalten und Suchbegriffe. */
export function filtereEintraege(eintraege: readonly Auswahleintrag[], eingabe: string): readonly Auswahleintrag[] {
  if (!eingabe.trim()) return eintraege
  const trifft = sucher(eingabe)
  return eintraege.filter((e) => trifft(e.wert, e.text, e.suche, ...(e.zellen ?? [])))
}

/** Index des nächsten wählbaren Eintrags ab `von` in Richtung `schritt`; -1, wenn es keinen gibt. */
export function naechsterEintrag(eintraege: readonly Auswahleintrag[], von: number, schritt: 1 | -1): number {
  for (let i = von; i >= 0 && i < eintraege.length; i += schritt) if (!eintraege[i]?.gesperrt) return i
  return -1
}

const gleich = (a: string, b: string) => normalisiere(a) === normalisiere(b)
const KEINE: readonly Auswahleintrag[] = []
/** So lange gehören nacheinander getippte Zeichen beim Springen zusammen. */
export const TIPPPAUSE_MS = 700

/**
 * Eigene Auswahlliste statt select/datalist (ARIA-Combobox): gleiche Farben wie die Seite in Hell und Dunkel, mehrspaltig,
 * mit Gruppen und Filter. Tasten: ↓ ↑ Pos1 Ende Bild↑ Bild↓ wählen, Enter übernimmt, Tab übernimmt und geht weiter, Esc
 * schließt nur die Liste (nicht den Dialog dahinter). Ein gesperrtes fieldset sperrt sie wie jedes andere Feld.
 * Wer tippt, bevor die Einträge geladen sind, verliert nichts: Der Text bleibt stehen und wird zugeordnet, sobald sie da sind.
 */
export function Auswahlliste({ id, value, onChange, eintraege = KEINE, lade, onUebernommen, spalten, leer, filter = false, freitext = false, nurVorschlag = false, placeholder, keineTreffer = 'Kein Treffer.', disabled, maxLength, zelle, className, ...aria }: Eigenschaften) {
  const listenId = useId()
  const rahmen = useRef<HTMLSpanElement>(null)
  const liste = useRef<HTMLDivElement>(null)
  const tippen = useRef({ text: '', zeit: 0 })
  const [offen, setOffen] = useState(false)
  /** Suchtext, solange getippt wird; null = das Feld zeigt die Auswahl und die Liste alle Einträge. */
  const [eingabe, setEingabe] = useState<string | null>(null)
  const [aktiv, setAktiv] = useState(-1)
  const mitEingabe = filter || freitext

  const alle = useMemo<readonly Auswahleintrag[]>(() => (leer === undefined ? eintraege : [{ wert: '', text: leer }, ...eintraege]), [eintraege, leer])
  /** Zuletzt vom Server geladene Treffer und die Eingabe, zu der sie gehören. */
  const [geladen, setGeladen] = useState<(Auswahltreffer & { eingabe: string }) | null>(null)
  /** Enter vor der Antwort: der erste Treffer wird übernommen, sobald sie da ist. */
  const enter = useRef(false)
  const gefragt = lade && offen ? (eingabe ?? '').trim() : null
  const sucht = gefragt !== null && geladen?.eingabe !== gefragt
  const sichtbar = useMemo(() => (lade ? (geladen?.eintraege ?? KEINE) : eingabe === null ? alle : filtereEintraege(alle, eingabe)), [lade, geladen, alle, eingabe])
  const gewaehlt = alle.find((e) => e.wert === value)
  /** Text, mit dem das Feld verlassen wurde, als noch keine Einträge da waren; `taste` wie beim Übernehmen von Hand. */
  const [wartet, setWartet] = useState<{ text: string; value: string; taste: 'Enter' | 'Tab' | null } | null>(null)
  /** Vorbelegte Zeile zu einem getippten Text. */
  const vorwahl = (treffer: readonly Auswahleintrag[], text: string) => {
    const genau = treffer.findIndex((e) => !e.gesperrt && gleich(e.wert, text))
    return !text.trim() && freitext ? -1 : genau >= 0 ? genau : nurVorschlag ? -1 : naechsterEintrag(treffer, 0, 1)
  }
  // Einträge kommen, während jemand tippt: Die Vorwahl gilt dann für sie, sonst übernähme Enter nichts.
  const ungeladen = !lade && eintraege.length === 0
  const anzeige = freitext ? value : (eingabe ?? (ungeladen && wartet?.value === value ? wartet.text : undefined) ?? gewaehlt?.text ?? value)
  const [warUngeladen, setWarUngeladen] = useState(ungeladen)
  if (warUngeladen !== ungeladen) {
    setWarUngeladen(ungeladen)
    if (ungeladen) setWartet(null)
    else if (offen && eingabe !== null) setAktiv(vorwahl(filtereEintraege(alle, eingabe), eingabe))
  }

  const schliesse = useCallback(() => { enter.current = false; setOffen(false); setEingabe(null) }, [])
  const oeffne = () => {
    // Auch ein gesperrtes fieldset um das Feld herum zählt.
    if (rahmen.current?.querySelector('.tw-auswahl-feld')?.matches(':disabled')) return
    setEingabe(null)
    if (lade) { setGeladen(null); setAktiv(-1); setOffen(true); return }
    const i = alle.findIndex((e) => (freitext ? gleich(e.wert, value) : e.wert === value))
    setAktiv(i >= 0 ? i : freitext ? -1 : naechsterEintrag(alle, 0, 1))
    setOffen(true)
  }
  /** `weiter`: mit Tab übernommen, der Fokus geht zum nächsten Feld. */
  const uebernimm = (e: Auswahleintrag | undefined, weiter = false) => {
    if (!e || e.gesperrt) return
    schliesse()
    if (e.wert !== value) onChange({ target: { value: e.wert } })
    if (!weiter) onUebernommen?.(e.wert)
  }
  /** Vollständig getippter Wert oder Text. */
  const genannt = (text: string) => alle.find((e) => !e.gesperrt && (gleich(e.wert, text) || gleich(e.text, text)))
  /** Noch keine Einträge: den Text behalten statt ihn zu verwerfen. */
  const merke = (taste: 'Enter' | 'Tab' | null) => {
    if (freitext || !ungeladen || !eingabe?.trim()) return false
    setWartet({ text: eingabe, value, taste })
    schliesse()
    return true
  }
  const nachgeladen = useEffectEvent(() => {
    // Inzwischen anders belegt (Satz geladen, Formular geleert): Das gilt.
    if (!wartet || value !== wartet.value) return
    const treffer = filtereEintraege(alle, wartet.text)
    const e = genannt(wartet.text) ?? (wartet.taste ? treffer[vorwahl(treffer, wartet.text)] : undefined)
    if (!e) return
    if (e.wert !== value) onChange({ target: { value: e.wert } })
    if (wartet.taste === 'Enter') onUebernommen?.(e.wert)
  })
  useEffect(() => { if (!ungeladen) nachgeladen() }, [ungeladen])
  const angekommen = useEffectEvent((text: string, r: Auswahltreffer) => {
    setGeladen({ ...r, eingabe: text })
    const genau = r.eintraege.findIndex((e) => !e.gesperrt && gleich(e.wert, text || value))
    const wahl = genau >= 0 ? genau : text && !nurVorschlag ? naechsterEintrag(r.eintraege, 0, 1) : -1
    setAktiv(wahl)
    if (!enter.current) return
    if (r.eintraege[wahl]) uebernimm(r.eintraege[wahl])
    else { schliesse(); onUebernommen?.(text) }
  })
  useEffect(() => {
    if (gefragt === null || !lade) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      // Ohne Antwort (kein Recht, Netz) bleibt das Feld ein gewöhnliches Eingabefeld; geprüft wird beim Sichern.
      lade(gefragt, ctrl.signal).catch(() => ({ eintraege: KEINE, treffer: 0 })).then((r) => { if (!ctrl.signal.aborted) angekommen(gefragt, r) })
    }, gefragt ? SUCHPAUSE_MS : 0)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [gefragt, lade])
  const tippe = (text: string) => {
    setEingabe(text)
    setWartet(null)
    enter.current = false
    if (lade) {
      setAktiv(-1)
      setOffen(true)
      onChange({ target: { value: text } })
      return
    }
    setAktiv(vorwahl(filtereEintraege(alle, text), text))
    setOffen(true)
    if (freitext) onChange({ target: { value: text } })
  }
  /** Ohne Eingabefeld: Anfangsbuchstaben springen zum Eintrag wie in einer gewöhnlichen Auswahl. */
  const springe = (zeichen: string, zeit: number) => {
    const text = (zeit - tippen.current.zeit < TIPPPAUSE_MS ? tippen.current.text : '') + zeichen
    tippen.current = { text, zeit }
    const treffer = alle.findIndex((e) => !e.gesperrt && normalisiere(e.text).startsWith(normalisiere(text)))
    if (!offen) oeffne()
    if (treffer >= 0) setAktiv(treffer)
  }
  const bewege = (ziel: number, schritt: 1 | -1) => {
    const grenze = Math.max(0, Math.min(sichtbar.length - 1, ziel))
    const i = naechsterEintrag(sichtbar, grenze, schritt)
    setAktiv(i >= 0 ? i : naechsterEintrag(sichtbar, grenze, schritt === 1 ? -1 : 1))
  }

  const onTaste = (e: KeyboardEvent) => {
    if (e.ctrlKey || e.metaKey) return
    if (e.altKey && e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    const halt = () => { e.preventDefault(); e.stopPropagation() }
    if (!offen) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp' || e.key === 'F4' || (!mitEingabe && (e.key === 'Enter' || e.key === ' '))) { halt(); oeffne() }
      else if (!mitEingabe && e.key.length === 1) { halt(); springe(e.key, e.timeStamp) }
      return
    }
    switch (e.key) {
      case 'ArrowDown': halt(); bewege(aktiv + 1, 1); break
      case 'ArrowUp': halt(); if (e.altKey) schliesse(); else bewege(aktiv - 1, -1); break
      case 'Home': halt(); bewege(0, 1); break
      case 'End': halt(); bewege(sichtbar.length - 1, -1); break
      case 'PageDown': halt(); bewege(aktiv + 8, 1); break
      case 'PageUp': halt(); bewege(aktiv - 8, -1); break
      case 'F4': halt(); schliesse(); break
      case 'Escape': halt(); schliesse(); break
      case 'Enter':
        halt()
        if (merke('Enter')) break
        if (sucht && eingabe?.trim()) enter.current = true
        else if (sichtbar[aktiv]) uebernimm(sichtbar[aktiv])
        else { schliesse(); onUebernommen?.(value) }
        break
      case 'Tab': if (merke('Tab')) break; if (!sucht && sichtbar[aktiv]) uebernimm(sichtbar[aktiv], true); else schliesse(); break
      case ' ': if (!mitEingabe) { halt(); uebernimm(sichtbar[aktiv]) } break
      default: if (!mitEingabe && e.key.length === 1) { halt(); springe(e.key, e.timeStamp) }
    }
  }
  /** Feld verlassen ohne Übernahme: vollständig getippter Wert oder Text gilt, sonst bleibt die bisherige Auswahl. */
  const onBlur = () => {
    if (!offen || merke(null)) return
    const genau = !freitext && eingabe !== null ? genannt(eingabe) : undefined
    if (genau) uebernimm(genau)
    else schliesse()
  }

  const aktiveId = offen && sichtbar[aktiv] ? `${listenId}-${aktiv}` : undefined
  useLayoutEffect(() => {
    if (aktiveId) zeigeZeile(liste.current, document.getElementById(aktiveId))
  }, [aktiveId])

  const aufgeklappt = offen && sichtbar.length > 0
  const combobox = {
    id,
    role: 'combobox',
    'aria-haspopup': 'listbox',
    'aria-expanded': aufgeklappt,
    'aria-controls': aufgeklappt ? listenId : undefined,
    'aria-activedescendant': aktiveId,
    disabled,
    onKeyDown: onTaste,
    onBlur,
    ...aria,
  } as const

  const zeile = (e: Auswahleintrag, i: number) => (
    <div key={`${e.wert}-${i}`} id={`${listenId}-${i}`} role="option" className="tw-klappe-zeile" data-wert={e.wert}
      aria-selected={e.wert === value} aria-disabled={e.gesperrt || undefined} data-aktiv={i === aktiv || undefined}
      onClick={() => uebernimm(e)}>
      {spalten && e.zellen
        ? spalten.map((s, j) => <span key={s.kopf} className={zellenklasse(s)}>{e.zellen?.[j] ?? ''}</span>)
        : <span className="tw-klappe-voll">{e.text}</span>}
    </div>
  )

  return (
    <span ref={rahmen} className={['tw-auswahl', zelle ? 'tw-auswahl-zelle' : '', offen ? 'tw-auswahl-offen' : '', className ?? ''].filter(Boolean).join(' ')}>
      {mitEingabe ? (
        <input {...combobox} type="text" className="tw-auswahl-feld" aria-autocomplete="list" autoComplete="off" spellCheck={false} maxLength={maxLength}
          placeholder={placeholder ?? (freitext ? undefined : leer)} value={anzeige}
          onFocus={(e) => { if (!freitext) e.target.select() }}
          onClick={() => { if (!offen) oeffne() }}
          onChange={(e) => tippe(e.target.value)} />
      ) : (
        <button {...combobox} type="button" className="tw-auswahl-feld"
          onClick={() => { if (offen) schliesse(); else oeffne() }}
          // Firefox löst den Klick der Leertaste erst beim Loslassen aus.
          onKeyUp={(e) => { if (e.key === ' ') e.preventDefault() }}>
          {gewaehlt?.text ?? (value || (placeholder ?? ''))}
        </button>
      )}
      <span className="tw-auswahl-pfeil" aria-hidden="true"
        onMouseDown={(e) => {
          // Der Pfeil gehört zum Feld: Fokus bleibt bzw. kommt dorthin.
          e.preventDefault()
          const feld = rahmen.current?.querySelector<HTMLElement>('.tw-auswahl-feld')
          if (!feld || feld.matches(':disabled')) return
          if (offen) schliesse()
          else { feld.focus(); oeffne() }
        }} />
      {offen ? (
        <Klappe anker={rahmen} onSchliessen={schliesse} className={`tw-klappe-sp${spalten?.length ?? 1}`}>
          {spalten ? <div className="tw-klappe-kopf" aria-hidden="true">{spalten.map((s) => <span key={s.kopf} className={s.ende ? 'tw-end' : undefined}>{s.kopf}</span>)}</div> : null}
          {sichtbar.length > 0 ? (
            // mousedown nimmt dem Feld sonst den Fokus, und die Liste schlösse vor dem Klick.
            <div ref={liste} id={listenId} role="listbox" className="tw-klappe-liste" aria-label={['Auswahl', aria['aria-label']].filter(Boolean).join(' ')} onMouseDown={(e) => e.preventDefault()}>
              {gruppiere(sichtbar).map(({ gruppe, start, eintraege: teil }) => (gruppe === undefined
                ? <Fragment key={`-${start}`}>{teil.map((e, j) => zeile(e, start + j))}</Fragment>
                : (
                  <div key={`${gruppe}-${start}`} role="group" aria-labelledby={`${listenId}-g${start}`} className="tw-klappe-gruppe">
                    <div id={`${listenId}-g${start}`} role="presentation" className="tw-klappe-titel">{gruppe}</div>
                    {teil.map((e, j) => zeile(e, start + j))}
                  </div>
                )))}
            </div>
          ) : <p className="tw-klappe-leer" role="status">{sucht ? 'wird gesucht …' : keineTreffer}</p>}
          {geladen && geladen.treffer > geladen.eintraege.length ? (
            <p className="tw-klappe-leer" role="status">{`${formatNumber(geladen.eintraege.length, 0)} von ${formatNumber(geladen.treffer, 0)}, weiter tippen grenzt ein`}</p>
          ) : null}
          {spalten ? <Tastenhinweis>{mitEingabe ? (lade ? 'tippen sucht' : 'tippen filtert') : null}</Tastenhinweis> : null}
        </Klappe>
      ) : null}
    </span>
  )
}

const zellenklasse = (s: Auswahlspalte) => [s.ende ? 'tw-end' : '', s.mono ? 'tw-mono' : '', s.gedaempft ? 'tw-muted' : ''].filter(Boolean).join(' ') || undefined

/** Fußzeile der Klappe mit den Tasten; auf Touch ausgeblendet. */
export function Tastenhinweis({ children }: { children?: ReactNode }) {
  return (
    <p className="tw-klappe-fuss" aria-hidden="true">
      <kbd>↑</kbd> <kbd>↓</kbd> wählen · <kbd>Enter</kbd> übernehmen · <kbd>Esc</kbd> schließen{children ? <> · {children}</> : null}
    </p>
  )
}

/** Aufeinanderfolgende Einträge gleicher Gruppe zusammenfassen; `start` = Index des ersten in der ganzen Liste. */
export function gruppiere<T extends { gruppe?: string }>(eintraege: readonly T[]): { gruppe: string | undefined; start: number; eintraege: T[] }[] {
  const teile: { gruppe: string | undefined; start: number; eintraege: T[] }[] = []
  eintraege.forEach((e, i) => {
    const letzter = teile.at(-1)
    if (letzter && letzter.gruppe === e.gruppe) letzter.eintraege.push(e)
    else teile.push({ gruppe: e.gruppe, start: i, eintraege: [e] })
  })
  return teile
}
