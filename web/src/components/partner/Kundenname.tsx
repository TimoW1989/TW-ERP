import { useCallback, useRef } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { getPartnerliste, ortText, type Partnerrolle } from '../../lib/partner'
import { normalisiere } from '../../lib/suche'
import { Auswahlliste, filtereEintraege, type Auswahleintrag, type Auswahltreffer } from '../Auswahlliste'

const HOECHSTENS = 20
const spaltenFuer = (kopf: string) => [{ kopf }, { kopf: 'Name', gedaempft: true }, { kopf: 'Ort', gedaempft: true }, { kopf: 'Partner', mono: true, gedaempft: true }]
const SPALTEN: Readonly<Record<Partnerrolle, ReturnType<typeof spaltenFuer>>> = { Kunde: spaltenFuer('Kunde'), Lieferant: spaltenFuer('Lieferant'), Fremdbearbeiter: spaltenFuer('Fremdbearbeiter'), Spediteur: spaltenFuer('Spediteur') }
const KEINE: readonly string[] = []

/**
 * Kundenname als Text mit Vorschlägen aus dem Partnerstamm (bis die Belege die Partnernummer tragen). Vorgeschlagen wird der Kurzname: So
 * heißen die Kunden in den vorhandenen Artikeln, eine andere Schreibweise ergäbe zur selben Zeichnung einen zweiten Artikel. Freitext bleibt
 * erlaubt, ein Vorschlag gilt erst, wenn er gewählt ist. Ohne Recht auf Partner ist es ein gewöhnliches Eingabefeld. Mit `rolle` dasselbe für Fremdbearbeiter
 * und Lieferanten; `zelle` für Tabellen.
 */
export function Kundenname({ id, value, onChange, maxLength, bekannt = KEINE, title, onPartner, rolle = 'Kunde', zelle = false, ...aria }: {
  id?: string
  value: string
  onChange: (e: { target: { value: string } }) => void
  maxLength: number
  /** Weitere schon benutzte Namen, z. B. aus der Liste der Seite; muss stabil sein. */
  bekannt?: readonly string[]
  title?: string
  disabled?: boolean
  /** Partnernummer zum Text, sobald er einem Vorschlag aus dem Stamm entspricht, sonst null; für Belege, die die Nummer tragen. */
  onPartner?: (nummer: string | null) => void
  rolle?: Partnerrolle
  zelle?: boolean
  'aria-label'?: string
  'data-spalte'?: string
  'aria-required'?: 'true'
  'aria-invalid'?: boolean
  'aria-describedby'?: string
}) {
  const stamm = useDarf()('partner.stamm.sehen')
  const nummern = useRef(new Map<string, string>())
  const lade = useCallback(async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const eigene = filtereEintraege(bekannt.map((k) => ({ wert: k, text: k, zellen: [k, '–', '–', '–'] })), suche)
    // Der Stamm ist nur ein Vorschlag: Antwortet er nicht, bleiben die Namen der Seite.
    const partner = stamm ? await getPartnerliste({ suche, rolle, groesse: HOECHSTENS }, signal).catch(() => null) : null
    const eintraege = new Map<string, Auswahleintrag>()
    for (const p of partner?.zeilen ?? []) nummern.current.set(p.kurzname, p.nummer)
    for (const p of partner?.zeilen ?? []) if (p.kurzname.length <= maxLength) eintraege.set(normalisiere(p.kurzname), { wert: p.kurzname, text: p.kurzname, zellen: [p.kurzname, p.name, ortText(p), p.nummer] })
    const ausStamm = eintraege.size
    for (const e of eigene) if (!eintraege.has(normalisiere(e.wert))) eintraege.set(normalisiere(e.wert), e)
    return { eintraege: [...eintraege.values()], treffer: (partner?.treffer ?? 0) + eintraege.size - ausStamm }
  }, [stamm, bekannt, maxLength, rolle])

  if (!stamm && bekannt.length === 0) return <input id={id} className={zelle ? 'tw-input-cell' : 'tw-input'} autoComplete="off" maxLength={maxLength} value={value} title={title} onChange={onChange} {...aria} />
  return <Auswahlliste id={id} zelle={zelle} freitext nurVorschlag lade={lade} value={value} onChange={(e) => { onChange(e); onPartner?.(nummern.current.get(e.target.value) ?? null) }} maxLength={maxLength} spalten={SPALTEN[rolle]} keineTreffer="Nicht im Partnerstamm; der Name wird so gespeichert." {...aria} />
}
