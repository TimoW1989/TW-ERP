import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { Preismatrix, Preismatrixansicht } from '../components/preise/Preismatrix'
import { Preiszeilen, Preiszeilenansicht, useStamm } from '../components/preise/Preiszeilen'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { preislistenbezug } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import {
  createPreisliste, deletePreisliste, fehlerImFormular, fehlerzusammenfassung, formularAus, formularZuEingabe, getPreiseinstellung, getPreisliste, getPreislisteAenderungen, gibFrei, istLeer, leereListe, neueVersion, preislistePdf, STAND, updatePreisliste, zieheZurueck,
  type Feldfehler, type Preisbasis, type Preisliste, type PreislisteFormular, type ZeileFormular,
} from '../lib/preise'
import { abloesetext, freigabefolgen } from '../lib/preislistenfolgen'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel, schliesseSeitenmeldung } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
/** Was nicht mehr gilt, gibt es nicht mehr als PDF für den Kunden. */
const MIT_PDF: ReadonlySet<Preisliste['stand']> = new Set<Preisliste['stand']>(['Entwurf', 'Kuenftig', 'Gueltig'])
type Kopffeld = 'bezeichnung' | 'waehrung' | 'gueltigAb' | 'gueltigBis' | 'bemerkung'

/** Preisliste anlegen (VK11, ohne `nummer`), ändern (VK12) und anzeigen (VK13). Nur Entwürfe sind änderbar; alles andere geht über eine neue Version. */
export function PreislistePage({ nummer, version, nurAnzeigen, onOpen }: { nummer?: string; version?: number; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('preise.liste.aendern')
  const neu = nummer === undefined
  const [l, setL] = useState<Preisliste | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<PreislisteFormular>(leereListe)
  const entwurf = neu || l?.stand === 'Entwurf'
  const nurLesen = Boolean(nurAnzeigen) || !aendern || !entwurf
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stand, setStand] = useState(0)
  const [basis, setBasis] = useState<Preisbasis>('KG')
  const [matrix, setMatrix] = useState(false)
  const { werkstoffe } = useStamm()

  useEffect(() => {
    if (nummer === undefined) return
    const ctrl = new AbortController()
    getPreisliste(nummer, version, ctrl.signal).then(
      (x) => { setL(x); laden(formularAus(x)); setFehler({}) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Die Preisliste ${nummer}${version ? `/${version}` : ''} gibt es nicht.` : 'Preisliste nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer, version, stand, laden])
  useEffect(() => {
    const ctrl = new AbortController()
    if (!nurLesen) getPreiseinstellung(ctrl.signal).then((e) => setBasis(e.basisvorgabe), () => undefined)
    return () => ctrl.abort()
  }, [nurLesen])

  const kennung = l ? `${l.nummer}/${l.versionsnummer}` : ''
  const route = (x: Preisliste): Route => ({ page: 'preisliste', nummer: x.nummer, version: x.versionsnummer })
  const melde = (e: unknown, titel: string) => {
    const konflikt = e instanceof ApiError && e.status === 409
    setMeldung({ tone: 'negative', title: titel, text: fehlertext(e), neuLaden: konflikt })
  }

  /** Sichert den Entwurf; null, wenn etwas nicht stimmt (Fehler und Meldung stehen dann da). */
  const sichere = async (): Promise<Preisliste | null> => {
    const { eingabe, fehler: hier, zeilennummern } = formularZuEingabe(form, l?.version ?? 0)
    const zeige = (f: Feldfehler) => {
      mitFehlerfokus(() => setFehler(f))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlerzusammenfassung(f) })
    }
    if (Object.keys(hier).length > 0) { zeige(hier); return null }
    try {
      const x = l ? await updatePreisliste(l.id, eingabe) : await createPreisliste(eingabe)
      setFehler({})
      return x
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) zeige(fehlerImFormular(e.fields, zeilennummern))
      else melde(e, 'Nicht gesichert.')
      return null
    }
  }
  const uebernimm = (x: Preisliste, titel: string, text: string) => {
    setL(x)
    laden(formularAus(x))
    // „angelegt, wirkt erst nach der Freigabe“ stimmt jetzt nicht mehr.
    schliesseSeitenmeldung()
    setMeldung({ tone: 'positive', title: titel, text })
  }
  /** Eine Aktion zur Zeit; ein zweiter Klick wartet nicht, er zählt nicht. */
  const einmal = async (tu: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try { await tu() } finally { setLaeuft(false) }
  }
  const sichern = () => einmal(async () => {
    if (nurLesen || (!neu && !l)) return
    const x = await sichere()
    if (!x) return
    const text = darf('preise.liste.freigeben') ? 'Sie wirkt erst nach der Freigabe.' : 'Sie wirkt erst, wenn sie jemand mit dem Recht dazu freigibt.'
    if (!neu) { uebernimm(x, `Entwurf ${x.nummer}/${x.versionsnummer} gesichert.`, text); return }
    freigeben()
    meldeNachWechsel(`Preisliste ${x.nummer} angelegt.`, text)
    onOpen(route(x))
  })
  const gebeFrei = () => einmal(async () => {
    if (!l) return
    const x = geaendert ? await sichere() : l
    if (!x) return
    if (x !== l) { setL(x); laden(formularAus(x)) }
    const heute = isoDate(new Date())
    const abloesung = abloesetext(x)
    // Ohne die Einstellung nennt die Rückfrage, wo sie steht.
    const ablauf = x.kunde === null ? null : await getPreiseinstellung().then((e) => e.abgelaufenesKundenblatt, () => null)
    const folgen = freigabefolgen(x, ablauf, heute)
    const vorbei = x.gueltigBis !== null && x.gueltigBis < heute ? 'Der Zeitraum ist schon vorbei: Heute gilt sie nicht. ' : ''
    if (!(await bestaetige({ titel: `Preisliste ${x.nummer}/${x.versionsnummer} freigeben?`, text: `${vorbei}Sie gilt ab ${formatDate(x.gueltigAb)}${x.gueltigBis ? ` bis ${formatDate(x.gueltigBis)}` : ''}${abloesung ? ` und ${abloesung}` : ''}. Danach lässt sie sich nicht mehr ändern.`, aktion: 'Freigeben', ton: 'normal', ...(folgen.length > 0 ? { liste: { titel: 'Was dann gilt', zeilen: folgen } } : {}) }))) return
    try {
      const frei = await gibFrei(x)
      uebernimm(frei, `Preisliste ${frei.nummer}/${frei.versionsnummer} freigegeben.`, `Gültig ab ${formatDate(frei.gueltigAb)}.`)
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) { mitFehlerfokus(() => setFehler(e.fields)); setMeldung({ tone: 'negative', title: 'Nicht freigegeben.', text: fehlerzusammenfassung(e.fields) }) } else melde(e, 'Nicht freigegeben.')
    }
  })
  const legeVersionAn = () => einmal(async () => {
    if (!l) return
    try {
      const x = await neueVersion(l)
      meldeNachWechsel(`Version ${x.nummer}/${x.versionsnummer} angelegt.`, `Kopie von Version ${l.versionsnummer}. „Gültig ab“ und Preise anpassen, dann freigeben.`)
      onOpen(route(x))
    } catch (e) { melde(e, 'Keine neue Version.') }
  })
  const zurueckziehen = () => einmal(async () => {
    if (!l) return
    const grund = await frageText({ titel: `Preisliste ${kennung} zurückziehen`, text: 'Sie wirkt sofort nicht mehr, auch nicht für zurückliegende Tage. Es gilt wieder die Version davor.', aktion: 'Zurückziehen', feld: 'Grund', maxLength: 200 })
    if (grund === null) return
    try { uebernimm(await zieheZurueck(l, grund), `Preisliste ${kennung} zurückgezogen.`, grund) } catch (e) { melde(e, 'Nicht zurückgezogen.') }
  })
  const loesche = () => einmal(async () => {
    if (!l || !(await bestaetige({ titel: `Entwurf ${kennung} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deletePreisliste(l)
      freigeben()
      meldeNachWechsel(`Entwurf ${kennung} gelöscht.`)
      onOpen({ page: 'preislisten' })
    } catch (e) { melde(e, 'Nicht gelöscht.') }
  })

  const liste: Route = { page: 'preislisten', ...(nurAnzeigen ? { nurAnzeigen } : {}) }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const id = l?.id ?? ''
  const ladeAenderungen = useCallback((signal: AbortSignal) => getPreislisteAenderungen(id, signal), [id])
  const setze = (feld: keyof Omit<PreislisteFormular, 'zeilen'>, wert: string) => {
    setForm((f) => ({ ...f, [feld]: wert }))
    if (fehler[feld]) setFehler((x) => ({ ...x, [feld]: undefined }))
  }
  const feld = (name: Kopffeld, label: string, mehr: { type?: string; max?: number; hint?: string; required?: boolean; wide?: boolean; short?: boolean; start?: boolean } = {}) => (
    <Field id={`vk-${name}`} label={label} error={fehler[name]} hint={mehr.hint} required={mehr.required} wide={mehr.wide} short={mehr.short}>
      <input id={`vk-${name}`} className="tw-input" type={mehr.type} maxLength={mehr.max} autoComplete="off" aria-required={mehr.required || undefined} value={form[name]} onChange={(e) => setze(name, e.target.value)} {...fieldAria(`vk-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const waehrung = nurLesen ? (l?.waehrung ?? 'EUR') : form.waehrung.trim().toUpperCase()
  const artikelpreise = l?.zeilen.filter((z) => z.artikel !== null) ?? []
  const ohneMatrix = form.zeilen.filter((z) => !istLeer(z) && (z.art === 'artikel' || !z.werkstoff)).length
  const aendereZeilen = (f: (alt: ZeileFormular[]) => ZeileFormular[]) => {
    setForm((alt) => ({ ...alt, zeilen: f(alt.zeilen) }))
    setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('zeilen'))))
  }
  const geltung = l ? (l.kunde ? `${l.kunde} ${l.kundenname ?? ''}` : 'alle Kunden') : ''
  const freigabeErlaubt = darf('preise.liste.freigeben') && l?.stand === 'Entwurf' && !nurAnzeigen
  const lebend = l && l.stand !== 'Entwurf' && l.stand !== 'Zurueckgezogen'
  const offenerEntwurf = l?.versionen.find((v) => v.stand === 'Entwurf' && v.versionsnummer !== l.versionsnummer)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Preisliste anlegen' : l ? `${kennung} ${l.bezeichnung}` : `Preisliste ${nummer}`}</h1>
            {l ? <StatusBadge tone={STAND[l.stand].tone}>{STAND[l.stand].text}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? <>Entwurf, wirkt erst nach der Freigabe <span className="tw-mono">VK11</span></> : <>{nurAnzeigen || !aendern ? 'Preisliste anzeigen' : 'Preisliste ändern'} <span className="tw-mono">{nurAnzeigen || !aendern ? 'VK13' : 'VK12'}</span></>}
            {l ? ` · gilt für ${geltung}, ab ${formatDate(l.gueltigAb)}${l.gueltigBis ? ` bis ${formatDate(l.gueltigBis)}` : ''} · angelegt von ${l.erstelltVon}` : null}
            {l?.freigegebenVon && l.freigegebenAm ? ` · freigegeben ${formatTag(l.freigegebenAm)} von ${l.freigegebenVon}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : <button type="button" className="tw-btn tw-btn-emphasized" disabled={(!neu && !l) || laeuft} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>}
            {freigabeErlaubt ? <button type="button" className="tw-btn" data-hauptaktion disabled={laeuft || l.freigabeDurchAndere} title={l.freigabeDurchAndere ? 'Freigeben muss jemand anderes, weil diese Version von dir ist.' : undefined} onClick={() => void gebeFrei()}>Freigeben</button> : null}
            {l && nurAnzeigen && aendern ? <a className="tw-btn" href={hrefFor(route(l))}>Ändern</a> : null}
            {lebend && aendern && !nurAnzeigen ? (offenerEntwurf ? <a className="tw-btn" href={hrefFor({ page: 'preisliste', nummer: l.nummer, version: offenerEntwurf.versionsnummer })}>Zum Entwurf {offenerEntwurf.versionsnummer}</a> : <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void legeVersionAn()}>Neue Version</button>) : null}
            {lebend && darf('preise.liste.freigeben') && !nurAnzeigen ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void zurueckziehen()}>Zurückziehen</button> : null}
            {l && !nurLesen ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void loesche()}>Löschen</button> : null}
            {lebend && aendern && !nurAnzeigen && !offenerEntwurf ? <a className="tw-btn" href={hrefFor({ page: 'preisliste-einlesen', nummer: l.nummer })}>Neue Version aus CSV</a> : null}
            {l && MIT_PDF.has(l.stand) && !geaendert ? <a className="tw-btn" href={preislistePdf(l.id)} target="_blank" rel="noreferrer">PDF</a> : null}
            {l && l.stand !== 'Zurueckgezogen' && !geaendert ? <a className="tw-btn" href={hrefFor({ page: 'preisliste-druck', nummer: l.nummer, version: l.versionsnummer })}>Druckansicht</a> : null}
            {neu ? <a className="tw-btn" href={hrefFor({ page: 'preisliste-einlesen' })}>Aus CSV einlesen</a> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
      </header>
      <div className="tw-objbody tw-vk-body">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip>
          ) : null}
          {l?.rueckzugsgrund ? <MessageStrip tone="warning" title="Zurückgezogen.">{l.rueckzugsgrund}</MessageStrip> : null}
          {l?.stand === 'Entwurf' && l.freigabeDurchAndere && darf('preise.liste.freigeben') ? <MessageStrip tone="information" title="Freigabe durch eine zweite Person.">{l.freigabegrund ?? 'Diese Version ist von dir; freigeben muss jemand anderes.'}</MessageStrip> : null}
          {l && l.ueberschneidungen.length > 0 ? <MessageStrip tone="information" title="Zur selben Zeit gelten auch:">{l.ueberschneidungen.join('; ')}. Für dasselbe Material gewinnt die Liste, die später beginnt.</MessageStrip> : null}
          {neu || l ? (
            <form className="tw-form" aria-label="Preisliste" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
              {nurLesen ? null : (
                <Card title="Kopf" id="card-vk-kopf">
                  <div className="tw-form-grid">
                    {neu ? <Partnerwahl id="vk-kunde" label="Kunde" rolle="Kunde" value={form.kunde} onChange={(kunde) => setze('kunde', kunde)} error={fehler.kunde} hint="leer = Standardliste für alle Kunden" /> : null}
                    {feld('bezeichnung', 'Bezeichnung', { max: 80, required: true })}
                    {feld('gueltigAb', 'Gültig ab', { type: 'date', required: true })}
                    {feld('gueltigBis', 'Gültig bis', { type: 'date', hint: 'leer = unbefristet' })}
                    {feld('waehrung', 'Währung', { max: 3, short: true, hint: neu ? 'leer = wie Kunde, sonst EUR' : undefined })}
                    {feld('bemerkung', 'Bemerkung', { max: 1000 })}
                  </div>
                </Card>
              )}
              <Card title="Preise" id="card-vk-zeilen" actions={(
                <span className="tw-vk-ansicht" role="group" aria-label="Ansicht">
                  <button type="button" className="tw-btn" aria-pressed={!matrix} onClick={() => setMatrix(false)}>Tabelle</button>
                  <button type="button" className="tw-btn" aria-pressed={matrix} onClick={() => setMatrix(true)}>Matrix</button>
                </span>
              )}>
                {fehler.zeilen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.zeilen}</p> : null}
                {nurLesen ? (
                  <>
                    {matrix ? <Preismatrixansicht zeilen={form.zeilen} waehrung={waehrung} /> : null}
                    {!matrix || artikelpreise.length > 0 ? <Preiszeilenansicht zeilen={matrix ? artikelpreise : (l?.zeilen ?? [])} waehrung={waehrung} /> : null}
                  </>
                ) : matrix ? (
                  <>
                    <Preismatrix key={`${l?.id ?? 'neu'}-${l?.version ?? 0}-${stand}`} zeilen={form.zeilen} fehler={fehler} waehrung={waehrung} basis={basis} werkstoffe={werkstoffe} onAendern={aendereZeilen} />
                    {ohneMatrix > 0 ? <p className="tw-caption">{ohneMatrix === 1 ? 'Eine Zeile (Artikelpreis oder ohne Werkstoff) steht' : `${ohneMatrix} Zeilen (Artikelpreise oder ohne Werkstoff) stehen`} nur in der Ansicht Tabelle.</p> : null}
                  </>
                ) : <Preiszeilen zeilen={form.zeilen} fehler={fehler} waehrung={waehrung} basis={basis} onAendern={aendereZeilen} />}
              </Card>
              {nurLesen && l?.bemerkung ? <p className="tw-caption">{l.bemerkung}</p> : null}
            </form>
          ) : null}
          {l ? (
            <Card title="Versionen" id="card-vk-versionen">
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-labelledby="card-vk-versionen">
                  <thead><tr><th scope="col">Version</th><th scope="col">Stand</th><th scope="col">Gültig ab</th><th scope="col">Gültig bis</th><th scope="col">Freigegeben</th></tr></thead>
                  <tbody>
                    {l.versionen.map((v) => (
                      <tr key={v.versionsnummer} aria-current={v.versionsnummer === l.versionsnummer || undefined}>
                        <td>{v.versionsnummer === l.versionsnummer ? <strong>{v.versionsnummer} (diese)</strong> : <a className="tw-link" href={hrefFor({ page: 'preisliste', nummer: l.nummer, version: v.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Version {v.versionsnummer}</a>}</td>
                        <td><StatusBadge tone={STAND[v.stand].tone}>{STAND[v.stand].text}</StatusBadge></td>
                        <td>{formatDate(v.gueltigAb)}</td>
                        <td>{v.gueltigBis ? formatDate(v.gueltigBis) : 'offen'}</td>
                        <td>{v.freigegebenAm ? `${formatTag(v.freigegebenAm)} von ${v.freigegebenVon ?? '–'}` : '–'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          ) : null}
          {l && darf('dms.dokument.sehen') ? <Dokumentekarte objekt={preislistenbezug(l.nummer)} nurLesen={nurAnzeigen} /> : null}
          {l ? <Aenderungen laden={ladeAenderungen} stand={`${l.id}-${l.version}`} /> : null}
        </div>
      </div>
    </div>
  )
}
