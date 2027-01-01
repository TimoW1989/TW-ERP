import { useEffect, useEffectEvent, useState, type ReactNode } from 'react'
import type { Feldfehler } from '../../lib/angebot'
import { ApiError, fehlertext } from '../../lib/api'
import { freigabezeilen, mengenzahl, WARTESTELLE, type Auftrag, type Auftragsaenderung, type Auftragsposition, type Einheit, type Stornogrund, type Terminvorschlag } from '../../lib/auftrag'
import { aenderungsfehler, aenderungsfehlertext, aenderungsformular, aenderungZuEingabe, bestaetigeAenderung, geliefertVon, nichtsGeaendert, rechneAenderung, sichereAenderung, STORNOGRUND, type AenderungFormular, type Zeilenform } from '../../lib/auftragAenderung'
import { sucheArtikelMitVorartikeln } from '../../lib/auswahlsuche'
import { formatDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { feldwert, formatNumber, parseNumber, preiswert } from '../../lib/format'
import { bestaetige } from '../../lib/rueckfrage'
import { useFormular, useUngesichert } from '../../lib/ungesichert'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { Menueknopf } from '../Menueknopf'
import { MessageStrip } from '../MessageStrip'
import { Aenderungsvergleich } from './Aenderungsvergleich'
import { Auftragspositionen } from './Auftragspositionen'
import { Teilfelder } from './Teillieferungen'

const RECHENPAUSE_MS = 250
const GRUENDE = (Object.keys(STORNOGRUND) as Stornogrund[]).map((g) => ({ wert: g, text: STORNOGRUND[g] }))
const AUSLOESER = [{ wert: 'Kunde', text: 'Kunde' }, { wert: 'Wir', text: 'Wir' }]
const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
interface Vorschau { form: AenderungFormular; antwort: Auftragsaenderung | null; gesendet: number[]; fehler: string | null }

/**
 * Änderung eines bestätigten Auftrags: alte Werte stehen da, überschrieben wird nur, was der Kunde anders will. Der Vergleich darunter ist derselbe wie im Beleg.
 * Bestätigen lässt sich gleich hier, wenn niemand anderes gefragt werden muss.
 */
export function Aenderungskarte({ a, vorschlag = null, einheiten, preise, preisAendern, onFertig, onMelde, onAbbrechen }: {
  a: Auftrag
  /** Termin aus einer Rückfrage, der hier übernommen wird. */
  vorschlag?: Terminvorschlag | null
  einheiten: readonly Einheit[]
  preise: boolean
  preisAendern: boolean
  onFertig: (x: Auftrag, bestaetigt: boolean) => void
  onMelde: (e: unknown, titel: string) => void
  onAbbrechen: () => void
}) {
  const { form, setForm, geaendert } = useFormular<AenderungFormular>(() => aenderungsformular(a, vorschlag))
  const freigeben = useUngesichert(geaendert || vorschlag !== null)
  const [offen, setOffen] = useState<ReadonlySet<string>>(new Set())
  const [vorschau, setVorschau] = useState<Vorschau | null>(null)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [laeuft, setLaeuft] = useState(false)

  const rahmen = a.art === 'Rahmen'
  const leer = nichtsGeaendert(aenderungZuEingabe(form, a, true).eingabe)
  const starteRechnen = useEffectEvent((signal: AbortSignal) => {
    const { eingabe, fehler: hier, plaetze } = aenderungZuEingabe(form, a, true)
    const ohne = (text: string | null) => setVorschau({ form, antwort: null, gesendet: [], fehler: text })
    if (nichtsGeaendert(eingabe)) { ohne(null); return }
    if (Object.keys(hier).length > 0) { ohne(aenderungsfehlertext(hier, a)); return }
    rechneAenderung(a, eingabe, signal).then((antwort) => setVorschau({ form, antwort, gesendet: plaetze.flatMap((p) => ('neue' in p ? [form.neue[p.neue]?.key ?? 0] : [])), fehler: null }), (e: unknown) => {
      if (!signal.aborted) ohne(e instanceof ApiError && Object.keys(e.fields).length > 0 ? aenderungsfehlertext(aenderungsfehler(e.fields, plaetze), a) : fehlertext(e))
    })
  })
  useEffect(() => {
    if (laeuft) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => starteRechnen(ctrl.signal), RECHENPAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [form, laeuft, a.version])
  const antwort = leer ? null : vorschau?.antwort ?? null
  const rechnet = vorschau?.form !== form
  const fertig = Boolean(antwort?.darfBestaetigen && antwort.offen.length === 0)

  const setze = (id: string, teil: Partial<Zeilenform>) => {
    setForm((f) => ({ ...f, zeilen: f.zeilen.map((z) => (z.id === id ? { ...z, ...teil } : z)) }))
    setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith(`${id}.`))))
  }
  /** Eine neue Menge oder ein neues Teil stellt die Preisfrage neu. */
  const setzeWare = (id: string, teil: Partial<Zeilenform>) => setze(id, { ...teil, preisBleibt: null })
  const klappe = (id: string) => setOffen((alt) => { const neu = new Set(alt); if (!neu.delete(id)) neu.add(id); return neu })
  /** `gleich`: auch bestätigen. Das gilt nur, wenn der Knopf es auch so genannt hat. */
  const lege = async (gleich: boolean) => {
    if (laeuft || leer) return
    const { eingabe, fehler: hier, plaetze } = aenderungZuEingabe(form, a)
    if (Object.keys(hier).length > 0) { mitFehlerfokus(() => setFehler(hier)); return }
    if (gleich && antwort?.storno && !(await bestaetige({ titel: 'Storno bestätigen?', text: 'Die stornierte Menge lässt sich nicht wieder aufleben, nur neu bestellen.', aktion: 'Stornieren' }))) return
    setLaeuft(true)
    try {
      const x = await sichereAenderung(a, eingabe)
      const antrag = x.aenderung
      if (!gleich || !antrag?.darfBestaetigen || antrag.offen.length > 0) { freigeben(); onFertig(x, false); return }
      try { const y = await bestaetigeAenderung(x); freigeben(); onFertig(y, true) } catch (e) { freigeben(); onFertig(x, false); onMelde(e, 'Änderung gesichert, noch nicht bestätigt.') }
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) { const f = aenderungsfehler(e.fields, plaetze); mitFehlerfokus(() => setFehler(f)) } else onMelde(e, 'Änderung nicht gesichert.')
    } finally { setLaeuft(false) }
  }
  const brichAb = async () => {
    if ((geaendert || vorschlag) && !(await bestaetige({ titel: 'Eingaben verwerfen?', text: 'Der Auftrag bleibt, wie er ist.', aktion: 'Verwerfen' }))) return
    freigeben()
    onAbbrechen()
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.defaultPrevented) return
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); void lege(fertig) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void lege(false) }
    else if (e.key === 'Escape') { e.preventDefault(); void brichAb() }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const einheitText = (k: string) => a.positionen.find((p) => p.einheit === k)?.einheitText ?? einheiten.find((e) => e.kennung === k)?.text ?? k
  const breite = (preise ? 7 : 5) - (rahmen ? 1 : 0)
  const zeile = (z: Zeilenform, p: Auftragsposition) => {
    const name = `Position ${p.nummer}`
    const g = antwort?.positionen.find((x) => x.position.id === z.id)
    const f = (feld: string) => fehler[`${z.id}.${feld}`]
    const texte = [...new Set(Object.entries(fehler).flatMap(([k, v]) => (k.startsWith(`${z.id}.`) && v ? [v] : [])))]
    const auf = offen.has(z.id) || Boolean(z.teile && z.teile.length > 1) || Boolean(f('artikel') ?? f('index') ?? f('einteilungen')) || z.artikel !== (p.artikel ?? '') || z.index !== (p.index ?? '')
    const preis = g?.position.preis ?? p.preis
    const geliefert = geliefertVon(p)
    const wunsch = p.einteilung?.wunschtermin ?? ''
    const geteilt = Boolean(z.teile && z.teile.length > 1)
    const liefert = p.art !== 'Einmalkosten'
    const ausRahmen = a.art === 'Abruf' && liefert
    const darunter = (key: string, inhalt: ReactNode) => <tr key={key}><td /><td colSpan={breite}>{inhalt}</td></tr>
    return (
      <tbody key={z.id}>
        <tr>
          <td className="tw-end">{p.nummer}</td>
          <td className="tw-cell-wrap">{p.bezeichnung}<span className="tw-caption tw-va-herkunft">{[p.artikel, p.index ? `Index ${p.index}` : null].filter(Boolean).join(' · ')}</span></td>
          {z.storno ? <td colSpan={breite - 2} className="tw-cell-wrap">{geliefert > 0 ? `Der Rest wird storniert (${STORNOGRUND[z.storno]}); ${feldwert(geliefert)}\u00A0${p.einheitText} sind geliefert.` : `Wird storniert: ${STORNOGRUND[z.storno]}`}</td> : (
            <>
              <td className="tw-end">
                {liefert ? <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Menge, ${name}`} aria-invalid={f('menge') ? true : undefined} value={z.menge} onChange={(e) => setzeWare(z.id, { menge: e.target.value })} /> : z.menge}
                {z.menge !== feldwert(p.menge) ? <span className="tw-caption tw-vo-wer">{`bisher ${feldwert(p.menge)}`}</span> : null}
                {rahmen && liefert ? <span className="tw-caption tw-vo-wer">{`abgerufen ${mengenzahl(a.rahmen?.positionen.find((x) => x.position === p.nummer)?.abgerufen ?? 0)}`}</span> : null}
              </td>
              <td>{p.einheitText}</td>
              {preise ? (
                <>
                  <td className="tw-end">
                    {preisAendern && !ausRahmen ? <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Preis, ${name}`} aria-invalid={f('preis') ? true : undefined} value={z.preis ?? preiswert(preis)} onChange={(e) => setze(z.id, { preis: e.target.value })}
                      onBlur={() => { if (z.preis !== null && (!z.preis.trim() || parseNumber(z.preis) === (z.menge === feldwert(p.menge) ? p.preis : NaN))) setze(z.id, { preis: null }) }} /> : preis == null ? '–' : formatNumber(preis)}
                    {preis !== p.preis && p.preis != null ? <span className="tw-caption tw-vo-wer">{`bisher ${formatNumber(p.preis)}`}</span> : null}
                  </td>
                  <td className="tw-end">{g?.position.preiseinheit ?? p.preiseinheit}</td>
                </>
              ) : null}
              {rahmen ? null : <td data-tag>
                {!liefert ? null : geteilt ? <span className="tw-caption">je Teillieferung</span>
                  : <input type="date" className="tw-input-cell" aria-label={`Wunschtermin, ${name}`} aria-invalid={f('wunschtermin') ? true : undefined} value={z.wunschtermin} onChange={(e) => setze(z.id, { wunschtermin: e.target.value })} />}
                {liefert && !geteilt ? <span className="tw-caption tw-vo-wer">{p.einteilung?.bestaetigterTermin ? `zugesagt ${formatDate(p.einteilung.bestaetigterTermin)}` : wunsch ? `bisher ${formatDate(wunsch)}` : ''}</span> : null}
              </td>}
            </>
          )}
          <td className="tw-nowrap tw-end">
            {z.storno ? <button type="button" className="tw-link" aria-label={`Doch nicht stornieren, ${name}`} onClick={() => setzeWare(z.id, { storno: null })}>Doch nicht</button> : (
              <>
                {liefert && !(rahmen && p.art === 'Zuschnitt') ? <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={auf} aria-label={`${auf ? 'Weniger' : 'Mehr'} Angaben, ${name}`} onClick={() => klappe(z.id)}>{auf ? 'Weniger' : 'Mehr'}</button> : null}
                <Menueknopf text="Stornieren" label={`Stornieren, ${name}`} className="tw-btn-transparent" eintraege={GRUENDE} onWahl={(g) => setzeWare(z.id, { storno: g as Stornogrund, preis: null })} />
              </>
            )}
          </td>
        </tr>
        {g?.preisfrage && preise ? darunter('preisfrage', (
          <div className="tw-vo-preisfrage" role="group" aria-label={`Preis zur neuen Menge, ${name}`}>
            <span>{`Zur neuen Menge gehört ein anderer Preis: ${g.position.fundpreis == null ? '–' : formatNumber(g.position.fundpreis)} statt ${p.preis == null ? '–' : formatNumber(p.preis)}.`}</span>
            <button type="button" className="tw-btn" aria-pressed={z.preisBleibt === false && z.preis === null} onClick={() => setze(z.id, { preisBleibt: false, preis: null })}>Neuen Preis nehmen</button>
            <button type="button" className="tw-btn" aria-pressed={z.preisBleibt === true && z.preis === null} onClick={() => setze(z.id, { preisBleibt: true, preis: null })}>Alten Preis behalten</button>
          </div>
        )) : null}
        {!z.storno && auf && liefert ? darunter('mehr', (
          <div className="tw-va-mehr">
            {p.art === 'Zuschnitt' || ausRahmen ? null : <div className="tw-label">Artikel<Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={z.artikel} maxLength={40} keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} aria-invalid={f('artikel') ? true : undefined} onChange={(e) => setzeWare(z.id, { artikel: e.target.value, index: '' })} /></div>}
            {p.art === 'Zuschnitt' || ausRahmen ? null : <label className="tw-label">Index<input className="tw-input-cell" autoComplete="off" maxLength={60} placeholder="freigegebener Index" aria-label={`Index, ${name}`} aria-invalid={f('index') ? true : undefined} value={z.index} onChange={(e) => setzeWare(z.id, { index: e.target.value })} /></label>}
            {rahmen ? null : <Teilfelder teile={z.teile} menge={z.menge} wunschtermin={z.wunschtermin} einheit={p.einheitText} name={name} falsch={Boolean(f('einteilungen'))} onAendern={(teile) => setze(z.id, { teile })} />}
          </div>
        )) : null}
        {texte.length > 0 ? darunter('fehler', <p className="tw-msg tw-msg-error" role="alert">{texte.join(' ')}</p>) : null}
      </tbody>
    )
  }

  return (
    <Card title="Änderung" id="card-vo-aenderung">
      <div className="tw-vo-inhalt">
        <div className="tw-tabelle-region tw-va-region">
          <table className="tw-table tw-vo-zeilen" data-ohne-preise={preise ? undefined : true} aria-labelledby="card-vo-aenderung" aria-busy={rechnet || undefined}>
            <thead>
              <tr>
                <th scope="col" className="tw-end tw-vo-nr">Pos.</th><th scope="col">Bezeichnung</th><th scope="col" className="tw-end tw-vo-menge">Menge</th><th scope="col" className="tw-vo-einheit">Einheit</th>
                {preise ? <><th scope="col" className="tw-end tw-vo-preis">Preis {a.waehrung}</th><th scope="col" className="tw-end tw-vo-je">je</th></> : null}
                {rahmen ? null : <th scope="col" className="tw-vo-datum">Wunschtermin</th>}<th scope="col" className="tw-vo-stornospalte"><span className="tw-visually-hidden">Aktionen</span></th>
              </tr>
            </thead>
            {form.zeilen.map((z) => { const p = a.positionen.find((x) => x.id === z.id); return p ? zeile(z, p) : null })}
          </table>
        </div>
        {form.zeilen.length > 1 && form.zeilen.some((z) => !z.storno) ? <p><Menueknopf text="Alles stornieren" eintraege={GRUENDE} onWahl={(g) => setForm((f) => ({ ...f, zeilen: f.zeilen.map((z) => ({ ...z, storno: g as Stornogrund, preis: null, preisBleibt: null })), neue: [] }))} /></p> : null}
        <h3 id="vo-neue-titel" className="tw-label">Position dazu</h3>
        <Auftragspositionen titelId="vo-neue-titel" leertext={null} positionen={form.neue} stand={{ ...a, status: 'Erfasst', abweichungen: [], positionen: antwort?.positionen.filter((x) => x.neu).map((x) => x.position) ?? [] }} gesendet={vorschau?.gesendet ?? []} einheiten={einheiten} fehler={fehler} nurLesen={false} preise={preise} preisAendern={preisAendern}
          rechnet={rechnet} zusagen={{}} onAendern={(f) => { setForm((alt) => ({ ...alt, neue: f(alt.neue) })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('positionen')))) }} />
        <div className="tw-form-grid tw-vo-anlass">
          {a.rahmen ? <Field id="vo-ae-laufzeitBis" label="Laufzeit bis" error={fehler.laufzeitBis} hint={form.laufzeitBis === a.rahmen.bis ? undefined : `bisher ${formatDate(a.rahmen.bis)}`}><input id="vo-ae-laufzeitBis" className="tw-input" type="date" min={a.rahmen.von} value={form.laufzeitBis} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, laufzeitBis: wert })); setFehler(({ laufzeitBis: _, ...x }) => x) }} {...fieldAria('vo-ae-laufzeitBis', fehler.laufzeitBis, form.laufzeitBis === a.rahmen.bis ? undefined : 'h')} /></Field> : null}
          <Field id="vo-ae-wer" label="Wer will die Änderung?"><Auswahlliste id="vo-ae-wer" value={form.ausloeser} eintraege={AUSLOESER} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, ausloeser: wert as 'Kunde' | 'Wir' })) }} /></Field>
          <Field id="vo-ae-grund" label="Vermerk (nur intern)" error={fehler.grund}><input id="vo-ae-grund" className="tw-input" maxLength={200} autoComplete="off" value={form.grund} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, grund: wert })) }} {...fieldAria('vo-ae-grund', fehler.grund)} /></Field>
        </div>
        <div className="tw-vo-inhalt" aria-live="polite" aria-busy={rechnet || undefined}>
          {!leer && vorschau?.fehler ? <p className="tw-msg tw-msg-error" role="status">{vorschau.fehler}</p> : null}
          {fehler.positionen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.positionen}</p> : null}
          {antwort && antwort.vergleich.length > 0 ? <Aenderungsvergleich titel="Was sich ändert" zeilen={antwort.vergleich} waehrung={a.waehrung} einheit={einheitText} /> : null}
          {antwort ? <Aenderungspunkte x={antwort} preise={preise} /> : null}
        </div>
        <div className="tw-vo-knoepfe">
          <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || leer} onClick={() => void lege(fertig)}>{fertig ? 'Änderung bestätigen' : 'Änderung vorlegen'} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button>
          {fertig ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void lege(false)}>Nur sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
          <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void brichAb()}>Abbrechen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>
        </div>
      </div>
    </Card>
  )
}

/** Was vor der Bestätigung noch fehlt und worauf zu achten ist. */
export function Aenderungspunkte({ x, preise, grenzenstand }: { x: Auftragsaenderung; preise: boolean; grenzenstand?: Auftrag['grenzenstand'] }) {
  const gruende = x.freigabegruende ?? []
  return (
    <>
      {preise && x.freigabepflichtig ? <MessageStrip tone="warning" title="Eine zweite Person muss freigeben.">{x.darfFreigeben ? <ul className="tw-list-plain">{freigabezeilen({ freigabegruende: gruende, positionen: x.positionen.map((p) => p.position), grenzenstand }).map((z) => <li key={z}>{z}</li>)}</ul> : `${gruende.join('; ')}.`}</MessageStrip> : null}
      {x.offen.length > 0 ? (
        <ul className="tw-list-plain tw-vo-offen" aria-label="Offen vor der Bestätigung">
          {x.offen.map((o) => <li key={`${o.position ?? ''}${o.text}`}>{o.sprungziel?.startsWith('#/') ? <a href={o.sprungziel}>{o.text}</a> : o.text}<span className="tw-caption">{WARTESTELLE[o.bei]}</span></li>)}
        </ul>
      ) : null}
      {x.hinweise.length > 0 ? <ul className="tw-list-plain tw-vo-hinweise" aria-label="Hinweise">{x.hinweise.map((h) => <li key={h}>{h}</li>)}</ul> : null}
    </>
  )
}
