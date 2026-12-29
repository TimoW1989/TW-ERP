import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Staffeltabelle } from '../components/preise/Staffeltabelle'
import { Freigabekarte } from '../components/preise/Freigabekarte'
import { fertigtext, Vereinbarungsdialog } from '../components/preise/Vereinbarungsdialog'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { STAND, type Feldfehler } from '../lib/preise'
import { zeitpunkt } from '../lib/protokoll'
import { beendeVereinbarung, belegziel, getVereinbarung, getFreigabeansicht, getVereinbarungAenderungen, gibVereinbarungFrei, gibVereinbarungZurueck, type Freigabeansicht, type Vereinbarung } from '../lib/preispflege'
import { frageText } from '../lib/rueckfrage'
import { berechtigungFuer, hrefFor, type Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'

/** Eine Vereinbarung (VK19): Preis, Zeitraum, Herkunft und Freigabe. Gilt sie, ist der Inhalt fest; solange sie wartet, lässt sie sich ändern. */
export function VereinbarungPage({ nummer, onOpen }: { nummer: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [v, setV] = useState<Vereinbarung | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [beenden, setBeenden] = useState(false)
  const [dialog, setDialog] = useState<'aendern' | 'neu' | null>(null)
  const [ansicht, setAnsicht] = useState<Freigabeansicht | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getVereinbarung(nummer, ctrl.signal).then(
      (x) => { if (x) setV(x); else setMeldung({ tone: 'negative', title: `Die Vereinbarung ${nummer} gibt es nicht.`, text: 'Die Nummer prüfen oder in der Liste suchen.' }) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vereinbarung nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer])
  const id = v?.id ?? ''
  const version = v?.version ?? 0
  useEffect(() => {
    if (!id) return
    const ctrl = new AbortController()
    getFreigabeansicht(id, ctrl.signal).then(setAnsicht, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vergleich mit dem Standardpreis nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [id, version])
  const nichtGilt = v?.stand === 'WartetAufFreigabe' || v?.stand === 'Zurueckgegeben'
  const entscheide = async (frei: boolean) => {
    if (!v || laeuft) return
    const grund = frei ? '' : await frageText({ titel: `${v.nummer} zurückgeben`, text: 'Der Vertrieb bekommt eine Aufgabe und sieht den Grund hier. Bis zu einer Freigabe gilt der bisherige Preis.', aktion: 'Zurückgeben', feld: 'Was muss sich ändern?', maxLength: 200 })
    if (grund === null) return
    setLaeuft(true)
    try {
      const x = frei ? await gibVereinbarungFrei(v) : await gibVereinbarungZurueck(v, grund)
      setAnsicht(x)
      setV(x.vereinbarung)
      setMeldung(frei ? { tone: 'positive', title: `${v.nummer} freigegeben.`, text: x.vereinbarung.gueltigAb > isoDate(new Date()) ? `Sie gilt ab ${formatDate(x.vereinbarung.gueltigAb)}.` : 'Sie gilt ab sofort.' } : { tone: 'information', title: `${v.nummer} zurückgegeben.`, text: 'Sie liegt wieder beim Vertrieb.' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: frei ? 'Nicht freigegeben.' : 'Nicht zurückgegeben.', text: e instanceof ApiError && e.status === 409 ? `${fehlertext(e)} Bitte die Seite neu öffnen und noch einmal ansehen.` : fehlertext(e) })
    } finally { setLaeuft(false) }
  }
  const ladeAenderungen = useCallback((signal: AbortSignal) => getVereinbarungAenderungen(id, signal), [id])
  const ziel = v ? belegziel(v) : null
  const recht = ziel ? berechtigungFuer(ziel) : null
  const offen = v?.stand === 'Gueltig' || v?.stand === 'Abgeloest' || v?.stand === 'Kuenftig'
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">Vereinbarter Preis {nummer}</h1>
            {v ? <StatusBadge tone={STAND[v.stand].tone}>{STAND[v.stand].text}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">Gilt nur für diesen Kunden und Artikel und geht Preisblatt und Standardpreis vor <span className="tw-mono">VK19</span></p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {v && ansicht?.entscheiden ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void entscheide(true)}>Freigeben</button> : null}
            {v && ansicht?.entscheiden ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void entscheide(false)}>Zurückgeben …</button> : null}
            {v && nichtGilt && darf('preise.vereinbarung.aendern') ? <button type="button" className={`tw-btn${v.stand === 'Zurueckgegeben' ? ' tw-btn-emphasized' : ''}`} disabled={laeuft} onClick={() => setDialog('aendern')}>Ändern …</button> : null}
            {v && offen && darf('preise.vereinbarung.aendern') ? <button type="button" className="tw-btn" onClick={() => setDialog('neu')}>Neuen Preis vereinbaren …</button> : null}
            {v && v.stand !== 'Zurueckgezogen' && darf('preise.vereinbarung.aendern') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => setBeenden(true)}>{offen ? 'Beenden' : 'Zurückziehen'}</button> : null}
            <a className="tw-btn tw-btn-transparent" href={hrefFor({ page: 'vereinbarungen' })}>Zur Liste</a>
          </div>
        </div>
      </header>
      <div className="tw-objbody tw-vk-body">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {v?.abgeloestDurch ? <MessageStrip tone="information" title="Abgelöst.">Der Kunde zahlt nach <a className="tw-link" href={hrefFor({ page: 'vereinbarung', nummer: v.abgeloestDurch })}>{v.abgeloestDurch}</a>. Endet sie vorher, gilt wieder diese.</MessageStrip> : null}
          {v?.endegrund ? <MessageStrip tone="warning" title={v.stand === 'Zurueckgezogen' ? 'Zurückgezogen.' : 'Vorzeitig beendet.'}>{v.endegrund}</MessageStrip> : null}
          {v && ansicht ? <Freigabekarte ansicht={ansicht} v={v} /> : null}
          {v ? (
            <Card title="Vereinbarung" id="card-vb">
              <dl className="tw-vk-daten">
                <dt>Kunde</dt>
                <dd>{darf('partner.stamm.sehen') ? <a className="tw-link" href={hrefFor({ page: 'partner', nummer: v.kunde, nurAnzeigen: true })}>{v.kunde} {v.kundenname}</a> : `${v.kunde} ${v.kundenname}`}</dd>
                <dt>Artikel</dt>
                <dd>{darf('material.artikel.sehen') ? <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: v.artikel, nurAnzeigen: true })}>{v.artikel} {v.artikelBezeichnung ?? ''}</a> : v.artikel}{v.index ? `, nur Index ${v.index}` : ''}</dd>
                <dt>Preis</dt>
                <dd><Staffeltabelle staffel={v.stufen} basis={v.einheit} preismenge={v.preismenge} waehrung={v.waehrung} /></dd>
                <dt>Gültig</dt>
                <dd>ab {formatDate(v.gueltigAb)}{v.gueltigBis ? ` bis ${formatDate(v.gueltigBis)}, beide Tage eingeschlossen` : ', unbefristet'}</dd>
                <dt>Vereinbart in</dt>
                <dd>{ziel && (!recht || darf(recht)) ? <a className="tw-link" href={hrefFor(ziel)}>{v.beleg}</a> : v.beleg}</dd>
                {v.bemerkung ? <><dt>Bemerkung</dt><dd>{v.bemerkung}</dd></> : null}
                <dt>Angelegt von</dt>
                <dd>{v.erstelltVon}{v.erstelltAm ? <span data-geaendert>, {zeitpunkt(v.erstelltAm)}</span> : null}{v.geaendertVon ? `; geändert von ${v.geaendertVon}` : ''}</dd>
              </dl>
            </Card>
          ) : null}
          {v ? <Aenderungen laden={ladeAenderungen} stand={`${v.id}-${v.version}`} /> : null}
        </div>
      </div>
      {dialog && v ? (
        <Vereinbarungsdialog kunde={v.kunde} vorlage={v} aendern={dialog === 'aendern'} onAbbruch={() => setDialog(null)} onFertig={(x) => {
          setDialog(null)
          if (x.nummer !== v.nummer) { meldeNachWechsel(`Vereinbarung ${x.nummer} angelegt.`, fertigtext(x)); onOpen({ page: 'vereinbarung', nummer: x.nummer }); return }
          setMeldung({ tone: x.wartet ? 'information' : 'positive', title: `${x.nummer} geändert.`, text: fertigtext(x) })
          getVereinbarung(nummer).then((neu) => { if (neu) setV(neu) }, (e: unknown) => setMeldung({ tone: 'negative', title: 'Vereinbarung nicht geladen.', text: fehlertext(e) }))
        }} />
      ) : null}
      {beenden && v ? <Beendendialog v={v} offen={offen} onAbbruch={() => setBeenden(false)} onFertig={(x) => { setBeenden(false); setV(x); setMeldung({ tone: 'positive', title: x.stand === 'Zurueckgezogen' ? `${x.nummer} zurückgezogen.` : `${x.nummer} endet am ${formatDate(x.gueltigBis ?? '')}.`, text: 'Danach gilt wieder das Preisblatt oder der Standardpreis.' }) }} /> : null}
    </div>
  )
}

function Beendendialog({ v, offen, onFertig, onAbbruch }: { v: Vereinbarung; offen: boolean; onFertig: (v: Vereinbarung) => void; onAbbruch: () => void }) {
  const heute = isoDate(new Date())
  const [ganz, setGanz] = useState(!offen)
  const [tag, setTag] = useState(v.gueltigAb > heute ? v.gueltigAb : heute)
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async () => {
    if (laeuft) return
    if (!ganz && !tag) { mitFehlerfokus(() => setFehler({ letzterTag: 'Bitte den letzten Tag angeben.' })); return }
    setLaeuft(true)
    try { onFertig(await beendeVereinbarung(v, ganz ? null : tag, grund)) } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(Object.keys(felder).length > 0 ? felder : { grund: fehlertext(e) }))
    }
  }
  return (
    <Dialog id="vb-ende" formular titel={`${v.nummer} ${offen ? 'beenden' : 'zurückziehen'}`} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {offen ? (
          <fieldset className="tw-vk-ende">
            <legend className="tw-visually-hidden">Wie beenden</legend>
            <label className="tw-check"><input type="radio" name="vb-ende" checked={!ganz} onChange={() => setGanz(false)} />Zu einem Tag beenden; bis dahin gilt der Preis</label>
            <label className="tw-check"><input type="radio" name="vb-ende" checked={ganz} onChange={() => setGanz(true)} />Ganz zurückziehen, auch für vergangene Tage (z. B. falscher Preis)</label>
          </fieldset>
        ) : <p>Sie gilt danach auch für vergangene Tage nicht mehr.</p>}
        <div className="tw-form-grid">
          {ganz ? null : (
            <Field id="vb-letzterTag" label="Letzter Tag" required error={fehler.letzterTag}>
              <input id="vb-letzterTag" className="tw-input" type="date" aria-required value={tag} onChange={(e) => { setTag(e.target.value); setFehler({}) }} {...fieldAria('vb-letzterTag', fehler.letzterTag)} />
            </Field>
          )}
          <Field id="vb-grund" label="Grund" required wide error={fehler.grund}>
            <input id="vb-grund" className="tw-input" maxLength={200} autoComplete="off" aria-required value={grund} data-startfokus onChange={(e) => { setGrund(e.target.value); setFehler({}) }} {...fieldAria('vb-grund', fehler.grund)} />
          </Field>
        </div>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-negative" disabled={laeuft}>{ganz ? 'Zurückziehen' : 'Beenden'}</button>
        </div>
      </form>
    </Dialog>
  )
}
