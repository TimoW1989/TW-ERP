import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { Dickenwahl } from '../components/preise/Dickenwahl'
import { Belegvorschau, Mengenhinweis, Warentext, Zuschnitttext } from '../components/preise/Belegvorschau'
import { Plattenvorschlag } from '../components/preise/Plattenvorschlag'
import { Preisherkunft } from '../components/preise/Preisherkunft'
import { Verschnittebene } from '../components/verschnitt/Verschnittebene'
import { legeOhneAnfrageAn, positionAus } from '../lib/angebotAnlegen'
import { ApiError, fehlertext } from '../lib/api'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { einordnungText } from '../lib/einordnung'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from '../lib/format'
import { getArtikelStamm, getWerkstoffe, KANTENAUSFUEHRUNG, OBERFLAECHE, type ArtikelStamm, type Werkstoff } from '../lib/material'
import { blaetterAusPreisfrage, type Planaufruf } from '../lib/planaufruf'
import { einheitenZu, fragePreis, geldText, jeText, type Preisergebnis, type Preisfrage } from '../lib/preise'
import type { Route } from '../lib/router'
import { frageText } from '../lib/rueckfrage'
import { alsFelder, dickenvorgabe, liesToleranz, TOLERANZ_HINWEIS, useToleranzen } from '../lib/toleranz'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const LEERER_ZUSCHNITT = { werkstoff: '', sorte: '', farbe: '', rezyklat: '', laenge: '', breite: '', staerke: '', oberflaeche: '', dicke: '', teile: '', toleranz: '', kante: '' }
/** So lange nach der letzten Eingabe wird gefragt. */
const PAUSE_MS = 250

/** Was die Position wiegt, wenn sie hinausgeht. Bezahlt wird bei gehobelten Zuschnitten das Gewicht davor; das steht beschriftet beim Zuschnitt und im Rechenweg. */
function gewichtstext({ preis, zuschnitt, ware }: Preisergebnis): string {
  const fertig = zuschnitt?.fertiggewichtKg ?? (ware ? ware.stueck * ware.kgJeStueck : null)
  const kg = fertig ?? preis?.gewichtKg
  return kg == null ? '' : ` · ${fertig === null ? 'Gewicht' : 'Fertiggewicht'} ${formatNumber(kg, kg < 1 ? 3 : 2)}\u00A0kg`
}

/** Preisauskunft (VK33): Kunde, Artikel oder Zuschnitt nach Maß, Menge; der Preis erscheint ohne Klick, mit Herkunft und Rechenweg. */
export function PreisauskunftPage({ absender, onOpen }: { absender?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [plan, setPlan] = useState<Planaufruf | null>(null)
  const [name, setName] = useState('')
  const [kundeSucht, setKundeSucht] = useState(false)
  const [anlage, setAnlage] = useState<{ laeuft: boolean; fehler: string | null }>({ laeuft: false, fehler: null })
  const [f, setF] = useState(() => ({ kunde: '', artikel: '', index: null as string | null, menge: '1', einheit: '', stichtag: isoDate(new Date()), preismenge: '' }))
  const [nachMass, setNachMass] = useState(false)
  const [z, setZ] = useState(LEERER_ZUSCHNITT)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [antwort, setAntwort] = useState<{ frage: string; ergebnis: Preisergebnis | null; fehler: string | null } | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelStamm(ctrl.signal).then(setStamm, () => undefined)
    getWerkstoffe('', ctrl.signal).then(setWerkstoffe, () => undefined)
    return () => ctrl.abort()
  }, [])
  const artikel = useArtikelZu(f.artikel)
  const werkstoff = werkstoffe.find((w) => w.nummer === z.werkstoff)
  const sorten = (werkstoff?.sorten ?? []).filter((s) => !s.gesperrt)
  const farben = sorten.find((s) => s.bezeichnung === z.sorte)?.farben ?? []
  const einheiten = nachMass ? ['STK'] : artikel ? einheitenZu(artikel) : []
  const einheit = einheiten.includes(f.einheit) ? f.einheit : (einheiten[0] ?? '')
  const index = f.index ?? artikel?.zeichnungsindex ?? ''
  const menge = parseNumber(f.menge)
  const preismenge = f.preismenge.trim() ? parseNumber(f.preismenge) : null
  const ganze = nachMass || stamm?.einheiten.feste.find((e) => e.kennung === einheit)?.nachkommastellen === 0 || stamm?.einheiten.eigene?.some((e) => e.kennung === einheit) === true
  const mengenfehler = f.menge.trim() && !(menge > 0 && (!ganze || Number.isInteger(menge))) ? zahlmeldung(f.menge, ganze ? 'Eine ganze Zahl größer als 0.' : 'Eine Zahl größer als 0.') : null
  /** Zahl größer 0, sonst null; `falsch` nur, wenn etwas dasteht. */
  const mass = (t: string, ganz = false) => { const n = parseNumber(t); const gut = n > 0 && (!ganz || Number.isInteger(n)); return { wert: t.trim() && gut ? n : null, falsch: t.trim() && !gut ? zahlmeldung(t, ganz ? 'Eine ganze Zahl größer als 0.' : 'Eine Zahl größer als 0.') : null } }
  const [laenge, breite, staerke, dicke, teile] = [mass(z.laenge), mass(z.breite), mass(z.staerke), mass(z.dicke), mass(z.teile, true)]
  const vorgaben = useToleranzen(nachMass)
  const wunsch = liesToleranz(z.toleranz)
  const toleranz = { wert: wunsch ? Math.max(wunsch.minusMm, wunsch.plusMm) : null, falsch: z.toleranz.trim() && !wunsch ? zahlmeldung(z.toleranz, TOLERANZ_HINWEIS) : null }
  const zufein = staerke.wert !== null && dicke.wert !== null && staerke.wert > dicke.wert ? 'Dünner als die gewünschte Stärke.' : null
  const zugrob = toleranz.wert !== null && toleranz.wert >= (staerke.wert ?? dicke.wert ?? Infinity) ? 'Kleiner als die Dicke angeben.' : null
  const jeFehler = preismenge !== null && !(preismenge > 0) ? zahlmeldung(f.preismenge, 'Eine Zahl größer als 0.') : null
  const gemeinsam = { kunde: f.kunde || null, menge, einheit, stichtag: f.stichtag, preismenge }
  const zuschnitt = laenge.wert !== null && breite.wert !== null && (staerke.wert ?? dicke.wert) !== null && z.werkstoff && ![staerke, dicke, teile, toleranz].some((x) => x.falsch) && !zufein && !zugrob
    ? { laengeMm: laenge.wert, breiteMm: breite.wert, staerkeMm: staerke.wert, ausgangsdickeMm: dicke.wert, teileJeZuschnitt: teile.wert ?? 1, werkstoff: z.werkstoff, sorte: z.sorte || null, farbe: z.farbe || null, oberflaeche: z.oberflaeche || null, ...alsFelder(wunsch), kante: z.kante || null, rezyklat: z.rezyklat || null } : null
  const bereit = menge > 0 && !mengenfehler && !jeFehler && Boolean(f.stichtag)
  // Solange der getippte Kunde gesucht wird, steht nicht fest, wessen Preis gefragt ist.
  const frage: Preisfrage | null = !bereit || kundeSucht ? null
    : nachMass ? (zuschnitt ? { ...gemeinsam, artikel: null, index: null, zuschnitt } : null)
      : artikel && einheit ? { ...gemeinsam, artikel: artikel.nummer, index: index || null } : null
  const schluessel = frage ? JSON.stringify(frage) : ''

  useEffect(() => {
    if (!schluessel) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      fragePreis(JSON.parse(schluessel) as Preisfrage, ctrl.signal).then(
        (ergebnis) => { if (!ctrl.signal.aborted) setAntwort({ frage: schluessel, ergebnis, fehler: null }) },
        (e: unknown) => { if (!ctrl.signal.aborted) setAntwort({ frage: schluessel, ergebnis: null, fehler: fehlertext(e) }) })
    }, PAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [schluessel])

  // Andere Toleranz als üblich: derselbe Zuschnitt aus jeder infrage kommenden Platte, damit beide Preise dastehen.
  const [dickenpreise, setDickenpreise] = useState<{ frage: string; dicken: { dickeMm: number; preis: number | null }[] } | null>(null)
  const wahl = antwort?.frage === schluessel ? (antwort.ergebnis?.zuschnitt?.dickenwahl ?? []).join('|') : ''
  useEffect(() => {
    if (!schluessel || !wahl) return
    const ctrl = new AbortController()
    const basis = JSON.parse(schluessel) as Preisfrage
    const masse = basis.zuschnitt
    if (!masse) return
    Promise.all(wahl.split('|').map(Number).map(async (dickeMm) => ({
      dickeMm, preis: (await fragePreis({ ...basis, zuschnitt: { ...masse, staerkeMm: masse.staerkeMm ?? masse.ausgangsdickeMm, ausgangsdickeMm: dickeMm } }, ctrl.signal)).preis?.betrag ?? null,
    }))).then((dicken) => { if (!ctrl.signal.aborted) setDickenpreise({ frage: schluessel, dicken }) }, () => undefined)
    return () => ctrl.abort()
  }, [schluessel, wahl])

  const einheitText = (k: string) => stamm?.einheiten.feste.find((e) => e.kennung === k)?.anzeige ?? k
  // Den alten Stand bis zur neuen Antwort zeigen, aber nie den Preis eines anderen Kunden.
  const gezeigt = schluessel && antwort && (JSON.parse(antwort.frage) as Preisfrage).kunde === gemeinsam.kunde ? antwort : null
  const aktuell = gezeigt?.frage === schluessel
  const p = gezeigt?.ergebnis?.preis
  /** Alles, was hier steht, wird ein Angebot ohne Anfrage; nur der Name fehlt vielleicht noch. */
  const insAngebot = async () => {
    if (!frage || anlage.laeuft) return
    const kunde = f.kunde || name ? name : await frageText({ titel: 'Angebot für wen?', text: 'Der Name genügt; ein Stammsatz lässt sich im Angebot zuordnen.', aktion: 'Angebot anlegen', ton: 'normal', feld: 'Kunde', maxLength: 200 })
    if (kunde === null) return
    setAnlage({ laeuft: true, fehler: null })
    const heute = isoDate(new Date())
    try {
      onOpen(await legeOhneAnfrageAn({ partner: f.kunde || null, kunde: f.kunde ? null : kunde, positionen: [positionAus(frage, gezeigt?.ergebnis?.zuschnitt?.zuschnitte ?? null)] },
        f.stichtag === heute ? 'Aus der Preisauskunft; prüfen und ausgeben.' : `Mit den Preisen von heute, nicht vom ${formatDate(f.stichtag)}.`))
    } catch (e) { setAnlage({ laeuft: false, fehler: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) }) }
  }
  const setze = (teil: Partial<typeof f>) => setF((alt) => ({ ...alt, ...teil }))
  const mitIndex = !nachMass && artikel !== null && (artikel.zeichnungsteil || artikel.indizes.length > 0)
  const setzeZ = (teil: Partial<typeof z>) => setZ((alt) => ({ ...alt, ...teil }))
  const massfeld = (name: 'laenge' | 'breite' | 'staerke' | 'dicke' | 'teile' | 'toleranz', label: string, unit: string, x: { falsch: string | null }, mehr: { required?: boolean; hint?: string; fehler?: string | null } = {}) => {
    const falsch = x.falsch ?? mehr.fehler ?? null
    return (
      <Field id={`pa-${name}`} label={label} number unit={unit} required={mehr.required} error={falsch} hint={mehr.hint}>
        <input id={`pa-${name}`} className="tw-input tw-input-end" inputMode={name === 'toleranz' ? 'text' : 'decimal'} autoComplete="off" maxLength={16} aria-required={mehr.required || undefined} value={z[name]} onFocus={(e) => e.target.select()} onChange={(e) => setzeZ({ [name]: e.target.value })} {...fieldAria(`pa-${name}`, falsch, mehr.hint)} />
      </Field>
    )
  }
  /** Bei mehreren Farben meist nötig für den Preis: dann steht das Feld gleich neben der Sorte. */
  const farbfeld = (
    <Field id="pa-farbe" label="Farbe">
      <Auswahlliste id="pa-farbe" leer="ohne Angabe" value={z.farbe} disabled={farben.length === 0} onChange={(e) => setzeZ({ farbe: e.target.value })} eintraege={farben.map((x) => ({ wert: x, text: x }))} />
    </Field>
  )

  return (
    <Verschnittebene aufruf={plan} absender={absender} onZurueck={() => setPlan(null)}>
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Preisauskunft</h1>
          <p className="tw-objhead-sub">Was kostet das für diesen Kunden an diesem Tag? <span className="tw-mono">VK33</span></p>
        </div>
      </header>
      <div className="tw-objbody tw-vk-auskunft">
        <div className="tw-col-main">
          <form className="tw-form" aria-label="Preisanfrage" noValidate onSubmit={(e) => e.preventDefault()}>
            <Card title="Anfrage" id="card-vk-frage" actions={(
              <span className="tw-vk-ansicht" role="group" aria-label="Preis für">
                <button type="button" className="tw-btn" aria-pressed={!nachMass} onClick={() => setNachMass(false)}>Artikel</button>
                <button type="button" className="tw-btn" aria-pressed={nachMass} onClick={() => setNachMass(true)}>Zuschnitt nach Maß</button>
              </span>
            )}>
              <div className="tw-form-grid">
                <Partnerwahl id="pa-kunde" label="Kunde" rolle="Kunde" anlegen={false} value={f.kunde} onChange={(kunde) => setze({ kunde })} onText={setName} onSucht={setKundeSucht} hint="leer = Standardpreis" />
                {nachMass ? (
                  <>
                    <Field id="pa-werkstoff" label="Werkstoff" required>
                      <Auswahlliste id="pa-werkstoff" filter eintraege={werkstoffe.filter((w) => !w.gesperrt).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))} value={z.werkstoff} onChange={(e) => {
                        const wert = e.target.value
                        const neu = werkstoffe.find((w) => w.nummer === wert)?.sorten.filter((s) => !s.gesperrt) ?? []
                        setzeZ({ werkstoff: wert, sorte: neu.length === 1 ? (neu[0]?.bezeichnung ?? '') : '', farbe: '' })
                      }} {...fieldAria('pa-werkstoff')} />
                    </Field>
                    <Field id="pa-sorte" label="Sorte">
                      <Auswahlliste id="pa-sorte" leer="ohne Angabe" value={z.sorte} disabled={!werkstoff} onChange={(e) => setzeZ({ sorte: e.target.value, farbe: '' })} eintraege={sorten.map((s) => ({ wert: s.bezeichnung, text: s.bezeichnung }))} />
                    </Field>
                    {farben.length > 1 ? farbfeld : null}
                    {massfeld('laenge', 'Länge', 'mm', laenge, { required: true })}
                    {massfeld('breite', 'Breite', 'mm', breite, { required: true })}
                    {massfeld('staerke', 'Stärke', 'mm', staerke, { required: true, hint: 'Zwischenstärken werden gehobelt' })}
                    <Field id="pa-oberflaeche" label="Oberfläche">
                      <Auswahlliste id="pa-oberflaeche" leer="ohne Angabe" value={z.oberflaeche} onChange={(e) => setzeZ({ oberflaeche: e.target.value })} eintraege={Object.entries(OBERFLAECHE).map(([wert, text]) => ({ wert, text }))} />
                    </Field>
                  </>
                ) : (
                  <Field id="pa-artikel" label="Artikel" required hint={artikel ? artikel.bezeichnung : f.artikel.trim() ? 'Noch kein Artikel gewählt.' : undefined}>
                    <Auswahlliste id="pa-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={f.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value, index: null, einheit: '' })} {...fieldAria('pa-artikel', null, artikel || f.artikel.trim() ? 'h' : null)} />
                  </Field>
                )}
                <Field id="pa-menge" label={nachMass && (teile.wert ?? 1) > 1 ? 'Menge (Teile)' : 'Menge'} number required error={mengenfehler}>
                  <input id="pa-menge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={f.menge} onFocus={(e) => e.target.select()} onChange={(e) => setze({ menge: e.target.value })} {...fieldAria('pa-menge', mengenfehler)} />
                </Field>
                {nachMass ? null : (
                  <Field id="pa-einheit" label="Einheit">
                    <Auswahlliste id="pa-einheit" value={einheit} disabled={!artikel} onChange={(e) => setze({ einheit: e.target.value })} eintraege={einheiten.map((k) => ({ wert: k, text: einheitText(k) }))} />
                  </Field>
                )}
                {mitIndex ? (
                  <Field id="pa-index" label="Index">
                    <Auswahlliste id="pa-index" leer="ohne" value={index} onChange={(e) => setze({ index: e.target.value })} eintraege={artikel.indizes.map((i) => ({ wert: i.index, text: i.index }))} />
                  </Field>
                ) : null}
                <Field id="pa-stichtag" label="Stichtag" hint="z. B. Tag des Bestelleingangs">
                  <input id="pa-stichtag" className="tw-input" type="date" value={f.stichtag} onChange={(e) => setze({ stichtag: e.target.value })} {...fieldAria('pa-stichtag', null, 'h')} />
                </Field>
                <Field id="pa-je" label="Preis je" number unit={einheit ? einheitText(einheit) : undefined} error={jeFehler} hint="leer = wie in der Liste">
                  <input id="pa-je" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={f.preismenge} onChange={(e) => setze({ preismenge: e.target.value })} {...fieldAria('pa-je', jeFehler, 'h')} />
                </Field>
              </div>
              {nachMass ? (
                <details className="tw-calc-weg">
                  <summary>Toleranz, Kanten, Platte vorgeben, mehrere Teile je Zuschnitt</summary>
                  <div className="tw-form-grid">
                    {massfeld('toleranz', 'Dickentoleranz', 'mm', toleranz, { hint: `leer = ${dickenvorgabe(vorgaben, z.oberflaeche)}, auch -0/+0,5`, fehler: zugrob })}
                    <Field id="pa-kante" label="Kanten">
                      <Auswahlliste id="pa-kante" leer="keine Angabe" value={z.kante} onChange={(e) => setzeZ({ kante: e.target.value })} eintraege={Object.entries(KANTENAUSFUEHRUNG).map(([wert, text]) => ({ wert, text }))} />
                    </Field>
                    <Field id="pa-rezyklat" label="Neuware oder Regenerat">
                      <Auswahlliste id="pa-rezyklat" leer="wie die Platte" value={z.rezyklat} onChange={(e) => setzeZ({ rezyklat: e.target.value })} eintraege={['Neuware', 'Rezyklat'].map((wert) => ({ wert, text: einordnungText(wert) }))} />
                    </Field>
                    {massfeld('dicke', 'Dicke der Platte', 'mm', dicke, { hint: 'leer = nächste passende Platte', fehler: zufein })}
                    {massfeld('teile', 'Teile je Zuschnitt', 'Stk', teile, { hint: 'leer = 1' })}
                    {farben.length > 1 ? null : farbfeld}
                  </div>
                </details>
              ) : null}
            </Card>
          </form>
        </div>
        <div className="tw-col-side">
          <Card title="Preis" id="card-vk-preis">
            <div className="tw-vk-ergebnis" aria-live="polite" aria-busy={Boolean(schluessel) && !aktuell}>
              {kundeSucht ? <p className="tw-muted">Kunde wird gesucht …</p> : !frage ? <p className="tw-muted">{nachMass ? 'Werkstoff, Maße und Menge angeben, der Preis erscheint von selbst.' : 'Artikel und Menge angeben, der Preis erscheint von selbst.'}</p> : null}
              {frage && !f.kunde && name ? <MessageStrip tone="warning" title="Standardpreis ohne Kunde.">{`„${name}“ ist kein gewählter Kunde. Seine Preise gelten erst, wenn er aus der Liste gewählt ist.`}</MessageStrip> : null}
              {gezeigt?.fehler ? <MessageStrip tone="negative" title="Keine Auskunft.">{gezeigt.fehler}</MessageStrip> : null}
              {gezeigt?.ergebnis?.keinPreis ? <MessageStrip tone="warning" title="Kein Preis.">{gezeigt.ergebnis.keinPreis}</MessageStrip> : null}
              {aktuell && gezeigt.ergebnis?.vorschlag ? <Plattenvorschlag v={gezeigt.ergebnis.vorschlag} onUebernehmen={() => setzeZ({ sorte: gezeigt.ergebnis?.vorschlag?.sorte ?? '', farbe: gezeigt.ergebnis?.vorschlag?.farbe ?? '' })} /> : null}
              {gezeigt?.ergebnis?.hinweise.filter((h) => h.art === 'RezyklatVorgabe').map((h) => <MessageStrip key={h.text} tone="warning" title="Vorgabe des Kunden zum Regenerat.">{h.text}</MessageStrip>)}
              {aktuell && wahl ? (
                <Dickenwahl offen={dicke.wert === null} waehrung={p?.waehrung ?? 'EUR'} je="je Zuschnitt" onWaehlen={(d) => setzeZ({ dicke: feldwert(d), staerke: z.staerke || z.dicke })}
                  dicken={wahl.split('|').map(Number).map((d) => ({ dickeMm: d, gewaehlt: dicke.wert === d, preis: dickenpreise?.frage === schluessel ? (dickenpreise.dicken.find((x) => x.dickeMm === d)?.preis ?? null) : null }))} />
              ) : null}
              {p ? (
                <>
                  <p className="tw-vk-preis"><strong>{geldText(p.betrag, p.waehrung)}</strong> je {gezeigt?.ergebnis?.zuschnitt && p.preismenge === 1 ? 'Zuschnitt' : p.preismenge === 1 ? einheitText(p.einheit) : jeText(p.preismenge, p.einheit)}</p>
                  <p>Position: <strong>{geldText(p.positionswert, p.waehrung)}</strong>{gezeigt?.ergebnis ? gewichtstext(gezeigt.ergebnis) : ''}</p>
                </>
              ) : null}
              {(p && aktuell && darf('angebot.angebot.anlegen')) || (frage?.zuschnitt && darf('kalkulation.verschnitt.rechnen')) ? (
                <div className="tw-form-row">
                  {p && aktuell && darf('angebot.angebot.anlegen') ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={anlage.laeuft} onClick={() => void insAngebot()}>Ins Angebot</button> : null}
                  {frage?.zuschnitt && darf('kalkulation.verschnitt.rechnen') ? <button type="button" className="tw-btn" title="Welche Platte passt, und wie wird sie gesägt? Ändert keinen Preis." onClick={() => { if (frage.zuschnitt) setPlan({ herkunft: 'Zuschnitt aus der Preisauskunft', zurueck: 'Zurück zur Preisauskunft', blaetter: blaetterAusPreisfrage(frage.zuschnitt, frage.menge) }) }}>Verschnittplan zeigen</button> : null}
                </div>
              ) : null}
              {anlage.fehler ? <MessageStrip tone="negative" title="Angebot nicht angelegt.">{anlage.fehler}</MessageStrip> : null}
              {aktuell && gezeigt.ergebnis?.beleg?.mengenvorteile.map((v) => (
                <Mengenhinweis key={v.position} v={v} einheit={nachMass && (teile.wert ?? 1) > 1 ? 'Teile' : einheitText(v.einheit)} onUebernehmen={() => { setze({ menge: feldwert(v.menge) }); document.getElementById('pa-menge')?.focus() }} />
              ))}
              {p && gezeigt?.ergebnis?.ware ? <Warentext w={gezeigt.ergebnis.ware} /> : null}
              {gezeigt?.ergebnis?.zuschnitt ? <Zuschnitttext z={gezeigt.ergebnis.zuschnitt} waehrung={p?.waehrung ?? 'EUR'} /> : null}
              {p && gezeigt?.ergebnis?.beleg ? <Belegvorschau beleg={gezeigt.ergebnis.beleg} waehrung={p.waehrung} /> : null}
              {gezeigt?.ergebnis ? <Preisherkunft ergebnis={gezeigt.ergebnis} /> : null}
            </div>
          </Card>
        </div>
      </div>
    </div>
    </Verschnittebene>
  )
}
