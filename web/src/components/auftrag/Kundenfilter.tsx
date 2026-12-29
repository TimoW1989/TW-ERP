/** Die Liste zeigt nur einen Kunden (Sprung von dessen Seite oder aus dem Rückstand); ein Klick hebt es auf. */
export function Kundenfilter({ kunde, name, onAufheben }: { kunde: string; name?: string; onAufheben: () => void }) {
  if (!kunde) return null
  return <button type="button" className="tw-btn" aria-label={`Kunde ${name ?? kunde}: Filter aufheben`} onClick={onAufheben}>{`Kunde ${name ?? kunde}`} <span aria-hidden="true">×</span></button>
}
