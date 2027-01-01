import type { Empfaenger } from '../lib/aufgaben'
import { Auswahlliste } from './Auswahlliste'
import { Field, fieldAria } from './Field'

/** „r:Rolle“ oder „p:Kennung“ als Felder der Eingabe; leer heißt: die Vorgabe gilt. */
export const empfaengerAus = (an: string): { rolle?: string; person?: string } => (an.startsWith('r:') ? { rolle: an.slice(2) } : an.startsWith('p:') ? { person: an.slice(2) } : {})

/** Rolle oder Person wählen; `leer` nennt, was ohne Wahl gilt. */
export function Empfaengerwahl({ id, value, onChange, empfaenger, leer, error, hint }: {
  id: string; value: string; onChange: (an: string) => void; empfaenger: Empfaenger | null; leer: string; error?: string; hint?: string
}) {
  return (
    <Field id={id} label="An" error={error} hint={hint}>
      <Auswahlliste id={id} filter leer={leer} value={value} onChange={(e) => onChange(e.target.value)} keineTreffer="Niemand gefunden." {...fieldAria(id, error, hint)} eintraege={[
        ...(empfaenger?.rollen ?? []).map((r) => ({ wert: `r:${r}`, text: r, gruppe: 'Rollen' })),
        ...(empfaenger?.personen ?? []).map((p) => ({ wert: `p:${p.id}`, text: p.name, suche: p.rollen.join(' '), gruppe: 'Personen' })),
      ]} />
    </Field>
  )
}
