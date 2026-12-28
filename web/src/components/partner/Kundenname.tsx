import { useCallback, useEffect, useEffectEvent, useRef, useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { getPartnerliste, ortText, sperrText, type Partnerrolle } from '../../lib/partner'
import { normalisiere } from '../../lib/suche'
import { Auswahlliste, filtereEintraege, type Auswahleintrag, type Auswahltreffer } from '../Auswahlliste'

const HOECHSTENS = 20
/** Beim Verlassen zählt nur der genaue Name; er soll nicht hinter ähnlichen verschwinden. */
const GENAU_HOECHSTENS = 200
const spaltenFuer = (kopf: string) => [{ kopf }, { kopf: 'Name', gedaempft: true }, { kopf: 'Ort', gedaempft: true }, { kopf: 'Partner', mono: true, gedaempft: true }]
const SPALTEN: Readonly<Record<Partnerrolle, ReturnType<typeof spaltenFuer>>> = { Kunde: spaltenFuer('Kunde'), Lieferant: spaltenFuer('Lieferant'), Fremdbearbeiter: spaltenFuer('Fremdbearbeiter'), Spediteur: spaltenFuer('Spediteur') }
const KEINE: readonly string[] = []

/**
 * Kundenname mit Vorschlägen aus dem Partnerstamm. Ein gewählter Vorschlag bringt die Partnernummer mit; Freitext bleibt
 * erlaubt, ein Vorschlag gilt erst, wenn er gewählt ist. Ohne Recht auf Partner ist es ein gewöhnliches Eingabefeld. Mit `rolle`
 * dasselbe für Fremdbearbeiter und Lieferanten; `zelle` für Tabellen.
 */
export function Kundenname({ id, value, onChange, maxLength, bekannt = KEINE, title, rolle = 'Kunde', zelle = false, onSperre, ...aria }: {
  id?: string
  value: string
  /** `partner`: Nummer zum Text, sobald er einem Vorschlag aus dem Stamm entspricht, sonst null. */
  onChange: (e: { target: { value: string } }, partner: string | null) => void
  maxLength: number
  /** Weitere schon benutzte Namen, z. B. aus der Liste der Seite; muss stabil sein. */
  bekannt?: readonly string[]
  title?: string
  disabled?: boolean
  rolle?: Partnerrolle
  zelle?: boolean
  /** Im Feld steht die Nummer eines gesperrten Partners: warum er nicht wählbar ist, sonst null. Muss stabil sein. */
  onSperre?: (grund: string | null) => void
  'aria-label'?: string
  'data-spalte'?: string
  'aria-required'?: 'true'
  'aria-invalid'?: boolean
  'aria-describedby'?: string
}) {
  const stamm = useDarf()('partner.stamm.sehen')
  /** Kurzname → Nummern; heißen zwei Partner gleich, steht die Nummer mit in der Auswahl, der Name allein wählt keinen. */
  const nummern = useRef(new Map<string, Set<string>>())
  const nummerZu = (text: string): string | null => { const n = nummern.current.get(text); return n?.size === 1 ? ([...n][0] ?? null) : null }
  /** Schnell getippt: Der Name steht schon da, wenn der Stamm antwortet. Dann kommt die Nummer nach, aber nur zu eigener Eingabe. */
  const getippt = useRef(false)
  const [antworten, setAntworten] = useState(0)
  const gesperrte = useRef(new Map<string, string>())
  const melde = useEffectEvent(() => onSperre?.(gesperrte.current.get(value.trim()) ?? null))
  useEffect(() => { melde() }, [value, antworten])
  const reicheNach = useEffectEvent(() => { const n = getippt.current ? nummerZu(value) : null; if (n) { getippt.current = false; onChange({ target: { value } }, n) } })
  useEffect(() => { if (antworten > 0) reicheNach() }, [antworten])
  const [verlassen, setVerlassen] = useState<string | null>(null)
  useEffect(() => {
    if (verlassen === null || !stamm) return
    const ctrl = new AbortController()
    getPartnerliste({ suche: verlassen, rolle, gesperrte: true, groesse: GENAU_HOECHSTENS }, ctrl.signal).then((l) => {
      if (ctrl.signal.aborted) return
      merke(nummern.current, l.zeilen.filter((p) => !sperrText(p)))
      merkeSperren(gesperrte.current, l.zeilen)
      setAntworten((x) => x + 1)
    }, () => undefined)
    return () => ctrl.abort()
  }, [verlassen, stamm, rolle])
  const lade = useCallback(async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const eigene = filtereEintraege(bekannt.map((k) => ({ wert: k, text: k, zellen: [k, '–', '–', '–'] })), suche)
    // Der Stamm ist nur ein Vorschlag: Antwortet er nicht, bleiben die Namen der Seite.
    const partner = stamm ? await getPartnerliste({ suche, rolle, gesperrte: true, groesse: HOECHSTENS }, signal).catch(() => null) : null
    const eintraege = new Map<string, Auswahleintrag>()
    merke(nummern.current, partner?.zeilen.filter((p) => !sperrText(p)) ?? [])
    merkeSperren(gesperrte.current, partner?.zeilen ?? [])
    for (const p of partner?.zeilen ?? []) {
      const sperre = sperrText(p)
      if (sperre) {
        const wert = `${p.kurzname} (${p.nummer})`
        eintraege.set(normalisiere(wert), { wert, text: wert, nummer: p.nummer, gesperrt: true, zellen: [p.kurzname, p.name, ortText(p), `${p.nummer} ${sperre}`] })
        continue
      }
      const mehrere = (nummern.current.get(p.kurzname)?.size ?? 0) > 1
      const wert = mehrere ? `${p.kurzname} (${p.nummer})` : p.kurzname
      if (mehrere) nummern.current.set(wert, new Set([p.nummer]))
      if (wert.length <= maxLength) eintraege.set(normalisiere(wert), { wert, text: wert, nummer: p.nummer, zellen: [p.kurzname, p.name, ortText(p), p.nummer] })
    }
    const ausStamm = eintraege.size
    if (partner) setAntworten((x) => x + 1)
    for (const e of eigene) if (!eintraege.has(normalisiere(e.wert))) eintraege.set(normalisiere(e.wert), e)
    return { eintraege: [...eintraege.values()], treffer: (partner?.treffer ?? 0) + eintraege.size - ausStamm }
  }, [stamm, bekannt, maxLength, rolle])

  if (!stamm && bekannt.length === 0) return <input id={id} className={zelle ? 'tw-input-cell' : 'tw-input'} autoComplete="off" maxLength={maxLength} value={value} title={title} onChange={(e) => onChange(e, null)} {...aria} />
  // Wer den Namen tippt und gleich weitergeht, wartet nicht auf die Vorschläge: Dann fragt das Feld beim Verlassen nach.
  return <span className="tw-auswahl" onBlurCapture={() => { if (getippt.current && value.trim()) setVerlassen(value.trim()) }}><Auswahlliste id={id} zelle={zelle} freitext nurVorschlag lade={lade} value={value} onChange={(e) => { const n = nummerZu(e.target.value); getippt.current = n === null; onChange(e, n) }}
    onUebernommen={(text) => { const n = nummerZu(text); if (n) onChange({ target: { value: text } }, n) }} maxLength={maxLength} spalten={SPALTEN[rolle]} keineTreffer="Nicht im Partnerstamm; der Name wird so gespeichert." {...aria} /></span>
}

function merkeSperren(gesperrte: Map<string, string>, partner: readonly Parameters<typeof sperrzeile>[0][]) {
  for (const p of partner) { const grund = sperrzeile(p); if (grund) gesperrte.set(p.nummer, grund) }
}
const sperrzeile = (p: Parameters<typeof sperrText>[0] & { nummer: string; kurzname: string }) => { const sperre = sperrText(p); return sperre ? `${p.nummer} ${p.kurzname} ist ${sperre}.` : null }

function merke(nummern: Map<string, Set<string>>, partner: readonly { kurzname: string; nummer: string }[]) {
  for (const p of partner) nummern.set(p.kurzname, (nummern.get(p.kurzname) ?? new Set()).add(p.nummer))
}
