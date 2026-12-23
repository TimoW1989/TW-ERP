import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { Preisherkunft } from '../components/preise/Preisherkunft'
import { fehlertext } from '../lib/api'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../lib/auswahlsuche'
import { isoDate } from '../lib/datum'
import { feldwert, parseNumber } from '../lib/format'
import { getArtikelStamm, type ArtikelStamm } from '../lib/material'
import { einheitenZu, fragePreis, geldText, jeText, type Preisergebnis, type Preisfrage } from '../lib/preise'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
/** So lange nach der letzten Eingabe wird gefragt. */
const PAUSE_MS = 250

/** Preisauskunft (VK33): Kunde, Artikel, Menge; der Preis erscheint ohne Klick, mit Herkunft und Rechenweg. */
export function PreisauskunftPage() {
  const [f, setF] = useState(() => ({ kunde: '', artikel: '', index: null as string | null, menge: '1', einheit: '', stichtag: isoDate(new Date()), preismenge: '' }))
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [antwort, setAntwort] = useState<{ frage: string; ergebnis: Preisergebnis | null; fehler: string | null } | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelStamm(ctrl.signal).then(setStamm, () => undefined)
    return () => ctrl.abort()
  }, [])
  const artikel = useArtikelZu(f.artikel)
  const einheiten = artikel ? einheitenZu(artikel) : []
  const einheit = einheiten.includes(f.einheit) ? f.einheit : (einheiten[0] ?? '')
  const index = f.index ?? artikel?.zeichnungsindex ?? ''
  const menge = parseNumber(f.menge)
  const preismenge = f.preismenge.trim() ? parseNumber(f.preismenge) : null
  const mengenfehler = f.menge.trim() && !(menge > 0) ? 'Eine Zahl größer als 0.' : null
  const jeFehler = preismenge !== null && !(preismenge > 0) ? 'Eine Zahl größer als 0.' : null
  const frage: Preisfrage | null = artikel && einheit && menge > 0 && !jeFehler && f.stichtag ? { artikel: artikel.nummer, index: index || null, kunde: f.kunde || null, menge, einheit, stichtag: f.stichtag, preismenge } : null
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

  const einheitText = (k: string) => stamm?.einheiten.feste.find((e) => e.kennung === k)?.anzeige ?? k
  const gezeigt = schluessel ? antwort : null
  const aktuell = gezeigt?.frage === schluessel
  const p = gezeigt?.ergebnis?.preis
  const setze = (teil: Partial<typeof f>) => setF((alt) => ({ ...alt, ...teil }))
  const mitIndex = artikel !== null && (artikel.zeichnungsteil || artikel.indizes.length > 0)
  return (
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
            <Card title="Anfrage" id="card-vk-frage">
              <div className="tw-form-grid">
                <Partnerwahl id="pa-kunde" label="Kunde" rolle="Kunde" anlegen={false} value={f.kunde} onChange={(kunde) => setze({ kunde })} hint="leer = Standardpreis" />
                <Field id="pa-artikel" label="Artikel" required hint={artikel ? artikel.bezeichnung : f.artikel.trim() ? 'Noch kein Artikel gewählt.' : undefined}>
                  <Auswahlliste id="pa-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={f.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value, index: null, einheit: '' })} {...fieldAria('pa-artikel', null, artikel || f.artikel.trim() ? 'h' : null)} />
                </Field>
                <Field id="pa-menge" label="Menge" number required error={mengenfehler}>
                  <input id="pa-menge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={f.menge} onFocus={(e) => e.target.select()} onChange={(e) => setze({ menge: e.target.value })} {...fieldAria('pa-menge', mengenfehler)} />
                </Field>
                <Field id="pa-einheit" label="Einheit">
                  <Auswahlliste id="pa-einheit" value={einheit} disabled={!artikel} onChange={(e) => setze({ einheit: e.target.value })} eintraege={einheiten.map((k) => ({ wert: k, text: einheitText(k) }))} />
                </Field>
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
            </Card>
          </form>
        </div>
        <div className="tw-col-side">
          <Card title="Preis" id="card-vk-preis">
            <div className="tw-vk-ergebnis" aria-live="polite" aria-busy={Boolean(schluessel) && !aktuell}>
              {!frage ? <p className="tw-muted">Artikel und Menge angeben, der Preis erscheint von selbst.</p> : null}
              {gezeigt?.fehler ? <MessageStrip tone="negative" title="Keine Auskunft.">{gezeigt.fehler}</MessageStrip> : null}
              {gezeigt?.ergebnis?.keinPreis ? <MessageStrip tone="warning" title="Kein Preis.">{gezeigt.ergebnis.keinPreis}</MessageStrip> : null}
              {p ? (
                <>
                  <p className="tw-vk-preis"><strong>{geldText(p.betrag, p.waehrung)}</strong> je {p.preismenge === 1 ? einheitText(p.einheit) : jeText(p.preismenge, p.einheit)}</p>
                  <p>Position: <strong>{geldText(p.positionswert, p.waehrung)}</strong>{p.gewichtKg === null ? '' : ` · ${feldwert(p.gewichtKg)} kg`}</p>
                </>
              ) : null}
              {gezeigt?.ergebnis ? <Preisherkunft ergebnis={gezeigt.ergebnis} /> : null}
            </div>
          </Card>
        </div>
      </div>
    </div>
  )
}
