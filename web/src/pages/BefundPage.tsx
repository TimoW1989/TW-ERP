import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Entscheidung, Stueckesperren } from '../components/qualitaet/Entscheidung'
import { Reklamationswahl } from '../components/qualitaet/Reklamationswahl'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { sucheArtikelMitVorartikeln, sucheCharge } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { mitIndex, stueck } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { zeitpunkt } from '../lib/protokoll'
import {
  aendereBefund, befundformAus, BEFUNDSTATUS, bucheEntscheid, ENTSCHEID, ENTSCHEIDEN, ENTSCHEIDSTAND, ERTEILEN, geordnet, getBefund, getBefundaenderungen, gibFrei, HERKUNFT, LEERER_BEFUND, REKLAMATION, setzeSperre, sperrkarteUrl, VERURSACHER,
  type Befund, type Befundform, type Entscheid,
} from '../lib/qualitaet'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean }
const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const CHARGENSPALTEN = [{ kopf: 'Charge', mono: true }, { kopf: 'Artikel' }, { kopf: 'Rest', gedaempft: true }]
const VERURSACHERWAHL = Object.entries(VERURSACHER).map(([wert, text]) => ({ wert, text }))

/** Ein Befund (QM02, QM03): entscheiden, was mit den Teilen geschieht, sperren, freigeben und bei Bedarf reklamieren. */
export function BefundPage({ nummer, nurAnzeigen, onOpen }: { nummer: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [b, setB] = useState<Befund | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Befundform>(() => LEERER_BEFUND)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stoss, setStoss] = useState(0)
  const [reklamieren, setReklamieren] = useState(false)
  const uebernimm = useCallback((x: Befund) => { setB(x); laden(befundformAus(x)); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getBefund(nummer, ctrl.signal).then(uebernimm, (e: unknown) => {
      if (ctrl.signal.aborted) return
      const weg = e instanceof ApiError && e.status === 404
      setMeldung({ tone: 'negative', title: weg ? `Befund ${nummer} gibt es nicht.` : 'Befund nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [nummer, stoss, uebernimm])
  const entscheiden = darf(ENTSCHEIDEN) && !nurAnzeigen
  const aenderbar = entscheiden && b !== null && b.status !== 'Zurueckgenommen'
  const freigeben = useUngesichert(geaendert && aenderbar)
  const liste: Route = { page: 'qualitaetsliste', ...(nurAnzeigen ? { nurAnzeigen } : {}) }

  /** Offene Eingaben gehen vor jedem Schritt mit, sonst verwürfe sie das Übernehmen des neuen Stands. */
  const tue = async (was: (b: Befund) => Promise<Befund>, titel: string, ablehnen: string): Promise<boolean> => {
    if (laeuft || !b) return false
    setLaeuft(true)
    setMeldung(null)
    let gut = true
    try {
      let x = b
      if (geaendert && aenderbar) { x = await aendereBefund(b, form); uebernimm(x) }
      x = await was(x)
      uebernimm(x)
      setMeldung(x.hinweis ? { tone: 'warning', title: 'Gesichert, aber nicht ganz.', text: x.hinweis } : { tone: 'positive', title: titel })
    } catch (e) {
      gut = false
      const felder = e instanceof ApiError ? e.fields : {}
      if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
      setMeldung(ungewiss(e) ? { tone: 'warning', title: 'Keine Antwort vom Server.', text: 'Vielleicht ist es gebucht. Bitte neu laden, dann steht hier der Stand.', neuLaden: true }
        : { tone: 'negative', title: ablehnen, text: Object.values(felder).join(' ') || fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
    setLaeuft(false)
    return gut
  }
  const sichern = () => { if (geaendert && aenderbar) void tue((x) => Promise.resolve(x), 'Gesichert.', 'Nicht gesichert.') }
  const sperre = (auftrag: boolean, charge: boolean, titel: string) => tue((x) => setzeSperre(x, auftrag, charge), titel, 'Nicht geändert.')
  const gibAuftragFrei = async () => {
    if (!b || !(await bestaetige({ titel: 'Auftrag weiterlaufen lassen?', text: `Fertigungsauftrag ${b.fertigungsauftrag ?? ''} lässt sich dann wieder melden${b.offen > 0 ? '. Die Teile in Klärung bleiben dort, bis entschieden ist' : ''}.`, aktion: 'Weiterlaufen lassen', ton: 'normal' }))) return
    await sperre(false, b.chargeGesperrt, 'Der Auftrag läuft weiter.')
  }
  const gibChargeFrei = async () => {
    if (!b || !(await bestaetige({ titel: `Charge ${b.charge ?? ''} freigeben?`, text: 'Sie lässt sich dann wieder verwenden. Eine Sperre, die jemand in MSC2 gesetzt hat, bleibt.', aktion: 'Freigeben', ton: 'normal' }))) return
    await sperre(b.auftragGesperrt, false, 'Die Charge ist frei.')
  }
  const erteile = (x: Entscheid) => { void tue((y) => gibFrei(y, x.id, true), 'Sonderfreigabe erteilt.', 'Nicht erteilt.') }
  const lehneAb = async (x: Entscheid) => {
    const eigener = !x.darfErteilen
    const bemerkung = await frageText({ titel: eigener ? 'Antrag zurückziehen?' : 'Sonderfreigabe ablehnen?', text: 'Die Teile bleiben in Klärung, bis anders entschieden ist.', aktion: eigener ? 'Zurückziehen' : 'Ablehnen', feld: 'Begründung', maxLength: 300 })
    if (bemerkung !== null) await tue((y) => gibFrei(y, x.id, false, bemerkung), eigener ? 'Zurückgezogen.' : 'Abgelehnt.', 'Nicht geändert.')
  }
  const buche = (x: Entscheid) => { void tue((y) => bucheEntscheid(y, x.id), 'Gebucht.', 'Nicht gebucht.') }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && aenderbar) { e.preventDefault(); sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getBefundaenderungen(nummer, signal), [nummer])
  const setze = (teil: Partial<Befundform>) => { setForm((f) => ({ ...f, ...teil })); setFehler({}) }
  const offen = b !== null && (b.offen > 0 || (b.menge === null && b.status === 'Offen'))
  const fest = !aenderbar || laeuft
  const fehlerarten = b ? geordnet(b.gruende).map((g) => ({ wert: g.schluessel, text: g.bezeichnung })) : []
  // Gesperrte Gründe stehen nicht mehr zur Wahl, der des Befunds muss trotzdem lesbar sein.
  const fehlerwahl = b && !fehlerarten.some((f) => f.wert === b.fehlerart) ? [{ wert: b.fehlerart, text: b.fehler }, ...fehlerarten] : fehlerarten

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{`Befund ${nummer}`}</h1>
            {b ? <StatusBadge tone={BEFUNDSTATUS[b.status].tone}>{BEFUNDSTATUS[b.status].text}</StatusBadge> : null}
            {b?.auftragGesperrt ? <StatusBadge tone="negative">Auftrag angehalten</StatusBadge> : null}
            {b?.chargeGesperrt ? <StatusBadge tone="negative">Charge gesperrt</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{b ? [b.fehler, b.bezeichnung ?? null, mitIndex(b.artikel, b.index) || null].filter(Boolean).join(' · ') : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {aenderbar ? <button type="button" className={geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || !geaendert} onClick={sichern}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {b && (b.status === 'Offen' || b.status === 'Beantragt') ? <a className="tw-btn" href={sperrkarteUrl(b.nummer)} target="_blank" rel="noreferrer">Sperrkarte drucken</a> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {b ? <div className="tw-objhead-figures"><Figure label="Betroffen" value={b.menge === null ? 'noch offen' : formatNumber(b.menge, 0)} unit={b.menge === null ? undefined : 'St'} />{b.offen > 0 ? <Figure label="Zu entscheiden" value={formatNumber(b.offen, 0)} unit="St" emphasized /> : null}</div> : null}
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStoss((n) => n + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip></div> : null}
      </header>
      {b ? (
        <div className="tw-objbody">
          <div className="tw-col-main">
            {entscheiden && offen ? <Entscheidung key={`${b.nummer}-${b.version}`} b={b} laeuft={laeuft} fehler={fehler} tue={tue} /> : null}
            {b.entscheide.length > 0 ? (
              <Card title="Entschieden" id="card-qb-entscheide">
                <ul className="tw-list-plain tw-qm-entscheide">
                  {b.entscheide.map((x) => (
                    <li key={x.id}>
                      <div className="tw-qm-entscheid">
                        <strong>{x.menge === null ? ENTSCHEID[x.art] : `${stueck(x.menge)} ${ENTSCHEID[x.art]}`}</strong>
                        <StatusBadge tone={ENTSCHEIDSTAND[x.stand].tone}>{ENTSCHEIDSTAND[x.stand].text}</StatusBadge>
                        {x.stand === 'Beantragt' && darf(ERTEILEN) && !nurAnzeigen ? (
                          x.darfErteilen ? <><button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => erteile(x)}>Freigeben</button><button type="button" className="tw-btn" disabled={laeuft} onClick={() => void lehneAb(x)}>Ablehnen</button></>
                            : <><span className="tw-caption">Eine zweite Person muss freigeben.</span><button type="button" className="tw-btn" disabled={laeuft} onClick={() => void lehneAb(x)}>Zurückziehen</button></>
                        ) : null}
                        {x.stand === 'Vorgemerkt' && entscheiden ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => buche(x)}>Jetzt buchen</button> : null}
                      </div>
                      {x.grund || x.auflage ? <p className="tw-of-text">{[x.grund, x.auflage].filter(Boolean).join('. ')}</p> : null}
                      {x.bemerkung ? <p className="tw-of-text">{x.bemerkung}</p> : null}
                      <p className="tw-caption">{[x.beantragtVon ? `beantragt von ${x.beantragtVon}${x.beantragtAm ? `, ${zeitpunkt(x.beantragtAm)}` : ''}` : null, x.entschiedenVon ? `${x.art === 'Sonderfreigabe' ? (x.stand === 'Abgelehnt' ? 'abgelehnt' : 'freigegeben') : 'entschieden'} von ${x.entschiedenVon}${x.entschiedenAm ? `, ${zeitpunkt(x.entschiedenAm)}` : ''}` : null, x.allein ? 'ohne zweite Person' : null, x.ohneBuchung ? 'nur vermerkt, in der Fertigung war nichts zu buchen' : null].filter(Boolean).join(' · ')}</p>
                    </li>
                  ))}
                </ul>
              </Card>
            ) : null}
            {entscheiden && b.arbeitsgaenge.length > 0 ? <Stueckesperren key={`sperre-${b.version}`} b={b} laeuft={laeuft} fehler={fehler} tue={tue} /> : null}
            <Card title="Was ist los" id="card-qb-angaben">
              <form className="tw-form" aria-label="Befund" noValidate onSubmit={(e) => { e.preventDefault(); sichern() }}>
                <fieldset className="tw-qm-fieldset" disabled={fest}>
                  <div className="tw-form-grid">
                    <Field id="qb-fehlerart" label="Fehler" error={fehler.fehlerart} hint={b.herkunft === 'Rueckmeldung' ? 'Kommt aus der Rückmeldung; berichtigen in CO02' : undefined}><Auswahlliste id="qb-fehlerart" disabled={fest || b.herkunft === 'Rueckmeldung'} value={form.fehlerart} eintraege={fehlerwahl} onChange={(e) => setze({ fehlerart: e.target.value })} {...fieldAria('qb-fehlerart', fehler.fehlerart, b.herkunft === 'Rueckmeldung' ? 'hint' : undefined)} /></Field>
                    <Field id="qb-verursacher" label="Verursacht durch" error={fehler.verursacher}><Auswahlliste id="qb-verursacher" disabled={fest} value={form.verursacher} eintraege={VERURSACHERWAHL} onChange={(e) => setze({ verursacher: e.target.value })} {...fieldAria('qb-verursacher', fehler.verursacher)} /></Field>
                    {b.fertigungsauftrag ? null : (
                      <>
                        <Field id="qb-artikel" label="Artikel" error={fehler.artikel}><Auswahlliste id="qb-artikel" disabled={fest} freitext lade={darf('material.artikel.sehen') ? sucheArtikelMitVorartikeln : undefined} spalten={ARTIKELSPALTEN} value={form.artikel} maxLength={20} keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value })} {...fieldAria('qb-artikel', fehler.artikel)} /></Field>
                        <Field id="qb-index" label="Index" error={fehler.index}><input id="qb-index" className="tw-input" autoComplete="off" maxLength={20} value={form.index} onChange={(e) => setze({ index: e.target.value })} {...fieldAria('qb-index', fehler.index)} /></Field>
                      </>
                    )}
                    <Field id="qb-charge" label="Materialcharge" error={fehler.charge} hint="Falls es am Material liegt"><Auswahlliste id="qb-charge" disabled={fest || b.chargeGesperrt} freitext lade={darf('material.charge.sehen') ? sucheCharge : undefined} spalten={CHARGENSPALTEN} value={form.charge} maxLength={40} keineTreffer="Keine Charge gefunden." onChange={(e) => setze({ charge: e.target.value })} {...fieldAria('qb-charge', fehler.charge, 'hint')} /></Field>
                    <Field id="qb-beschreibung" label="Beschreibung" wide error={fehler.beschreibung}><textarea id="qb-beschreibung" className="tw-input tw-qm-text" rows={3} maxLength={2000} value={form.beschreibung} onChange={(e) => setze({ beschreibung: e.target.value })} {...fieldAria('qb-beschreibung', fehler.beschreibung)} /></Field>
                  </div>
                </fieldset>
                <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
              </form>
            </Card>
            <Dokumentekarte objekt={{ modul: 'qualitaet', objektart: 'Befund', schluessel: b.nummer }} titel="Fotos und Dokumente" nurLesen={Boolean(nurAnzeigen)} />
            <Aenderungen laden={ladeAenderungen} stand={`${b.nummer}-${b.version}`} />
          </div>
          <div className="tw-col-side">
            <Card title="Woher" id="card-qb-woher">
              <dl className="tw-va-angaben">
                <div><dt className="tw-label">Gemeldet</dt><dd data-tag>{`${zeitpunkt(b.gemeldetAm)}${b.gemeldetVon ? `, ${b.gemeldetVon}` : ''}`}</dd></div>
                <div><dt className="tw-label">Über</dt><dd>{HERKUNFT[b.herkunft]}</dd></div>
                {b.fertigungsauftrag ? <div><dt className="tw-label">Fertigungsauftrag</dt><dd>{darf('fertigung.auftrag.sehen') ? <a className="tw-link tw-mono" href={hrefFor({ page: 'fertigungsauftrag', nummer: b.fertigungsauftrag })}>{b.fertigungsauftrag}</a> : b.fertigungsauftrag}{b.arbeitsgang ? `, Arbeitsgang ${b.arbeitsgang}${b.arbeitsplatz ? ` an ${b.arbeitsplatz}` : ''}` : ''}</dd></div> : null}
              </dl>
            </Card>
            {entscheiden && (b.status === 'Zurueckgenommen' ? b.chargeGesperrt : b.fertigungsauftrag || b.charge) ? (
              <Card title="Anhalten" id="card-qb-sperre">
                <div className="tw-qm-sperren">
                  {b.fertigungsauftrag && b.status !== 'Zurueckgenommen' ? (b.auftragGesperrt ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void gibAuftragFrei()}>Auftrag weiterlaufen lassen</button>
                    : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sperre(true, b.chargeGesperrt, 'Der Auftrag ist angehalten.')}>Auftrag anhalten</button>) : null}
                  {b.charge ? (b.chargeGesperrt ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void gibChargeFrei()}>Charge freigeben</button>
                    : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sperre(b.auftragGesperrt, true, 'Die Charge ist gesperrt.')}>{`Charge ${b.charge} sperren`}</button>) : null}
                  <p className="tw-caption">{b.charge ? 'Eine gesperrte Charge lässt sich nirgends mehr verwenden.' : 'Ein angehaltener Auftrag lässt sich nicht weiter melden.'}</p>
                </div>
              </Card>
            ) : null}
            {b.reklamation ? <Card title="Reklamation" id="card-qb-reklamation"><a className="tw-link tw-mono" href={hrefFor({ page: 'reklamation', nummer: b.reklamation, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>{b.reklamation}</a></Card>
              : darf(REKLAMATION) && !nurAnzeigen && b.status !== 'Zurueckgenommen' ? <Card title="Reklamation" id="card-qb-reklamation"><div className="tw-qm-sperren"><button type="button" className="tw-btn" disabled={laeuft || geaendert} onClick={() => setReklamieren(true)}>Reklamieren</button><p className="tw-caption">{geaendert ? 'Bitte zuerst sichern.' : 'An den Lieferanten, vom Kunden oder intern, mit Maßnahmen und 8D-Bericht.'}</p></div></Card> : null}
            <Rueckfragenkarte objekt={{ modul: 'qualitaet', objektart: 'Befund', schluessel: b.nummer }} stand={`${b.status}-${b.version}`} />
          </div>
        </div>
      ) : null}
      {reklamieren && b ? <Reklamationswahl b={b} onAbbruch={() => setReklamieren(false)} onFertig={(x) => { freigeben(); meldeNachWechsel(`${b.nummer} gehört zu Reklamation ${x}.`); onOpen({ page: 'reklamation', nummer: x }) }} /> : null}
    </div>
  )
}
