import { useCallback, useEffect, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { CalcSchema } from '../components/CalcSchema'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import {
  aktiviereSchema,
  ApiError,
  createSchema,
  deleteSchema,
  getSchema,
  getSchemaAenderungen,
  getSchemaAuswahl,
  neueSchemaVersion,
  probeSchema,
  setzeSchemaVorgabe,
  updateSchema,
  type Festbetragsbezug,
  type Kostenart,
  type SchemaDetail,
  type SchemaProbeErgebnis,
  type Schemarolle,
  type Zeilentyp,
} from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { formatCurrency } from '../lib/format'
import type { Route } from '../lib/router'
import {
  BEZUG_TEXT,
  feldSchluessel,
  fehlerJeFeld,
  KOSTENART_TEXT,
  KOSTENARTEN,
  mitBasis,
  mitSatz,
  neueZeile,
  ROLLE_TEXT,
  ROLLEN,
  setzeTyp,
  verschiebe,
  ZEILENTYP_TEXT,
  ZEILENTYPEN,
  zeileAusVorgabe,
  zeilenfehler,
  zeilenZuVorgaben,
  type SchemaZeileFormular,
} from '../lib/schema'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { Schemastatusbadge } from './SchemataPage'

interface Meldung { tone: Tone; title: string; text: string }
const DEBOUNCE_MS = 300
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/**
 * Kalkulationsschema anlegen (KS01, Vorlage: Vorgabeschema oder ein anderes Schema), ändern (KS02) und anzeigen (KS03).
 * Nur Entwürfe sind änderbar; Aktivieren prüft das Schema fachlich und löst die aktive Version derselben Kennung ab.
 * Die Probe rechnet live mit dem Beispielteil und vergleicht mit dem Vorgabeschema.
 */
export function SchemaPage({ id, vorlage, nurAnzeigen, onOpen }: { id: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const darfAendern = darf('kalkulation.schema.aendern')
  const [schema, setSchema] = useState<SchemaDetail | null>(null)
  const [kennung, setKennung] = useState('')
  const [bezeichnung, setBezeichnung] = useState('')
  const [zeilen, setZeilen] = useState<SchemaZeileFormular[]>([])
  const [gueltigAb, setGueltigAb] = useState('')
  const [serverfehler, setServerfehler] = useState<Record<string, string>>({})
  const [probe, setProbe] = useState<SchemaProbeErgebnis | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laedt, setLaedt] = useState(true)
  const [arbeitet, setArbeitet] = useState(false)
  const [loeschenFragen, setLoeschenFragen] = useState(false)

  /** Geladener Stand für die Rückfrage bei ungesicherten Änderungen. */
  const [stand, setStand] = useState<string | null>(null)

  const uebernehmen = useCallback((s: SchemaDetail) => {
    setStand(formularstand([s.kennung, s.bezeichnung, s.zeilen.map(zeileAusVorgabe)]))
    setSchema(s)
    setKennung(s.kennung)
    setBezeichnung(s.bezeichnung)
    setZeilen(s.zeilen.map(zeileAusVorgabe))
    setServerfehler({})
  }, [])

  // Laden: Schema (KS02/KS03) bzw. Vorlage für KS01 (anderes Schema oder das Vorgabeschema des Mandanten).
  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) { setLaedt(false); setMeldung({ tone: 'negative', title: 'Schema nicht geladen.', text: text(e) }) } }
    if (id) {
      getSchema(id, ctrl.signal).then((s) => { setLaedt(false); uebernehmen(s) }, fehlt)
    } else if (vorlage) {
      getSchema(vorlage, ctrl.signal).then((s) => {
        setLaedt(false)
        const kopie = s.zeilen.map(zeileAusVorgabe)
        setKennung('')
        setBezeichnung(`${s.bezeichnung} (Kopie)`)
        setZeilen(kopie)
        setStand(formularstand(['', `${s.bezeichnung} (Kopie)`, kopie]))
      }, fehlt)
    } else {
      getSchemaAuswahl(ctrl.signal).then((liste) => {
        setLaedt(false)
        const v = liste.find((s) => s.vorgabe) ?? liste[0]
        const start = v ? v.zeilen.map(zeileAusVorgabe) : []
        setZeilen(start)
        setStand(formularstand(['', '', start]))
      }, fehlt)
    }
    return () => ctrl.abort()
  }, [id, vorlage, uebernehmen])

  const neu = id === null
  const bearbeitbar = darfAendern && !nurAnzeigen && (neu || schema?.status === 'Entwurf')
  const freigeben = useUngesichert(bearbeitbar && !laedt && stand !== null && formularstand([kennung, bezeichnung, zeilen]) !== stand)
  const umgewandelt = useMemo(() => zeilenZuVorgaben(zeilen), [zeilen])

  // Probe: fachliche Prüfung und Rechnung mit dem Beispielteil, sobald sich etwas ändert.
  useEffect(() => {
    if (laedt || Object.keys(umgewandelt.fehler).length > 0) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      probeSchema({ kennung: kennung || 'NEU', bezeichnung, zeilen: umgewandelt.zeilen }, ctrl.signal).then(setProbe, () => undefined)
    }, DEBOUNCE_MS)
    return () => { window.clearTimeout(timer); ctrl.abort() }
  }, [laedt, kennung, bezeichnung, umgewandelt])

  const je = useMemo(() => ({ ...fehlerJeFeld(probe?.fehler ?? []), ...serverfehler, ...umgewandelt.fehler }), [probe, serverfehler, umgewandelt])
  const aendere = (key: number, f: (z: SchemaZeileFormular) => SchemaZeileFormular) => setZeilen((zs) => zs.map((z) => (z.key === key ? f(z) : z)))

  const ausfuehren = async (aktion: () => Promise<SchemaDetail>, erfolg: (s: SchemaDetail) => Meldung) => {
    if (arbeitet) return
    setArbeitet(true)
    try {
      const s = await aktion()
      setMeldung(erfolg(s))
      return s
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) setServerfehler(e.fields)
      const konflikt = e instanceof ApiError && e.status === 409
      setMeldung({ tone: 'negative', title: konflikt ? 'Nicht ausgeführt: Schema wurde inzwischen geändert oder ist kein Entwurf.' : 'Nicht ausgeführt.', text: text(e) })
      return undefined
    } finally {
      setArbeitet(false)
    }
  }

  const sichern = async () => {
    if (Object.keys(umgewandelt.fehler).length > 0) {
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(umgewandelt.fehler).join(' ') })
      return
    }
    const s = await ausfuehren(
      () => (schema ? updateSchema(schema.id, { version: schema.version, bezeichnung, zeilen: umgewandelt.zeilen }) : createSchema({ kennung, bezeichnung, zeilen: umgewandelt.zeilen })),
      (x) => ({ tone: 'positive', title: `Entwurf ${x.kennung} ${x.schemaVersion} gesichert.`, text: 'Zum Verwenden in Kalkulationen aktivieren; dabei wird das Schema vollständig geprüft.' }),
    )
    if (s) {
      uebernehmen(s)
      if (neu) onOpen({ page: 'schema', id: s.id })
    }
  }
  const aktion = async (f: (s: SchemaDetail) => Promise<SchemaDetail>, titel: (s: SchemaDetail) => string, hinweis: string) => {
    if (!schema) return
    const s = await ausfuehren(() => f(schema), (x) => ({ tone: 'positive', title: titel(x), text: hinweis }))
    if (s) {
      uebernehmen(s)
      if (s.id !== schema.id) onOpen({ page: 'schema', id: s.id })
    }
  }
  const loeschen = async () => {
    if (!schema) return
    setLoeschenFragen(false)
    try {
      await deleteSchema(schema.id, schema.version)
      freigeben()
      onOpen({ page: 'schemata' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: text(e) })
    }
  }

  const ladeAenderungen = useCallback((signal: AbortSignal) => getSchemaAenderungen(schema?.id ?? '', signal), [schema?.id])
  const titel = schema ? `${schema.kennung} ${schema.schemaVersion} ${schema.bezeichnung}` : 'Schema anlegen'
  const tcode = neu ? 'KS01' : bearbeitbar || (darfAendern && !nurAnzeigen) ? 'KS02' : 'KS03'
  const allgemein = je.zeilen
  const satzSichtbar = darf('kalkulation.details.sehen')

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {schema ? <Schemastatusbadge status={schema.status} vorgabe={schema.vorgabe} /> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Kalkulationsschema anlegen' : bearbeitbar ? 'Entwurf bearbeiten' : 'Kalkulationsschema anzeigen'} <span className="tw-mono">{tcode}</span>
            {schema ? ` · ${schema.verwendungen} Kalkulationen · ${schema.gueltigAb ? `gültig ab ${formatDate(schema.gueltigAb)}` : 'noch nicht aktiviert'}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {bearbeitbar ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={arbeitet || laedt} onClick={() => void sichern()}>{neu ? 'Entwurf anlegen' : 'Sichern'}</button> : null}
            {schema && bearbeitbar ? (
              <button type="button" className="tw-btn" disabled={arbeitet} onClick={() => void aktion((s) => aktiviereSchema(s.id, s.version, gueltigAb || null), (s) => `${s.kennung} ${s.schemaVersion} aktiviert.`, 'Neue Kalkulationen mit dieser Kennung rechnen jetzt mit dieser Version; gesicherte behalten ihre Version.')}>Aktivieren</button>
            ) : null}
            {schema && darfAendern && !nurAnzeigen && schema.status !== 'Entwurf' ? (
              <button type="button" className="tw-btn" disabled={arbeitet} onClick={() => void aktion((s) => neueSchemaVersion(s.id, s.version), (s) => `Entwurf ${s.kennung} ${s.schemaVersion} angelegt.`, 'Ändern, prüfen und aktivieren; bis dahin gilt die bisherige Version.')}>Neue Version</button>
            ) : null}
            {schema && darfAendern && !nurAnzeigen && schema.status === 'Aktiv' && !schema.vorgabe ? (
              <button type="button" className="tw-btn" disabled={arbeitet} onClick={() => void aktion((s) => setzeSchemaVorgabe(s.id, s.version), (s) => `${s.kennung} ist Vorgabe.`, 'Neue Kalkulationen starten mit diesem Schema.')}>Als Vorgabe</button>
            ) : null}
            {schema && darfAendern ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'schema-anlegen', vorlage: schema.id })}>Als Vorlage kopieren</button> : null}
            {schema && bearbeitbar ? <button type="button" className="tw-btn tw-btn-negative" disabled={arbeitet} onClick={() => setLoeschenFragen(true)}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'schemata', nurAnzeigen: tcode === 'KS03' })}>Zur Liste</button>
          </div>
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {loeschenFragen && schema ? (
            <MessageStrip
              tone="warning"
              title={`Entwurf ${schema.kennung} ${schema.schemaVersion} löschen?`}
              actions={<><button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Endgültig löschen</button><button type="button" className="tw-btn" onClick={() => setLoeschenFragen(false)}>Abbrechen</button></>}
            >
              Das lässt sich nicht rückgängig machen.
            </MessageStrip>
          ) : null}
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {schema && schema.status !== 'Entwurf' && darfAendern && !nurAnzeigen ? (
            <MessageStrip tone="information" title={`${schema.kennung} ${schema.schemaVersion} ist ${schema.status === 'Aktiv' ? 'aktiv' : 'abgelöst'}.`}>
              Aktive und abgelöste Versionen bleiben unverändert, damit gesicherte Kalkulationen nachvollziehbar bleiben. Änderungen über „Neue Version“.
            </MessageStrip>
          ) : null}
          <form className="tw-form" aria-label="Kalkulationsschema" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className="tw-fieldset-plain" disabled={!bearbeitbar}>
              <Card title="Kopf" id="card-ks-kopf">
                <div className="tw-form-grid">
                  <Field id="ks-kennung" label="Kennung" required error={je.kennung} hint={neu ? 'Großbuchstaben, Ziffern, - oder _, z. B. KUNDE-A' : null}>
                    <input id="ks-kennung" className="tw-input tw-mono" value={kennung} maxLength={20} autoComplete="off" aria-required="true" readOnly={!neu} onChange={(e) => setKennung(e.target.value.toUpperCase())} {...fieldAria('ks-kennung', je.kennung, neu ? 'hint' : null)} />
                  </Field>
                  <Field id="ks-bezeichnung" label="Bezeichnung" required wide error={je.bezeichnung}>
                    <input id="ks-bezeichnung" className="tw-input" value={bezeichnung} maxLength={100} autoComplete="off" aria-required="true" onChange={(e) => setBezeichnung(e.target.value)} {...fieldAria('ks-bezeichnung', je.bezeichnung)} />
                  </Field>
                  {schema && bearbeitbar ? (
                    <Field id="ks-gueltig" label="Gültig ab" hint="beim Aktivieren; leer = heute">
                      <input id="ks-gueltig" className="tw-input" type="date" value={gueltigAb} onChange={(e) => setGueltigAb(e.target.value)} {...fieldAria('ks-gueltig', null, 'hint')} />
                    </Field>
                  ) : null}
                </div>
              </Card>
            </fieldset>

              <Card title="Zeilen" id="card-ks-zeilen">
                {allgemein ? <MessageStrip tone="negative" title="Schema unvollständig.">{allgemein}</MessageStrip> : null}
                <p className="tw-caption tw-caption-inset">Gerechnet wird von oben nach unten; Basis sind frühere Zeilen. Jede Kostenart steht in genau einer Zeile; Rüsten und Laufen lassen sich in Maschine, Lohn und Energie teilen.</p>
                <div className="tw-schema-scroll" tabIndex={0} role="region" aria-label="Zeilen des Schemas, waagerecht scrollbar">
                <fieldset className="tw-fieldset-plain" disabled={!bearbeitbar}>
                <table className="tw-table tw-table-form tw-schema-table" aria-labelledby="card-ks-zeilen">
                  <thead>
                    <tr>
                      <th scope="col" className="tw-schema-nr">Zeile</th>
                      <th scope="col" className="tw-schema-text">Bezeichnung</th>
                      <th scope="col" className="tw-schema-art">Art</th>
                      <th scope="col" className="tw-schema-kosten">Kostenarten / Basis</th>
                      {satzSichtbar ? <th scope="col" className="tw-end">Satz</th> : null}
                      <th scope="col" className="tw-schema-art">Rolle</th>
                      <th scope="col">Optionen</th>
                      {bearbeitbar ? <th scope="col"><span className="tw-visually-hidden">Verschieben, entfernen</span></th> : null}
                    </tr>
                  </thead>
                  <tbody>
                    {zeilen.map((z, i) => {
                      const n = z.nummer || String(i + 1)
                      const f = (feld: string) => (je[feldSchluessel(i, feld)] ? true : undefined)
                      const meldungen = zeilenfehler(je, i)
                      return (
                        <tr key={z.key} data-zeile={z.nummer}>
                          <td>
                            <input className="tw-input-cell tw-input-short tw-mono" aria-label={`Nummer Zeile ${i + 1}`} value={z.nummer} maxLength={10} aria-invalid={f('nummer')} onChange={(e) => aendere(z.key, (x) => ({ ...x, nummer: e.target.value }))} />
                          </td>
                          <td className="tw-cell-wrap">
                            <input className="tw-input-cell" aria-label={`Bezeichnung Zeile ${n}`} value={z.bezeichnung} maxLength={100} aria-invalid={f('bezeichnung')} onChange={(e) => aendere(z.key, (x) => ({ ...x, bezeichnung: e.target.value }))} />
                            {meldungen.length > 0 ? <span className="tw-caption tw-cell-msg" role="note">{meldungen.join(' ')}</span> : null}
                          </td>
                          <td>
                            <select className="tw-input-cell" aria-label={`Art Zeile ${n}`} value={z.typ} onChange={(e) => aendere(z.key, (x) => setzeTyp(x, e.target.value as Zeilentyp))}>
                              {ZEILENTYPEN.map((t) => <option key={t} value={t}>{ZEILENTYP_TEXT[t]}</option>)}
                            </select>
                          </td>
                          <td className="tw-cell-wrap tw-schema-kosten">
                            {z.typ === 'Kostenart' && !bearbeitbar ? (
                              <span>{z.kostenarten.map((x) => KOSTENART_TEXT[x]).join(', ') || '–'}</span>
                            ) : z.typ === 'Kostenart' ? (
                              <fieldset className="tw-fieldset-plain tw-checks tw-checks-compact" aria-label={`Kostenarten Zeile ${n}`} aria-invalid={f('kostenarten')}>
                                {KOSTENARTEN.map((k: Kostenart) => (
                                  <label key={k} className="tw-check tw-caption">
                                    <input type="checkbox" checked={z.kostenarten.includes(k)} onChange={(e) => { const an = e.target.checked; aendere(z.key, (x) => ({ ...x, kostenarten: an ? [...x.kostenarten, k] : x.kostenarten.filter((y) => y !== k) })) }} />
                                    {KOSTENART_TEXT[k]}
                                  </label>
                                ))}
                              </fieldset>
                            ) : mitBasis(z.typ) ? (
                              <input className="tw-input-cell" aria-label={`Basis Zeile ${n}`} placeholder="z. B. 10, 20" value={z.basis} aria-invalid={f('basis')} onChange={(e) => aendere(z.key, (x) => ({ ...x, basis: e.target.value }))} />
                            ) : z.typ === 'Festbetrag' ? (
                              <select className="tw-input-cell" aria-label={`Bezug Festbetrag Zeile ${n}`} value={z.bezug} onChange={(e) => aendere(z.key, (x) => ({ ...x, bezug: e.target.value as Festbetragsbezug }))}>
                                {(Object.keys(BEZUG_TEXT) as Festbetragsbezug[]).map((b) => <option key={b} value={b}>{BEZUG_TEXT[b]}</option>)}
                              </select>
                            ) : <span className="tw-muted tw-caption">separat ausgewiesene Einmalkosten</span>}
                          </td>
                          {satzSichtbar ? (
                            <td>
                              {mitSatz(z.typ) || z.typ === 'Festbetrag' ? (
                                <span className="tw-cell-unit">
                                  <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`${z.typ === 'Festbetrag' ? 'Betrag €' : 'Satz %'} Zeile ${n}`} value={z.satz} aria-invalid={f(z.typ === 'Festbetrag' ? 'betragEuro' : 'satzProzent')} onChange={(e) => aendere(z.key, (x) => ({ ...x, satz: e.target.value }))} />
                                  <span className="tw-caption" aria-hidden="true">{z.typ === 'Festbetrag' ? '€' : '%'}</span>
                                </span>
                              ) : null}
                            </td>
                          ) : null}
                          <td>
                            <select className="tw-input-cell" aria-label={`Rolle Zeile ${n}`} value={z.rolle} aria-invalid={f('rolle')} onChange={(e) => aendere(z.key, (x) => ({ ...x, rolle: e.target.value as Schemarolle }))}>
                              {ROLLEN.map((r) => <option key={r} value={r}>{ROLLE_TEXT[r]}</option>)}
                            </select>
                          </td>
                          <td className="tw-cell-wrap">
                            {z.typ === 'Summe' ? (
                              <label className="tw-check tw-caption"><input type="checkbox" checked={z.zwischensumme} onChange={(e) => { const an = e.target.checked; aendere(z.key, (x) => ({ ...x, zwischensumme: an })) }} />Zwischensumme</label>
                            ) : null}
                            {mitSatz(z.typ) || z.typ === 'Festbetrag' ? (
                              <label className="tw-check tw-caption"><input type="checkbox" checked={z.uebersteuerbar} onChange={(e) => { const an = e.target.checked; aendere(z.key, (x) => ({ ...x, uebersteuerbar: an })) }} />in Kalkulation übersteuerbar</label>
                            ) : null}
                          </td>
                          {bearbeitbar ? (
                            <td className="tw-nowrap">
                              <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} nach oben`} disabled={i === 0} onClick={() => setZeilen((zs) => verschiebe(zs, i, -1))}>↑</button>
                              <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} nach unten`} disabled={i === zeilen.length - 1} onClick={() => setZeilen((zs) => verschiebe(zs, i, 1))}>↓</button>
                              <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} entfernen`} onClick={() => setZeilen((zs) => zs.filter((y) => y.key !== z.key))}>×</button>
                            </td>
                          ) : null}
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
                </fieldset>
                </div>
                {bearbeitbar ? (
                  <p className="tw-card-note">
                    <button type="button" className="tw-btn" onClick={() => setZeilen((zs) => [...zs, neueZeile(zs)])}>Zeile hinzufügen</button>
                  </p>
                ) : null}
              </Card>
          </form>
          {schema ? <Aenderungen laden={ladeAenderungen} stand={`${schema.id}-${schema.version}`} /> : null}
        </div>

        <div className="tw-col-side">
          <Card title="Prüfung" id="card-ks-pruefung">
            {probe === null ? <p className="tw-muted">{laedt ? 'Schema wird geladen …' : 'Wird geprüft …'}</p> : probe.fehler.length === 0 && Object.keys(umgewandelt.fehler).length === 0 ? (
              <MessageStrip tone="positive" title="Schema ist gültig.">Keine Zyklen, jede Kostenart genau einmal, Herstellkosten und Verkaufspreis eindeutig.</MessageStrip>
            ) : (
              <ul className="tw-caption tw-caption-inset" aria-label="Prüfmeldungen">
                {[...probe.fehler.map((x) => x.meldung), ...Object.values(umgewandelt.fehler)].map((m) => <li key={m}>{m}</li>)}
              </ul>
            )}
          </Card>
          {satzSichtbar ? (
            <Card title="Probe mit Beispielteil" id="card-ks-probe">
              {probe?.ergebnis ? (
                <>
                  <p className="tw-caption tw-caption-inset">
                    {`${probe.kalkulation}: ${formatCurrency(probe.ergebnis.preisJePreiseinheit)} je Stück`}
                    {probe.vergleichPreisJePreiseinheit != null ? ` · mit ${probe.vergleichSchema} ${formatCurrency(probe.vergleichPreisJePreiseinheit)}` : ''}
                  </p>
                  {probe.ergebnis.schema ? <CalcSchema rows={probe.ergebnis.schema} caption="Probe Kalkulationsschema" preiseinheit={probe.ergebnis.preiseinheit} /> : null}
                </>
              ) : <p className="tw-muted">Rechnet, sobald das Schema gültig ist.</p>}
            </Card>
          ) : null}
        </div>
      </div>
    </div>
  )
}
