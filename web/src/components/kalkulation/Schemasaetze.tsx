import type { SchemaAuswahl, Schemabezug } from '../../lib/api'
import { bezugText, feldwert, hatSatz, satzSchluessel, schemasatz, setzeSchemasatz, type Feldfehler } from '../../lib/kalkulationFormular'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const schemaWert = (s: SchemaAuswahl) => `${s.kennung}|${s.schemaVersion}`

/** Schemawahl und übersteuerbare Sätze einer Kalkulation. Kennt weder Seite noch Server. */
export function Schemasaetze({ schemata, schema, bezug, nachfolger, saetze, fehler, details, nurLesen, schemaFrei, darfZuschlaege, schemaText, onSchema, onSaetze, onSchemata }: {
  /** Schemata zur Wahl. */
  schemata: readonly SchemaAuswahl[]
  schema: SchemaAuswahl | undefined
  bezug: Schemabezug | null
  /** Neuere aktive Version, wenn die gesicherte abgelöst ist. */
  nachfolger: SchemaAuswahl | undefined
  /** Übersteuerte Sätze je Schemazeile. */
  saetze: Readonly<Record<string, string>>
  fehler: Feldfehler
  details: boolean
  nurLesen: boolean
  /** Schema wählbar: neue Kalkulation oder Recht auf Zuschläge. */
  schemaFrei: boolean
  darfZuschlaege: boolean
  /** Schema der Anzeige („STANDARD 1 – …“). */
  schemaText: string
  onSchema: (s: SchemaAuswahl) => void
  onSaetze: (saetze: Record<string, string>) => void
  /** Zur Schemapflege; fehlt ohne Recht. */
  onSchemata?: () => void
}) {
  return (
    <Card title="Schema und Sätze" id="card-saetze">
      {nachfolger && bezug && !nurLesen && schemaFrei ? (
        <MessageStrip
          tone="information"
          title={`Schema ${bezugText(bezug)} ist abgelöst.`}
          actions={<button type="button" className="tw-btn" onClick={() => onSchema(nachfolger)}>{`Auf ${nachfolger.kennung} ${nachfolger.schemaVersion} umstellen`}</button>}
        >
          {`Aktuell ist Version ${nachfolger.schemaVersion}. Der gesicherte Preis bleibt, bis neu gesichert wird; umstellen rechnet mit der neuen Version und zeigt die Abweichung im Kalkulationsschema.`}
        </MessageStrip>
      ) : null}
      <div className="tw-form-grid">
        {nurLesen ? (
          <Field id="ka-schema" label="Kalkulationsschema" wide>
            <input id="ka-schema" className="tw-input" readOnly value={schemaText} />
          </Field>
        ) : (
          <Field
            id="ka-schema"
            label="Kalkulationsschema"
            wide
            hint={schema ? `${schema.bezeichnung}${schema.status === 'Abgeloest' ? ' · abgelöst' : ''}${darfZuschlaege ? '' : schemaFrei ? ' · Zuschläge ändert der Kalkulator' : ' · Schema und Zuschläge ändert der Kalkulator'}` : null}
            extra={onSchemata ? <button type="button" className="tw-link" onClick={onSchemata}>Schemata anzeigen (KS03)</button> : null}
          >
            <Auswahlliste id="ka-schema" disabled={!schemaFrei} value={schema ? schemaWert(schema) : ''} placeholder="Vorgabeschema"
              onChange={(e) => { const wert = e.target.value; const s = schemata.find((x) => schemaWert(x) === wert); if (s) onSchema(s) }}
              eintraege={schemata.map((x) => ({ wert: schemaWert(x), text: `${x.kennung} ${x.schemaVersion}${x.vorgabe ? ' (Vorgabe)' : ''}${x.status === 'Abgeloest' ? ' (abgelöst)' : ''}` }))} {...fieldAria('ka-schema', null, schema ? 'hint' : null)} />
          </Field>
        )}
        {details && schema && !nurLesen ? schema.zeilen.filter(hatSatz).map((z) => {
          const id = `ka-${satzSchluessel(z.nummer)}`
          const vorgabe = schemasatz(z)
          const eigen = saetze[z.nummer]
          const einheit = z.typ === 'Festbetrag' ? '€' : '%'
          const meldung = fehler[satzSchluessel(z.nummer)]
          const hint = !z.uebersteuerbar ? 'im Schema fest' : eigen !== undefined ? `übersteuert; Schema ${feldwert(vorgabe)} ${einheit}` : 'aus dem Schema'
          return (
            <Field
              key={z.nummer}
              id={id}
              label={`${z.nummer} ${z.bezeichnung}`}
              unit={einheit}
              number
              hint={hint}
              error={meldung}
              extra={eigen !== undefined && darfZuschlaege ? <button type="button" className="tw-link" onClick={() => onSaetze(setzeSchemasatz(saetze, z, ''))}>Schemasatz übernehmen</button> : null}
            >
              <input id={id} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" disabled={!z.uebersteuerbar || !darfZuschlaege} value={eigen ?? feldwert(vorgabe)} onChange={(e) => onSaetze(setzeSchemasatz(saetze, z, e.target.value))} {...fieldAria(id, meldung, hint)} />
            </Field>
          )
        }) : null}
      </div>
    </Card>
  )
}
