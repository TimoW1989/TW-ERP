import { feldwert } from '../../lib/format'
import { geldText, jeText, PREISBASIS, type Preisbasis, type Staffelstufe } from '../../lib/preise'

/** Preis einer Zeile zum Lesen: ein Betrag oder je Stufe eine Zeile „ab 100 kg  6,20 €“. Leer ist die Basis nur beim Einlesen, wenn die Einheit der Datei unbekannt ist. */
export function Staffeltabelle({ staffel, basis, preismenge, waehrung }: { staffel: readonly Staffelstufe[]; basis: Preisbasis | ''; preismenge: number; waehrung: string }) {
  const je = basis ? `je ${jeText(preismenge, basis)}` : '(Einheit unbekannt)'
  if (staffel.length === 1) return <span className="tw-nowrap">{geldText(staffel[0]?.preis ?? 0, waehrung)} {je}</span>
  return (
    <ul className="tw-vk-staffel" aria-label={`Staffelpreise ${je}`}>
      {staffel.map((s, i) => (
        <li key={`${i}-${s.abMenge}`}><span className="tw-muted">ab {feldwert(s.abMenge)} {basis ? PREISBASIS[basis] : ''}</span><span>{geldText(s.preis, waehrung)}{i === 0 ? ` ${je}` : ''}</span></li>
      ))}
    </ul>
  )
}
