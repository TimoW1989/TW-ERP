import type { FehlendeAngabe } from '../../lib/api'

/** Was für den endgültigen Beleg fehlt; mit Link, wo es sich nachtragen lässt. Nur Adressen der eigenen Oberfläche werden zum Link. */
export function Fehlliste({ angaben }: { angaben: readonly FehlendeAngabe[] }) {
  return (
    <ul className="tw-va-fehlliste">
      {angaben.map((f) => <li key={f.text}>{f.sprungziel?.startsWith('#/') ? <a href={f.sprungziel}>{f.text}</a> : f.text}</li>)}
    </ul>
  )
}
