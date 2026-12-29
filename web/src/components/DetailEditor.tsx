import { useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from 'react'
import {
  ApiError,
  berechneDetail,
  createBaustein,
  getBausteine,
  type Bausteinvorlage,
  type Detailauftrag,
  type Detailergebnis,
  type DetailMeldung,
  type Elementtypinfo,
  type Parameterdefinition,
  type Technologiebeschreibung,
  type Zeitvorgabefeld,
  fehlertext,
} from '../lib/api'
import {
  detailFormularZu,
  elementAusEingabe,
  elementeFuerBaustein,
  fuegeEin,
  kopiereElement,
  neueAufspannung,
  neuesElement,
  verschiebe,
  type AufspannungZeile,
  type DetailFormular,
  type ElementZeile,
} from '../lib/detailFormular'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber, parseNumber } from '../lib/format'
import { Auswahlliste } from './Auswahlliste'
import { Elementskizze } from './Elementskizze'
import { Field, fieldAria } from './Field'
import { Figure } from './Figure'
import { Menueknopf, type Menuesteuerung } from './Menueknopf'
import { MessageStrip } from './MessageStrip'

const DEBOUNCE_MS = 250
const min3 = (n: number) => formatNumber(n, 3)
/** Zahl ohne unnötige Nullen für Platzhalter („12“, „1,5“). */
const kurz = (n: number) => formatNumber(n, 2).replace(/,?0+$/, '')


/** Auswahl in der Liste: eine Aufspannung (Kopfzeile) oder ein Element darin. */
type Auswahl = { a: number; e: number | null }

/**
 * Inhalt des Detaildialogs für eine Technologie, gezeichnet aus ihrer Beschreibung: Kopffelder und Zeitvorgaben, links
 * Aufspannungen und Elemente, in der Mitte die Maske des gewählten Elements, rechts te/tr und Rechenweg, live gerechnet.
 * Übernehmen (Strg+Enter) setzt tr/te im Arbeitsgang.
 * Tastatur: Einfg neues Element, Strg+D kopieren, Strg+↑/↓ verschieben, Entf entfernen (in der Liste), Esc abbrechen.
 */
export function DetailEditor({ titel, untertitel, technologie, technologiezeile, arbeitsplatz, form, setForm, nurLesen, onUebernehmen, onAbbrechen }: {
  titel: string
  untertitel: string
  technologie: Technologiebeschreibung
  /** Wahl der Technologie und Hinweise dazu, unter der Kopfzeile. */
  technologiezeile: ReactNode
  arbeitsplatz: string | null
  form: DetailFormular
  setForm: (f: (alt: DetailFormular) => DetailFormular) => void
  nurLesen: boolean
  onUebernehmen: (detail: Detailauftrag, ergebnis: Detailergebnis) => void
  onAbbrechen: () => void
}) {
  const inhalt = useRef<HTMLDivElement>(null)
  const neuWahl = useRef<Menuesteuerung>(null)
  const liste = useRef<HTMLOListElement>(null)
  const darf = useDarf()
  const bausteineSehen = !nurLesen && darf('kalkulation.vorlagen.sehen')
  const [auswahl, setAuswahl] = useState<Auswahl>(() => {
    const erste = form.aufspannungen[0]
    return { a: erste?.key ?? 0, e: erste?.elemente[0]?.key ?? null }
  })
  const [fokusFeld, setFokusFeld] = useState<string | null>(null)
  /** Letzte Antwort des Servers und für welche Eingabe sie gilt (ältere Eingabe = rechnet noch). */
  const [stand, setStand] = useState<{ fuer: Detailauftrag; ergebnis: Detailergebnis | null; fehler: string | null } | null>(null)
  const [bausteine, setBausteine] = useState<Bausteinvorlage[] | null>(null)
  const [bausteinName, setBausteinName] = useState('')
  const [markiert, setMarkiert] = useState<ReadonlySet<number>>(new Set())
  const [bausteinMeldung, setBausteinMeldung] = useState<{ ok: boolean; text: string } | null>(null)

  const typen = technologie.elementtypen
  const gliederung = technologie.gliederung ?? { bezeichnung: 'Abschnitt', mehrzahl: 'Abschnitte', weitere: 'weiterer', wechsel: 'Wechsel je Stück', wechselhinweis: '', weitererWechsel: 'Wechsel je Stück', weitererWechselhinweis: '', ruesthinweis: '' }
  const typInfo = (typ: string) => typen.find((t) => t.typ === typ)
  const live = useMemo(() => detailFormularZu(form, technologie), [form, technologie])

  // Nach der Wahl der Technologie ist der gedrückte Knopf weg: weiter im ersten Kopffeld.
  useEffect(() => {
    if (!inhalt.current?.contains(document.activeElement)) inhalt.current?.querySelector<HTMLElement>('.tw-detail-kopf input:enabled, .tw-detail-kopf button:enabled')?.focus()
  }, [])

  useEffect(() => {
    if (!bausteineSehen) return
    const ctrl = new AbortController()
    getBausteine(ctrl.signal).then(setBausteine, () => setBausteine(null))
    return () => ctrl.abort()
  }, [bausteineSehen])

  useEffect(() => {
    if (!live.detail) return
    const fuer = live.detail
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      berechneDetail(fuer, arbeitsplatz, ctrl.signal).then(
        (r) => setStand({ fuer, ergebnis: r, fehler: null }),
        (e: unknown) => { if (!(e instanceof DOMException)) setStand({ fuer, ergebnis: null, fehler: fehlertext(e) }) },
      )
    }, DEBOUNCE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [live.detail, arbeitsplatz])

  const aufspannung = form.aufspannungen.find((a) => a.key === auswahl.a) ?? form.aufspannungen[0]
  const element = aufspannung?.elemente.find((e) => e.key === auswahl.e) ?? null
  const rechnet = live.detail !== null && stand?.fuer !== live.detail
  const rechenfehler = stand?.fehler ?? null
  const aktuell = live.detail && !rechenfehler ? (stand?.ergebnis ?? null) : null
  const kannUebernehmen = !nurLesen && !!aktuell?.rechenbar && !rechnet && !!live.detail

  const aendereAufspannung = (key: number, f: (a: AufspannungZeile) => AufspannungZeile) =>
    setForm((x) => ({ ...x, aufspannungen: x.aufspannungen.map((a) => (a.key === key ? f(a) : a)) }))
  const aendereElement = (key: number, f: (e: ElementZeile) => ElementZeile) =>
    aufspannung && aendereAufspannung(aufspannung.key, (a) => ({ ...a, elemente: a.elemente.map((e) => (e.key === key ? f(e) : e)) }))

  const fuegeElementeEin = (neue: ElementZeile[]) => {
    if (!aufspannung || neue.length === 0) return
    aendereAufspannung(aufspannung.key, (a) => ({ ...a, elemente: fuegeEin(a.elemente, auswahl.e, neue) }))
    setAuswahl({ a: aufspannung.key, e: neue[0]?.key ?? null })
  }
  const neueAufspannungAnlegen = () => {
    const neu = neueAufspannung(form.aufspannungen.length + 1, gliederung)
    setForm((x) => ({ ...x, aufspannungen: [...x.aufspannungen, neu] }))
    setAuswahl({ a: neu.key, e: null })
  }
  const entferneAuswahl = () => {
    if (!aufspannung) return
    if (element) {
      const i = aufspannung.elemente.findIndex((e) => e.key === element.key)
      const rest = aufspannung.elemente.filter((e) => e.key !== element.key)
      aendereAufspannung(aufspannung.key, (a) => ({ ...a, elemente: rest }))
      setAuswahl({ a: aufspannung.key, e: rest[Math.min(i, rest.length - 1)]?.key ?? null })
    } else if (form.aufspannungen.length > 1 && aufspannung.elemente.length === 0) {
      const rest = form.aufspannungen.filter((a) => a.key !== aufspannung.key)
      setForm((x) => ({ ...x, aufspannungen: rest }))
      setAuswahl({ a: rest[0]?.key ?? 0, e: null })
    }
  }
  const verschiebeAuswahl = (richtung: -1 | 1) => {
    if (!aufspannung || !element) return
    const i = aufspannung.elemente.findIndex((e) => e.key === element.key)
    aendereAufspannung(aufspannung.key, (a) => ({ ...a, elemente: verschiebe(a.elemente, i, richtung) }))
  }
  const kopiereAuswahl = () => element && fuegeElementeEin([kopiereElement(element)])

  /** Flache Reihenfolge für ↑/↓ in der Liste: Aufspannung, ihre Elemente, nächste Aufspannung … */
  const flach: Auswahl[] = form.aufspannungen.flatMap((a) => [{ a: a.key, e: null }, ...a.elemente.map((e) => ({ a: a.key, e: e.key }))])
  const wechsleAuswahl = (richtung: -1 | 1) => {
    const i = flach.findIndex((x) => x.a === auswahl.a && x.e === auswahl.e)
    const ziel = flach[Math.max(0, Math.min(flach.length - 1, i + richtung))]
    if (ziel) {
      setAuswahl(ziel)
      requestAnimationFrame(() => liste.current?.querySelector<HTMLButtonElement>('[aria-current="true"]')?.focus())
    }
  }

  /** Übernehmen hält die verwendeten Schnitt- und Richtwerte als Stand fest: spätere Änderungen in KA11 wirken erst nach „Neu rechnen“. */
  const uebernehmen = () => {
    if (kannUebernehmen && live.detail && aktuell) onUebernehmen({ ...live.detail, regelwerk: aktuell.regelwerk, schnittwertstand: aktuell.verwendeteSchnittwerte, richtwertstand: aktuell.verwendeteRichtwerte }, aktuell)
  }
  const mitStand = form.schnittwertstand !== null || form.richtwertstand !== null
  const neuRechnen = () => setForm((x) => ({ ...x, schnittwertstand: null, richtwertstand: null }))
  const geaendert = mitStand && aktuell ? [...aktuell.geaenderteSchnittwerte.map((g) => g.text), ...aktuell.geaenderteRichtwerte] : []

  /** Vorgabe zu einer Zeit: Arbeitsplatz, Richtwert der Technologie, sonst Standard; der Hinweis zeigt, woher der Wert kommt. */
  const vorgabe = (feld: string) => aktuell?.vorgaben.find((v) => v.feld === feld)
  const vorschlag = (z: Zeitvorgabefeld) => {
    const v = vorgabe(z.name)
    return { wert: v?.vorgabeWert ?? z.standard, quelle: v?.vorgabeHerkunft ?? 'Standard' }
  }
  const wechsel = vorgabe('werkstueckwechselS')
  const wechselVorgabe = wechsel?.vorgabeWert ?? null
  const kalibrier = aktuell?.vorgaben.find((v) => v.feld === 'kalibrierfaktor')

  const onTaste = (e: ReactKeyboardEvent) => {
    if (nurLesen) return
    const strg = e.ctrlKey || e.metaKey
    if (strg && e.key === 'Enter') { e.preventDefault(); uebernehmen(); return }
    if (e.key === 'Insert') { e.preventDefault(); neuWahl.current?.oeffne(); return }
    if (strg && (e.key === 'd' || e.key === 'D')) { e.preventDefault(); kopiereAuswahl(); return }
    if (strg && e.key === 'ArrowUp') { e.preventDefault(); verschiebeAuswahl(-1); return }
    if (strg && e.key === 'ArrowDown') { e.preventDefault(); verschiebeAuswahl(1) }
  }
  const onListenTaste = (e: ReactKeyboardEvent) => {
    if (e.ctrlKey || e.metaKey) return
    if (e.key === 'ArrowDown') { e.preventDefault(); wechsleAuswahl(1) }
    else if (e.key === 'ArrowUp') { e.preventDefault(); wechsleAuswahl(-1) }
    else if (e.key === 'Delete' && !nurLesen) { e.preventDefault(); entferneAuswahl() }
  }

  const bausteinSichern = async () => {
    const quelle = aufspannung?.elemente.filter((e) => markiert.has(e.key)) ?? []
    const elemente = elementeFuerBaustein(quelle, typen)
    if (!bausteinName.trim() || !elemente || elemente.length === 0) {
      setBausteinMeldung({ ok: false, text: 'Name eingeben und mindestens ein Element markieren.' })
      return
    }
    try {
      const b = await createBaustein(bausteinName.trim(), elemente)
      setBausteine((x) => [...(x ?? []), b].sort((p, q) => p.name.localeCompare(q.name, 'de')))
      setBausteinMeldung({ ok: true, text: `Baustein „${b.name}“ gesichert.` })
      setBausteinName('')
      setMarkiert(new Set())
    } catch (e) {
      setBausteinMeldung({ ok: false, text: e instanceof ApiError ? (Object.values(e.fields)[0] ?? e.message) : fehlertext(e) })
    }
  }

  const ergebnisVon = (key: number) => {
    let pos = 0
    for (const a of form.aufspannungen) for (const e of a.elemente) { pos++; if (e.key === key) return aktuell?.elemente.find((r) => r.position === pos) }
    return undefined
  }
  const positionVon = (key: number) => {
    let pos = 0
    for (const a of form.aufspannungen) for (const e of a.elemente) { pos++; if (e.key === key) return pos }
    return 0
  }
  const meldungenAufspannung = (nr: number) => aktuell?.meldungen.filter((m) => m.aufspannung === nr) ?? []
  const kopfMeldungen = aktuell?.meldungen.filter((m) => m.position === null && m.aufspannung === null) ?? []
  const elementErgebnis = element ? ergebnisVon(element.key) : undefined
  const setzeKopf = (teil: keyof DetailFormular['kopf'], name: string) => (e: { target: { value: string } }) => { const wert = e.target.value; setForm((x) => ({ ...x, kopf: { ...x.kopf, [teil]: { ...x.kopf[teil], [name]: wert } } })) }
  /** Meldung des Servers am Kopffeld; „fehlt“ wird erst rot, wenn es Elemente gibt, die den Wert brauchen. */
  const kopffehler = (name: string, leer: boolean) =>
    live.fehler[`kopf-${name}`] ?? (leer && form.aufspannungen.every((a) => a.elemente.length === 0) ? undefined : kopfMeldungen.find((m) => m.parameter === name && m.schwere === 'Fehler')?.text)
  const nummerAufspannung = aufspannung ? form.aufspannungen.indexOf(aufspannung) + 1 : 1
  const gruppen = [...new Set(typen.map((t) => t.gruppe))]
  /** Bibliothek: nur Bausteine, deren Elemente es in dieser Technologie gibt. */
  const passendeBausteine = (bausteine ?? []).filter((b) => b.elemente.every((e) => typInfo(e.typ)))

  return (
    <div ref={inhalt} className="tw-detail-inhalt" onKeyDown={onTaste}>
      <header className="tw-detail-head">
        <div>
          <h2 id="dk-titel" className="tw-detail-title">{titel}</h2>
          <p className="tw-objhead-sub">
            {untertitel}
            {aktuell?.maschine.herkunft
              ? ` · n max ${aktuell.maschine.drehzahlMax === null ? '–' : formatNumber(aktuell.maschine.drehzahlMax, 0)} 1/min · ${aktuell.maschine.leistungKw === null ? '–' : formatNumber(aktuell.maschine.leistungKw, 1)} kW · Werkzeugwechsel ${aktuell.maschine.werkzeugwechselS === null ? '–' : formatNumber(aktuell.maschine.werkzeugwechselS, 1)} s`
              : arbeitsplatz ? ' · keine Maschinendaten' : ' · keine Prüfung gegen eine Maschine, Zeiten nach Standard'}
            {kalibrier?.wert !== null && kalibrier?.wert !== undefined && kalibrier.wert !== 1 ? ` · Kalibrierfaktor th ${kurz(kalibrier.wert)}` : ''}
          </p>
        </div>
        <div className="tw-objhead-figures" aria-live="polite" aria-busy={rechnet}>
          <Figure label="te je Stück" value={aktuell ? formatNumber(aktuell.teMin) : '–'} unit="min" emphasized />
          <Figure label="tr je Los" value={aktuell ? formatNumber(aktuell.trMin) : '–'} unit="min" />
          <Figure label="th" value={aktuell ? min3(aktuell.thMin) : '–'} unit="min" />
          <Figure label="tn" value={aktuell ? min3(aktuell.tnMin) : '–'} unit="min" />
        </div>
      </header>
      {technologiezeile}

      <div className="tw-detail-kopf">
        <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen}>
        {technologie.kopffelder.map((p) => (p.typ === 'Auswahl' ? (
          <Kopfauswahl key={p.name} feld={p} wert={form.kopf.auswahl[p.name] ?? ''} fehler={kopffehler(p.name, !form.kopf.auswahl[p.name])} onChange={setzeKopf('auswahl', p.name)} />
        ) : (
          <Zahlfeld key={p.name} id={`dk-k-${p.name}`} label={p.bezeichnung} unit={p.einheit ?? undefined} required={p.standard === null && !p.optional} value={form.kopf.werte[p.name] ?? ''}
            hint={p.hinweis} onChange={setzeKopf('werte', p.name)} error={kopffehler(p.name, !form.kopf.werte[p.name]?.trim())} />
        )))}
        {technologie.zeitvorgaben.map((z) => {
          const vs = vorschlag(z)
          const eingabe = form.kopf.zeiten[z.name] ?? ''
          return (
            <Zahlfeld key={z.name} id={`dk-z-${z.name}`} label={z.bezeichnung} unit={z.einheit} value={eingabe} onChange={setzeKopf('zeiten', z.name)} error={kopffehler(z.name, false)}
              placeholder={kurz(vs.wert)}
              hint={!eingabe.trim() || parseNumber(eingabe) === vs.wert ? `Vorgabe ${vs.quelle}` : `übersteuert · Vorgabe ${kurz(vs.wert)} ${z.einheit} (${vs.quelle})`} />
          )
        })}
        </fieldset>
      </div>

      <div className="tw-detail-body">
        <section className="tw-detail-list" aria-labelledby="dk-liste">
          <h3 id="dk-liste" className="tw-detail-section">{`${gliederung.mehrzahl} und Elemente`}</h3>
          <ol ref={liste} className="tw-elist" onKeyDown={onListenTaste}>
            {form.aufspannungen.map((a, ai) => (
              <li key={a.key}>
                <button type="button" className="tw-elist-item tw-elist-spann" aria-current={auswahl.a === a.key && auswahl.e === null ? 'true' : undefined} onClick={() => setAuswahl({ a: a.key, e: null })}>
                  <span className="tw-elist-name">{a.bezeichnung.trim() || `${gliederung.bezeichnung} ${ai + 1}`}</span>
                  <span className="tw-elist-zeit">{a.wechsel.trim() ? `${a.wechsel} s` : wechselVorgabe !== null ? `${kurz(wechselVorgabe)} s (Vorgabe)` : 'Wechsel fehlt'}</span>
                </button>
                <ol className="tw-elist-sub">
                  {a.elemente.map((e) => {
                    const info = typInfo(e.typ)
                    const r = ergebnisVon(e.key)
                    const fehler = r && !r.rechenbar
                    return (
                      <li key={e.key} className="tw-elist-row">
                        {nurLesen ? null : <input type="checkbox" className="tw-elist-mark" aria-label={`Element ${positionVon(e.key)} für Baustein markieren`} checked={markiert.has(e.key)}
                          onChange={(x) => { const angehakt = x.target.checked; setMarkiert((m) => { const n = new Set(m); if (angehakt) n.add(e.key); else n.delete(e.key); return n }) }} />}
                        <button type="button" className={`tw-elist-item${fehler ? ' tw-elist-error' : ''}`} aria-current={auswahl.e === e.key ? 'true' : undefined} onClick={() => setAuswahl({ a: a.key, e: e.key })}>
                          <span className="tw-elist-kuerzel tw-mono">{info?.kuerzel ?? '?'}</span>
                          <span className="tw-elist-name">{e.bezeichnung.trim() || info?.bezeichnung || e.typ}</span>
                          <span className="tw-elist-zeit">{fehler ? 'Fehler' : r ? `${min3(r.thMin)} min` : ''}</span>
                        </button>
                      </li>
                    )
                  })}
                </ol>
              </li>
            ))}
          </ol>
          {nurLesen ? null : <><div className="tw-detail-actions">
            <Menueknopf id="dk-neu" text="Element hinzufügen" taste="Einfg" steuerung={neuWahl} onWahl={(typ) => fuegeElementeEin([neuesElement(typ)])}
              eintraege={gruppen.flatMap((g) => typen.filter((t) => t.gruppe === g).map((t) => ({ wert: t.typ, text: t.bezeichnung, kuerzel: t.kuerzel, gruppe: g })))} />
            <div className="tw-detail-buttons">
              <button type="button" className="tw-btn" disabled={!element} onClick={kopiereAuswahl}>Kopieren <span className="tw-btn-key" aria-hidden="true">Strg+D</span></button>
              <button type="button" className="tw-btn" disabled={!element} aria-label="Element nach oben" onClick={() => verschiebeAuswahl(-1)}>↑</button>
              <button type="button" className="tw-btn" disabled={!element} aria-label="Element nach unten" onClick={() => verschiebeAuswahl(1)}>↓</button>
              <button type="button" className="tw-btn tw-btn-negative" disabled={!element && !(form.aufspannungen.length > 1 && aufspannung?.elemente.length === 0)} onClick={entferneAuswahl}>Entfernen <span className="tw-btn-key" aria-hidden="true">Entf</span></button>
            </div>
            <button type="button" className="tw-btn" onClick={neueAufspannungAnlegen}>{`${gliederung.bezeichnung} hinzufügen (${gliederung.weitere})`}</button>
          </div>
          <div className="tw-detail-bausteine">
            <h3 className="tw-detail-section">Bausteine</h3>
            {bausteine === null ? (
              <p className="tw-caption tw-muted">Bausteinbibliothek nur mit Datenbank.</p>
            ) : (
              <>
                <Menueknopf id="dk-baustein" text="Baustein einfügen" eintraege={passendeBausteine.map((b) => ({ wert: b.id, text: b.name, zusatz: `${b.elemente.length} Elemente` }))}
                  onWahl={(id) => fuegeElementeEin(passendeBausteine.find((x) => x.id === id)?.elemente.map(elementAusEingabe) ?? [])} />
                {darf('kalkulation.vorlagen.aendern') ? <div className="tw-detail-baustein-neu">
                  <label className="tw-visually-hidden" htmlFor="dk-bname">Name des neuen Bausteins</label>
                  <input id="dk-bname" className="tw-input" placeholder="Name für markierte Elemente" maxLength={100} value={bausteinName} onChange={(e) => setBausteinName(e.target.value)} />
                  <button type="button" className="tw-btn" disabled={markiert.size === 0} onClick={() => void bausteinSichern()}>Als Baustein sichern</button>
                </div> : null}
                {bausteinMeldung ? <p className={`tw-caption${bausteinMeldung.ok ? '' : ' tw-msg-error'}`} role="status">{bausteinMeldung.text}</p> : null}
              </>
            )}
          </div></>}
        </section>

        {/* Nur lesen: keine Eingabe nimmt den Fokus, der Bereich muss trotzdem mit der Tastatur scrollen. */}
        <section className="tw-detail-mask" aria-labelledby="dk-maske" tabIndex={nurLesen ? 0 : undefined}>
          <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen}>
          {element ? (
            <ElementMaske
              key={element.key}
              position={positionVon(element.key)}
              zeile={element}
              info={typInfo(element.typ)}
              ergebnis={elementErgebnis}
              fehler={live.fehler}
              fokusFeld={fokusFeld}
              onFokus={setFokusFeld}
              onChange={(f) => aendereElement(element.key, f)}
            />
          ) : aufspannung ? (
            <>
              <h3 id="dk-maske" className="tw-detail-section">{`${gliederung.bezeichnung} ${nummerAufspannung}`}</h3>
              <div className="tw-detail-grid">
                <Field id="dk-a-bez" label="Bezeichnung" wide>
                  <input id="dk-a-bez" className="tw-input" maxLength={100} value={aufspannung.bezeichnung} onChange={(e) => { const wert = e.target.value; aendereAufspannung(aufspannung.key, (a) => ({ ...a, bezeichnung: wert })) }} />
                </Field>
                <Zahlfeld id="dk-a-wechsel" label={nummerAufspannung === 1 ? gliederung.wechsel : gliederung.weitererWechsel} unit="s" required={wechselVorgabe === null} value={aufspannung.wechsel}
                  placeholder={wechselVorgabe !== null ? kurz(wechselVorgabe) : undefined}
                  hint={wechselVorgabe !== null && !aufspannung.wechsel.trim()
                    ? `Vorgabe ${wechsel?.vorgabeHerkunft ?? ''}`
                    : nummerAufspannung === 1 ? gliederung.wechselhinweis : gliederung.weitererWechselhinweis}
                  error={live.fehler[`a-${aufspannung.key}-wechsel`] ?? meldungenAufspannung(nummerAufspannung).find((m) => m.parameter === 'werkstueckwechselS' && m.schwere === 'Fehler')?.text}
                  onChange={(e) => { const wert = e.target.value; aendereAufspannung(aufspannung.key, (a) => ({ ...a, wechsel: wert })) }} />
                <Zahlfeld id="dk-a-ruest" label="Rüstanteil je Los" unit="min" hint={gliederung.ruesthinweis} value={aufspannung.ruest}
                  error={live.fehler[`a-${aufspannung.key}-ruest`]} onChange={(e) => { const wert = e.target.value; aendereAufspannung(aufspannung.key, (a) => ({ ...a, ruest: wert })) }} />
              </div>
              <Meldungen liste={meldungenAufspannung(nummerAufspannung).filter((m) => m.schwere === 'Warnung')} />
              <p className="tw-caption tw-muted">Element hinzufügen mit Einfg oder über den Knopf links; ein Baustein fügt mehrere Elemente ein.</p>
            </>
          ) : null}
          </fieldset>
        </section>

        <section className="tw-detail-result" aria-labelledby="dk-ergebnis">
          <h3 id="dk-ergebnis" className="tw-detail-section">Zeiten und Rechenweg</h3>
          {rechenfehler ? <MessageStrip tone="negative" title="Nicht gerechnet.">{rechenfehler}</MessageStrip> : null}
          {Object.keys(live.fehler).length > 0 ? <MessageStrip tone="warning" title="Eingabe prüfen.">{Object.values(live.fehler)[0]}</MessageStrip> : null}
          <Meldungen liste={kopfMeldungen} />
          {geaendert.length > 0 ? (
            <MessageStrip tone="warning" title={`${technologie.tabellen.length > 0 ? 'Schnitt- oder Richtwerte' : 'Schnittwerte'} haben sich geändert – neu rechnen?`}
              actions={nurLesen ? undefined : <button type="button" className="tw-btn" onClick={neuRechnen}>Neu rechnen</button>}>
              {`Gerechnet mit dem Stand vom Übernehmen. Heute in KA11: ${geaendert.join('; ')}.`}
            </MessageStrip>
          ) : null}
          {aktuell ? (
            <>
              <table className="tw-table tw-detail-table">
                <thead>
                  <tr>
                    <th scope="col">Pos</th>
                    <th scope="col">Element</th>
                    <th scope="col" className="tw-end">th min</th>
                    <th scope="col" className="tw-end">tn min</th>
                  </tr>
                </thead>
                <tbody>
                  {aktuell.aufspannungen.map((a) => (
                    <FragmentAufspannung key={a.nummer} nummer={a.nummer} bezeichnung={a.bezeichnung} wechsel={a.werkstueckwechselMin} elemente={aktuell.elemente.filter((e) => e.aufspannung === a.nummer)} />
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <td colSpan={2}>{`Werkzeugwechsel ${aktuell.werkzeugwechsel} × (${aktuell.werkzeuge} Werkzeuge)`}</td>
                    <td />
                    <td className="tw-end">{min3(aktuell.werkzeugwechselMin)}</td>
                  </tr>
                  <tr>
                    <td colSpan={2}>Summe</td>
                    <td className="tw-end">{min3(aktuell.thMin)}</td>
                    <td className="tw-end">{min3(aktuell.tnMin)}</td>
                  </tr>
                </tfoot>
              </table>
              <details className="tw-detail-rechenweg">
                <summary>Rechenweg te und tr</summary>
                <ul>{aktuell.rechenweg.map((z, i) => <li key={i}>{z}</li>)}</ul>
              </details>
              <p className="tw-caption">{`Maschinenzeit ${formatNumber(aktuell.maschinenzeitMin)} min · Personenzeit ${formatNumber(aktuell.personenzeitMin)} min je Stück. ${aktuell.bedienanteil === null
                ? 'Eine Person je Maschine; der Bedienanteil des Arbeitsgangs bleibt beim Übernehmen.'
                : `Übernehmen setzt den Bedienanteil des Arbeitsgangs auf ${formatNumber(aktuell.bedienanteil, 2)}.`}`}</p>
              <p className="tw-caption tw-muted">{`${mitStand
                ? 'Schnittwerte: Stand vom Übernehmen (Änderungen in KA11 wirken erst nach „Neu rechnen“).'
                : 'Schnittwerte: Tabelle des Mandanten bzw. Richtwerte (firmenspezifisch anpassen, KA11); Übernehmen hält sie als Stand fest.'} Regelwerk ${aktuell.regelwerk}.`}</p>
            </>
          ) : <p className="tw-muted">{rechnet ? 'Rechnet …' : 'Elemente eintragen; die Zeiten rechnen mit.'}</p>}
        </section>
      </div>

      <footer className="tw-detail-foot">
        {nurLesen ? null : <button type="button" className="tw-btn tw-btn-emphasized" disabled={!kannUebernehmen} onClick={uebernehmen}>
          tr/te übernehmen <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span>
        </button>}
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>
          {nurLesen ? 'Schließen' : 'Abbrechen'} <span className="tw-btn-key" aria-hidden="true">Esc</span>
        </button>
        {nurLesen ? <span className="tw-caption">Nur Anzeige: für Änderungen fehlt die Berechtigung.</span> : null}
        {!nurLesen && aktuell && !aktuell.rechenbar ? <span className="tw-caption tw-msg-error">Übernehmen erst ohne Fehler (rot markierte Elemente und Aufspannungen).</span> : null}
      </footer>
    </div>
  )
}

/** Auswahlfeld im Kopf: Wert, Bezeichnung und Zusatz als Spalten; lange Listen filtern beim Tippen. Nichts ist vorgewählt. */
function Kopfauswahl({ feld, wert, fehler, onChange }: { feld: Parameterdefinition; wert: string; fehler: string | undefined; onChange: (e: { target: { value: string } }) => void }) {
  const id = `dk-k-${feld.name}`
  const werte = feld.auswahlwerte ?? []
  const lang = werte.length > 5
  const mitZusatz = werte.some((w) => w.zusatz)
  const gewaehlt = werte.find((w) => w.wert === wert)
  const hinweis = gewaehlt?.zusatz ?? feld.hinweis
  const eintrag = (w: string, bezeichnung: string, zusatz: string | null) => ({ wert: w, text: `${w} – ${bezeichnung}`, zellen: [w, bezeichnung, ...(mitZusatz ? [zusatz ?? ''] : [])] })
  return (
    <Field id={id} label={feld.bezeichnung} required={!feld.optional} error={fehler} hint={hinweis}>
      <Auswahlliste id={id} className={lang ? 'tw-auswahl-l' : 'tw-auswahl-m'} filter={lang} placeholder="wählen …" keineTreffer="Nichts gefunden." value={wert} onChange={onChange}
        spalten={[{ kopf: 'Kürzel', mono: true }, { kopf: 'Bezeichnung' }, ...(mitZusatz ? [{ kopf: 'Beispiele', gedaempft: true }] : [])]}
        eintraege={[
          // Abgelöster Wert (z. B. frühere Sammelgruppe P) aus einem gespeicherten Detail: bleibt sichtbar, bis ein neuer gewählt ist.
          ...(wert && !gewaehlt ? [eintrag(wert, 'nicht mehr vorhanden', null)] : []),
          ...werte.map((w) => eintrag(w.wert, w.bezeichnung, w.zusatz)),
        ]} {...fieldAria(id, fehler, hinweis)} />
    </Field>
  )
}

function FragmentAufspannung({ nummer, bezeichnung, wechsel, elemente }: { nummer: number; bezeichnung: string; wechsel: number; elemente: Detailergebnis['elemente'] }) {
  return (
    <>
      <tr className="tw-detail-spannrow">
        <td className="tw-mono">{`A${nummer}`}</td>
        <td>{`${bezeichnung} – Werkstückwechsel`}</td>
        <td />
        <td className="tw-end">{min3(wechsel)}</td>
      </tr>
      {elemente.map((e) => (
        <tr key={e.position}>
          <td className="tw-mono">{e.position}</td>
          <td>{`${e.kuerzel} ${e.bezeichnung}`}{e.rechenbar ? null : <span className="tw-msg-error"> · Fehler</span>}</td>
          <td className="tw-end">{e.rechenbar ? min3(e.thMin) : '–'}</td>
          <td className="tw-end">{e.rechenbar ? min3(e.tnMin) : '–'}</td>
        </tr>
      ))}
    </>
  )
}

function Meldungen({ liste }: { liste: readonly DetailMeldung[] }) {
  if (liste.length === 0) return null
  const fehler = liste.filter((m) => m.schwere === 'Fehler')
  const warnungen = liste.filter((m) => m.schwere === 'Warnung')
  return (
    <>
      {fehler.length > 0 ? <MessageStrip tone="negative" title="Fehler:">{fehler.map((m) => m.text).join(' ')}</MessageStrip> : null}
      {warnungen.length > 0 ? <MessageStrip tone="warning" title="Hinweis:">{warnungen.map((m) => m.text).join(' ')}</MessageStrip> : null}
    </>
  )
}

function Zahlfeld({ id, label, unit, value, onChange, error, hint, required, placeholder, onFocus }: {
  id: string
  label: string
  unit?: string
  value: string
  onChange: (e: { target: { value: string } }) => void
  error?: string | null
  hint?: string | null
  required?: boolean
  placeholder?: string
  onFocus?: () => void
}) {
  return (
    <Field id={id} label={label} unit={unit ?? undefined} error={error} hint={hint} required={required} number>
      <input id={id} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={value} placeholder={placeholder} onChange={onChange} onFocus={onFocus} {...fieldAria(id, error, hint)} />
    </Field>
  )
}

/** Generische Maske aus dem Eingabeschema des Elementtyps, gruppiert (Geometrie, Schnittwerte …), mit Skizze und Rechenweg. */
function ElementMaske({ position, zeile, info, ergebnis, fehler, fokusFeld, onFokus, onChange }: {
  position: number
  zeile: ElementZeile
  info: Elementtypinfo | undefined
  ergebnis: Detailergebnis['elemente'][number] | undefined
  fehler: Readonly<Record<string, string>>
  fokusFeld: string | null
  onFokus: (name: string | null) => void
  onChange: (f: (e: ElementZeile) => ElementZeile) => void
}) {
  if (!info) return <MessageStrip tone="negative" title="Unbekannter Elementtyp.">{`„${zeile.typ}“ gibt es nicht (mehr). Element entfernen.`}</MessageStrip>
  const gruppen = [...new Set(info.parameter.map((p) => p.gruppe))]
  const serverFehler = (p: Parameterdefinition) => ergebnis?.meldungen.find((m) => m.parameter === p.name && m.schwere === 'Fehler')?.text
  const setze = (name: string, wert: string) => onChange((e) => ({ ...e, werte: { ...e.werte, [name]: wert } }))
  return (
    <>
      <h3 id="dk-maske" className="tw-detail-section">
        <span className="tw-mono">{`${position} ${info.kuerzel}`}</span> {info.bezeichnung}
        <span className="tw-caption tw-muted"> · {info.gruppe}</span>
      </h3>
      <div className="tw-detail-maskhead">
        <div className="tw-detail-grid">
          <Field id="dk-e-bez" label="Bezeichnung" wide>
            <input id="dk-e-bez" className="tw-input" maxLength={100} placeholder={info.bezeichnung} value={zeile.bezeichnung} onChange={(e) => { const wert = e.target.value; onChange((x) => ({ ...x, bezeichnung: wert })) }} />
          </Field>
          <Field id="dk-e-wz" label="Werkzeug" hint="leer = Vorschlag; gleiche Werkzeuge rüsten einmal" wide>
            <input id="dk-e-wz" className="tw-input" maxLength={100} placeholder={ergebnis?.werkzeug ?? ''} value={zeile.werkzeug} onChange={(e) => { const wert = e.target.value; onChange((x) => ({ ...x, werkzeug: wert })) }} {...fieldAria('dk-e-wz', null, 'hint')} />
          </Field>
        </div>
        <Elementskizze typ={info.typ} aktiv={fokusFeld} />
      </div>
      {gruppen.map((g) => (
        <fieldset key={g} className="tw-detail-fieldset">
          <legend className="tw-label">{g}</legend>
          <div className="tw-detail-grid">
            {info.parameter.filter((p) => p.gruppe === g).map((p) => {
              const id = `dk-p-${p.name}`
              const wert = zeile.werte[p.name] ?? ''
              if (p.typ === 'Schalter') {
                return (
                  <label key={p.name} className="tw-check" htmlFor={id}>
                    <input id={id} type="checkbox" checked={wert === '1' || (wert === '' && p.standard === 1)} onChange={(e) => setze(p.name, e.target.checked ? '1' : '0')} />
                    {p.bezeichnung}
                  </label>
                )
              }
              // Leer = Standard (als Platzhalter), bei optionalen Feldern ohne Standard „Tabelle“ bzw. „auto“ mit Hinweis darunter.
              const schnittwert = p.gruppe === 'Schnittwerte'
              const standard = p.standard !== null ? formatNumber(p.standard, 4).replace(/,?0+$/, '') : p.optional ? (schnittwert ? 'Tabelle' : 'auto') : ''
              return (
                <Zahlfeld key={p.name} id={id} label={p.bezeichnung} unit={p.einheit ?? undefined} value={wert} placeholder={standard}
                  required={p.standard === null && !p.optional}
                  hint={schnittwert ? null : (p.hinweis ?? null)}
                  error={fehler[`e-${zeile.key}-${p.name}`] ?? serverFehler(p)}
                  onFocus={() => onFokus(p.name)}
                  onChange={(e) => setze(p.name, e.target.value)} />
              )
            })}
          </div>
        </fieldset>
      ))}
      {ergebnis ? (
        <>
          <Meldungen liste={ergebnis.meldungen.filter((m) => !m.parameter || m.schwere === 'Warnung')} />
          <details className="tw-detail-rechenweg" open>
            <summary>{`Rechenweg: th ${min3(ergebnis.thMin)} min, ${ergebnis.schnitte} ${ergebnis.schnitte === 1 ? 'Schnitt' : 'Schnitte'}, tn ${min3(ergebnis.tnMin)} min${ergebnis.trAnteilMin ? `, tr-Anteil ${formatNumber(ergebnis.trAnteilMin)} min` : ''}`}</summary>
            <ul>{ergebnis.rechenweg.map((z, i) => <li key={i}>{z}</li>)}</ul>
          </details>
        </>
      ) : null}
    </>
  )
}
