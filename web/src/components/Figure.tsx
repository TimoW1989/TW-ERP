/**
 * Kennzahl im Objektkopf wie design/components/ObjectHeader: Beschriftung über dem Wert,
 * Einheit klein in ink-muted hinter dem Wert. Der Textinhalt liest sich als „25,03 €“.
 */
export function Figure({ label, value, unit, emphasized = false }: { label: string; value: string; unit?: string; emphasized?: boolean }) {
  return (
    <div role="group" aria-label={label} className={`tw-figure${emphasized ? ' tw-figure-emph' : ''}`}>
      <div className="tw-figure-label">{label}</div>
      <div className="tw-figure-value">
        {value}
        {unit ? (
          <>
            <span className="tw-visually-hidden">{'\u00A0'}</span>
            <span className="tw-figure-unit">{unit}</span>
          </>
        ) : null}
      </div>
    </div>
  )
}
