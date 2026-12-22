import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Artikelartkarte } from '../components/artikel/Artikelartkarte'
import { Freigabekarte } from '../components/artikel/Freigabekarte'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { parseNumber } from '../lib/format'
import {
  anzeigeEinheit,
  artikelformularAus,
  artikelformularAusVorlage,
  artikelformularZuEingabe,
  betragText,
  bezeichnungsvorschlag,
  brueckeText,
  createArtikel,
  createIndex,
  deleteArtikel,
  deleteIndex,
  einheitenauswahl,
  feldregel,
  findArtikel,
  getArtikelAenderungen,
  getArtikelliste,
  getArtikelStamm,
  getArtikelvorlagen,
  getWerkstoffe,
  indexAktion,
  indexText,
  INDEXSTATUS,
  leeresArtikelformular,
  mengeText,
  OBERFLAECHE,
  umrechnen,
  updateArtikel,
  vorschauArtikel,
  zahlText,
  zeigtFeld,
  type Artikel,
  type ArtikelEingabe,
  werkstoffeZu,
  type ArtikelFeldfehler,
  type ArtikelFormular,
  type ArtikelIndex,
  type ArtikelStamm,
  type Artikelvorlagen,
  type ArtikelVorschau,
  type Umrechnungsergebnis,
  type Umrechnungszeile,
  type Werkstoff,
} from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { nehmeArtikelWiederAuf } from '../lib/vorartikel'

const PLATTENSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Maße', gedaempft: true }]

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Kürzerer von Nummer und Bezeichnung: „C45“ statt „1.0503“, „EN AW-6082“ statt „EN AW-AlSi1MgMn“. */
export function werkstoffKurz(w: Pick<Werkstoff, 'nummer' | 'bezeichnung'> | undefined, eingabe: string): string {
  if (!w) return eingabe.trim()
  return w.bezeichnung.length < w.nummer.length ? w.bezeichnung : w.nummer
}

/** Wofür eine Einheit am Artikel steht: Basis, Lager, Einkauf, Verkauf. */
export function rollen(f: Pick<ArtikelFormular, 'basiseinheit' | 'lagereinheit' | 'einkaufseinheit' | 'verkaufseinheit'>, einheit: string): string {
  return [
    f.basiseinheit === einheit ? 'Basis' : '',
    f.lagereinheit === einheit ? 'Lager' : '',
    f.einkaufseinheit === einheit ? 'Einkauf' : '',
    f.verkaufseinheit === einheit ? 'Verkauf' : '',
  ].filter(Boolean).join(', ')
}

const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }, { kopf: 'Dichte', ende: true }]

/** Artikel anlegen (MM01), ändern (MM02), anzeigen (MM03): Form und Maße, Umrechnungstabelle live vom Server, Proberechner. */
export function ArtikelPage({ nummer, vorlage, nurAnzeigen = false, onOpen }: { nummer: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const darfAendern = darf('material.artikel.aendern')
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [vorlagen, setVorlagen] = useState<Artikelvorlagen | null>(null)
  const [platten, setPlatten] = useState<Artikel[]>([])
  const [a, setA] = useState<Artikel | null>(null)
  const nurLesen = nurAnzeigen || a?.status === 'Archiviert' || !darf(neu ? 'material.artikel.anlegen' : 'material.artikel.aendern')
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<ArtikelFormular>(leeresArtikelformular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [feldfehler, setFeldfehler] = useState<ArtikelFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [vorschau, setVorschau] = useState<ArtikelVorschau | null>(null)
  const [sichert, setSichert] = useState(false)
  const [nichtGefunden, setNichtGefunden] = useState(false)
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setNichtGefunden(false)
    if (nummer === null && vorlage === undefined) {
      setA(null)
      setGeladen(null)
      laden(leeresArtikelformular())
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: text(e) }) }
    getArtikelStamm(ctrl.signal).then(setStamm, fehlt)
    getArtikelvorlagen(ctrl.signal).then(setVorlagen, fehlt)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then(setWerkstoffe, fehlt)
    return () => ctrl.abort()
  }, [werkstoffSehen])

  useEffect(() => {
    const ziel = nummer ?? vorlage
    if (ziel === undefined || (nummer !== null && nummer === geladen)) return
    const ctrl = new AbortController()
    findArtikel(ziel, ctrl.signal).then(
      (x) => {
        setLaedt(false)
        if (!x) {
          setNichtGefunden(true)
          setMeldung({ tone: 'negative', title: `Artikel ${ziel} gibt es nicht.`, text: 'Nummer prüfen oder den Artikel anlegen.' })
          return
        }
        if (nummer !== null) {
          setGeladen(x.nummer)
          setA(x)
          laden(artikelformularAus(x))
        } else {
          setA(null)
          laden(artikelformularAusVorlage(x))
          setMeldung({ tone: 'information', title: `Kopie von ${x.nummer}.`, text: 'Werte sind übernommen; Bezeichnung eintragen, die Nummer vergibt das System.' })
        }
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Artikel nicht geladen.', text: text(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen, laden])

  const formInfo = stamm?.formen.find((f) => f.form === form.form)
  const vorlagenregel = vorlagen?.vorlagen.find((v) => v.kennung === form.vorlage)
  const zeigt = (feld: string) => zeigtFeld(vorlagenregel, feld)
  const pflicht = (feld: string) => feldregel(vorlagenregel, feld) === 'Pflicht'
  const zuschnitt = form.vorlage === 'zuschnitt'
  // Beim Anlegen kommen die Felder erst mit der Vorlage.
  const mitFeldern = !neu || form.vorlage !== ''
  // Nummer oder Kurzname („C45“ → 1.0503); gesichert wird die Nummer.
  const werkstofftreffer = werkstoffeZu(werkstoffe, form.werkstoff)
  const werkstoff = werkstofftreffer.length === 1 ? werkstofftreffer[0] : undefined
  // Wie der Server: bei Rohstoff und Eigenhalbzeug erst mit einem Kunststoff Pflicht.
  const sortePflicht = (feld: 'sorte' | 'farbe') => pflicht(feld) && (!['Rohstoff', 'Eigenhalbzeug'].includes(form.art) || werkstoff?.art === 'Kunststoff')
  const werkstoffHinweis = werkstoff
    ? `${werkstoff.nummer === form.werkstoff.trim() ? '' : `${werkstoff.nummer} · `}${werkstoff.bezeichnung} · ${zahlText(werkstoff.dichteGcm3)} g/cm³${werkstoff.zerspanungsgruppe ? ` · Gruppe ${werkstoff.zerspanungsgruppe}` : ''}`
    : werkstofftreffer.length > 1 ? `Mehrdeutig: ${werkstofftreffer.slice(0, 5).map((w) => `${w.nummer} (${w.bezeichnung})`).join(', ')} – Nummer eintragen` : 'Nummer oder Kurzname, z. B. 1.0503 oder C45'
  const entwurf = useMemo(() => artikelformularZuEingabe(form, formInfo, a?.gesperrt ?? false, a?.version ?? 0), [form, formInfo, a])

  // Umrechnung live: der Server rechnet wie beim Sichern (MM03 zeigt den gesicherten Stand).
  const entwurfJson = JSON.stringify(entwurf.eingabe)
  const artikelId = a?.id ?? null
  const rechenbar = Object.keys(entwurf.fehler).length === 0
  useEffect(() => {
    if (nurLesen || !rechenbar || laedt || !mitFeldern) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      vorschauArtikel(JSON.parse(entwurfJson) as ArtikelEingabe, artikelId, ctrl.signal).then(setVorschau, (e: unknown) => {
        if (!ctrl.signal.aborted) setVorschau({ fehler: { vorschau: text(e) }, basiseinheit: null, einheiten: [], dichteWirksam: 0 })
      })
    }, 250)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [entwurfJson, nurLesen, rechenbar, laedt, artikelId, mitFeldern])

  // Platten und Bleche, aus denen ein Standardzuschnitt gesägt wird.
  useEffect(() => {
    if (!zuschnitt || nurLesen) return
    const ctrl = new AbortController()
    getArtikelliste({}, ctrl.signal).then((l) => setPlatten(l.filter((x) => !x.gesperrt && ['Halbzeug', 'Eigenhalbzeug'].includes(x.art) && ['Platte', 'Blech'].includes(x.form))), () => undefined)
    return () => ctrl.abort()
  }, [zuschnitt, nurLesen])
  const platte = platten.find((x) => x.nummer === form.ausgangsartikel.trim())

  const tabelle: Umrechnungszeile[] = nurLesen ? (a?.einheiten ?? []) : mitFeldern ? (vorschau?.einheiten ?? []) : []
  const basis = (nurLesen ? a?.basiseinheit : vorschau?.basiseinheit) ?? form.basiseinheit
  const basisAnzeige = anzeigeEinheit(stamm, basis)
  const dichte = nurLesen ? a?.dichteWirksam : vorschau?.dichteWirksam
  const vorschauFehler = nurLesen || !mitFeldern ? [] : Object.values({ ...entwurf.fehler, ...(vorschau?.fehler ?? {}) })

  const sichern = useCallback(async (gesperrt: boolean, erfolg: string) => {
    if (sichert || nurLesen) return
    const { eingabe, fehler } = artikelformularZuEingabe(form, formInfo, gesperrt, a?.version ?? 0)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const x = a ? await updateArtikel(a.id, eingabe) : await createArtikel(eingabe)
      setGeladen(x.nummer)
      setA(x)
      laden(artikelformularAus(x))
      setFeldfehler({})
      const lager = x.einheiten.find((e) => e.einheit === x.lagereinheit)
      setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} ${a ? erfolg : 'angelegt'}.`, text: lager ? `${brueckeText(lager, anzeigeEinheit(stamm, x.basiseinheit))}.` : `Basiseinheit ${anzeigeEinheit(stamm, x.basiseinheit)}.` })
      if (!a) onOpen({ page: 'artikel', nummer: x.nummer })
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
      } else if (e instanceof ApiError && e.status === 400) {
        mitFehlerfokus(() => setFeldfehler(e.fields))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: text(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [a, form, formInfo, laden, nurLesen, onOpen, sichert, stamm])

  const loeschen = async () => {
    if (!a || !(await bestaetige({ titel: `Artikel ${a.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteArtikel(a.id, a.version)
      freigeben()
      meldeNachWechsel(`Artikel ${a.nummer} gelöscht.`)
      onOpen({ page: 'artikelliste' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: text(e) })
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
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: text(e), neuLaden: true })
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

  const setzeWert = (feld: keyof ArtikelFormular, wert: string) => {
    setForm((f) => {
      if (feld === 'basiseinheit' && !lagergefuehrt) return { ...f, basiseinheit: wert, lagereinheit: wert }
      if (feld !== 'form') return { ...f, [feld]: wert }
      // Neue Form: Basiseinheit der Form vorschlagen; Lagereinheit folgt, wenn sie die Basis war.
      const neueBasis = stamm?.formen.find((x) => x.form === wert)?.basiseinheit ?? f.basiseinheit
      return { ...f, form: wert, basiseinheit: neueBasis, lagereinheit: f.lagereinheit === f.basiseinheit ? neueBasis : f.lagereinheit }
    })
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  // Dienstleistungen liegen nie im Lager: ihre Lagereinheit ist die Basiseinheit.
  const lagergefuehrt = form.art !== 'Dienstleistung'
  const setze = (feld: keyof ArtikelFormular) => (e: { target: { value: string } }) => setzeWert(feld, e.target.value)
  const setzeBruecke = (i: number, feld: 'einheit' | 'zaehler' | 'nenner', wert: string) =>
    setForm((f) => ({ ...f, einheiten: f.einheiten.map((b, j) => (j === i ? { ...b, [feld]: wert } : b)) }))
  const f = (feld: string) => ({ id: `mm-${feld}`, error: feldfehler[feld] })
  const vorschlag = bezeichnungsvorschlag(formInfo?.bezeichnung, werkstoffKurz(werkstoff, form.werkstoff), form)
  const auswahl = einheitenauswahl(stamm, [form.basiseinheit, form.lagereinheit, form.einkaufseinheit, form.verkaufseinheit, ...form.einheiten.map((b) => b.einheit)])
  const aId = a?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getArtikelAenderungen(aId ?? '', signal), [aId])
  const tcode = neu ? 'MM01' : nurAnzeigen ? 'MM03' : 'MM02'
  const titel = neu ? 'Artikel anlegen' : a ? `${a.nummer} ${a.bezeichnung}` : `Artikel ${nummer}`
  const lagerzeile = tabelle.find((z) => z.einheit === form.lagereinheit)
  const einheitSelect = (feld: 'basiseinheit' | 'lagereinheit' | 'einkaufseinheit' | 'verkaufseinheit', label: string, pflicht: boolean, hint?: string) => (
    <Field {...f(feld)} label={label} required={pflicht} hint={hint}>
      <Auswahlliste id={`mm-${feld}`} value={form[feld]} aria-required={pflicht || undefined} onChange={setze(feld)} filter leer={pflicht ? undefined : 'Wie Lagereinheit'} keineTreffer="Keine Einheit gefunden."
        eintraege={auswahl.map((e) => ({ wert: e.kennung, text: e.text }))} {...fieldAria(`mm-${feld}`, feldfehler[feld], hint)} />
    </Field>
  )

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {a && a.status !== 'Freigegeben' ? <StatusBadge tone={a.status === 'Vorartikel' ? 'information' : 'neutral'}>{a.status}</StatusBadge> : null}
            {a?.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : a?.status === 'Freigegeben' ? <StatusBadge tone="positive">Aktiv</StatusBadge> : null}
            {neu && !a ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {a?.chargenpflichtig ? <StatusBadge tone="information">Chargenpflicht</StatusBadge> : null}
            {a?.zeichnungsindex ? <StatusBadge tone="neutral">{`Index ${indexText(a)}`}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Artikel anlegen' : nurAnzeigen ? 'Artikel anzeigen' : 'Artikel ändern'} <span className="tw-mono">{tcode}</span>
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
              <button type="button" className={`tw-btn ${a.gesperrt ? 'tw-btn-positive' : 'tw-btn-negative'}`} disabled={sichert} onClick={() => void sichern(!a.gesperrt, a.gesperrt ? 'entsperrt' : 'gesperrt')}>
                {a.gesperrt ? 'Entsperren' : 'Sperren'}
              </button>
            ) : null}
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
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setGeladen(null) }}>Neu laden</button> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {a?.werkstoffGesperrt ? <MessageStrip tone="warning" title="Werkstoff gesperrt.">{`Werkstoff ${a.werkstoff ?? ''} ist gesperrt; der Artikel behält ihn, neue Artikel können ihn nicht wählen.`}</MessageStrip> : null}
          {a?.ersetztDurch ? (
            <MessageStrip tone="information" title={`Ersetzt durch Artikel ${a.ersetztDurch}.`} actions={<a className="tw-btn" href={hrefFor({ page: 'artikel', nummer: a.ersetztDurch, nurAnzeigen })}>Nachfolger öffnen</a>}>Für neue Vorgänge den Nachfolger verwenden.</MessageStrip>
          ) : null}
          {a?.status === 'Archiviert' ? <MessageStrip tone="information" title="Archiviert.">Der Artikel ist überall ausgeblendet und nicht änderbar. Kommt die Zeichnung wieder, findet ihn die Dublettenprüfung.</MessageStrip>
            : nurLesen && !nurAnzeigen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}

          <form className="tw-form" aria-label="Artikel" onSubmit={(e) => { e.preventDefault(); void sichern(a?.gesperrt ?? false, 'gesichert') }}>
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>
              <Artikelartkarte vorlagen={vorlagen} form={form} setForm={(aendern) => { (neu ? vorbelegen : setForm)(aendern); setFeldfehler({}) }} fehler={feldfehler} artikel={a} />

              {mitFeldern ? (<>
                {zuschnitt ? (
                  <Card title="Zuschnitt" id="card-mm-halbzeug">
                    <div className="tw-form-grid">
                      <Field {...f('ausgangsartikel')} label="Platte, aus der gesägt wird" required wide
                        hint={platte ? `${platte.bezeichnung} · Werkstoff, Sorte, Farbe und Dicke kommen von der Platte` : 'Werkstoff, Sorte, Farbe und Dicke kommen von der Platte'}>
                        <Auswahlliste id="mm-ausgangsartikel" className="tw-auswahl-mono" freitext value={form.ausgangsartikel} maxLength={40} aria-required="true" onChange={setze('ausgangsartikel')} keineTreffer="Keine Platte gefunden."
                          spalten={PLATTENSPALTEN} eintraege={platten.map((x) => ({ wert: x.nummer, text: x.nummer, zellen: [x.nummer, x.bezeichnung, x.masskurz], suche: x.werkstoffKurzname ?? undefined }))} {...fieldAria('mm-ausgangsartikel', feldfehler.ausgangsartikel, 'hint')} />
                      </Field>
                      {(['laenge', 'breite'] as const).map((m) => (
                        <Field key={m} {...f(m)} label={m === 'laenge' ? 'Länge L' : 'Breite B'} unit="mm" number required>
                          <input id={`mm-${m}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required="true" value={form[m]} onChange={setze(m)} {...fieldAria(`mm-${m}`, feldfehler[m])} />
                        </Field>
                      ))}
                      <Field {...f('endstaerke')} label="Endstärke" unit="mm" number hint={platte?.mass1 ? `Leer = Dicke der Platte (${zahlText(platte.mass1, 3)} mm); kleiner = beidseitig gehobelt` : 'Leer = Dicke der Platte; kleiner = beidseitig gehobelt'}>
                        <input id="mm-endstaerke" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.endstaerke} onChange={setze('endstaerke')} {...fieldAria('mm-endstaerke', feldfehler.endstaerke, 'hint')} />
                      </Field>
                    </div>
                  </Card>
              ) : zeigt('form') || zeigt('werkstoff') ? (
                <Card title={zeigt('form') ? 'Halbzeug' : 'Material'} id="card-mm-halbzeug">
                  <div className="tw-form-grid">
                    {zeigt('form') ? (
                      <Field {...f('form')} label="Form" required hint={formInfo?.formel}>
                        <Auswahlliste id="mm-form" value={form.form} aria-required="true" onChange={setze('form')} eintraege={stamm?.formen.filter((x) => !vorlagenregel || vorlagenregel.formen.includes(x.form)).map((x) => ({ wert: x.form, text: x.bezeichnung })) ?? []} {...fieldAria('mm-form', feldfehler.form, formInfo ? 'hint' : null)} />
                      </Field>
                    ) : null}
                    {zeigt('werkstoff') ? (
                      <Field {...f('werkstoff')} label="Werkstoff" required={pflicht('werkstoff') && a?.status !== 'Vorartikel'} hint={werkstoffHinweis}>
                        <Auswahlliste id="mm-werkstoff" className="tw-auswahl-mono" freitext value={form.werkstoff} maxLength={100} onChange={setze('werkstoff')} keineTreffer="Kein Werkstoff gefunden."
                          spalten={WERKSTOFFSPALTEN} eintraege={werkstoffe.filter((w) => !w.gesperrt).map((w) => ({ wert: w.nummer, text: w.nummer, zellen: [w.nummer, w.bezeichnung, w.art, `${zahlText(w.dichteGcm3)} g/cm³`], suche: w.kurzname ?? undefined }))} {...fieldAria('mm-werkstoff', feldfehler.werkstoff, 'hint')} />
                      </Field>
                    ) : null}
                    {zeigt('form') ? formInfo?.felder.map((m) => (
                      <Field key={m.feld} {...f(m.feld)} label={m.bezeichnung} unit="mm" number required={m.pflicht || pflicht(m.feld)}>
                        <input id={`mm-${m.feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required={m.pflicht || pflicht(m.feld) || undefined} value={form[m.feld]} onChange={setze(m.feld)} {...fieldAria(`mm-${m.feld}`, feldfehler[m.feld])} />
                      </Field>
                    )) : null}
                    {zeigt('oberflaeche') && form.form === 'Platte' ? (
                      <Field {...f('oberflaeche')} label="Oberfläche" hint="Pressblank ist ein eigener Artikel mit eigenem Preis">
                        <Auswahlliste id="mm-oberflaeche" value={form.oberflaeche || 'Gehobelt'} onChange={setze('oberflaeche')} eintraege={(vorlagen?.oberflaechen ?? []).map((x) => ({ wert: x, text: OBERFLAECHE[x] ?? x }))} {...fieldAria('mm-oberflaeche', feldfehler.oberflaeche, 'hint')} />
                      </Field>
                    ) : null}
                    {zeigt('dichteGcm3') ? (
                      <Field {...f('dichteGcm3')} label="Dichte am Artikel" unit="g/cm³" number hint={werkstoff ? `Leer = Werkstoff (${zahlText(werkstoff.dichteGcm3)} g/cm³)` : 'Leer = Dichte des Werkstoffs'}>
                        <input id="mm-dichteGcm3" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.dichteGcm3} onChange={setze('dichteGcm3')} {...fieldAria('mm-dichteGcm3', feldfehler.dichteGcm3, 'hint')} />
                      </Field>
                    ) : null}
                  </div>
                </Card>
              ) : null}

              <Card title="Grunddaten" id="card-mm-grund">
                <div className="tw-form-grid">
                  <Field {...f('bezeichnung')} label="Bezeichnung" required wide hint={!nurLesen && vorschlag && vorschlag !== form.bezeichnung ? `Vorschlag: ${vorschlag}` : null}>
                    <input id="mm-bezeichnung" className="tw-input" value={form.bezeichnung} maxLength={120} autoComplete="off" aria-required="true" onChange={setze('bezeichnung')} {...fieldAria('mm-bezeichnung', feldfehler.bezeichnung, vorschlag ? 'hint' : null)} />
                  </Field>
                  {!nurLesen && vorschlag && vorschlag !== form.bezeichnung ? (
                    <div className="tw-form-row">
                      <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setzeWert('bezeichnung', vorschlag)}>Vorschlag übernehmen</button>
                    </div>
                  ) : null}
                  {a ? (
                    <Field {...f('nummer')} label="Nummer" hint={a.altnummer ? `Vom System vergeben · früher ${a.altnummer}` : 'Vom System vergeben, nicht änderbar'}>
                      <input id="mm-nummer" className="tw-input tw-mono" value={a.nummer} readOnly {...fieldAria('mm-nummer', feldfehler.nummer, 'hint')} />
                    </Field>
                  ) : null}
                  {zeigt('rezyklat') ? (
                    <Field {...f('rezyklat')} label="Neuware / Rezyklat" hint={form.rezyklat === '' ? 'Sorte REIN = Neuware, jede andere Kunststoffsorte = Rezyklat' : null}>
                      <Auswahlliste id="mm-rezyklat" value={form.rezyklat} onChange={setze('rezyklat')} leer={a ? undefined : 'Nach Vorlage und Sorte'} eintraege={(stamm?.rezyklat ?? []).map((x) => ({ wert: x, text: x }))} {...fieldAria('mm-rezyklat', feldfehler.rezyklat, form.rezyklat === '' ? 'hint' : null)} />
                    </Field>
                  ) : null}
                  {zeigt('chargenpflichtig') ? (
                    <Field {...f('chargenpflichtig')} label="Chargenpflicht" hint={zuschnitt ? 'Standard: wie die Platte' : 'Standard: Rohstoff, Eigenhalbzeug und Kunststoff ja, Metall nein'}>
                      <Auswahlliste id="mm-chargenpflichtig" value={form.chargenpflicht} onChange={setze('chargenpflicht')} leer="Standard der Artikelart" eintraege={[{ wert: 'ja', text: 'Ja' }, { wert: 'nein', text: 'Nein' }]} {...fieldAria('mm-chargenpflichtig', feldfehler.chargenpflichtig, 'hint')} />
                    </Field>
                  ) : null}
                  {zeigt('farbe') ? (
                    <Field {...f('farbe')} label="Farbe" required={sortePflicht('farbe')}>
                      <input id="mm-farbe" className="tw-input" value={form.farbe} maxLength={40} autoComplete="off" aria-required={sortePflicht('farbe') || undefined} onChange={setze('farbe')} {...fieldAria('mm-farbe', feldfehler.farbe)} />
                    </Field>
                  ) : null}
                  {zeigt('sorte') ? (
                    <Field {...f('sorte')} label="Sorte" required={sortePflicht('sorte')}>
                      <input id="mm-sorte" className="tw-input" value={form.sorte} maxLength={40} autoComplete="off" aria-required={sortePflicht('sorte') || undefined} onChange={setze('sorte')} {...fieldAria('mm-sorte', feldfehler.sorte)} />
                    </Field>
                  ) : null}
                  {a && a.status === 'Freigegeben' ? (
                    <Field {...f('ersetztDurch')} label="Ersetzt durch" hint="Nummer des Nachfolgers, z. B. nach einem Wechsel der Artikelart">
                      <input id="mm-ersetztDurch" className="tw-input tw-mono" value={form.ersetztDurch} maxLength={40} autoComplete="off" onChange={setze('ersetztDurch')} {...fieldAria('mm-ersetztDurch', feldfehler.ersetztDurch, 'hint')} />
                    </Field>
                  ) : null}
                </div>
              </Card>

              {zeigt('zeichnungsnummer') || zeigt('kundenSachnummer') ? (
                <Card title="Zeichnung und Kunde" id="card-mm-zeichnung">
                  <div className="tw-form-grid">
                    {zeigt('zeichnungsnummer') ? (<>
                      {pflicht('zeichnungsnummer') ? null : (
                      <label className="tw-check tw-field-wide">
                        <input type="checkbox" checked={form.zeichnungsteil} onChange={(e) => setForm((x) => ({ ...x, zeichnungsteil: e.target.checked }))} />
                        Zeichnungsteil (Zeichnungsnummer und Index Pflicht)
                      </label>
                    )}
                    <Field {...f('zeichnungsnummer')} label="Zeichnungsnummer" required={form.zeichnungsteil} hint="Kunden- oder eigene Zeichnung">
                      <input id="mm-zeichnungsnummer" className="tw-input tw-mono" value={form.zeichnungsnummer} maxLength={40} autoComplete="off" aria-required={form.zeichnungsteil || undefined} onChange={setze('zeichnungsnummer')} {...fieldAria('mm-zeichnungsnummer', feldfehler.zeichnungsnummer, 'hint')} />
                    </Field>
                    {a && a.indizes.length > 0 ? (
                      <Field {...f('zeichnungsindex')} label="Aktueller Index" hint={a.zeichnungsindex ? 'Neue Indizes unten mit „Neuer Index“' : 'Noch keiner freigegeben, siehe Zeichnungsindizes'}>
                        <input id="mm-zeichnungsindex" className="tw-input tw-mono tw-input-short" value={form.zeichnungsindex} readOnly {...fieldAria('mm-zeichnungsindex', feldfehler.zeichnungsindex, 'hint')} />
                      </Field>
                    ) : (
                      <Field {...f('zeichnungsindex')} label="Erster Index" required={form.zeichnungsteil}
                        hint={darf('material.index.freigeben') ? 'z. B. A; wird beim Sichern freigegeben' : 'z. B. A; bleibt in Arbeit, bis ihn die Arbeitsvorbereitung freigibt'}>
                        <input id="mm-zeichnungsindex" className="tw-input tw-mono tw-input-short" value={form.zeichnungsindex} maxLength={10} autoComplete="off" aria-required={form.zeichnungsteil || undefined} onChange={setze('zeichnungsindex')} {...fieldAria('mm-zeichnungsindex', feldfehler.zeichnungsindex, 'hint')} />
                      </Field>
                    )}
                    </>) : null}
                    {zeigt('kunde') ? (
                      <Field {...f('kunde')} label="Kunde" hint="Je Kunde und Zeichnung gibt es einen Artikel">
                        <input id="mm-kunde" className="tw-input" value={form.kunde} maxLength={80} autoComplete="off" onChange={setze('kunde')} {...fieldAria('mm-kunde', feldfehler.kunde, 'hint')} />
                      </Field>
                    ) : null}
                    {zeigt('kundenSachnummer') ? (
                      <Field {...f('kundenSachnummer')} label="Kunden-Sachnummer" hint="Nummer des Teils beim Kunden">
                        <input id="mm-kundenSachnummer" className="tw-input tw-mono" value={form.kundenSachnummer} maxLength={40} autoComplete="off" onChange={setze('kundenSachnummer')} {...fieldAria('mm-kundenSachnummer', feldfehler.kundenSachnummer, 'hint')} />
                      </Field>
                    ) : null}
                  </div>
                </Card>
              ) : null}

              <Card title="Einheiten" id="card-mm-einheiten">
                <div className="tw-form-grid tw-card-section">
                  {einheitSelect('basiseinheit', 'Basiseinheit', true, 'Darin rechnen Bestand, Preis und Kalkulation')}
                  {lagergefuehrt ? einheitSelect('lagereinheit', 'Lagereinheit', true) : null}
                  {zeigt('einkaufseinheit') ? einheitSelect('einkaufseinheit', 'Einkaufseinheit', false) : null}
                  {einheitSelect('verkaufseinheit', 'Verkaufseinheit', false)}
                  {zeigt('stueckgewichtKg') && ['STK', 'KG'].includes(form.basiseinheit) ? (
                    <Field {...f('stueckgewichtKg')} label="Stückgewicht" unit="kg" number hint="Fertiggewicht; ergibt die Umrechnung Stk ↔ kg">
                      <input id="mm-stueckgewichtKg" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.stueckgewichtKg} onChange={setze('stueckgewichtKg')} {...fieldAria('mm-stueckgewichtKg', feldfehler.stueckgewichtKg, 'hint')} />
                    </Field>
                  ) : null}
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
              </>) : null}
            </fieldset>
          </form>
          {a?.zeichnungsteil || (a && a.indizes.length > 0) ? (
            <Indizes artikel={a} schreiben={darfAendern && !nurAnzeigen} freigeben={darf('material.index.freigeben') && !nurAnzeigen}
              onArtikel={(x, t) => {
                setA(x)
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
              onFehler={(e) => setMeldung({ tone: 'negative', title: 'Nicht freigegeben.', text: text(e), neuLaden: e instanceof ApiError && e.status === 409 })} />
          ) : null}
          <Card title="Umrechnungstabelle" id="card-mm-umrechnung">
            <table className="tw-table" aria-labelledby="card-mm-umrechnung">
              <thead>
                <tr>
                  <th scope="col">Einheit</th>
                  <th scope="col" className="tw-end">1 Einheit in {basisAnzeige}</th>
                  <th scope="col" className="tw-end">1 {basisAnzeige} in Einheit</th>
                  <th scope="col">Herkunft</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td>{basisAnzeige} <span className="tw-muted">· Basis</span></td>
                  <td className="tw-end">1</td>
                  <td className="tw-end">1</td>
                  <td>–</td>
                </tr>
                {tabelle.map((z) => (
                  <tr key={z.einheit}>
                    <td>
                      {z.anzeige}
                      {rollen(form, z.einheit) ? <span className="tw-muted"> · {rollen(form, z.einheit)}</span> : null}
                      {z.rechenweg ? <span className="tw-caption tw-rechenweg">{z.rechenweg}</span> : null}
                    </td>
                    <td className="tw-end">{mengeText(z.einsInBasis, 6)}</td>
                    <td className="tw-end">{mengeText(z.basisInEinheit, 6)}</td>
                    <td>{z.herkunft === 'Berechnet' ? <StatusBadge tone="information">berechnet</StatusBadge> : <StatusBadge tone="neutral">von Hand</StatusBadge>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {vorschauFehler.length ? (
              <ul className="tw-caption tw-card-note tw-punkte-note" aria-live="polite">
                {vorschauFehler.map((t) => <li key={t}>{t}</li>)}
              </ul>
            ) : (
              <p className="tw-caption tw-card-note">{nurLesen ? 'Gesicherter Stand.' : 'Rechnet der Server bei jeder Eingabe neu; gesichert wird erst mit „Sichern“.'} Gerechnet wird exakt mit Brüchen über die Basiseinheit.</p>
            )}
          </Card>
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
function Indizes({ artikel, schreiben, freigeben, onArtikel, onFehler }: {
  artikel: Artikel
  schreiben: boolean
  freigeben: boolean
  onArtikel: (a: Artikel, titel: string) => void
  onFehler: (text: string) => void
}) {
  const [neu, setNeu] = useState({ index: '', gueltigAb: '', grund: '', notiz: '' })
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
      } else onFehler(text(e))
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
      <p className="tw-caption tw-card-note">Freigegebene Indizes sind fertig- und bestellbar, auch ältere. Der aktuelle ist der Vorschlag für neue Kalkulationen und Aufträge; diese merken sich später Artikel und Index.</p>
      {schreiben && artikel.zeichnungsteil ? (
        <form className="tw-form-grid tw-card-section tw-card-section-end" aria-label="Neuer Index" onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
          <Field id="ix-index" label="Neuer Index" required error={fehler.index}>
            <input id="ix-index" className="tw-input tw-mono tw-input-short" value={neu.index} maxLength={10} autoComplete="off" aria-required="true" onChange={(e) => setNeu({ ...neu, index: e.target.value })} {...fieldAria('ix-index', fehler.index)} />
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
      setFehler('Menge und Preis als Zahl eingeben, z. B. 2 oder 3,20.')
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
      setFehler(text(e))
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
