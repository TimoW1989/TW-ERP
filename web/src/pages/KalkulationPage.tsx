import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { CalcSchema } from '../components/CalcSchema'
import { DetailDialog } from '../components/DetailDialog'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import {
  ApiError,
  berechne,
  berechneStaffel,
  createKalkulation,
  deleteKalkulation,
  findKalkulation,
  getBeispielauftrag,
  getDetailStamm,
  getKalkulationAenderungen,
  getKalkulationStaffel,
  getKalkulationsArbeitsplaetze,
  updateKalkulation,
  type ArbeitsplatzAuswahl,
  type DetailStamm,
  type GespeicherteKalkulation,
  type Kalkulation,
  type Staffelpreis,
} from '../lib/api'
import { formatDate } from '../lib/datum'
import { formatCurrency, formatNumber } from '../lib/format'
import {
  agHinweis,
  formularAusAuftrag,
  formularZuAuftrag,
  leereAgZeile,
  leereFlZeile,
  leeresKalkulationsFormular,
  naechsteAgNummer,
  parseStaffel,
  setzeSatz,
  setzeZeit,
  stammAus,
  uebernimmDetail,
  uebernimmStammsatz,
  waehleArbeitsplatz,
  type AgZeile,
  type Feldfehler,
  type FlZeile,
  type KalkulationsFormular,
  type ZuschlagsFormular,
} from '../lib/kalkulationFormular'
import { useDarf } from '../lib/berechtigungen'
import type { Route } from '../lib/router'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

const DEBOUNCE_MS = 250
const START_STAFFEL = '1 10 50 100 500'
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

const ZUSCHLAG_FELDER: readonly [keyof ZuschlagsFormular, string][] = [
  ['mgk', 'Materialgemeinkosten'],
  ['fl', 'Zuschlag Fremdleistung'],
  ['vwgk', 'Verwaltungsgemeinkosten'],
  ['vtgk', 'Vertriebsgemeinkosten'],
  ['gewinn', 'Gewinn'],
  ['skonto', 'Skonto'],
]

/**
 * Kalkulation anlegen (KA01, leer oder mit Vorlage) und bearbeiten (KA02): Kopf, Arbeitsgänge mit
 * Arbeitsplatz und Stammsatz, Fremdleistungen, Zuschläge; Schema und Staffel rechnen live.
 * Strg+S sichert, F3 führt zur Liste (KA03), F6 öffnet die Detailkalkulation des Arbeitsgangs mit dem Fokus.
 */
export function KalkulationPage({ nummer, vorlage, onOpen }: { nummer: number | null; vorlage?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  // Ohne details.sehen fehlen Sätze, Zuschläge und Kosten im JSON; ohne Schreibrecht ist das Formular nur lesbar.
  const details = darf('kalkulation.details.sehen')
  const nurLesen = !darf(nummer !== null ? 'kalkulation.kalkulation.aendern' : 'kalkulation.kalkulation.anlegen')
  const darfAnlegen = darf('kalkulation.kalkulation.anlegen')
  const darfLoeschen = darf('kalkulation.kalkulation.loeschen')
  const [form, setForm] = useState<KalkulationsFormular>(leeresKalkulationsFormular)
  const [gespeichert, setGespeichert] = useState<GespeicherteKalkulation | null>(null)
  const [auswahl, setAuswahl] = useState<ArbeitsplatzAuswahl[]>([])
  const [feldfehler, setFeldfehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [ergebnis, setErgebnis] = useState<Kalkulation | null>(null)
  const [rechenfehler, setRechenfehler] = useState<string | null>(null)
  const [staffelText, setStaffelText] = useState(START_STAFFEL)
  const [staffel, setStaffel] = useState<Staffelpreis[] | null>(null)
  const [sichert, setSichert] = useState(false)
  const [loeschenFragen, setLoeschenFragen] = useState(false)
  /** Detailkalkulation: Zeile (key) im Dialog, zuletzt fokussierte Zeile für F6, Stammlisten (einmal geladen). */
  const [detailZeile, setDetailZeile] = useState<number | null>(null)
  const [fokusZeile, setFokusZeile] = useState<number | null>(null)
  const [detailStamm, setDetailStamm] = useState<DetailStamm | null>(null)
  /** Nummer der angezeigten gesicherten Kalkulation; null erzwingt das (Neu-)Laden. */
  const [geladen, setGeladen] = useState<number | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  // Wechsel der Adresse (Zustand beim Rendern anpassen statt setState im Effect).
  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setLoeschenFragen(false)
    if (nummer === null && vorlage === undefined) {
      setGespeichert(null)
      setGeladen(null)
      setForm(leeresKalkulationsFormular())
      setFeldfehler({})
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  const stamm = useMemo(() => stammAus(auswahl, gespeichert?.abgleich), [auswahl, gespeichert])

  // Auswahl der Arbeitsplätze (aktiv, mit Satz); ohne Datenbank leer.
  useEffect(() => {
    const ctrl = new AbortController()
    getKalkulationsArbeitsplaetze(ctrl.signal).then(setAuswahl, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'warning', title: 'Arbeitsplätze nicht geladen.', text: `${text(e)} Sätze von Hand eintragen.` })
    })
    return () => ctrl.abort()
  }, [])

  // Kalkulation laden (KA02) bzw. Vorlage übernehmen (KA01 mit Vorlage).
  useEffect(() => {
    if (nummer === null && vorlage === undefined) return
    if (nummer !== null && nummer === geladen) return
    const ctrl = new AbortController()
    const laden = nummer !== null
      ? findKalkulation(nummer, ctrl.signal)
      : vorlage === 'beispiel'
        ? getBeispielauftrag(ctrl.signal).then((auftrag) => ({ auftrag }))
        : findKalkulation(Number(vorlage), ctrl.signal)
    Promise.all([laden, nummer === null ? getKalkulationsArbeitsplaetze(ctrl.signal).catch(() => []) : Promise.resolve([])]).then(
      ([k, aktiv]) => {
        setLaedt(false)
        setFeldfehler({})
        if (!k) {
          setMeldung({ tone: 'negative', title: `Kalkulation ${nummer ?? vorlage} gibt es nicht.`, text: 'Nummer prüfen oder in der Liste suchen (KA03).' })
          return
        }
        if (nummer !== null && 'id' in k) {
          setGespeichert(k)
          setGeladen(k.nummer)
          setForm(formularAusAuftrag(k.auftrag))
          return
        }
        // Vorlage: neue Kalkulation; nicht übersteuerte Sätze kommen beim Sichern ohnehin aus dem aktuellen Stamm.
        const neu = formularAusAuftrag(k.auftrag)
        const aktuell = stammAus(aktiv)
        setGespeichert(null)
        setForm({
          ...neu,
          bezeichnung: vorlage === 'beispiel' ? neu.bezeichnung : `${neu.bezeichnung} (Kopie)`,
          arbeitsgaenge: neu.arbeitsgaenge.map((z) => (z.uebersteuert ? z : uebernimmStammsatz(z, aktuell))),
        })
        if (vorlage !== 'beispiel') setMeldung({ tone: 'information', title: `Vorlage Kalkulation ${vorlage}.`, text: 'Werte sind übernommen; Bezeichnung anpassen und sichern.' })
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Kalkulation nicht geladen.', text: text(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen])

  // Live rechnen: Schema und Staffel über die Berechnungs-Endpunkte (ohne zu sichern).
  const live = useMemo(() => formularZuAuftrag(form), [form])
  const staffelLose = useMemo(() => parseStaffel(staffelText), [staffelText])
  useEffect(() => {
    const auftrag = live.auftrag
    if (!auftrag || nurLesen) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      berechne(auftrag, ctrl.signal).then(
        (k) => {
          setErgebnis(k)
          setRechenfehler(null)
        },
        (e: unknown) => {
          if (!ctrl.signal.aborted) setRechenfehler(text(e))
        },
      )
      if (staffelLose.length > 0) berechneStaffel(auftrag, staffelLose, ctrl.signal).then(setStaffel, () => undefined)
    }, DEBOUNCE_MS)
    return () => {
      window.clearTimeout(timer)
      ctrl.abort()
    }
  }, [live, staffelLose, nurLesen])

  // Nur lesen: Staffel der gesicherten Kalkulation rechnet der Server (Sätze fehlen im Browser).
  const gespeichertId = gespeichert?.id
  useEffect(() => {
    if (!nurLesen || !gespeichertId || staffelLose.length === 0) return
    const ctrl = new AbortController()
    getKalkulationStaffel(gespeichertId, staffelLose, ctrl.signal).then(setStaffel, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen, gespeichertId, staffelLose])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getKalkulationAenderungen(gespeichertId ?? '', signal), [gespeichertId])

  const sichern = useCallback(async () => {
    if (sichert || laedt || nurLesen) return
    const { auftrag, fehler } = formularZuAuftrag(form)
    if (!auftrag) {
      setFeldfehler(fehler)
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const neu = gespeichert ? await updateKalkulation(gespeichert.id, gespeichert.version, auftrag) : await createKalkulation(auftrag)
      setGespeichert(neu)
      setGeladen(neu.nummer)
      setForm(formularAusAuftrag(neu.auftrag))
      setFeldfehler({})
      setMeldung({ tone: 'positive', title: `Kalkulation ${neu.nummer} ${gespeichert ? 'gesichert' : 'angelegt'}.`, text: `Verkaufspreis ${formatCurrency(neu.ergebnis.verkaufspreisJeStueck)} je Stück bei ${formatNumber(neu.auftrag.losgroesse, 0)} Stk.` })
      if (!gespeichert) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer })
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Kalkulation wurde inzwischen geändert.', text: `Jemand anderes hat sie gesichert oder gelöscht. „Neu laden“ holt den aktuellen Stand; Ihre Eingaben hier gehen dabei verloren. (${e.message})`, neuLaden: true })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: text(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [form, gespeichert, laedt, nurLesen, onOpen, sichert])

  const loeschen = async () => {
    if (!gespeichert) return
    try {
      await deleteKalkulation(gespeichert.id, gespeichert.version)
      onOpen({ page: 'kalkulationen' })
    } catch (e) {
      setLoeschenFragen(false)
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: text(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
  }

  const neuLaden = () => {
    setMeldung(null)
    setLaedt(true)
    setGeladen(null)
  }

  const oeffneDetail = async (key: number) => {
    try {
      if (!detailStamm) setDetailStamm(await getDetailStamm())
      setDetailZeile(key)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Detailkalkulation nicht verfügbar.', text: text(e) })
    }
  }

  // Tastatur: Strg+S sichert, F3 zurück zur Liste, F6 Detail. Im Detaildialog gelten dessen Tasten.
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (detailZeile !== null) return
    if (e.key === 'F6' && !nurLesen) {
      e.preventDefault()
      const key = fokusZeile ?? form.arbeitsgaenge[0]?.key
      if (key !== undefined) void oeffneDetail(key)
    } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'kalkulationen' })
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setzeKopf = (feld: 'bezeichnung' | 'losgroesse' | 'mek' | 'materialHinweis' | 'sekf') => (e: { target: { value: string } }) =>
    setForm((f) => ({ ...f, [feld]: e.target.value }))
  const setzeZuschlag = (feld: keyof ZuschlagsFormular) => (e: { target: { value: string } }) =>
    setForm((f) => ({ ...f, zuschlaege: { ...f.zuschlaege, [feld]: e.target.value } }))
  const aendereAg = (key: number, aendern: (z: AgZeile) => AgZeile) =>
    setForm((f) => ({ ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => (z.key === key ? aendern(z) : z)) }))
  const aendereFl = (key: number, aendern: (z: FlZeile) => FlZeile) =>
    setForm((f) => ({ ...f, fremdleistungen: f.fremdleistungen.map((z) => (z.key === key ? aendern(z) : z)) }))

  const hinweise = form.arbeitsgaenge.map((z) => agHinweis(z, stamm))
  const abweichend = form.arbeitsgaenge.filter((_, i) => hinweise[i]?.art === 'abweichung')
  const gesperrt = form.arbeitsgaenge.filter((_, i) => hinweise[i]?.art === 'gesperrt')

  // Losgröße: eigene Prüfung sofort, Meldung des Servers (z. B. „muss größer 0 sein“) am Feld.
  const losFehler = (form.losgroesse.trim() ? live.fehler.losgroesse : undefined) ?? (rechenfehler?.includes('Losgröße') ? rechenfehler : undefined) ?? feldfehler.losgroesse
  const sonstigerRechenfehler = rechenfehler && !rechenfehler.includes('Losgröße') ? rechenfehler : null
  const aktuell = nurLesen ? (gespeichert?.ergebnis ?? null) : live.auftrag && !rechenfehler ? ergebnis : null
  const titel = gespeichert ? `${gespeichert.nummer} ${gespeichert.auftrag.bezeichnung}` : form.bezeichnung.trim() || 'Kalkulation anlegen'

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {gespeichert ? <StatusBadge tone="information">In Kalkulation</StatusBadge> : <StatusBadge tone="neutral">Neu, nicht gesichert</StatusBadge>}
          </div>
          <p className="tw-objhead-sub">
            {gespeichert ? (nurLesen ? 'Kalkulation anzeigen' : 'Kalkulation bearbeiten') : 'Kalkulation anlegen'} <span className="tw-mono">{gespeichert ? 'KA02' : 'KA01'}</span>
            {gespeichert ? ` · Version ${gespeichert.version} · geändert ${formatDate(gespeichert.geaendertAm.slice(0, 10))}` : vorlage === 'beispiel' ? ' · Beispielteil als Vorlage' : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {gespeichert && darfAnlegen ? (
              <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kalkulation', vorlage: String(gespeichert.nummer) })}>
                Als Vorlage kopieren
              </button>
            ) : null}
            {gespeichert && darfLoeschen ? (
              <button type="button" className="tw-btn tw-btn-negative" disabled={sichert} onClick={() => setLoeschenFragen(true)}>
                Löschen
              </button>
            ) : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'kalkulationen' })}>
              Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span>
            </button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Losgröße" value={aktuell ? formatNumber(aktuell.losgroesse, 0) : '–'} unit={aktuell ? 'Stk' : undefined} />
          {details ? <Figure label="Herstellkosten je Stück" value={aktuell?.herstellkosten !== undefined ? formatNumber(aktuell.herstellkosten) : '–'} unit={aktuell ? '€' : undefined} /> : null}
          <Figure label="Verkaufspreis je Stück" value={aktuell ? formatNumber(aktuell.verkaufspreisJeStueck) : '–'} unit={aktuell ? '€' : undefined} emphasized />
          <Figure label="Verkaufspreis je Los" value={aktuell ? formatNumber(aktuell.verkaufspreisJeLos) : '–'} unit={aktuell ? '€' : undefined} />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {loeschenFragen && gespeichert ? (
            <MessageStrip
              tone="warning"
              title={`Kalkulation ${gespeichert.nummer} löschen?`}
              actions={(
                <>
                  <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Endgültig löschen</button>
                  <button type="button" className="tw-btn" onClick={() => setLoeschenFragen(false)}>Abbrechen</button>
                </>
              )}
            >
              Das lässt sich nicht rückgängig machen.
            </MessageStrip>
          ) : null}
          {meldung ? (
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button> : undefined}
            >
              {meldung.text}
            </MessageStrip>
          ) : null}
          {abweichend.length > 0 ? (
            <MessageStrip
              tone="warning"
              title="Stammsatz geändert."
              actions={(
                <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => (agHinweis(z, stamm).art === 'abweichung' ? uebernimmStammsatz(z, stamm) : z)) }))}>
                  Stammsätze übernehmen
                </button>
              )}
            >
              {`Arbeitsgang ${abweichend.map((z) => z.nummer).join(', ')}: Der Satz im Arbeitsplatzstamm hat sich seit dem Anlegen geändert.`}
            </MessageStrip>
          ) : null}
          {gesperrt.length > 0 ? (
            <MessageStrip tone="warning" title="Arbeitsplatz gesperrt.">
              {`Arbeitsgang ${gesperrt.map((z) => `${z.nummer} (${z.arbeitsplatz})`).join(', ')}: Der Arbeitsplatz ist gesperrt. Die Kalkulation bleibt gültig; für neue Arbeitsgänge einen anderen wählen.`}
            </MessageStrip>
          ) : null}

          {nurLesen ? <MessageStrip tone="information" title="Nur Anzeige.">{details ? 'Für Änderungen fehlt die Berechtigung.' : 'Sätze, Zuschläge und Kosten sind ohne Berechtigung ausgeblendet; Änderungen sind nicht möglich.'}</MessageStrip> : null}
          <form className="tw-form" aria-label="Kalkulation" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className="tw-fieldset-plain" disabled={nurLesen}>
            <Card title="Kopf" id="card-kopf">
              <div className="tw-form-grid">
                <Field id="ka-bezeichnung" label="Bezeichnung" required wide error={feldfehler.bezeichnung}>
                  <input id="ka-bezeichnung" className="tw-input" value={form.bezeichnung} autoComplete="off" maxLength={200} aria-required="true" placeholder="Teil, z. B. Halter 5 mm S355" onChange={setzeKopf('bezeichnung')} {...fieldAria('ka-bezeichnung', feldfehler.bezeichnung)} />
                </Field>
                <Field id="losgroesse" label="Losgröße" unit="Stk" number required error={losFehler}>
                  <input id="losgroesse" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.losgroesse} aria-required="true" onChange={setzeKopf('losgroesse')} {...fieldAria('losgroesse', losFehler)} />
                </Field>
                {details ? (
                  <Field id="ka-mek" label="Materialeinzelkosten je Stück" unit="€" number error={feldfehler.mek}>
                    <input id="ka-mek" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.mek} onChange={setzeKopf('mek')} {...fieldAria('ka-mek', feldfehler.mek)} />
                  </Field>
                ) : null}
                <Field id="ka-material" label="Material (Rechenweg)" hint="z. B. S355 5 mm, 0,82 kg inkl. Verschnitt">
                  <input id="ka-material" className="tw-input" autoComplete="off" maxLength={200} value={form.materialHinweis} onChange={setzeKopf('materialHinweis')} {...fieldAria('ka-material', null, 'hint')} />
                </Field>
                {details ? (
                  <Field id="ka-sekf" label="Sondereinzelkosten Fertigung je Los" unit="€" number hint="Programmierung, Vorrichtung" error={feldfehler.sekf}>
                    <input id="ka-sekf" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.sekf} onChange={setzeKopf('sekf')} {...fieldAria('ka-sekf', feldfehler.sekf, 'hint')} />
                  </Field>
                ) : null}
              </div>
            </Card>

            <Card title="Arbeitsgänge" id="card-ag">
              <datalist id="ka-arbeitsplaetze">
                {auswahl.map((a) => (
                  <option key={a.nummer} value={a.nummer}>{a.stundensatzEuro === undefined ? a.bezeichnung : `${a.bezeichnung} · ${formatNumber(a.stundensatzEuro)} €/h`}</option>
                ))}
              </datalist>
              <table className="tw-table tw-table-form" aria-labelledby="card-ag">
                <thead>
                  <tr>
                    <th scope="col" className="tw-col-key">AG</th>
                    <th scope="col">Arbeitsplatz</th>
                    <th scope="col">Arbeitsgang</th>
                    <th scope="col" className="tw-end">tr min</th>
                    <th scope="col" className="tw-end">te min</th>
                    {details ? <th scope="col" className="tw-end">Satz €/h</th> : null}
                    {details ? <th scope="col" className="tw-end">Kosten je Stk</th> : null}
                    {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Detailkalkulation</span></th>}
                    {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
                  </tr>
                </thead>
                <tbody>
                  {form.arbeitsgaenge.map((z, i) => {
                    const h = hinweise[i] ?? { art: 'keiner' as const }
                    const kosten = aktuell?.arbeitsgaenge[i]?.kostenJeStueck
                    const f = (feld: string) => (feldfehler[`ag-${z.key}-${feld}`] ? true : undefined)
                    const setze = (feld: 'nummer' | 'bezeichnung') => (e: { target: { value: string } }) => aendereAg(z.key, (x) => ({ ...x, [feld]: e.target.value }))
                    const zeit = (feld: 'tr' | 'te') => (e: { target: { value: string } }) => aendereAg(z.key, (x) => setzeZeit(x, feld, e.target.value))
                    return (
                      <tr key={z.key} onFocusCapture={() => setFokusZeile(z.key)}>
                        <td>
                          <input className="tw-input-cell tw-input-short tw-mono" aria-label={`AG-Nummer Zeile ${i + 1}`} value={z.nummer} maxLength={20} aria-invalid={f('nummer')} onChange={setze('nummer')} />
                        </td>
                        <td>
                          <input className="tw-input-cell tw-input-short tw-mono" list="ka-arbeitsplaetze" aria-label={`Arbeitsplatz ${z.nummer}`} placeholder="Suche" autoComplete="off" value={z.arbeitsplatz} maxLength={20} onChange={(e) => aendereAg(z.key, (x) => waehleArbeitsplatz(x, e.target.value, stamm))} />
                          {h.art === 'gesperrt' ? <p className="tw-caption tw-msg-error">gesperrt</p> : h.art === 'unbekannt' ? <p className="tw-caption tw-msg-error">nicht im Stamm</p> : null}
                        </td>
                        <td>
                          <input className="tw-input-cell" aria-label={`Bezeichnung ${z.nummer}`} value={z.bezeichnung} maxLength={200} aria-invalid={f('bezeichnung')} onChange={setze('bezeichnung')} />
                        </td>
                        <td>
                          <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`Rüstzeit ${z.nummer}`} value={z.tr} aria-invalid={f('tr')} onChange={zeit('tr')} />
                        </td>
                        <td>
                          <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`Stückzeit ${z.nummer}`} value={z.te} aria-invalid={f('te')} onChange={zeit('te')} />
                          {z.detail ? <p className="tw-caption">{z.zeitenUebersteuert ? 'übersteuert' : 'aus Detail'}</p> : null}
                        </td>
                        {details ? <td>
                          <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`Satz ${z.nummer}`} value={z.satz} aria-invalid={f('satz')} onChange={(e) => aendereAg(z.key, (x) => setzeSatz(x, e.target.value, stamm))} />
                          {h.art === 'uebersteuert' || h.art === 'abweichung' ? (
                            <p className="tw-caption">
                              {h.art === 'uebersteuert' ? 'übersteuert' : 'Stamm geändert'}, Stamm {formatNumber(h.stammsatz)}{' '}
                              <button type="button" className="tw-link" aria-label={`Stammsatz ${z.nummer} übernehmen`} onClick={() => aendereAg(z.key, (x) => uebernimmStammsatz(x, stamm))}>übernehmen</button>
                            </p>
                          ) : null}
                        </td> : null}
                        {details ? <td className="tw-end">{kosten === undefined ? '–' : formatCurrency(kosten)}</td> : null}
                        {nurLesen ? null : <td>
                          <button type="button" className={z.detail ? 'tw-btn tw-btn-detail-on' : 'tw-btn tw-btn-transparent'} title="Detailkalkulation (F6)" onClick={() => void oeffneDetail(z.key)}>
                            Detail<span className="tw-visually-hidden">{` Arbeitsgang ${z.nummer}`}</span>
                          </button>
                        </td>}
                        {nurLesen ? null : <td>
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Arbeitsgang ${z.nummer} entfernen`} onClick={() => setForm((x) => ({ ...x, arbeitsgaenge: x.arbeitsgaenge.filter((y) => y.key !== z.key) }))}>×</button>
                        </td>}
                      </tr>
                    )
                  })}
                </tbody>
                {details ? (
                  <tfoot>
                    <tr>
                      <td colSpan={6}>Fertigungskosten</td>
                      <td className="tw-end">{aktuell?.fertigungskosten !== undefined ? formatCurrency(aktuell.fertigungskosten) : '–'}</td>
                      {nurLesen ? null : <><td /><td /></>}
                    </tr>
                  </tfoot>
                ) : null}
              </table>
              {nurLesen ? null : (
                <p className="tw-card-note">
                  <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: [...f.arbeitsgaenge, leereAgZeile(naechsteAgNummer(f.arbeitsgaenge))] }))}>
                    Arbeitsgang hinzufügen
                  </button>
                </p>
              )}
            </Card>

            <Card title="Fremdleistungen" id="card-fl">
              <table className="tw-table tw-table-form" aria-labelledby="card-fl">
                <thead>
                  <tr>
                    <th scope="col">Fremdleistung</th>
                    {details ? <th scope="col" className="tw-end">Preis je Stk €</th> : null}
                    {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
                  </tr>
                </thead>
                <tbody>
                  {form.fremdleistungen.map((z, i) => (
                    <tr key={z.key}>
                      <td>
                        <input className="tw-input-cell" aria-label={`Fremdleistung Zeile ${i + 1}`} value={z.bezeichnung} maxLength={200} aria-invalid={feldfehler[`fl-${z.key}-bezeichnung`] ? true : undefined} onChange={(e) => aendereFl(z.key, (x) => ({ ...x, bezeichnung: e.target.value }))} />
                      </td>
                      {details ? <td>
                        <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`Preis Fremdleistung Zeile ${i + 1}`} value={z.preis} aria-invalid={feldfehler[`fl-${z.key}-preis`] ? true : undefined} onChange={(e) => aendereFl(z.key, (x) => ({ ...x, preis: e.target.value }))} />
                      </td> : null}
                      {nurLesen ? null : <td>
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Fremdleistung Zeile ${i + 1} entfernen`} onClick={() => setForm((x) => ({ ...x, fremdleistungen: x.fremdleistungen.filter((y) => y.key !== z.key) }))}>×</button>
                      </td>}
                    </tr>
                  ))}
                  {form.fremdleistungen.length === 0 ? (
                    <tr><td colSpan={3} className="tw-muted">Keine Fremdleistung.</td></tr>
                  ) : null}
                </tbody>
              </table>
              {nurLesen ? null : (
                <p className="tw-card-note">
                  <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, fremdleistungen: [...f.fremdleistungen, leereFlZeile()] }))}>
                    Fremdleistung hinzufügen
                  </button>
                </p>
              )}
            </Card>

            {details ? <Card title="Zuschläge" id="card-zuschlaege">
              <div className="tw-form-grid">
                {ZUSCHLAG_FELDER.map(([feld, name]) => (
                  <Field key={feld} id={`ka-${feld}`} label={name} unit="%" number error={feldfehler[feld]}>
                    <input id={`ka-${feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.zuschlaege[feld]} onChange={setzeZuschlag(feld)} {...fieldAria(`ka-${feld}`, feldfehler[feld])} />
                  </Field>
                ))}
              </div>
            </Card> : null}
            </fieldset>
          </form>
          {gespeichert ? <Aenderungen laden={ladeAenderungen} stand={`${gespeichert.id}-${gespeichert.version}`} /> : null}
        </div>

        <div className="tw-col-side">
          {details ? (
            <Card title="Kalkulationsschema" id="card-schema">
              {sonstigerRechenfehler ? <MessageStrip tone="negative" title="Nicht rechenbar.">{sonstigerRechenfehler}</MessageStrip> : null}
              {aktuell?.schema ? <CalcSchema rows={aktuell.schema} /> : <p className="tw-muted">{laedt ? 'Kalkulation wird geladen …' : 'Bezeichnung, Losgröße und Arbeitsgänge eintragen; das Schema rechnet mit.'}</p>}
            </Card>
          ) : null}
          <Card title="Staffelpreise" id="card-staffel">
            <table className="tw-table" aria-labelledby="card-staffel">
              <thead>
                <tr>
                  <th scope="col" className="tw-end">Losgröße Stk</th>
                  {details ? <th scope="col" className="tw-end">Herstellkosten</th> : null}
                  <th scope="col" className="tw-end">Preis je Stk</th>
                  <th scope="col" className="tw-end">Preis je Los</th>
                </tr>
              </thead>
              <tbody>
                {aktuell ? staffel?.filter((s) => staffelLose.includes(s.losgroesse)).map((s) => {
                  const aktiv = aktuell.losgroesse === s.losgroesse
                  return (
                    <tr key={s.losgroesse} className={aktiv ? 'tw-row-selected' : undefined} aria-current={aktiv ? 'true' : undefined}>
                      <td className="tw-end">{formatNumber(s.losgroesse, 0)}</td>
                      {details ? <td className="tw-end">{s.herstellkosten === undefined ? '–' : formatCurrency(s.herstellkosten)}</td> : null}
                      <td className="tw-end">{formatCurrency(s.verkaufspreisJeStueck)}</td>
                      <td className="tw-end">{formatCurrency(s.verkaufspreisJeLos)}</td>
                    </tr>
                  )
                }) : null}
              </tbody>
            </table>
            <div className="tw-card-note">
              <Field id="ka-staffel" label="Staffelmengen" unit="Stk" hint="mit Leerzeichen getrennt, z. B. 50 200 500">
                <input id="ka-staffel" className="tw-input" autoComplete="off" value={staffelText} onChange={(e) => setStaffelText(e.target.value)} {...fieldAria('ka-staffel', null, 'hint')} />
              </Field>
            </div>
          </Card>
        </div>
      </div>
      {detailZeile !== null && detailStamm ? (() => {
        const z = form.arbeitsgaenge.find((x) => x.key === detailZeile)
        return z ? (
          <DetailDialog
            ag={`${z.nummer}${z.bezeichnung.trim() ? ` ${z.bezeichnung.trim()}` : ''}`}
            arbeitsplatz={z.arbeitsplatz.trim() || null}
            detail={z.detail}
            stamm={detailStamm}
            onAbbrechen={() => setDetailZeile(null)}
            onUebernehmen={(detail, ergebnis) => {
              aendereAg(z.key, (x) => uebernimmDetail(x, detail, ergebnis))
              setDetailZeile(null)
              setMeldung({ tone: 'positive', title: 'Detail übernommen.', text: `Arbeitsgang ${z.nummer}: tr ${formatNumber(ergebnis.trMin)} min, te ${formatNumber(ergebnis.teMin)} min. Zum Speichern sichern (Strg+S).` })
            }}
          />
        ) : null
      })() : null}
    </div>
  )
}
