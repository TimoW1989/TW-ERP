import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Bestandskarten } from '../components/werkzeuge/Bestandskarten'
import { Komponentenfelder } from '../components/werkzeuge/Komponentenfelder'
import { useScan } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { formularstand, useFormular, useUngesichert } from '../lib/ungesichert'
import {
  STANDGROESSE, aendereKomponente, fachetikettenUrl, getKlassen, getKomponente, getKomponentenaenderungen, getLagerorte, komponenteAus, komponenteAusVorlage, komponenteZuEingabe, leereKomponente, legeKomponenteAn, loescheKomponente, mass, stueck,
  type Buchungsart, type Feldfehler, type Klasse, type Komponente, type Lagerort,
} from '../lib/werkzeuge'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean }

/** Werkzeugkomponente anlegen (WZ01), ändern (WZ02) oder anzeigen (WZ03). Buchen darf hier auch, wer den Stamm nicht pflegt. */
export function WerkzeugkomponentePage({ nummer, vorlage, nurAnzeigen, onOpen }: { nummer: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const pflegen = darf('werkzeuge.stamm.aendern')
  const nurLesen = Boolean(nurAnzeigen) || !pflegen
  const mitBestand = neu && darf('werkzeuge.bestand.buchen')
  const [k, setK] = useState<Komponente | null>(null)
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  const [orte, setOrte] = useState<readonly Lagerort[]>([])
  const { form, stand, setForm, laden, gesichert, geaendert } = useFormular(leereKomponente)
  /** Version, auf der die Eingaben beruhen; sie zieht nur mit, wenn der Stamm auf dem Server noch derselbe ist. */
  const [version, setVersion] = useState(0)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [laedt, setLaedt] = useState(!neu || vorlage !== undefined)
  const [fehlt, setFehlt] = useState(false)
  const [stoss, setStoss] = useState(0)
  const [dialog, setDialog] = useState<Buchungsart | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getKlassen(ctrl.signal), mitBestand ? getLagerorte(ctrl.signal) : []]).then(([c, l]) => { setKlassen(c); setOrte(l) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [mitBestand])
  const quelle = nummer ?? vorlage
  useEffect(() => {
    if (quelle === undefined) return
    const ctrl = new AbortController()
    getKomponente(quelle, ctrl.signal).then((x) => {
      setLaedt(false)
      if (neu) { laden(komponenteAusVorlage(x)); return }
      setK(x)
      setVersion(x.version)
      laden(komponenteAus(x))
      setFehler({})
    }, (e: unknown) => {
      if (ctrl.signal.aborted) return
      setLaedt(false)
      const weg = e instanceof ApiError && e.status === 404
      setFehlt(weg)
      setMeldung({ tone: 'negative', title: weg ? `Werkzeugkomponente ${quelle} gibt es nicht.` : 'Werkzeugkomponente nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [quelle, neu, laden, stoss])

  /** Nach einer Buchung: Der Bestand ist neu, der Stamm im Formular bleibt, wie er gerade getippt wird. */
  const uebernimm = (x: Komponente) => {
    const neuerStamm = komponenteAus(x)
    if (formularstand(neuerStamm) === formularstand(stand)) setVersion(x.version)
    else if (!geaendert) { laden(neuerStamm); setVersion(x.version) }
    setK(x)
  }
  const lies = () => { if (nummer) getKomponente(nummer).then(uebernimm, () => undefined) }
  const oeffne = (n: string) => { if (n === nummer) { setDialog(null); return } setDialog(null); onOpen({ page: 'werkzeugkomponente', nummer: n, ...(nurLesen ? { nurAnzeigen: true } : {}) }) }
  useScan(oeffne)

  const sichern = async () => {
    if (laeuft || laedt || nurLesen || fehlt || klassen.length === 0) return
    const gesendet = form
    const { eingabe, fehler: falsch } = komponenteZuEingabe(gesendet, klassen.find((x) => x.schluessel === gesendet.klasse), version, neu)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(falsch).join(' ') }); return }
    setLaeuft(true)
    try {
      const x = nummer === null ? await legeKomponenteAn(eingabe) : await aendereKomponente(nummer, eingabe)
      if (neu) {
        freigeben()
        meldeNachWechsel(`${x.nummer} ${x.bezeichnung} angelegt.`, x.bestandNeu > 0 ? `${stueck(x.bestandNeu)} eingelagert.` : '')
        onOpen({ page: 'werkzeugkomponente', nummer: x.nummer }, true)
        return
      }
      setK(x)
      setVersion(x.version)
      gesichert(gesendet, komponenteAus(x))
      setFehler({})
      setMeldung({ tone: 'positive', title: `${x.nummer} gesichert.` })
    } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.keys(felder).length > 0 ? Object.values(felder).join(' ') : fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 && !neu })
    }
    setLaeuft(false)
  }
  const loesche = async () => {
    if (!k || laeuft || !(await bestaetige({ titel: `${k.nummer} ${k.bezeichnung} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    setLaeuft(true)
    try {
      await loescheKomponente(k)
      freigeben()
      meldeNachWechsel(`${k.nummer} gelöscht.`)
      onOpen({ page: 'werkzeugbestand' })
    } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) }); setLaeuft(false) }
  }
  const liste: Route = nurAnzeigen ? { page: 'werkzeugbestand', nurAnzeigen } : { page: 'werkzeugbestand' }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const knr = k?.nummer
  const ladeAenderungen = useCallback((signal: AbortSignal) => getKomponentenaenderungen(knr ?? '', signal), [knr])
  const unbenutzt = k !== null && k.bestand.length === 0 && k.verwendung.length === 0

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Werkzeugkomponente anlegen' : k ? `${k.nummer} ${k.bezeichnung}` : `Werkzeugkomponente ${nummer}`}</h1>
            {neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {k?.gesperrt ? <StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge> : null}
            {k && k.bestellvorschlag > 0 ? <StatusBadge tone="warning">Nachbestellen</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{neu ? 'Klasse wählen, Maße eintragen, sichern' : k ? [k.kurztext, [k.hersteller, k.bestellnummer].filter(Boolean).join(' ')].filter(Boolean).join(' · ') || k.klasseText : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : <button type="button" className={neu || geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || laedt} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>}
            {k ? <a className="tw-btn" href={fachetikettenUrl([k.nummer])} target="_blank" rel="noreferrer">Etikett drucken</a> : null}
            {k && !nurAnzeigen && pflegen ? <a className="tw-btn" href={hrefFor({ page: 'werkzeugkomponente-anlegen', vorlage: k.nummer })}>Ähnliches anlegen</a> : null}
            {k && nurAnzeigen && pflegen ? <a className="tw-btn" href={hrefFor({ page: 'werkzeugkomponente', nummer: k.nummer })}>Ändern</a> : null}
            {k && !nurLesen && unbenutzt ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void loesche()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {k ? (
          <div className="tw-objhead-figures" aria-busy={laedt}>
            <Figure label="Neu im Lager" value={formatNumber(k.bestandNeu, 0)} unit="Stück" emphasized />
            <Figure label="Meldebestand" value={k.meldebestand === null ? '–' : formatNumber(k.meldebestand, 0)} unit={k.meldebestand === null ? undefined : 'Stück'} />
          </div>
        ) : null}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setStoss((n) => n + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {k ? <Bestandskarten k={k} dialog={dialog} setDialog={setDialog} onStand={uebernimm} onNeuLaden={lies} onMeldung={setMeldung} /> : null}
          {nurLesen ? (k ? <Angaben k={k} klasse={klassen.find((x) => x.schluessel === k.klasse)} /> : null) : (
            <form className="tw-form" aria-label="Werkzeugkomponente" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
              <fieldset className="tw-fieldset-plain" disabled={laedt || fehlt || klassen.length === 0 || (neu && laeuft)}>
                <Komponentenfelder form={form} setForm={setForm} fehler={fehler} setFehler={setFehler} klassen={klassen} orte={mitBestand ? orte : null} k={k} />
              </fieldset>
              {/* Enter in einem Feld sichert. */}
              <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
            </form>
          )}
          {k ? <Aenderungen laden={ladeAenderungen} stand={`${k.nummer}-${k.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {k ? (
            <>
              <Card title="Steckt in" id="card-wz-verwendung">
                {k.verwendung.length === 0 ? <p className="tw-muted">In keinem Komplettwerkzeug.</p> : (
                  <ul className="tw-list-plain">{k.verwendung.map((t) => <li key={t.nummer}><a className="tw-link" href={hrefFor({ page: 'komplettwerkzeug', nummer: t.nummer, ...(nurLesen ? { nurAnzeigen: true } : {}) })}><span className="tw-mono">{t.nummer}</span> {t.bezeichnung}</a></li>)}</ul>
                )}
              </Card>
              <Dokumentekarte objekt={{ modul: 'werkzeuge', objektart: 'Komponente', schluessel: k.nummer }} nurLesen={nurLesen} />
            </>
          ) : null}
        </div>
      </div>
    </div>
  )
}

/** Stamm ohne Eingabefelder, für alle, die nur nachsehen. */
function Angaben({ k, klasse }: { k: Komponente; klasse: Klasse | undefined }) {
  const art = k.standgroessenart ? STANDGROESSE[k.standgroessenart] : null
  const zeilen: readonly (readonly [string, string | null | undefined])[] = [
    ['Klasse', k.klasseText], ...k.merkmale.map((m) => { const x = klasse?.merkmale.find((y) => y.kuerzel === m.kuerzel); return [x?.bezeichnung ?? m.kuerzel, m.text ?? mass(m.zahl, x?.einheit)] as const }), ['Schneiden', k.schneiden === null ? null : String(k.schneiden)], ['Schneidstoff', k.schneidstoff],
    ['Hersteller', k.hersteller], ['Bestellnummer', k.bestellnummer], ['Lieferant', k.lieferant], ['Preis je Stück', k.preisEuro === undefined || k.preisEuro === null ? null : `${formatNumber(k.preisEuro)}\u00A0€`], ['Stück je Packung', k.packung > 1 ? formatNumber(k.packung, 0) : null],
    ['Auffüllen bis', k.hoechstbestand === null ? null : stueck(k.hoechstbestand)], [art?.text ?? 'Standgröße', k.standgroesse ?? k.standgroesseKlasse ? `${mass(k.standgroesse ?? k.standgroesseKlasse, art?.einheit)}${k.standgroesse === null && k.klasseAbWerk ? ' (Richtwert)' : ''}` : null], ['Bemerkung', k.bemerkung],
  ]
  return (
    <Card title="Angaben" id="card-wz-angaben">
      <dl className="tw-va-angaben">{zeilen.map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd>{wert}</dd></div> : null))}</dl>
    </Card>
  )
}
