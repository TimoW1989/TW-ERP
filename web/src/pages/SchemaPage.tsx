import { useCallback, useEffect, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { CalcSchema } from '../components/CalcSchema'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Schemazeilen } from '../components/kalkulation/Schemazeilen'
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
  stilllegeSchema,
  updateSchema,
  type SchemaDetail,
  type SchemaProbeErgebnis,
  fehlertext,
} from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { formatCurrency } from '../lib/format'
import { protokollnamen } from '../lib/protokoll'
import type { Route } from '../lib/router'
import { fehlerJeFeld, zeileAusVorgabe, zeilenZuVorgaben, type SchemaZeileFormular } from '../lib/schema'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { useObjektname } from '../lib/objektname'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { Schemastatusbadge } from './SchemataPage'

interface Meldung { tone: Tone; title: string; text: string }
const DEBOUNCE_MS = 300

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
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) { setLaedt(false); setMeldung({ tone: 'negative', title: 'Schema nicht geladen.', text: fehlertext(e) }) } }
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
  const satzSichtbar = darf('kalkulation.details.sehen')
  const bearbeitbar = darfAendern && !nurAnzeigen && (neu || schema?.status === 'Entwurf')
  const freigeben = useUngesichert(bearbeitbar && !laedt && stand !== null && formularstand([kennung, bezeichnung, zeilen]) !== stand)
  const umgewandelt = useMemo(() => zeilenZuVorgaben(zeilen), [zeilen])

  // Probe: fachliche Prüfung und Rechnung mit dem Beispielteil, sobald sich etwas ändert.
  // Sie nennt Preise und braucht deshalb die Sicht auf Kosten.
  useEffect(() => {
    if (!satzSichtbar || laedt || Object.keys(umgewandelt.fehler).length > 0) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      probeSchema({ kennung: kennung || 'NEU', bezeichnung, zeilen: umgewandelt.zeilen }, ctrl.signal).then(setProbe, () => undefined)
    }, DEBOUNCE_MS)
    return () => { window.clearTimeout(timer); ctrl.abort() }
  }, [satzSichtbar, laedt, kennung, bezeichnung, umgewandelt])

  const je = useMemo(() => ({ ...fehlerJeFeld(probe?.fehler ?? []), ...serverfehler, ...umgewandelt.fehler }), [probe, serverfehler, umgewandelt])

  const ausfuehren = async (aktion: () => Promise<SchemaDetail>, erfolg: (s: SchemaDetail) => Meldung) => {
    if (arbeitet) return
    setArbeitet(true)
    try {
      const s = await aktion()
      setMeldung(erfolg(s))
      return s
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setServerfehler(e.fields))
      const konflikt = e instanceof ApiError && e.status === 409
      setMeldung({ tone: 'negative', title: konflikt ? 'Nicht ausgeführt: Schema wurde inzwischen geändert oder ist kein Entwurf.' : 'Nicht ausgeführt.', text: fehlertext(e) })
      return undefined
    } finally {
      setArbeitet(false)
    }
  }

  const sichern = async () => {
    if (Object.keys(umgewandelt.fehler).length > 0) {
      mitFehlerfokus(() => setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(umgewandelt.fehler).join(' ') }))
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
  const stilllegen = async () => {
    if (!schema || !(await bestaetige({ titel: `Schema ${schema.kennung} ${schema.schemaVersion} stilllegen?`, text: 'Es steht danach für Kalkulationen nicht mehr zur Wahl. Wieder verwenden: „Neue Version“ anlegen und aktivieren.', aktion: 'Stilllegen' }))) return
    await aktion((s) => stilllegeSchema(s.id, s.version), (s) => `${s.kennung} ${s.schemaVersion} stillgelegt.`, 'Keine Kalkulation hat es verwendet; neue können es nicht mehr wählen.')
  }
  const loeschen = async () => {
    if (!schema || !(await bestaetige({ titel: `Entwurf ${schema.kennung} ${schema.schemaVersion} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteSchema(schema.id, schema.version)
      freigeben()
      meldeNachWechsel(`Entwurf ${schema.kennung} ${schema.schemaVersion} gelöscht.`)
      onOpen({ page: 'schemata' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }

  const ladeAenderungen = useCallback((signal: AbortSignal) => getSchemaAenderungen(schema?.id ?? '', signal), [schema?.id])
  const titel = schema ? `${schema.kennung} ${schema.schemaVersion} ${schema.bezeichnung}` : 'Schema anlegen'
  const tcode = neu ? 'KS01' : bearbeitbar || (darfAendern && !nurAnzeigen) ? 'KS02' : 'KS03'
  useObjektname(schema ? `${schema.kennung} ${schema.schemaVersion}` : null)
  const namen = useMemo(() => protokollnamen({ zeilen: umgewandelt.zeilen }), [umgewandelt])

  return (
    <div className="tw-objpage tw-objpage-schema">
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
            {schema && darfAendern && !nurAnzeigen && schema.status === 'Aktiv' && !schema.vorgabe && schema.verwendungen === 0 ? (
              <button type="button" className="tw-btn" disabled={arbeitet} title="Aktives, nirgends verwendetes Schema aus der Auswahl nehmen" onClick={() => void stilllegen()}>Stilllegen</button>
            ) : null}
            {schema && darfAendern ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'schema-anlegen', vorlage: schema.id })}>Als Vorlage kopieren</button> : null}
            {schema && bearbeitbar ? <button type="button" className="tw-btn tw-btn-negative" disabled={arbeitet} onClick={() => void loeschen()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'schemata', nurAnzeigen: tcode === 'KS03' })}>Zur Liste</button>
          </div>
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {schema && schema.status !== 'Entwurf' && darfAendern && !nurAnzeigen ? (
            <MessageStrip tone="information" title={`${schema.kennung} ${schema.schemaVersion} ist ${schema.status === 'Aktiv' ? 'aktiv' : 'abgelöst'}.`}>
              Aktive und abgelöste Versionen bleiben unverändert, damit gesicherte Kalkulationen nachvollziehbar bleiben. Änderungen über „Neue Version“.
            </MessageStrip>
          ) : null}
          <form className="tw-form" aria-label="Kalkulationsschema" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className={bearbeitbar ? 'tw-fieldset-plain' : 'tw-fieldset-plain tw-nur-lesen'} disabled={!bearbeitbar}>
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

            <Schemazeilen zeilen={zeilen} aendern={setZeilen} fehler={je} bearbeitbar={bearbeitbar} satzSichtbar={satzSichtbar} />
          </form>
          {schema ? <Aenderungen laden={ladeAenderungen} stand={`${schema.id}-${schema.version}`} namen={namen} /> : null}
        </div>

        <div className="tw-col-side">
          {satzSichtbar ? <Card title="Prüfung" id="card-ks-pruefung">
            {probe === null ? <p className="tw-muted">{laedt ? 'Schema wird geladen …' : 'Wird geprüft …'}</p> : probe.fehler.length === 0 && Object.keys(umgewandelt.fehler).length === 0 ? (
              <MessageStrip tone="positive" title="Schema ist gültig.">Keine Zyklen, jede Kostenart genau einmal, Herstellkosten und Verkaufspreis eindeutig.</MessageStrip>
            ) : (
              <ul className="tw-caption tw-caption-inset" aria-label="Prüfmeldungen">
                {[...probe.fehler.map((x) => x.meldung), ...Object.values(umgewandelt.fehler)].map((m) => <li key={m}>{m}</li>)}
              </ul>
            )}
          </Card> : null}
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
