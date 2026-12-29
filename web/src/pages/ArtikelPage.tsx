import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Artikelartkarte } from '../components/artikel/Artikelartkarte'
import { Artikelfeld, mitWert, type Feldkontext, type Feldname } from '../components/artikel/Artikelfelder'
import { Dublettenhinweis } from '../components/artikel/Dublettenhinweis'
import { Freigabekarte } from '../components/artikel/Freigabekarte'
import { Indexdokumente } from '../components/artikel/Indexdokumente'
import { Indexverwendung } from '../components/artikel/Indexverwendung'
import { Mitgebrachtes } from '../components/artikel/Mitgebracht'
import { Umrechnungskarte } from '../components/artikel/Umrechnungskarte'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useArtikelvorschau } from '../lib/artikelvorschau'
import { useArtikelZu } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { getMitgebracht, haeltAn, mitGrund, nimmMit, vergleicheMitgebracht, type Mitgebracht } from '../lib/dubletten'
import { einordnungText } from '../lib/einordnung'
import { parseNumber, zahlmeldung } from '../lib/format'
import {
  anzeigeEinheit,
  artikelformularAus,
  artikelformularZuEingabe,
  betragText,
  brueckeText,
  createIndex,
  deleteArtikel,
  deleteIndex,
  einheitenauswahl,
  findArtikel,
  getArtikelAenderungen,
  getArtikelStamm,
  getArtikelvorlagen,
  getWerkstoffe,
  indexAktion,
  indexText,
  INDEXSTATUS,
  leeresArtikelformular,
  mengeText,
  umrechnen,
  updateArtikel,
  zahlText,
  zeigtFeld,
  type Artikel,
  type ArtikelFeldfehler,
  type ArtikelFormular,
  type ArtikelIndex,
  type ArtikelStamm,
  type Artikelvorlagen,
  type Umrechnungsergebnis,
  type Umrechnungszeile,
  type Werkstoff,
} from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { archiviereVorartikel, nehmeArtikelWiederAuf } from '../lib/vorartikel'

/** Felder je Karte; welche es gibt, sagt die Vorlage des Artikels. Sorte und Farbe stehen beim Werkstoff, das Gewicht oben bei den Maßen. */
const MATERIALFELDER: readonly Feldname[] = ['ausgangsartikel', 'form', 'werkstoff', 'sorte', 'farbe', 'masse', 'endstaerke', 'dickentoleranzMm', 'kantenausfuehrung', 'oberflaeche', 'zustand', 'ausfuehrung', 'norm', 'beschichtung', 'farbton', 'glanzgrad', 'metergewicht', 'stueckgewichtKg', 'dichteGcm3']
const ZEICHNUNGSFELDER: readonly Feldname[] = ['zeichnungsnummer', 'zeichnungsindex', 'kunde', 'kundenSachnummer']
const EINHEITENFELDER: readonly Feldname[] = ['basiseinheit', 'lagereinheit', 'einkaufseinheit', 'verkaufseinheit']

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean; archivieren?: boolean }

/**
 * Artikel ändern (MM02) und anzeigen (MM03): die Felder seiner Vorlage, Umrechnungstabelle live vom Server, Proberechner. Angelegt
 * wird geführt (ArtikelAnlegenPage) mit denselben Feldern (components/artikel/Artikelfelder).
 */
export function ArtikelPage({ nummer, nurAnzeigen = false, onOpen }: { nummer: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const darfAendern = darf('material.artikel.aendern')
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [vorlagen, setVorlagen] = useState<Artikelvorlagen | null>(null)
  const [a, setA] = useState<Artikel | null>(null)
  const nurLesen = nurAnzeigen || a?.status === 'Archiviert' || !darfAendern
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<ArtikelFormular>(leeresArtikelformular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [feldfehler, setFeldfehler] = useState<ArtikelFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)
  /** Index, dessen Dokumente die Karte zeigt; null = der aktuelle. Ein neu angelegter Index wird gewählt: seine Zeichnung kommt als Nächstes. */
  const [dokumentindex, setDokumentindex] = useState<string | null>(null)
  /** Warum es trotz eines sicheren Treffers ein eigener Artikel ist. */
  const [grund, setGrund] = useState('')
  /** Eingaben aus der Anlage, wenn dieser Artikel statt eines neuen verwendet wird. */
  const [mitgebracht, setMitgebracht] = useState<Mitgebracht | null>(getMitgebracht)
  const [nichtGefunden, setNichtGefunden] = useState(false)
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(true)
  const [ohneListen, setOhneListen] = useState(false)

  const [adresse, setAdresse] = useState(nummer)
  if (adresse !== nummer) {
    setAdresse(nummer)
    setDokumentindex(null)
    setGrund('')
    setMitgebracht(getMitgebracht())
    setNichtGefunden(false)
    if (nummer !== geladen) setLaedt(true)
  }

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => {
      if (ctrl.signal.aborted) return
      setOhneListen(true)
      setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) })
    }
    getArtikelStamm(ctrl.signal).then(setStamm, fehlt)
    getArtikelvorlagen(ctrl.signal).then(setVorlagen, fehlt)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then(setWerkstoffe, fehlt)
    return () => ctrl.abort()
  }, [werkstoffSehen])

  // Sprungziel aus dem Angebot (`?feld=`): einmal, sobald Artikel und Vorlagen da sind.
  const ziel = useRef(new URLSearchParams(window.location.hash.split('?')[1] ?? '').get('feld'))
  const bereit = a !== null && vorlagen !== null && stamm !== null
  useEffect(() => {
    if (!bereit || !ziel.current) return
    fokussiereFeld(`mm-${ziel.current}`)
    ziel.current = null
  }, [bereit])

  useEffect(() => {
    if (nummer === geladen) return
    const ctrl = new AbortController()
    findArtikel(nummer, ctrl.signal).then(
      (x) => {
        setLaedt(false)
        if (!x) {
          setNichtGefunden(true)
          setMeldung({ tone: 'negative', title: `Artikel ${nummer} gibt es nicht.`, text: 'Nummer prüfen oder den Artikel anlegen.' })
          return
        }
        setGeladen(x.nummer)
        setA(x)
        laden(artikelformularAus(x))
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Artikel nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, geladen, laden])

  const formInfo = stamm?.formen.find((f) => f.form === form.form)
  const vorlage = vorlagen?.vorlagen.find((v) => v.kennung === form.vorlage)
  const zuschnitt = form.vorlage === 'zuschnitt'
  const entwurf = useMemo(() => artikelformularZuEingabe(form, formInfo, a?.gesperrt ?? false, a?.version ?? 0), [form, formInfo, a])

  // Umrechnung live: der Server rechnet wie beim Sichern (MM03 zeigt den gesicherten Stand).
  const { vorschau, frischAuf } = useArtikelvorschau(entwurf.eingabe, { id: a?.id, aktiv: !nurLesen && !laedt && a !== null && Object.keys(entwurf.fehler).length === 0 })

  // Platte, aus der ein Standardzuschnitt gesägt wird.
  const platte = useArtikelZu(form.ausgangsartikel, zuschnitt)

  const tabelle: Umrechnungszeile[] = nurLesen ? (a?.einheiten ?? []) : (vorschau?.einheiten ?? [])
  const basis = (nurLesen ? a?.basiseinheit : vorschau?.basiseinheit) ?? form.basiseinheit
  const basisAnzeige = anzeigeEinheit(stamm, basis)
  const dichte = nurLesen ? a?.dichteWirksam : vorschau?.dichteWirksam
  const vorschauFehler = nurLesen ? [] : Object.values({ ...entwurf.fehler, ...(vorschau?.fehler ?? {}) })

  const dubletten = useMemo(() => (nurLesen || !geaendert ? [] : (vorschau?.dubletten ?? [])), [geaendert, nurLesen, vorschau])

  const sichern = useCallback(async (gesperrt: boolean, erfolg: string, sperrgrund: string | null = null) => {
    if (sichert || nurLesen || !a) return
    const { eingabe, fehler } = artikelformularZuEingabe(form, formInfo, gesperrt, a.version)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const x = await updateArtikel(a.id, { ...mitGrund(eingabe, dubletten, grund), sperrgrund })
      setGeladen(x.nummer)
      setA(x)
      laden(artikelformularAus(x))
      setGrund('')
      setFeldfehler({})
      const lager = x.einheiten.find((e) => e.einheit === x.lagereinheit)
      setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} ${erfolg}.`, text: lager ? `${brueckeText(lager, anzeigeEinheit(stamm, x.basiseinheit))}.` : `Basiseinheit ${anzeigeEinheit(stamm, x.basiseinheit)}.` })
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
      } else if (e instanceof ApiError && e.status === 400) {
        if (e.fields.dublettengrund) frischAuf()
        mitFehlerfokus(() => setFeldfehler(e.fields))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [a, dubletten, form, formInfo, frischAuf, grund, laden, nurLesen, sichert, stamm])

  const sperreUm = async () => {
    if (!a) return
    if (a.gesperrt) { void sichern(false, 'entsperrt'); return }
    const grund = await frageText({ titel: `Artikel ${a.nummer} sperren?`, text: 'Danach ist er für neue Vorgänge nicht mehr wählbar. Den Grund sieht jeder, der ihn verwenden will.', aktion: 'Sperren', feld: 'Sperrgrund', maxLength: 200 })
    if (grund !== null) void sichern(true, 'gesperrt', grund)
  }

  const archiviere = async () => {
    if (!a || !(await bestaetige({ titel: `Artikel ${a.nummer} archivieren?`, text: `Er wird überall ausgeblendet. Gelöscht wird nichts, die Nummer bleibt.${geaendert ? ' Ungesicherte Änderungen gehen verloren.' : ''}`, aktion: 'Archivieren' }))) return
    try {
      const r = await archiviereVorartikel([a])
      if (r.uebersprungen.length) { setMeldung({ tone: 'negative', title: 'Nicht archiviert.', text: r.uebersprungen.join(' ') }); return }
      const x = await findArtikel(a.nummer)
      if (x) { setA(x); laden(artikelformularAus(x)) }
      setMeldung({ tone: 'positive', title: `Artikel ${a.nummer} archiviert.`, text: '' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht archiviert.', text: fehlertext(e), neuLaden: true })
    }
  }

  const loeschen = async () => {
    if (!a || !(await bestaetige({ titel: `Artikel ${a.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteArtikel(a.id, a.version)
      freigeben()
      meldeNachWechsel(`Artikel ${a.nummer} gelöscht.`)
      onOpen({ page: 'artikelliste' })
    } catch (e) {
      const konflikt = e instanceof ApiError && e.status === 409
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e), neuLaden: konflikt && e.aktuelleVersion !== null, archivieren: konflikt && e.aktuelleVersion === null && a.status !== 'Archiviert' && darf('material.artikel.archivieren') })
    }
  }

  const wiederAufnehmen = async () => {
    if (!a) return
    try {
      const x = await nehmeArtikelWiederAuf(a.id, a.version)
      setA(x)
      laden(artikelformularAus(x))
      setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} wieder aufgenommen.`, text: 'Er ist wieder Vorartikel.' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: fehlertext(e), neuLaden: true })
    }
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern(a?.gesperrt ?? false, 'gesichert')
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'artikelliste' })
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof ArtikelFormular, wert: string) => {
    setForm((f) => mitWert(f, feld, wert, stamm, vorlage))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  const k: Feldkontext = { form, setForm, setze, fehler: feldfehler, stamm, vorlagen, vorlage, werkstoffe, platte, artikel: a, vorschau: nurLesen ? null : vorschau, darfIndexFreigeben: darf('material.index.freigeben') }
  const zeigt = (feld: string) => zeigtFeld(vorlage, feld)
  const setzeBruecke = (i: number, feld: 'einheit' | 'zaehler' | 'nenner', wert: string) =>
    setForm((f) => ({ ...f, einheiten: f.einheiten.map((b, j) => (j === i ? { ...b, [feld]: wert } : b)) }))
  const f = (feld: string) => ({ id: `mm-${feld}`, error: feldfehler[feld] })
  const vorschlag = nurLesen ? '' : (vorschau?.bezeichnungsvorschlag ?? '')
  const auswahl = einheitenauswahl(stamm, [form.basiseinheit, form.lagereinheit, form.einkaufseinheit, form.verkaufseinheit, ...form.einheiten.map((b) => b.einheit)])
  const aId = a?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getArtikelAenderungen(aId ?? '', signal), [aId])
  const tcode = nurAnzeigen || !darfAendern ? 'MM03' : 'MM02'
  const titel = a ? `${a.nummer} ${a.bezeichnung}` : `Artikel ${nummer}`
  const neuerIndex = a && mitgebracht?.zu === a.nummer ? (vergleicheMitgebracht(mitgebracht.form, artikelformularAus(a), a.indizes.map((i) => i.index)).index ?? '') : ''
  const lagerzeile = tabelle.find((z) => z.einheit === form.lagereinheit)
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {a && a.status !== 'Freigegeben' ? <StatusBadge tone={a.status === 'Vorartikel' ? 'information' : 'neutral'}>{a.status}</StatusBadge> : null}
            {a?.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : a?.status === 'Freigegeben' ? <StatusBadge tone="positive">Aktiv</StatusBadge> : null}
            {a?.chargenpflichtig ? <StatusBadge tone="information">Chargenpflicht</StatusBadge> : null}
            {a?.zeichnungsindex ? <StatusBadge tone="neutral">{`Index ${indexText(a)}`}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {tcode === 'MM03' ? 'Artikel anzeigen' : 'Artikel ändern'} <span className="tw-mono">{tcode}</span>
            {a ? ` · ${a.vorlageBezeichnung ?? a.formBezeichnung}${a.masskurz ? ` ${a.masskurz}` : ''} · Version ${a.version} · geändert ${formatTag(a.geaendertAm)}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || nichtGefunden || laedt} onClick={() => void sichern(a?.gesperrt ?? false, 'gesichert')}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {a?.status === 'Archiviert' && darf('material.artikel.archivieren') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => void wiederAufnehmen()}>Wieder aufnehmen</button> : null}
            {nurAnzeigen && a && a.status !== 'Archiviert' && darfAendern ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'artikel', nummer: a.nummer })}>Ändern</button> : null}
            {a && !nurLesen ? (
              <button type="button" className={`tw-btn ${a.gesperrt ? 'tw-btn-positive' : 'tw-btn-negative'}`} disabled={sichert} onClick={() => void sperreUm()}>
                {a.gesperrt ? 'Entsperren' : 'Sperren'}
              </button>
            ) : null}
            {a && a.zeichnungsteil && !a.gesperrt && a.status !== 'Archiviert' && darf('kalkulation.kalkulation.anlegen') ? <a className="tw-btn" href={hrefFor({ page: 'kalkulation', artikel: a.nummer })}>Kalkulieren</a> : null}
            {a && a.chargenpflichtig && darf('material.charge.sehen') ? <a className="tw-btn" href={hrefFor({ page: 'chargen', artikel: a.nummer, nurAnzeigen: !darf('material.charge.aendern') })}>Chargen</a> : null}
            {a && darf('material.artikel.anlegen') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'artikel-anlegen', vorlage: a.nummer })}>Als Vorlage kopieren</button> : null}
            {a && !nurAnzeigen && darf('material.artikel.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'artikelliste' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Dichte" value={dichte ? zahlText(dichte) : '–'} unit={dichte ? 'g/cm³' : undefined} />
          <Figure label={`1 ${anzeigeEinheit(stamm, form.lagereinheit)} (Lager)`} value={lagerzeile ? mengeText(lagerzeile.einsInBasis) : form.lagereinheit === basis ? '1' : '–'} unit={basisAnzeige} emphasized />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setGeladen(null) }}>Neu laden</button>
                : meldung.archivieren ? <button type="button" className="tw-btn" onClick={() => void archiviere()}>Archivieren</button> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {a?.gesperrt ? <MessageStrip tone="warning" title="Gesperrt.">{a.sperrgrund ? `Grund: ${a.sperrgrund}` : 'Gesperrt, bevor ein Grund Pflicht war.'}</MessageStrip> : null}
          {a?.werkstoffGesperrt ? <MessageStrip tone="warning" title="Werkstoff gesperrt.">{`Werkstoff ${a.werkstoff ?? ''} ist gesperrt; der Artikel behält ihn, neue Artikel können ihn nicht wählen.`}</MessageStrip> : null}
          {a?.ersetztDurch ? (
            <MessageStrip tone="information" title={`Ersetzt durch Artikel ${a.ersetztDurch}.`} actions={<a className="tw-btn" href={hrefFor({ page: 'artikel', nummer: a.ersetztDurch, nurAnzeigen })}>Nachfolger öffnen</a>}>Für neue Vorgänge den Nachfolger verwenden.</MessageStrip>
          ) : null}
          {a?.status === 'Archiviert' ? <MessageStrip tone="information" title="Archiviert.">Der Artikel ist überall ausgeblendet und nicht änderbar. Kommt die Zeichnung wieder, findet ihn die Dublettenprüfung.</MessageStrip>
            : nurLesen && !nurAnzeigen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}

          {a?.dublettengrund ? <MessageStrip tone="information" title="Eigener Artikel trotz ähnlichem.">{a.dublettengrund}</MessageStrip> : null}
          {a && mitgebracht?.zu === a.nummer ? (
            <Mitgebrachtes m={mitgebracht} artikel={a} onSchliessen={() => setMitgebracht(null)} onFuellen={nurLesen ? undefined : (werte) => { setForm((f) => ({ ...f, ...werte })); setMitgebracht(null); nimmMit(null) }}
              onZurueck={() => { nimmMit({ ...mitgebracht, zurueck: true }); onOpen({ page: 'artikel-anlegen' }) }} />
          ) : null}
          {dubletten.length ? <Dublettenhinweis dubletten={dubletten} grund={haeltAn(dubletten, '') ? { wert: grund, onChange: (w) => { setGrund(w); setFeldfehler((ff) => ({ ...ff, dublettengrund: undefined })) }, fehler: feldfehler.dublettengrund } : undefined} /> : null}

          <form className="tw-form" aria-label="Artikel" onSubmit={(e) => { e.preventDefault(); void sichern(a?.gesperrt ?? false, 'gesichert') }}>
            {/* Erst die Vorlage sagt, welche Felder es gibt; vorher ginge der Startfokus in ein Feld, das gleich wieder verschwindet. */}
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt || (vorlagen === null && !ohneListen)}>
              {a ? <Artikelartkarte vorlagen={vorlagen} form={form} setForm={(aendern) => { setForm(aendern); setFeldfehler({}) }} fehler={feldfehler} artikel={a} /> : null}
              {zuschnitt || zeigt('form') || zeigt('werkstoff') || zeigt('beschichtung') ? (
                <Card title={zuschnitt ? 'Zuschnitt' : zeigt('form') ? 'Halbzeug' : 'Material'} id="card-mm-halbzeug">
                  <div className="tw-form-grid">
                    {MATERIALFELDER.map((name) => <Artikelfeld key={name} name={name} k={k} />)}
                  </div>
                </Card>
              ) : null}

              <Card title="Grunddaten" id="card-mm-grund">
                <div className="tw-form-grid">
                  <Field {...f('bezeichnung')} label="Bezeichnung" required wide hint={!nurLesen && vorschlag && vorschlag !== form.bezeichnung ? `Vorschlag: ${vorschlag}` : null}>
                    <input id="mm-bezeichnung" className="tw-input" value={form.bezeichnung} maxLength={120} autoComplete="off" aria-required="true" onChange={(e) => setze('bezeichnung', e.target.value)} {...fieldAria('mm-bezeichnung', feldfehler.bezeichnung, vorschlag && vorschlag !== form.bezeichnung ? 'hint' : null)} />
                  </Field>
                  {!nurLesen && vorschlag && vorschlag !== form.bezeichnung ? (
                    <div className="tw-form-row tw-field-wide">
                      <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setze('bezeichnung', vorschlag)}>Vorschlag übernehmen</button>
                    </div>
                  ) : null}
                  {a ? (
                    <Field {...f('nummer')} label="Nummer" hint={a.altnummer ? `Vom System vergeben · früher ${a.altnummer}` : 'Vom System vergeben, nicht änderbar'}>
                      <input id="mm-nummer" className="tw-input tw-mono" value={a.nummer} readOnly {...fieldAria('mm-nummer', feldfehler.nummer, 'hint')} />
                    </Field>
                  ) : null}
                  {zeigt('rezyklat') ? (
                    <Field {...f('rezyklat')} label="Neuware / Regenerat" hint={nurLesen ? null : 'Laut Sortenstamm; fehlt die Sorte dort, ist nur REIN Neuware'}>
                      <Auswahlliste id="mm-rezyklat" value={form.rezyklat} onChange={(e) => setze('rezyklat', e.target.value)} eintraege={(stamm?.rezyklat ?? []).map((x) => ({ wert: x, text: einordnungText(x) }))} {...fieldAria('mm-rezyklat', feldfehler.rezyklat, nurLesen ? null : 'hint')} />
                    </Field>
                  ) : null}
                  <Artikelfeld name="chargenpflichtig" k={k} />
                  <Artikelfeld name="hersteller" k={k} />
                  <Artikelfeld name="herstellerTeilenummer" k={k} />
                  {a && a.status === 'Freigegeben' ? (
                    <Field {...f('ersetztDurch')} label="Ersetzt durch" hint="Nummer des Nachfolgers, z. B. nach einem Wechsel der Artikelart">
                      <input id="mm-ersetztDurch" className="tw-input tw-mono" value={form.ersetztDurch} maxLength={40} autoComplete="off" onChange={(e) => setze('ersetztDurch', e.target.value)} {...fieldAria('mm-ersetztDurch', feldfehler.ersetztDurch, 'hint')} />
                    </Field>
                  ) : null}
                </div>
              </Card>

              {zeigt('zeichnungsnummer') || zeigt('kundenSachnummer') ? (
                <Card title="Zeichnung und Kunde" id="card-mm-zeichnung">
                  <div className="tw-form-grid">
                    {ZEICHNUNGSFELDER.map((name) => <Artikelfeld key={name} name={name} k={k} />)}
                  </div>
                </Card>
              ) : null}

              <Card title="Einheiten" id="card-mm-einheiten">
                <div className="tw-form-grid tw-card-section">
                  {EINHEITENFELDER.map((name) => <Artikelfeld key={name} name={name} k={k} />)}
                </div>
                <table className="tw-table tw-table-form">
                  <caption className="tw-label tw-caption-start tw-caption-inset">Umrechnung von Hand: Menge Einheit = Menge {basisAnzeige} (übersteuert die berechnete derselben Dimension)</caption>
                  <thead>
                    <tr>
                      <th scope="col" className="tw-end">Menge</th>
                      <th scope="col">Einheit</th>
                      <th scope="col" className="tw-end">= Menge {basisAnzeige}</th>
                      <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                    </tr>
                  </thead>
                  <tbody>
                    {form.einheiten.map((b, i) => (
                      <tr key={i}>
                        <td><input className="tw-input tw-input-cell tw-input-end" inputMode="decimal" aria-label={`Umrechnung ${i + 1} Menge`} value={b.zaehler} onChange={(e) => setzeBruecke(i, 'zaehler', e.target.value)} /></td>
                        <td>
                          <Auswahlliste zelle filter aria-label={`Umrechnung ${i + 1} Einheit`} value={b.einheit} onChange={(e) => setzeBruecke(i, 'einheit', e.target.value)} placeholder="Einheit …" keineTreffer="Keine Einheit gefunden."
                            eintraege={auswahl.filter((e) => e.kennung !== form.basiseinheit).map((e) => ({ wert: e.kennung, text: e.text }))} />
                        </td>
                        <td><input className="tw-input tw-input-cell tw-input-end" inputMode="decimal" aria-label={`Umrechnung ${i + 1} Menge in ${basisAnzeige}`} value={b.nenner} onChange={(e) => setzeBruecke(i, 'nenner', e.target.value)} /></td>
                        <td className="tw-end">
                          <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Umrechnung ${i + 1} entfernen`} onClick={() => setForm((x) => ({ ...x, einheiten: x.einheiten.filter((_, j) => j !== i) }))}>Entfernen</button>
                        </td>
                      </tr>
                    ))}
                    {form.einheiten.length === 0 ? <tr><td colSpan={4} className="tw-muted">Keine. Halbzeuge rechnen m, m² und Stk aus Maßen und Dichte.</td></tr> : null}
                  </tbody>
                </table>
                <div className="tw-card-section tw-card-section-end">
                  {Object.entries(feldfehler).filter(([k]) => k.startsWith('einheiten')).map(([k, v]) => <p key={k} className="tw-msg tw-msg-error" role="alert">{v}</p>)}
                  {nurLesen ? null : (
                    <div className="tw-form-row">
                      <button type="button" className="tw-btn" onClick={() => setForm((x) => ({ ...x, einheiten: [...x.einheiten, { einheit: '', zaehler: '1', nenner: '' }] }))}>Umrechnung hinzufügen</button>
                    </div>
                  )}
                </div>
              </Card>
            </fieldset>
          </form>
          {a?.zeichnungsteil || (a && a.indizes.length > 0) ? (
            <Indizes key={`${a.id}-${neuerIndex}`} artikel={a} vorschlag={neuerIndex} schreiben={darfAendern && !nurAnzeigen} freigeben={darf('material.index.freigeben') && !nurAnzeigen}
              onArtikel={(x, t) => {
                setA(x)
                setDokumentindex((d) => x.indizes.find((i) => !a.indizes.some((y) => y.id === i.id))?.index ?? (x.indizes.some((i) => i.index === d) ? d : null))
                vorbelegen((alt) => ({ ...alt, zeichnungsindex: x.zeichnungsindex ?? '' }))
                setMeldung({ tone: 'positive', title: t, text: `Aktueller Index ${indexText(x) || '–'}.` })
              }}
              onFehler={(t) => setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: t, neuLaden: true })} />
          ) : null}
          {a ? <Aenderungen laden={ladeAenderungen} stand={`${a.id}-${a.version}`} /> : null}
        </div>

        <div className="tw-col-side">
          {a?.status === 'Vorartikel' ? (
            <Freigabekarte artikel={a} darfFreigeben={darf('material.artikel.freigeben') && !nurAnzeigen} geaendert={geaendert}
              onFreigegeben={(x) => {
                setA(x)
                laden(artikelformularAus(x))
                setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} freigegeben.`, text: 'Lager, Einkauf und Fertigung können ihn verwenden.' })
              }}
              onFehler={(e) => setMeldung({ tone: 'negative', title: 'Nicht freigegeben.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })} />
          ) : null}
          {/* Wer Artikel nicht ändern darf (Vertrieb), kommt aus den Listen immer in die Anzeige; Dokumente legt er trotzdem ab, wenn der Server es erlaubt. */}
          {a && a.indizes.length > 0 ? <Indexdokumente artikel={a} index={dokumentindex} onIndex={setDokumentindex} nurLesen={nurAnzeigen && darfAendern} offenerZuerst={!nurAnzeigen && darf('material.index.freigeben')} /> : null}
          <Umrechnungskarte form={form} basis={basis} tabelle={tabelle} stamm={stamm}>
            {vorschauFehler.length ? (
              <ul className="tw-caption tw-card-note tw-punkte-note" aria-live="polite">
                {vorschauFehler.map((t) => <li key={t}>{t}</li>)}
              </ul>
            ) : (
              <p className="tw-caption tw-card-note">{nurLesen ? 'Gesicherter Stand.' : 'Rechnet der Server bei jeder Eingabe neu; gesichert wird erst mit „Sichern“.'} Gerechnet wird exakt mit Brüchen über die Basiseinheit.</p>
            )}
          </Umrechnungskarte>
          <Proberechner basis={basis} tabelle={tabelle} stamm={stamm} artikel={a?.nummer ?? null} vorschlagVon={form.lagereinheit} vorschlagNach={form.verkaufseinheit || basis} />
        </div>
      </div>
    </div>
  )
}

/**
 * Zeichnungsindizes: mehrere freigegeben (Kunden bestellen auch ältere), genau einer aktuell (Vorschlag für neue Vorgänge).
 * Neuer Index „in Arbeit“ mit Grund; Freigeben macht ihn aktuell, der alte bleibt freigegeben; Sperren nur bewusst mit Grund.
 */
function Indizes({ artikel, vorschlag, schreiben, freigeben, onArtikel, onFehler }: {
  artikel: Artikel
  /** Index, der aus der Anlage mitkommt. */
  vorschlag: string
  schreiben: boolean
  freigeben: boolean
  onArtikel: (a: Artikel, titel: string) => void
  onFehler: (text: string) => void
}) {
  const [neu, setNeu] = useState({ index: vorschlag, gueltigAb: '', grund: '', notiz: '' })
  useUngesichert(Object.values(neu).some((x) => x.trim() !== ''))
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [arbeitet, setArbeitet] = useState(false)

  const ausfuehren = async (aktion: () => Promise<Artikel>, titel: string) => {
    setArbeitet(true)
    try {
      onArtikel(await aktion(), titel)
      setFehler({})
      return true
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length) {
        mitFehlerfokus(() => setFehler(e.fields))
      } else onFehler(fehlertext(e))
      return false
    } finally {
      setArbeitet(false)
    }
  }
  const anlegen = async () => {
    const ok = await ausfuehren(() => createIndex(artikel.id, {
      index: neu.index.trim(), gueltigAb: neu.gueltigAb || null, aenderungsgrund: neu.grund.trim(), aenderungsnotiz: neu.notiz.trim() || null, version: artikel.version,
    }), `Index ${neu.index.trim()} angelegt (in Arbeit).`)
    if (ok) setNeu({ index: '', gueltigAb: '', grund: '', notiz: '' })
  }
  const loeschen = async (i: ArtikelIndex) => {
    if (await bestaetige({ titel: `Index ${i.index} löschen?`, text: 'Der Index ist noch in Arbeit und nirgends freigegeben.', aktion: 'Löschen' })) void ausfuehren(() => deleteIndex(artikel.id, i.id, artikel.version), `Index ${i.index} gelöscht.`)
  }
  const sperren = async (i: ArtikelIndex) => {
    const grund = await frageText({ titel: `Index ${i.index} sperren?`, text: 'Danach ist er nicht mehr fertig- und bestellbar.', aktion: 'Sperren', feld: 'Sperrgrund', maxLength: 200 })
    if (grund === null) return
    void ausfuehren(() => indexAktion(artikel.id, i.id, 'sperren', artikel.version, grund), `Index ${i.index} gesperrt.`)
  }

  return (
    <Card title="Zeichnungsindizes" id="card-mm-indizes">
      <table className="tw-table" aria-labelledby="card-mm-indizes">
        <thead>
          <tr>
            <th scope="col" className="tw-col-key">Index</th>
            <th scope="col">Status</th>
            <th scope="col">Gültig ab</th>
            <th scope="col">Änderung</th>
            {schreiben || freigeben ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
          </tr>
        </thead>
        <tbody>
          {artikel.indizes.map((i) => (
            <tr key={i.id} className={i.aktuell ? 'tw-row-selected' : undefined}>
              <td className="tw-mono">{i.index}</td>
              <td>
                {i.aktuell ? <StatusBadge tone="positive">aktuell</StatusBadge> : null}{' '}
                <StatusBadge tone={i.status === 'Freigegeben' ? 'information' : i.status === 'Gesperrt' ? 'warning' : 'neutral'}>{INDEXSTATUS[i.status]}</StatusBadge>
              </td>
              <td>{i.gueltigAb ? formatDate(i.gueltigAb) : '–'}</td>
              <td className="tw-cell-wrap">
                {i.aenderungsgrund}
                {i.aenderungsnotiz ? <span className="tw-caption tw-rechenweg">{i.aenderungsnotiz}</span> : null}
                {i.sperrgrund ? <span className="tw-caption tw-rechenweg">{`Gesperrt: ${i.sperrgrund}`}</span> : null}
              </td>
              {schreiben || freigeben ? (
                <td className="tw-end">
                  {freigeben && i.status !== 'Freigegeben' ? (
                    <button type="button" className="tw-btn tw-btn-transparent tw-btn-positive" disabled={arbeitet} aria-label={`Index ${i.index} freigeben`}
                      onClick={() => void ausfuehren(() => indexAktion(artikel.id, i.id, 'freigeben', artikel.version), `Index ${i.index} freigegeben.`)}>Freigeben</button>
                  ) : null}
                  {freigeben && i.status === 'Freigegeben' && !i.aktuell ? (
                    <>
                      <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Index ${i.index} als aktuell setzen`}
                        onClick={() => void ausfuehren(() => indexAktion(artikel.id, i.id, 'aktuell', artikel.version), `Index ${i.index} ist aktuell.`)}>Als aktuell</button>
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Index ${i.index} sperren`} onClick={() => void sperren(i)}>Sperren</button>
                    </>
                  ) : null}
                  {schreiben && i.status === 'InArbeit' ? (
                    <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Index ${i.index} löschen`}
                      onClick={() => void loeschen(i)}>Löschen</button>
                  ) : null}
                </td>
              ) : null}
            </tr>
          ))}
        </tbody>
      </table>
      {fehler.index && !schreiben ? <p className="tw-msg tw-msg-error" role="alert">{fehler.index}</p> : null}
      <p className="tw-caption tw-card-note">Freigegebene Indizes sind fertig- und bestellbar, auch ältere. Der aktuelle ist der Vorschlag für neue Kalkulationen und Aufträge; diese merken sich Artikel und Index.</p>
      <Indexverwendung artikelId={artikel.id} indizes={artikel.indizes} stand={artikel.version} />
      {schreiben && artikel.zeichnungsteil ? (
        <form className="tw-form-grid tw-card-section tw-card-section-end" aria-label="Neuer Index" onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
          <Field id="ix-index" label="Neuer Index" required short error={fehler.index}>
            <input id="ix-index" className="tw-input tw-mono" value={neu.index} maxLength={10} autoComplete="off" aria-required="true" onChange={(e) => setNeu({ ...neu, index: e.target.value })} {...fieldAria('ix-index', fehler.index)} />
          </Field>
          <Field id="ix-gueltigAb" label="Gültig ab" hint="Leer = bei Freigabe">
            <input id="ix-gueltigAb" className="tw-input" type="date" value={neu.gueltigAb} onChange={(e) => setNeu({ ...neu, gueltigAb: e.target.value })} {...fieldAria('ix-gueltigAb', null, 'hint')} />
          </Field>
          <Field id="ix-aenderungsgrund" label="Änderungsgrund" required wide error={fehler.aenderungsgrund}>
            <input id="ix-aenderungsgrund" className="tw-input" value={neu.grund} maxLength={200} autoComplete="off" aria-required="true" onChange={(e) => setNeu({ ...neu, grund: e.target.value })} {...fieldAria('ix-aenderungsgrund', fehler.aenderungsgrund)} />
          </Field>
          <Field id="ix-aenderungsnotiz" label="Änderungsnotiz" wide error={fehler.aenderungsnotiz}>
            <input id="ix-aenderungsnotiz" className="tw-input" value={neu.notiz} maxLength={2000} autoComplete="off" onChange={(e) => setNeu({ ...neu, notiz: e.target.value })} {...fieldAria('ix-aenderungsnotiz', fehler.aenderungsnotiz)} />
          </Field>
          <div className="tw-form-row">
            <button type="submit" className="tw-btn" disabled={arbeitet}>Neuer Index</button>
          </div>
        </form>
      ) : null}
    </Card>
  )
}

/** Proberechner: Menge und optional Preis über die (auch ungesicherte) Umrechnung, mit Weg über die Basis. */
function Proberechner({ basis, tabelle, stamm, artikel, vorschlagVon, vorschlagNach }: {
  basis: string
  tabelle: readonly Umrechnungszeile[]
  stamm: ArtikelStamm | null
  artikel: string | null
  vorschlagVon: string
  vorschlagNach: string
}) {
  const [wert, setWert] = useState('1')
  const [von, setVon] = useState('')
  const [nach, setNach] = useState('')
  const [preis, setPreis] = useState('')
  const [preismenge, setPreismenge] = useState('1')
  const [preiseinheit, setPreiseinheit] = useState('')
  const [ergebnis, setErgebnis] = useState<Umrechnungsergebnis | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const einheiten = [basis, ...tabelle.map((z) => z.einheit)]
  const vonWirksam = einheiten.includes(von) ? von : einheiten.includes(vorschlagVon) ? vorschlagVon : basis
  const nachWirksam = einheiten.includes(nach) ? nach : einheiten.includes(vorschlagNach) ? vorschlagNach : basis
  const preiseinheitWirksam = einheiten.includes(preiseinheit) ? preiseinheit : basis

  const rechnen = async () => {
    setFehler(null)
    const w = parseNumber(wert)
    const p = preis.trim() ? parseNumber(preis) : null
    const pm = parseNumber(preismenge)
    if (!Number.isFinite(w) || (p !== null && (!Number.isFinite(p) || !Number.isFinite(pm)))) {
      setErgebnis(null)
      setFehler([wert, preis, preismenge].reduce((m, t) => zahlmeldung(t, m), 'Menge und Preis als Zahl eingeben, z. B. 2 oder 3,20.'))
      return
    }
    try {
      setErgebnis(await umrechnen({
        basiseinheit: basis,
        einheiten: tabelle.map((z) => ({ einheit: z.einheit, zaehler: z.zaehler, nenner: z.nenner })),
        wert: w,
        von: vonWirksam,
        nach: nachWirksam,
        preis: p === null ? null : { betrag: p, preismenge: pm, einheit: preiseinheitWirksam },
        artikel,
      }))
    } catch (e) {
      setErgebnis(null)
      setFehler(fehlertext(e))
    }
  }

  const wahl = [...new Set(einheiten)].map((k) => ({ wert: k, text: anzeigeEinheit(stamm, k) }))
  return (
    <Card title="Proberechner" id="card-mm-proberechner">
      <form className="tw-form-grid" aria-label="Proberechner" onSubmit={(e) => { e.preventDefault(); void rechnen() }}>
        <Field id="pr-wert" label="Menge" number>
          <input id="pr-wert" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={wert} onChange={(e) => setWert(e.target.value)} />
        </Field>
        <Field id="pr-von" label="Von">
          <Auswahlliste id="pr-von" value={vonWirksam} onChange={(e) => setVon(e.target.value)} eintraege={wahl} />
        </Field>
        <Field id="pr-nach" label="Nach">
          <Auswahlliste id="pr-nach" value={nachWirksam} onChange={(e) => setNach(e.target.value)} eintraege={wahl} />
        </Field>
        <Field id="pr-preis" label="Preis (optional)" unit="€" number>
          <input id="pr-preis" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={preis} onChange={(e) => setPreis(e.target.value)} />
        </Field>
        <Field id="pr-preismenge" label="je Menge" number>
          <input id="pr-preismenge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={preismenge} onChange={(e) => setPreismenge(e.target.value)} />
        </Field>
        <Field id="pr-preiseinheit" label="Preiseinheit">
          <Auswahlliste id="pr-preiseinheit" value={preiseinheitWirksam} onChange={(e) => setPreiseinheit(e.target.value)} eintraege={wahl} />
        </Field>
        <div className="tw-form-row">
          <button type="submit" className="tw-btn tw-btn-emphasized">Rechnen</button>
        </div>
      </form>
      <div aria-live="polite">
        {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
        {ergebnis ? (
          <>
            <p className="tw-figure-value" data-testid="pr-ergebnis">
              {mengeText(ergebnis.weg[0]?.wert ?? 0, 6)} {ergebnis.weg[0]?.anzeige} = {mengeText(ergebnis.ergebnis.wert, 6)} {ergebnis.ergebnis.anzeige}
            </p>
            <p className="tw-caption">Weg: {ergebnis.weg.map((m) => `${mengeText(m.wert, 6)} ${m.anzeige}`).join(' → ')} · gerundet {mengeText(ergebnis.ergebnis.gerundet, 6)} {ergebnis.ergebnis.anzeige}</p>
            {ergebnis.betrag !== null ? <p className="tw-caption">Betrag: <strong>{betragText(ergebnis.betrag)}</strong></p> : null}
          </>
        ) : null}
      </div>
    </Card>
  )
}
