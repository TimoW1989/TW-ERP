import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Zeugniswahl, legeZeugnisseAb } from '../components/pruefmittel/Dateiwahl'
import { Kalibrierformular } from '../components/pruefmittel/Kalibrierformular'
import { Faelligkeit, Pruefmittelstatus } from '../components/pruefmittel/Pruefmittelstand'
import { Sperrdialog, Uebersteuerdialog } from '../components/pruefmittel/Sperrdialoge'
import { Stammfelder } from '../components/pruefmittel/Stammfelder'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { feldwert } from '../lib/format'
import { zeitpunkt } from '../lib/protokoll'
import {
  ART, KLASSE, URTEIL, VORGANGSSTATUS, WEG, aenderePruefmittel, ausserHaus, erfasseKalibrierung, etikettenUrl, getPruefmittel, getPruefmittelaenderungen, getPruefmitteleinstellung, getTypen, gibFrei, grenztext, leererStamm, legePruefmittelAn, mass, messbereich, mustereAus,
  laborkalibrierung, neueKalibrierung, stammAus, stammAusVorlage, stammZuEingabe, type Pruefmittel, type Typ,
} from '../lib/pruefmittel'
import { werHat } from '../lib/pruefmittelversand'
import { hrefFor, type Route } from '../lib/router'
import { frageText } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { formularstand, useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean; etikett?: string }
type Dialog = 'sperren' | 'uebersteuern' | null

/** Prüfmittel anlegen (PM01), ändern (PM02) oder anzeigen (PM03); hier wird auch gesperrt, übersteuert und eine Kalibrierung eingetragen. */
export function PruefmittelPage({ nummer, vorlage, nurAnzeigen, onOpen }: { nummer: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const nurLesen = Boolean(nurAnzeigen) || !darf(neu ? 'pruefmittel.pruefmittel.anlegen' : 'pruefmittel.pruefmittel.aendern')
  const [p, setP] = useState<Pruefmittel | null>(null)
  const [typen, setTypen] = useState<readonly Typ[]>([])
  const [einheiten, setEinheiten] = useState<readonly string[]>([])
  const { form, stand, setForm, laden, gesichert, geaendert } = useFormular(leererStamm)
  /** Version, auf der die Eingaben beruhen; sie zieht nur mit, wenn der Stamm auf dem Server noch derselbe ist. */
  const [version, setVersion] = useState(0)
  const [dateien, setDateien] = useState<readonly File[]>([])
  const freigeben = useUngesichert((geaendert && !nurLesen) || dateien.length > 0)
  const [fehler, setFehler] = useState<Readonly<Partial<Record<string, string>>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [laedt, setLaedt] = useState(!neu || vorlage !== undefined)
  const [fehlt, setFehlt] = useState(false)
  const [stoss, setStoss] = useState(0)
  const [dialog, setDialog] = useState<Dialog>(null)
  const [kalibriert, setKalibriert] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getTypen(ctrl.signal), getPruefmitteleinstellung(ctrl.signal)]).then(([t, e]) => { setTypen(t); setEinheiten(e.einheiten) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const quelle = nummer ?? vorlage
  useEffect(() => {
    if (quelle === undefined) return
    const ctrl = new AbortController()
    getPruefmittel(quelle, ctrl.signal).then((x) => {
      setLaedt(false)
      if (neu) { laden(stammAusVorlage(x)); return }
      setP(x)
      setVersion(x.version)
      laden(stammAus(x))
      setFehler({})
    }, (e: unknown) => {
      if (ctrl.signal.aborted) return
      setLaedt(false)
      const weg = e instanceof ApiError && e.status === 404
      setFehlt(weg)
      setMeldung({ tone: 'negative', title: weg ? `Prüfmittel ${quelle} gibt es nicht.` : 'Prüfmittel nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [quelle, neu, laden, stoss])

  /** Antwort auf Sperren, Freigeben, Kalibrieren: Der Stamm im Formular bleibt, wie er gerade getippt wird. */
  const uebernimm = (x: Pruefmittel) => {
    const neuerStamm = stammAus(x)
    if (formularstand(neuerStamm) === formularstand(stand)) setVersion(x.version)
    else if (!geaendert) { laden(neuerStamm); setVersion(x.version) }
    setP(x)
  }
  const ablehnung = (e: unknown, titel: string) => {
    if (e instanceof ApiError && e.status === 409) setMeldung({ tone: 'negative', title: titel, text: e.message, neuLaden: true })
    else setMeldung({ tone: 'negative', title: titel, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
  }
  const tue = async (was: () => Promise<Pruefmittel>, titel: string, ablehnen: string) => {
    if (laeuft) return
    setLaeuft(true)
    try { uebernimm(await was()); setMeldung({ tone: 'positive', title: titel }) } catch (e) { ablehnung(e, ablehnen) }
    setLaeuft(false)
  }

  const sichern = async (mitEtikett: boolean) => {
    if (laeuft || laedt || nurLesen || fehlt) return
    const gesendet = form
    const { eingabe, fehler: falsch } = stammZuEingabe(gesendet, version)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(falsch).join(' ') }); return }
    // Das Fenster muss im Klick aufgehen; die Adresse bekommt es, sobald es die Nummer gibt.
    const fenster = mitEtikett ? window.open('', '_blank') : null
    setLaeuft(true)
    try {
      const x = nummer === null ? await legePruefmittelAn(eingabe) : await aenderePruefmittel(nummer, eingabe)
      if (fenster) fenster.location.href = etikettenUrl([x.nummer])
      if (neu) {
        const offen = await legeZeugnisseAb('Pruefmittel', x.nummer, dateien)
        freigeben()
        meldeNachWechsel(`Prüfmittel ${x.nummer} angelegt.`, offen ?? (x.einsetzbar ? '' : 'Benutzt werden darf es erst nach der Erstprüfung.'))
        onOpen({ page: 'pruefmittel', nummer: x.nummer }, true)
        return
      }
      setP(x)
      setVersion(x.version)
      gesichert(gesendet, stammAus(x))
      setFehler({})
      setMeldung({ tone: 'positive', title: `Prüfmittel ${x.nummer} gesichert.` })
    } catch (e) {
      fenster?.close()
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      ablehnung(e, 'Nicht gesichert.')
    }
    setLaeuft(false)
  }
  const kalibriere = async (eingabe: object, zeugnisse: readonly File[], abschliessen: boolean) => {
    if (!p) return
    const { vorgang, pruefmittel: x } = await erfasseKalibrierung(p.nummer, eingabe)
    uebernimm(x)
    setKalibriert(false)
    const offen = await legeZeugnisseAb('Kalibriervorgang', vorgang, zeugnisse)
    setMeldung({ tone: offen ? 'warning' : 'positive', title: abschliessen ? `Kalibrierung ${vorgang} abgeschlossen.` : `Kalibrierung ${vorgang} festgehalten.`, text: offen ?? (abschliessen ? x.hindernis ?? (x.faelligAm ? `Frei bis ${formatDate(x.faelligAm)}.` : undefined) : 'Sie zählt, sobald sie bewertet ist.'), etikett: abschliessen ? etikettenUrl([x.nummer]) : undefined })
  }
  const begruende = async (frage: { titel: string; text: string; aktion: string; ton?: 'normal' }, was: (grund: string) => Promise<Pruefmittel>, titel: string) => {
    const grund = await frageText({ ...frage, feld: 'Grund', maxLength: 300 })
    if (grund !== null) await tue(() => was(grund), titel, 'Nicht ausgeführt.')
  }
  const liste: Route = nurAnzeigen ? { page: 'pruefmittelliste', nurAnzeigen } : { page: 'pruefmittelliste' }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    // Während eine Kalibrierung offen ist, gehört Strg+S ihrem Formular.
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !kalibriert) { e.preventDefault(); void sichern(neu) }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const pnr = p?.nummer
  const ladeAenderungen = useCallback((signal: AbortSignal) => getPruefmittelaenderungen(pnr ?? '', signal), [pnr])
  const handeln = p !== null && !nurAnzeigen
  const weg = p?.status === 'Ausgemustert'
  const kalibrierbar = handeln && !weg && p.klasse !== 'Hilfsmittel' && darf('pruefmittel.kalibrierung.erfassen')
  /** Wer nur sperren kann, steht an der Maschine: großes Ziel. */
  const werkstatt = nurLesen && !kalibrierbar
  const freizugeben = handeln && darf('pruefmittel.pruefmittel.freigeben') && (p.klasse === 'Hilfsmittel' ? p.status !== 'Frei' : p.status === 'Verloren' || (p.status === 'AusserHaus' && p.sendung?.stand !== 'Unterwegs') || weg)
  const offeneVorgaenge = p?.vorgaenge.filter((v) => v.status === 'Erfasst') ?? []
  /** Mit Messpunkten geht es ans Messprotokoll; was zum Labor muss, wird hier nur eingetragen. */
  const vomLabor = p?.sendung && p.sendung.kalibrierung === null && (p.sendung.stand === 'Unterwegs' || p.sendung.stand === 'Zurueck') ? p.sendung : null
  const messbar = kalibrierbar && p.plan.punkte.length > 0
  const zuerstMessen = messbar && !ausserHaus(p.weg)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Prüfmittel anlegen' : p ? `${p.nummer} ${p.bezeichnung}` : `Prüfmittel ${nummer}`}</h1>
            {p ? <Pruefmittelstatus p={p} /> : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {p && p.klasse !== 'Ueberwacht' ? <StatusBadge tone="information">{p.klasse === 'Normal' ? 'Nur zum Kalibrieren' : 'Nicht für Abnahme'}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{neu ? 'Typ wählen, Seriennummer eintragen, sichern' : p ? [p.typText, messbereich(p), p.seriennummer ? `Seriennummer ${p.seriennummer}` : null].filter(Boolean).join(' · ') || 'Angaben fehlen noch' : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {kalibriert ? null : (
              <>
                {neu && !nurLesen ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || laedt} onClick={() => void sichern(true)}>Sichern und Etikett drucken <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
                {neu && !nurLesen ? <button type="button" className="tw-btn" disabled={laeuft || laedt} onClick={() => void sichern(false)}>Nur sichern</button> : null}
                {p && !nurLesen ? <button type="button" className={geaendert || !kalibrierbar ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || laedt} onClick={() => void sichern(false)}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
                {messbar ? <a className={geaendert || !zuerstMessen ? 'tw-btn' : 'tw-btn tw-btn-emphasized'} href={hrefFor({ page: 'messprotokoll', nummer: p.nummer })}>{p.inArbeit ? 'Weiter messen' : zuerstMessen ? 'Kalibrieren' : 'Zwischenprüfen'}</a> : null}
                {kalibrierbar ? <button type="button" className={geaendert || zuerstMessen ? 'tw-btn' : 'tw-btn tw-btn-emphasized'} disabled={laeuft} onClick={() => { setMeldung(null); setKalibriert(true) }}>Kalibrierung eintragen</button> : null}
                {handeln && !weg && p.status !== 'Verloren' && darf('pruefmittel.pruefmittel.sperren') ? <button type="button" className={werkstatt ? 'tw-btn tw-btn-negative tw-rm-knopf' : 'tw-btn tw-btn-negative'} disabled={laeuft} onClick={() => setDialog('sperren')}>Sperren</button> : null}
                {handeln && p.uebersteuerbarBis && darf('pruefmittel.frist.uebersteuern') ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('uebersteuern')}>Frist übersteuern</button> : null}
                {freizugeben ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void begruende({ titel: `${p.nummer} ${p.klasse === 'Hilfsmittel' ? 'freigeben' : 'zurückholen'}?`, text: p.klasse === 'Hilfsmittel' ? 'Danach darf es wieder benutzt werden.' : 'Es bleibt gesperrt, bis eine Kalibrierung bestanden ist.', aktion: p.klasse === 'Hilfsmittel' ? 'Freigeben' : 'Zurückholen', ton: 'normal' }, (g) => gibFrei(p, g), p.klasse === 'Hilfsmittel' ? 'Freigegeben.' : 'Wieder da, bitte kalibrieren.')}>{p.klasse === 'Hilfsmittel' ? 'Freigeben' : 'Wieder da'}</button> : null}
                {p && !weg ? <a className="tw-btn" href={etikettenUrl([p.nummer])} target="_blank" rel="noreferrer">Etikett drucken</a> : null}
                {p && !nurAnzeigen && darf('pruefmittel.pruefmittel.anlegen') ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittel-anlegen', vorlage: p.nummer })}>Gleiches anlegen</a> : null}
                {p && nurAnzeigen && darf('pruefmittel.pruefmittel.aendern') ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittel', nummer: p.nummer })}>Ändern</a> : null}
                {p && !nurLesen && !weg ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void begruende({ titel: `${p.nummer} ausmustern?`, text: 'Es verschwindet aus der Liste und darf nicht mehr benutzt werden. Nachweise und Nummer bleiben.', aktion: 'Ausmustern' }, (g) => mustereAus(p, g), 'Ausgemustert.')}>Ausmustern</button> : null}
              </>
            )}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {p ? (
          <div className="tw-objhead-figures" aria-busy={laedt}>
            <Figure label="Fällig" value={p.faelligAm ? formatDate(p.faelligAm) : '–'} emphasized />
            <Figure label="Kalibriert" value={p.klasse === 'Hilfsmittel' ? 'ohne' : p.intervallMonate ? `alle ${p.intervallMonate} Monate` : '–'} />
          </div>
        ) : null}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setStoss((n) => n + 1) }}>Neu laden</button> : meldung.etikett ? <a className="tw-btn" href={meldung.etikett} target="_blank" rel="noreferrer">Etikett öffnen</a> : undefined}>{meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {p?.hindernis ? <MessageStrip tone="negative" title="Nicht benutzen.">{p.hindernis}</MessageStrip> : null}
          {p?.einsetzbar && p.uebersteuertBis && p.frist === 'Ueberfaellig' ? <MessageStrip tone="warning" title={`Frist übersteuert bis ${formatDate(p.uebersteuertBis)}.`}>{`${p.uebersteuertVon ?? ''}: ${p.uebersteuertGrund ?? ''}`}</MessageStrip> : null}
          {p && !weg && p.fehlt.length > 0 ? <MessageStrip tone="information" title="Angaben fehlen noch.">{`${p.fehlt.join(', ')}.${p.umgezogen ? ' Das Prüfmittel kommt aus den Betriebsmitteln.' : ''}`}</MessageStrip> : null}
          {nurLesen && !nurAnzeigen && !neu ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen am Stamm fehlt die Berechtigung.</MessageStrip> : null}
          {kalibriert && p ? (
            <Kalibrierformular start={vomLabor ? laborkalibrierung(p, vomLabor, ausserHaus(p.weg) ? p.weg : 'Extern') : neueKalibrierung(p, isoDate(new Date()))} version={p.version} einheit={p.einheit} grenze={grenztext(p)} neu onSichern={kalibriere} onNeuLaden={async () => uebernimm(await getPruefmittel(p.nummer))} onAbbrechen={() => setKalibriert(false)} />
          ) : nurLesen ? (p ? <Angaben p={p} /> : null) : (
            <form className="tw-form" aria-label="Prüfmittel" noValidate onSubmit={(e) => { e.preventDefault(); void sichern(neu) }}>
              <fieldset className="tw-fieldset-plain" disabled={laedt || fehlt || typen.length === 0 || (neu && laeuft)}>
                <Stammfelder form={form} setForm={setForm} fehler={fehler} setFehler={setFehler} typen={typen} einheiten={einheiten} p={p} />
              </fieldset>
              {/* Enter in einem Feld sichert. */}
              <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
            </form>
          )}
          {p ? <Aenderungen laden={ladeAenderungen} stand={`${p.nummer}-${p.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {neu && !nurLesen ? <Zeugniswahl dateien={dateien} setDateien={setDateien} laeuft={laeuft} /> : null}
          {p ? (
            <>
              {p.vorEinsatz ? <Card title="Vor jedem Benutzen" id="card-pm-einsatz"><p>{p.vorEinsatz}</p></Card> : null}
              {p.ausgegeben ? <MessageStrip tone="information" title={`Ausgegeben: ${werHat(p.ausgegeben)}.`} actions={!nurAnzeigen && darf('pruefmittel.ausgabe.buchen') ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittelausgabe' })}>Zurücknehmen</a> : undefined}>{`Seit ${zeitpunkt(p.ausgegeben.seit)}.`}</MessageStrip> : null}
              {p.sendung && p.sendung.stand !== 'Storniert' && (p.sendung.stand !== 'Zurueck' || p.sendung.kalibrierung === null) ? <MessageStrip tone="information" title={p.sendung.stand === 'Vorgesehen' ? `Vorgemerkt für ${p.sendung.nummer}.` : p.sendung.stand === 'Unterwegs' ? `Beim Labor${p.sendung.labor ? `: ${p.sendung.labor}` : ''}.` : p.sendung.stand === 'Zurueck' ? 'Zurück vom Labor, das Zeugnis fehlt noch.' : 'Kam vom Labor nicht zurück.'} actions={darf('pruefmittel.sendung.bearbeiten') ? <a className="tw-btn" href={hrefFor({ page: 'sendung', nummer: p.sendung.nummer })}>Sendung öffnen</a> : undefined}>{p.sendung.stand === 'Unterwegs' ? `${p.sendung.nummer}, zurück bis ${formatDate(p.sendung.ruecktermin)}.` : p.sendung.nummer}</MessageStrip> : null}
              {offeneVorgaenge.map((v) => <MessageStrip key={v.nummer} tone="warning" title={`${v.nummer} wartet auf die Bewertung.`} actions={<a className="tw-btn" href={hrefFor(v.mitProtokoll && kalibrierbar ? { page: 'messprotokoll', nummer: p.nummer } : { page: 'kalibrierung', nummer: v.nummer })}>Öffnen</a>}>{v.hinterlassen === 'NichtBestanden' && v.mitProtokoll ? 'Es ist durchgefallen und bis dahin gesperrt.' : 'Bis dahin gilt der alte Stand.'}</MessageStrip>)}
              <Card title="Kalibrierungen" id="card-pm-vorgaenge">
                {p.vorgaenge.length === 0 ? <p className="tw-muted">{p.klasse === 'Hilfsmittel' ? 'Hilfsmittel werden nicht kalibriert.' : p.umgezogen ? 'Noch keine. Die Fälligkeit stammt aus den Betriebsmitteln.' : 'Noch keine.'}</p> : (
                  <table className="tw-table" aria-labelledby="card-pm-vorgaenge">
                    <thead><tr><th scope="col">Datum</th><th scope="col">Anlass</th><th scope="col">Ergebnis</th></tr></thead>
                    <tbody>
                      {p.vorgaenge.map((v) => (
                        <tr key={v.nummer}>
                          <td data-tag><a className="tw-link" href={hrefFor({ page: 'kalibrierung', nummer: v.nummer })} aria-label={`Kalibrierung ${v.nummer} vom ${formatDate(v.datum)}`}>{formatDate(v.datum)}</a></td>
                          <td className="tw-cell-wrap">{ART[v.art]}</td>
                          <td className="tw-cell-wrap">{v.status === 'Abgeschlossen' && v.hinterlassen ? <StatusBadge tone={v.hinterlassen === 'Bestanden' ? 'positive' : 'negative'}>{URTEIL[v.hinterlassen]}</StatusBadge> : <StatusBadge tone={VORGANGSSTATUS[v.status].tone}>{VORGANGSSTATUS[v.status].text}</StatusBadge>}{v.status === 'Abgeschlossen' && v.vorgefunden === 'NichtBestanden' && v.hinterlassen === 'Bestanden' ? <span className="tw-caption tw-vo-unten">nach dem Justieren</span> : null}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
                {p.kostenEuro ? <p className="tw-caption tw-card-note">{`Kosten bisher ${mass(p.kostenEuro, '€')}`}</p> : null}
              </Card>
              {p.meldungen.length > 0 ? (
                <Card title="Meldungen" id="card-pm-meldungen">
                  <ul className="tw-list-plain">
                    {p.meldungen.map((m, i) => <li key={`${m.zeit}${i}`}><strong>{m.grundText}</strong>{m.text ? `: ${m.text}` : ''} {m.erledigtDurch ? null : <StatusBadge tone="negative">offen</StatusBadge>}<span className="tw-caption tw-vo-unten">{`${zeitpunkt(m.zeit)} ${m.von}${m.erledigtDurch ? ` · erledigt durch ${m.erledigtDurch}` : ''}`}</span></li>)}
                  </ul>
                </Card>
              ) : null}
              {kalibriert ? null : <Dokumentekarte objekt={{ modul: 'pruefmittel', objektart: 'Pruefmittel', schluessel: p.nummer }} nurLesen={Boolean(nurAnzeigen)} />}
            </>
          ) : null}
        </div>
      </div>
      {dialog === 'sperren' && p ? <Sperrdialog p={p} onAbbruch={() => setDialog(null)} onFertig={(x) => { uebernimm(x); setDialog(null); setMeldung({ tone: 'positive', title: `${x.nummer} ist gesperrt.`, text: 'Bitte beiseitelegen und kennzeichnen.', etikett: etikettenUrl([x.nummer]) }) }} /> : null}
      {dialog === 'uebersteuern' && p ? <Uebersteuerdialog p={p} onAbbruch={() => setDialog(null)} onFertig={(x) => { uebernimm(x); setDialog(null); setMeldung({ tone: 'positive', title: `${x.nummer} darf bis ${formatDate(x.uebersteuertBis ?? '')} benutzt werden.` }) }} /> : null}
    </div>
  )
}

/** Stamm ohne Eingabefelder, für alle, die nur nachsehen. */
function Angaben({ p }: { p: Pruefmittel }) {
  const zeilen: readonly (readonly [string, string | null | undefined])[] = [
    ['Typ', p.typText], ['Seriennummer', p.seriennummer], ['Hersteller', [p.hersteller, p.modell].filter(Boolean).join(' ')], ['Wofür', KLASSE[p.klasse]], ['Messbereich', messbereich(p)], ['Ablesbar auf', p.aufloesung === null ? null : mass(p.aufloesung, p.einheit)],
    ['Erlaubte Abweichung', grenztext(p)], ['Messpunkte', p.plan.punkte.length === 0 ? null : `${p.plan.punkte.map((x) => feldwert(x.soll)).join(' · ')} ${p.einheit ?? ''}`], ['Einschränkung', p.einschraenkung], ['Kalibrierung', p.klasse === 'Hilfsmittel' ? null : [WEG[p.weg], p.labor].filter(Boolean).join(', ')], ['Richtlinie', p.richtlinie], ['Arbeitsplatz', p.arbeitsplatz], ['Lagerort', p.standort],
    ['Gehört', p.eigentum === 'Kunde' ? `Kunde ${p.kunde ?? ''}` : p.eigentum === 'Mitarbeiter' ? `Mitarbeiter ${p.mitarbeiter ?? ''}` : null], ['Kennzeichnung des Eigentümers', p.fremdkennzeichnung], ['Angeschafft am', p.angeschafftAm ? formatDate(p.angeschafftAm) : null],
    ['Anschaffungswert', p.anschaffungswertEuro === undefined || p.anschaffungswertEuro === null ? null : mass(p.anschaffungswertEuro, '€')], ['Bemerkung', p.bemerkung],
  ]
  return (
    <Card title="Angaben" id="card-pm-angaben">
      <dl className="tw-va-angaben">
        <div><dt className="tw-label">Fällig</dt><dd data-tag><Faelligkeit p={p} /></dd></div>
        {zeilen.map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={label === 'Angeschafft am' || undefined}>{wert}</dd></div> : null))}
      </dl>
    </Card>
  )
}
