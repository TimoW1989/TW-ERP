import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Pressformen } from '../components/Pressformen'
import { ArbeitsplatzStatus, StatusBadge } from '../components/StatusBadge'
import {
  ApiError,
  createArbeitsplatz,
  findArbeitsplatz,
  getArbeitsplatzAenderungen,
  getGruppen,
  getKapazitaet,
  getSchichtmodelle,
  getTechnologien,
  updateArbeitsplatz,
  type Arbeitsplatz,
  type Arbeitsplatzgruppe,
  type Kapazitaet,
  type Schichtmodell,
  type Technologie,
  fehlertext,
} from '../lib/api'
import {
  formularAus,
  formularAusVorlage,
  formularZuEingabe,
  gesamtsatz,
  leeresFormular,
  arbeitsraumfelder,
  saegefelder,
  vorgabefelder,
  type ArbeitsplatzFormular,
  type Feldfehler,
} from '../lib/arbeitsplatzFormular'
import {
  ENERGIEARTEN,
  energiezeilenAus,
  energiezeilenZuEingabe,
  euroText,
  getArbeitsplatzEnergie,
  leereEnergiezeile,
  type ArbeitsplatzEnergie,
  type EnergiebedarfZeile,
} from '../lib/betriebsmittel'
import { describeSchichtmodell, formatDate, formatHours, formatRange, formatTag, isoDate, wochenAb } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { useDarf } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitHaupttechnologie, mitWeiterer, SONSTIGE, technologieName } from '../lib/technologie'
import { mitFehlerfokus } from '../lib/fokus'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }


/**
 * Arbeitsplatz ändern (CR02) bzw. anlegen: Objektkopf mit Kennzahlen, Formular, Kapazitätsvorschau
 * der nächsten vier Wochen. Strg+S sichert, F3 führt zur Liste zurück.
 */

/** Arbeitsraum (Karte „Arbeitsraum“, nur Fräsen und Bohren). */
const arbeitsraumFelder: { feld: (typeof arbeitsraumfelder)[number]; label: string; unit: string; hint?: string }[] = [
  { feld: 'vorschubMaxMmMin', label: 'Größter Vorschub', unit: 'mm/min', hint: 'Begrenzt den Vorschub in der Detailkalkulation; leer = keine Grenze' },
  { feld: 'verfahrwegXMm', label: 'Verfahrweg X', unit: 'mm', hint: 'Hinweis, wenn das Rohteil nicht hineinpasst' },
  { feld: 'verfahrwegYMm', label: 'Verfahrweg Y', unit: 'mm' },
  { feld: 'verfahrwegZMm', label: 'Verfahrweg Z', unit: 'mm' },
  { feld: 'vakuumLaengeMm', label: 'Vakuumplatte Länge', unit: 'mm', hint: 'Nutzbare Fläche; leer = keine Prüfung' },
  { feld: 'vakuumBreiteMm', label: 'Vakuumplatte Breite', unit: 'mm' },
]

/** Grenzen der Plattensäge (Karte „Plattensäge“, nur Technologie Sägen); der Verschnittplan hält sie ein. */
const saegeFelder: { feld: (typeof saegefelder)[number]; label: string; unit?: string; hint?: string }[] = [
  { feld: 'saegeSchnittlaengeMm', label: 'Längster Schnitt', unit: 'mm', hint: 'Leere Felder prüft der Verschnittplan nicht' },
  { feld: 'saegeSchnitthoeheMm', label: 'Dickste Platte', unit: 'mm' },
  { feld: 'saegeAnschlagMm', label: 'Größtes Anschlagmaß', unit: 'mm' },
  { feld: 'saegeTeilMinMm', label: 'Schmalstes Teil', unit: 'mm' },
  { feld: 'saegeKlemmrandMm', label: 'Klemmrand', unit: 'mm', hint: 'Platz für den Spanner bei jedem Schnitt; leer = Vorgabe aus OMB2' },
  { feld: 'saegePlattenmasseKg', label: 'Schwerste Platte', unit: 'kg' },
  { feld: 'saegeSchnittstufen', label: 'Schnittstufen', hint: '3 = längs, quer, Nachschnitt; leer = 3' },
]

/** Angaben der Plattenpresse (Karte „Presse“, nur Technologie Plattenpressen); das Format steht an der Pressform. */
const PRESSFELDER = [
  { feld: 'pressEtagen', label: 'Etagen', unit: undefined, hint: 'Platten je Presszyklus' },
  { feld: 'pressDickeVonMm', label: 'Rohdicke von', unit: 'mm', hint: 'dünnste Platte vor dem Hobeln' },
  { feld: 'pressDickeBisMm', label: 'Rohdicke bis', unit: 'mm', hint: 'dickste Platte, dieser Wert geht noch' },
] as const satisfies readonly { feld: keyof ArbeitsplatzFormular; label: string; unit?: string; hint: string }[]

/** Vorgaben für die Detailkalkulation (Karte „Vorgaben“); Standardwerte wie im Rechner. */
const vorgabeFelder: { feld: (typeof vorgabefelder)[number]; label: string; unit?: string; hint: string }[] = [
  { feld: 'verteilzeitProzent', label: 'Verteilzeitzuschlag zv', unit: '%', hint: 'auf th + tn; leer = 10 %' },
  { feld: 'grundruestzeitMin', label: 'Grundrüsten je Los', unit: 'min', hint: 'Programm, Spannmittel, Erstteil; leer = 30 min' },
  { feld: 'ruestzeitJeWerkzeugMin', label: 'Rüsten je Werkzeug', unit: 'min', hint: 'je verschiedenem Werkzeug; leer = 5 min' },
  { feld: 'werkstueckwechselS', label: 'Werkstückwechsel je Stück', unit: 's', hint: 'Spannen und Entnehmen; leer = im Detail eintragen' },
  { feld: 'nebenzeitJeSchnittS', label: 'Zeit je Schnitt', unit: 's', hint: 'Zustellen, Abheben, Eilgang; leer = 2 s' },
  { feld: 'kalibrierfaktor', label: 'Kalibrierfaktor th', hint: 'th · Faktor (Ist/Soll aus der Nachkalkulation); leer = 1,0' },
]

export function ArbeitsplatzPage({ nummer, vorlage, onOpen }: { nummer: string | null; vorlage?: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  // Ohne saetze.sehen fehlen Kostenstelle und Sätze; ohne Schreibrecht ist das Formular nur lesbar.
  const saetze = darf('ressourcen.saetze.sehen')
  const nurLesen = !darf(nummer !== null ? 'ressourcen.arbeitsplatz.aendern' : 'ressourcen.arbeitsplatz.anlegen')
  const darfAnlegen = darf('ressourcen.arbeitsplatz.anlegen')
  // Die Listen braucht nur, wer auswählt. Ohne das Recht darauf genügen die Namen, die am Arbeitsplatz stehen.
  const stammdaten = darf('ressourcen.stammdaten.sehen')
  const [ap, setAp] = useState<Arbeitsplatz | null>(null)
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<ArbeitsplatzFormular>(() => leeresFormular())
  const [feldfehler, setFeldfehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [gruppenliste, setGruppen] = useState<Arbeitsplatzgruppe[]>([])
  const [modellliste, setModelle] = useState<Schichtmodell[]>([])
  const [technologien, setTechnologien] = useState<Technologie[]>([])
  const [kapazitaet, setKapazitaet] = useState<{ schluessel: string; daten: Kapazitaet } | null>(null)
  const { form: energie, setForm: setEnergie, laden: ladeEnergie, geaendert: energieGeaendert } = useFormular<EnergiebedarfZeile[]>(() => [])
  useUngesichert((geaendert || energieGeaendert) && !nurLesen)
  const [energiefehler, setEnergiefehler] = useState<Record<string, string>>({})
  const [energiekosten, setEnergiekosten] = useState<{ schluessel: string; daten: ArbeitsplatzEnergie } | null>(null)
  const [sichert, setSichert] = useState(false)
  const [nichtGefunden, setNichtGefunden] = useState(false)
  /** Nummer des angezeigten gesicherten Arbeitsplatzes; null erzwingt das (Neu-)Laden. */
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  // Wechsel der Adresse (Muster „Zustand beim Rendern anpassen“ statt setState im Effect).
  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setNichtGefunden(false)
    if (nummer === null && vorlage === undefined) {
      setAp(null)
      setGeladen(null)
      laden(leeresFormular(form.schichtmodellId))
      ladeEnergie([])
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([stammdaten ? getGruppen(ctrl.signal) : [], stammdaten ? getSchichtmodelle(ctrl.signal) : [], getTechnologien(ctrl.signal)]).then(
      ([g, m, t]) => {
        setGruppen(g)
        setTechnologien(t)
        setModelle(m)
        vorbelegen((f) => (f.schichtmodellId || !m[0] ? f : { ...f, schichtmodellId: m[0].id }))
      },
      (e: unknown) => {
        if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Stammdaten nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [stammdaten, vorbelegen])

  // Arbeitsplatz laden (Ändern) bzw. Vorlage übernehmen (Anlegen). Nach dem Anlegen wechselt nur die Adresse.
  useEffect(() => {
    const ziel = nummer ?? vorlage
    if (ziel === undefined || (nummer !== null && nummer === geladen)) return
    const ctrl = new AbortController()
    findArbeitsplatz(ziel, ctrl.signal).then(
      (a) => {
        setLaedt(false)
        if (!a) {
          setNichtGefunden(true)
          setMeldung({ tone: 'negative', title: `Arbeitsplatz ${ziel} gibt es nicht.`, text: 'Nummer prüfen oder den Arbeitsplatz anlegen.' })
          return
        }
        if (nummer !== null) {
          setGeladen(a.nummer)
          setAp(a)
          laden(formularAus(a))
        } else {
          setAp(null)
          laden(formularAusVorlage(a))
          setMeldung({ tone: 'information', title: `Vorlage ${a.nummer}.`, text: 'Werte sind übernommen; neue Nummer und Bezeichnung eintragen.' })
        }
        ladeEnergie(energiezeilenAus(a.energiebedarf ?? undefined))
        setEnergiefehler({})
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Arbeitsplatz nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen, laden, ladeEnergie])

  // Kapazitätsvorschau des gesicherten Stands: vier Wochen ab Montag der laufenden Woche.
  const schluessel = ap ? `${ap.id}/${ap.version}` : null
  useEffect(() => {
    if (!schluessel) return
    const ctrl = new AbortController()
    const { von, bis } = wochenAb(new Date(), 4)
    getKapazitaet(schluessel.split('/')[0] ?? '', von, bis, ctrl.signal).then((daten) => setKapazitaet({ schluessel, daten }), (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Kapazität nicht berechnet.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [schluessel])
  const vorschau = kapazitaet && kapazitaet.schluessel === schluessel ? kapazitaet.daten : null

  // Energiekosten des gesicherten Stands zum heutigen Tag (nur mit saetze.sehen: Preise und Rechenweg).
  useEffect(() => {
    if (!schluessel || !saetze) return
    const ctrl = new AbortController()
    getArbeitsplatzEnergie(schluessel.split('/')[0] ?? '', isoDate(new Date()), ctrl.signal).then((daten) => setEnergiekosten({ schluessel, daten }), () => setEnergiekosten(null))
    return () => ctrl.abort()
  }, [schluessel, saetze])
  const kosten = energiekosten && energiekosten.schluessel === schluessel ? energiekosten.daten : null

  const neuLaden = () => {
    setMeldung(null)
    setLaedt(true)
    setGeladen(null)
  }

  const sichern = useCallback(
    async (gesperrt: boolean, erfolg: string) => {
      if (sichert || nurLesen) return
      const { eingabe, fehler } = formularZuEingabe(form, gesperrt, ap?.version ?? 0)
      const { bedarf, fehler: efehler } = energiezeilenZuEingabe(energie)
      if (Object.keys(fehler).length > 0 || Object.keys(efehler).length > 0) {
        mitFehlerfokus(() => { setFeldfehler(fehler); setEnergiefehler(efehler) })
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: [...Object.values(fehler), ...Object.values(efehler)].join(' ') })
        return
      }
      setSichert(true)
      try {
        const mitEnergie = { ...eingabe, energiebedarf: bedarf }
        const neu = ap ? await updateArbeitsplatz(ap.id, mitEnergie) : await createArbeitsplatz(mitEnergie)
        setGeladen(neu.nummer)
        setAp(neu)
        laden(formularAus(neu))
        ladeEnergie(energiezeilenAus(neu.energiebedarf ?? undefined))
        setEnergiefehler({})
        setFeldfehler({})
        setMeldung({ tone: 'positive', title: `Arbeitsplatz ${neu.nummer} ${ap ? erfolg : 'angelegt'}.`, text: `Kapazität ${formatHours(neu.kapazitaetStundenJeWoche)} h je Woche.` })
        if (!ap) onOpen({ page: 'arbeitsplatz', nummer: neu.nummer }, true)
      } catch (e) {
        if (e instanceof ApiError && e.status === 409) {
          setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
        } else if (e instanceof ApiError && e.status === 400) {
          mitFehlerfokus(() => { setFeldfehler(e.fields as Feldfehler); setEnergiefehler(Object.fromEntries(Object.entries(e.fields).filter(([k]) => k.startsWith('energiebedarf')))) })
          setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
        } else {
          setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
        }
      } finally {
        setSichert(false)
      }
    },
    [ap, energie, form, laden, ladeEnergie, nurLesen, onOpen, sichert],
  )

  // Tastatur: Strg+S sichert, F3 zurück zur Liste.
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern(ap?.gesperrt ?? false, 'gesichert')
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'arbeitsplaetze' })
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof ArbeitsplatzFormular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }

  const setzeEnergie = (i: number, feld: keyof EnergiebedarfZeile) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setEnergie((z) => z.map((r, j) => (j === i ? { ...r, [feld]: wert } : r)))
    const key = `energiebedarf[${i}].${feld}`
    if (energiefehler[key]) setEnergiefehler((ff) => Object.fromEntries(Object.entries(ff).filter(([k]) => k !== key)))
  }
  const energieMeldungen = Object.values(energiefehler)

  const neu = nummer === null
  const apId = ap?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getArbeitsplatzAenderungen(apId ?? '', signal), [apId])
  const satz = gesamtsatz(form)
  const gruppen = useMemo(() => (stammdaten || !ap ? gruppenliste : [{ id: ap.gruppeId, nummer: ap.gruppeNummer, bezeichnung: ap.gruppeBezeichnung, technologie: ap.technologienAusGruppe ? (ap.technologien[0] ?? null) : null }]), [stammdaten, ap, gruppenliste])
  const modelle = useMemo(() => (stammdaten || !ap ? modellliste : [{ id: ap.schichtmodellId, name: ap.schichtmodellName, schichten: null }]), [stammdaten, ap, modellliste])
  const gruppentechnologie = gruppen.find((g) => g.id === form.gruppeId)?.technologie ?? null
  const haupttechnologie = form.technologien[0] ?? ''
  const wirksam = form.technologien.length > 0 ? form.technologien : gruppentechnologie ? [gruppentechnologie] : []
  const setzeTechnologien = (technologien: string[]) => {
    setForm((x) => ({ ...x, technologien }))
    setFeldfehler((ff) => ({ ...ff, technologien: undefined }))
  }
  const modell = modelle.find((m) => m.id === form.schichtmodellId)
  /** Gruppe und Schichtmodell stehen im Änderungsprotokoll als Id. */
  const protokollnamen = useMemo(() => ({ ids: Object.fromEntries([...gruppen.map((g) => [g.id, `${g.nummer} · ${g.bezeichnung}`]), ...modelle.map((m) => [m.id, m.name])]) }), [gruppen, modelle])
  const titel = neu ? 'Arbeitsplatz anlegen' : ap ? `${ap.nummer} ${ap.bezeichnung}` : `Arbeitsplatz ${nummer}`
  const f = (feld: keyof ArbeitsplatzFormular) => ({ id: `ap-${feld}`, error: feldfehler[feld] })

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {ap ? <ArbeitsplatzStatus gesperrt={ap.gesperrt} /> : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Arbeitsplatz anlegen' : nurLesen ? 'Arbeitsplatz anzeigen' : 'Arbeitsplatz ändern'} <span className="tw-mono">{neu ? 'CR01' : 'CR02'}</span>
            {ap ? ` · Gruppe ${ap.gruppeBezeichnung} · Version ${ap.version} · geändert ${formatTag(ap.geaendertAm)}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || nichtGefunden || laedt} onClick={() => void sichern(ap?.gesperrt ?? false, 'gesichert')}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {ap && !nurLesen ? (
              <button type="button" className={`tw-btn ${ap.gesperrt ? 'tw-btn-positive' : 'tw-btn-negative'}`} disabled={sichert} onClick={() => void sichern(!ap.gesperrt, ap.gesperrt ? 'freigegeben' : 'gesperrt')}>
                {ap.gesperrt ? 'Freigeben' : 'Sperren'}
              </button>
            ) : null}
            {ap && darfAnlegen ? (
              <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'arbeitsplatz-anlegen', vorlage: ap.nummer })}>
                Als Vorlage kopieren
              </button>
            ) : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>
              Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span>
            </button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          {saetze ? <Figure label="Stundensatz" value={satz === null ? '–' : formatNumber(satz)} unit={satz === null ? undefined : '€/h'} emphasized /> : null}
          <Figure label="Kapazität je Woche" value={ap ? formatHours(ap.kapazitaetStundenJeWoche) : '–'} unit={ap ? 'h' : undefined} />
          <Figure label="Plätze" value={ap ? formatNumber(ap.plaetze, 0) : '–'} />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? (
                <button type="button" className="tw-btn" onClick={neuLaden}>
                  Neu laden
                </button>
              ) : undefined}
            >
              {meldung.text}
            </MessageStrip>
          ) : null}
          {ap?.gesperrt ? (
            <MessageStrip tone="warning" title="Gesperrt.">Der Arbeitsplatz wird nicht eingeplant und zählt nicht zur Summe der Kapazität. Mit „Freigeben“ wieder nutzbar machen.</MessageStrip>
          ) : null}

          {nurLesen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}
          <form className="tw-form" aria-label="Arbeitsplatz" onSubmit={(e) => { e.preventDefault(); void sichern(ap?.gesperrt ?? false, 'gesichert') }}>
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>
            <Card title="Grunddaten" id="card-grund">
              <div className="tw-form-grid">
                <Field {...f('nummer')} label="Nummer" required hint={neu ? 'Bis 20 Zeichen, z. B. 3202. Später nicht mehr änderbar.' : 'Nicht änderbar.'}>
                  <input id="ap-nummer" className="tw-input tw-mono" value={form.nummer} readOnly={!neu} aria-required="true" autoComplete="off" maxLength={20} onChange={setze('nummer')} {...fieldAria('ap-nummer', feldfehler.nummer, 'hint')} />
                </Field>
                <Field {...f('bezeichnung')} label="Bezeichnung" required wide>
                  <input id="ap-bezeichnung" className="tw-input" value={form.bezeichnung} aria-required="true" autoComplete="off" maxLength={200} onChange={setze('bezeichnung')} {...fieldAria('ap-bezeichnung', feldfehler.bezeichnung)} />
                </Field>
                <Field {...f('gruppeId')} label="Arbeitsplatzgruppe" required>
                  <Auswahlliste id="ap-gruppeId" value={form.gruppeId} aria-required="true" onChange={setze('gruppeId')} placeholder="Gruppe wählen …" eintraege={gruppen.map((g) => ({ wert: g.id, text: `${g.nummer} · ${g.bezeichnung}` }))} {...fieldAria('ap-gruppeId', feldfehler.gruppeId)} />
                </Field>
                {saetze ? (
                  <Field {...f('kostenstelle')} label="Kostenstelle">
                    <input id="ap-kostenstelle" className="tw-input tw-mono" value={form.kostenstelle} autoComplete="off" maxLength={10} onChange={setze('kostenstelle')} {...fieldAria('ap-kostenstelle', feldfehler.kostenstelle)} />
                  </Field>
                ) : null}
              </div>
            </Card>

            <Card title="Technologie" id="card-technologie">
              <div className="tw-form-grid">
                <Field {...f('technologien')} label="Haupttechnologie" hint={haupttechnologie ? 'Bestimmt Angaben und Elemente der Detailkalkulation.' : gruppentechnologie ? 'Aus der Arbeitsplatzgruppe; eigene Auswahl geht vor.' : 'Technologie fehlt: Die Detailkalkulation fragt jedes Mal danach.'}>
                  <Auswahlliste id="ap-technologien" value={haupttechnologie} onChange={(e) => setzeTechnologien(mitHaupttechnologie(form.technologien, e.target.value))}
                    leer={gruppentechnologie ? `${technologieName(gruppentechnologie, technologien)} (Vorgabe der Gruppe)` : 'keine'}
                    eintraege={technologien.map((t) => ({ wert: t.kennung, text: t.bezeichnung }))} {...fieldAria('ap-technologien', feldfehler.technologien, 'hint')} />
                </Field>
                {haupttechnologie && haupttechnologie !== SONSTIGE ? (
                  <div className="tw-field tw-field-wide" role="group" aria-labelledby="ap-weitere">
                    <span id="ap-weitere" className="tw-label">Weitere Technologien</span>
                    <div className="tw-checks">
                      {technologien.filter((t) => t.kennung !== haupttechnologie && t.kennung !== SONSTIGE).map((t) => (
                        <label key={t.kennung} className="tw-check">
                          <input type="checkbox" checked={form.technologien.includes(t.kennung)} onChange={(e) => setzeTechnologien(mitWeiterer(form.technologien, t.kennung, e.target.checked, technologien))} />
                          {t.bezeichnung}
                        </label>
                      ))}
                    </div>
                  </div>
                ) : null}
              </div>
            </Card>

            {saetze ? <Card title="Stundensätze" id="card-saetze">
              <div className="tw-form-grid">
                <Field {...f('maschinenstundensatzEuro')} label="Maschinenstundensatz" unit="€/h" number required>
                  <input id="ap-maschinenstundensatzEuro" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.maschinenstundensatzEuro} onChange={setze('maschinenstundensatzEuro')} {...fieldAria('ap-maschinenstundensatzEuro', feldfehler.maschinenstundensatzEuro)} />
                </Field>
                <Field {...f('lohnstundensatzEuro')} label="Lohnstundensatz" unit="€/h" number required>
                  <input id="ap-lohnstundensatzEuro" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.lohnstundensatzEuro} onChange={setze('lohnstundensatzEuro')} {...fieldAria('ap-lohnstundensatzEuro', feldfehler.lohnstundensatzEuro)} />
                </Field>
                <Field id="ap-gesamtsatz" label="Stundensatz gesamt" unit="€/h" number hint="Maschine + Lohn, für die Kalkulation">
                  <input id="ap-gesamtsatz" className="tw-input tw-input-end" readOnly tabIndex={-1} value={satz === null ? '' : formatNumber(satz)} {...fieldAria('ap-gesamtsatz', null, 'hint')} />
                </Field>
              </div>
            </Card> : null}

            <Card title="Kapazität" id="card-kap">
              <div className="tw-form-grid">
                <Field {...f('plaetze')} label="Plätze" unit="Stk" number required hint="Gleichartige Plätze, die parallel arbeiten">
                  <input id="ap-plaetze" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" value={form.plaetze} onChange={setze('plaetze')} {...fieldAria('ap-plaetze', feldfehler.plaetze, 'hint')} />
                </Field>
                <Field {...f('nutzungsgradProzent')} label="Nutzungsgrad" unit="%" number required hint="Produktiver Anteil der Schichtzeit, 1 bis 100">
                  <input id="ap-nutzungsgradProzent" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.nutzungsgradProzent} onChange={setze('nutzungsgradProzent')} {...fieldAria('ap-nutzungsgradProzent', feldfehler.nutzungsgradProzent, 'hint')} />
                </Field>
                <Field {...f('schichtmodellId')} label="Schichtmodell" required wide hint={modell?.schichten ? describeSchichtmodell(modell) : null}>
                  <Auswahlliste id="ap-schichtmodellId" value={form.schichtmodellId} aria-required="true" onChange={setze('schichtmodellId')} placeholder="Schichtmodell wählen …"
                    eintraege={modelle.map((m) => ({ wert: m.id, text: m.name }))} {...fieldAria('ap-schichtmodellId', feldfehler.schichtmodellId, modell?.schichten ? 'hint' : null)} />
                </Field>
              </div>
              {stammdaten ? (
                <p className="tw-caption tw-card-note">
                  Fehlt eine Gruppe oder ein Schichtmodell? <a className="tw-link" href={hrefFor({ page: 'schichtmodelle' })}>Gruppen und Schichtmodelle pflegen (OP4A)</a>
                </p>
              ) : null}
            </Card>

            <Card title="Maschinendaten" id="card-maschine">
              <div className="tw-form-grid">
                <Field {...f('drehzahlMax')} label="Höchstdrehzahl n max" unit="1/min" number hint="Begrenzt die Drehzahl in der Detailkalkulation; leer = keine Grenze">
                  <input id="ap-drehzahlMax" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" value={form.drehzahlMax} onChange={setze('drehzahlMax')} {...fieldAria('ap-drehzahlMax', feldfehler.drehzahlMax, 'hint')} />
                </Field>
                <Field {...f('antriebsleistungKw')} label="Antriebsleistung" unit="kW" number hint="Warnung, wenn die Schnittleistung darüber liegt">
                  <input id="ap-antriebsleistungKw" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.antriebsleistungKw} onChange={setze('antriebsleistungKw')} {...fieldAria('ap-antriebsleistungKw', feldfehler.antriebsleistungKw, 'hint')} />
                </Field>
                <Field {...f('werkzeugwechselS')} label="Werkzeugwechselzeit" unit="s" number hint="Span zu Span; leer = 5 s Vorgabe">
                  <input id="ap-werkzeugwechselS" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.werkzeugwechselS} onChange={setze('werkzeugwechselS')} {...fieldAria('ap-werkzeugwechselS', feldfehler.werkzeugwechselS, 'hint')} />
                </Field>
              </div>
            </Card>

            {/* Nur für Maschinen, deren Detailkalkulation den Arbeitsraum prüft. */}
            {wirksam.some((k) => k === 'fraesen' || k === 'bohren') ? <Card title="Arbeitsraum" id="card-arbeitsraum">
              <div className="tw-form-grid">
                {arbeitsraumFelder.map(({ feld, label, unit, hint }) => (
                  <Field key={feld} {...f(feld)} label={label} unit={unit} number hint={hint}>
                    <input id={`ap-${feld}`} className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" value={form[feld]} onChange={setze(feld)} {...fieldAria(`ap-${feld}`, feldfehler[feld], hint)} />
                  </Field>
                ))}
              </div>
            </Card> : null}

            {wirksam.includes('saegen') ? <Card title="Plattensäge" id="card-saege">
              <div className="tw-form-grid">
                {saegeFelder.map(({ feld, label, unit, hint }) => (
                  <Field key={feld} {...f(feld)} label={label} unit={unit} number hint={hint}>
                    <input id={`ap-${feld}`} className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" value={form[feld]} onChange={setze(feld)} {...fieldAria(`ap-${feld}`, feldfehler[feld], hint)} />
                  </Field>
                ))}
              </div>
            </Card> : null}
            {wirksam.includes('hobeln') ? <Card title="Hobeln" id="card-hobeln">
              <div className="tw-form-grid">
                <Field {...f('hobelSpanMm')} label="Größter Span je Durchgang" unit="mm" number hint="Leer = 1,0 mm (Schätzwert)">
                  <input id="ap-hobelSpanMm" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.hobelSpanMm} onChange={setze('hobelSpanMm')} {...fieldAria('ap-hobelSpanMm', feldfehler.hobelSpanMm, 'hint')} />
                </Field>
              </div>
            </Card> : null}
            {wirksam.includes('plattenpressen') ? <Card title="Presse" id="card-presse">
              <div className="tw-form-grid">
                {PRESSFELDER.map(({ feld, label, unit, hint }) => (
                  <Field key={feld} {...f(feld)} label={label} unit={unit} number hint={hint}>
                    <input id={`ap-${feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form[feld]} onChange={setze(feld)} {...fieldAria(`ap-${feld}`, feldfehler[feld], hint)} />
                  </Field>
                ))}
              </div>
              {ap === null ? <p className="tw-caption">Nach dem Sichern der Presse ihre Pressformen zuordnen (CF01).</p> : darf('ressourcen.betriebsmittel.sehen') ? <Pressformen presse={ap.nummer} anlegen={darf('ressourcen.betriebsmittel.anlegen')} /> : null}
              <p className="tw-caption">Zeiten je Werkstoff und Dicke: <a className="tw-link" href={hrefFor({ page: 'presszeiten' })}>Presszeiten (OP4P)</a></p>
            </Card> : null}

            <Card title="Energiebedarf" id="card-energie"
              actions={nurLesen || energie.length >= ENERGIEARTEN.length ? undefined : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setEnergie((z) => [...z, leereEnergiezeile(z)])}>Energieart hinzufügen</button>}>
              {energie.length > 0 ? (
                <table className="tw-table tw-table-form" aria-labelledby="card-energie">
                  <thead>
                    <tr>
                      <th scope="col">Energieart</th>
                      <th scope="col">Einheit</th>
                      <th scope="col" className="tw-end">Anschluss</th>
                      <th scope="col" className="tw-end">Betrieb</th>
                      <th scope="col" className="tw-end">Bereitschaft</th>
                      {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>}
                    </tr>
                  </thead>
                  <tbody>
                    {energie.map((z, i) => {
                      const fehlt = (feld: string) => (energiefehler[`energiebedarf[${i}].${feld}`] ? true : undefined)
                      return (
                        <tr key={i}>
                          <td>
                            <Auswahlliste zelle aria-label={`Zeile ${i + 1} Energieart`} aria-invalid={fehlt('energieart')} value={z.energieart} onChange={setzeEnergie(i, 'energieart')} eintraege={ENERGIEARTEN.map((a) => ({ wert: a, text: a }))} />
                          </td>
                          <td>
                            <Auswahlliste zelle aria-label={`Zeile ${i + 1} Einheit`} aria-invalid={fehlt('einheit')} value={z.einheit} onChange={setzeEnergie(i, 'einheit')} eintraege={[{ wert: 'KW', text: 'kW' }, { wert: 'W', text: 'W' }]} />
                          </td>
                          {(['anschlussleistung', 'leistungBetrieb', 'leistungBereitschaft'] as const).map((feld) => (
                            <td key={feld}>
                              <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-invalid={fehlt(feld)}
                                aria-label={`Zeile ${i + 1} ${feld === 'anschlussleistung' ? 'Anschlussleistung' : feld === 'leistungBetrieb' ? 'Leistung in Betrieb' : 'Leistung in Bereitschaft'}`}
                                value={z[feld]} onChange={setzeEnergie(i, feld)} />
                            </td>
                          ))}
                          {nurLesen ? null : (
                            <td className="tw-end">
                              <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${i + 1} ${z.energieart} entfernen`} onClick={() => setEnergie((r) => r.filter((_, j) => j !== i))}>Entfernen</button>
                            </td>
                          )}
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              ) : <p className="tw-muted">Kein Energiebedarf gepflegt.</p>}
              {energieMeldungen.length > 0 ? <p className="tw-msg tw-card-note" role="alert">{energieMeldungen.join(' ')}</p> : null}
              <div className="tw-card-note">
                <label className="tw-check">
                  <input type="checkbox" checked={form.energieGetrennt} onChange={(e) => { const angehakt = e.target.checked; setForm((x) => ({ ...x, energieGetrennt: angehakt })) }} />
                  Energie in der Kalkulation getrennt rechnen
                </label>
                <p className="tw-caption">{form.energieGetrennt ? 'Neue Kalkulationen rechnen Betrieb und Bereitschaft zum Energiepreis am Anlagedatum; der Maschinenstundensatz enthält dann keine Energie.' : 'Aus: Die Energie steckt im Maschinenstundensatz.'}</p>
              </div>
              <p className="tw-caption tw-card-note">
                Mittlere Leistung in Betrieb (leer = Anschlussleistung) und in Bereitschaft (leer = 0). Preise je Energieart in <a className="tw-link" href={hrefFor({ page: 'energiepreise' })}>Energiepreise (OP4E)</a>.
              </p>
            </Card>

            <Card title="Vorgaben Detailkalkulation" id="card-vorgaben">
              <p className="tw-caption tw-muted">Vorschlag für den Kopf der Detailkalkulation; der Kalkulator kann jeden Wert im Detail übersteuern. Leer = Standard.</p>
              <div className="tw-form-grid">
                {vorgabeFelder.map((v) => (
                  <Field key={v.feld} {...f(v.feld)} label={v.label} unit={v.unit} number hint={v.hint}>
                    <input id={`ap-${v.feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form[v.feld]} onChange={setze(v.feld)} {...fieldAria(`ap-${v.feld}`, feldfehler[v.feld], 'hint')} />
                  </Field>
                ))}
              </div>
            </Card>
            </fieldset>
          </form>
          {ap ? <Aenderungen laden={ladeAenderungen} stand={`${ap.id}-${ap.version}`} namen={protokollnamen} /> : null}
        </div>

        <div className="tw-col-side">
          {saetze && kosten && kosten.bedarf.length > 0 && kosten.energiekosten ? (
            <Card title="Energiekosten" id="card-energiekosten">
              <table className="tw-table" aria-labelledby="card-energiekosten">
                <thead>
                  <tr>
                    <th scope="col">Energieart</th>
                    <th scope="col" className="tw-end">Betrieb €/h</th>
                    <th scope="col" className="tw-end">Bereitschaft €/h</th>
                  </tr>
                </thead>
                <tbody>
                  {kosten.energiekosten.zeilen.map((z) => (
                    <tr key={z.energieart}>
                      <td>{z.energieart}</td>
                      <td className="tw-end">{euroText(z.betriebEuroJeStunde)}</td>
                      <td className="tw-end">{euroText(z.bereitschaftEuroJeStunde)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <td>Summe</td>
                    <td className="tw-end">{euroText(kosten.energiekosten.betriebEuroJeStunde)}</td>
                    <td className="tw-end">{euroText(kosten.energiekosten.bereitschaftEuroJeStunde)}</td>
                  </tr>
                </tfoot>
              </table>
              <div className="tw-caption tw-rechenweg tw-card-note" aria-label="Rechenweg Energiekosten">
                {kosten.energiekosten.zeilen.map((z) => <p key={z.energieart}>{z.rechenweg}</p>)}
                {kosten.hinweise.map((h) => <p key={h}>{h}</p>)}
                <p>Stand {formatDate(kosten.stichtag)}. {form.energieGetrennt ? 'Neue Kalkulationen rechnen damit getrennt.' : 'Neue Kalkulationen rechnen sie nur mit dem Schalter „getrennt rechnen“; sonst steckt die Energie im Maschinenstundensatz.'}</p>
              </div>
            </Card>
          ) : null}
          <Card title="Kapazitätsvorschau" id="card-vorschau">
            {vorschau ? (
              <>
                <table className="tw-table" aria-labelledby="card-vorschau">
                  <thead>
                    <tr>
                      <th scope="col" className="tw-col-key">KW</th>
                      <th scope="col">Zeitraum</th>
                      <th scope="col" className="tw-end">Arbeitstage</th>
                      <th scope="col" className="tw-end">Kapazität h</th>
                      <th scope="col">Ohne Kapazität</th>
                    </tr>
                  </thead>
                  <tbody>
                    {vorschau.wochen.map((w) => {
                      const frei = vorschau.tage.filter((t) => t.kalendertag && t.datum >= w.von && t.datum <= w.bis && t.schichtstunden > 0)
                      return (
                        <tr key={`${w.jahr}-${w.kalenderwoche}`}>
                          <td>{w.kalenderwoche}</td>
                          <td>{formatRange(w.von, w.bis)}</td>
                          <td className="tw-end">{w.arbeitstage}</td>
                          <td className="tw-end">{formatHours(w.stunden)}</td>
                          <td className="tw-cell-wrap">{frei.length ? frei.map((t) => `${formatDate(t.datum).slice(0, 6)} ${t.kalendertag ?? ''}`).join(', ') : '–'}</td>
                        </tr>
                      )
                    })}
                  </tbody>
                  <tfoot>
                    <tr>
                      <td colSpan={3}>Summe 4 Wochen</td>
                      <td className="tw-end">{formatHours(vorschau.summe)}</td>
                      <td />
                    </tr>
                  </tfoot>
                </table>
                <p className="tw-caption tw-card-note">
                  Gesicherter Stand ab {formatDate(vorschau.von)}: Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, 0 an Feiertagen und Betriebsurlaub.
                </p>
              </>
            ) : (
              <p className="tw-muted">{neu ? 'Die Vorschau erscheint nach dem Sichern.' : 'Kapazität wird berechnet …'}</p>
            )}
          </Card>
        </div>
      </div>
    </div>
  )
}
