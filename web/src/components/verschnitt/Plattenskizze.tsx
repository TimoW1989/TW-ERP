// Maßstäbliche Zeichnung einer Platte: Zuschnitte mit Zeilennummer und Maß, verwertbare Reste, Abfall. Was darin steht, steht auch in den Tabellen daneben;
// Zuschnitt, Rest und Abfall unterscheiden sich zusätzlich in Rand und Schraffur, nicht nur in der Farbe.
import { useId } from 'react'
import { feldwert } from '../../lib/format'
import { masstext, type Plattenplan } from '../../lib/verschnitt'

const BREITE = 1000
const HOEHE = 520
const RAND = 34

export function Plattenskizze({ plan, laenge, breite }: { plan: Plattenplan; laenge: number; breite: number }) {
  const id = useId()
  const m = Math.min(BREITE / laenge, HOEHE / breite)
  const [w, h] = [laenge * m, breite * m]
  const titel = `Platte ${plan.name}, ${masstext(laenge, breite)} mm: ${plan.teile.length} Zuschnitte, ${plan.reste.filter((r) => r.verwertbar).length} verwertbare Reste`
  /** Schrift so groß wie möglich; was nicht hineinpasst, bleibt weg und steht in der Tabelle. */
  const text = (s: string, x: number, y: number, b: number, t: number) => {
    const hoch = t > b
    const groesse = Math.min(20, (hoch ? t : b) / (s.length * 0.62), (hoch ? b : t) * 0.7)
    if (groesse < 9) return null
    const [cx, cy] = [x + b / 2, y + t / 2]
    return <text x={cx} y={cy} fontSize={groesse} textAnchor="middle" dominantBaseline="central" transform={hoch ? `rotate(-90 ${cx} ${cy})` : undefined}>{s}</text>
  }
  return (
    <svg className="tw-vs-skizze" viewBox={`0 0 ${w + RAND + 2} ${h + RAND + 2}`} role="img" aria-label={titel}>
      <defs><pattern id={`${id}-abfall`} width="10" height="10" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line className="tw-vs-schraffur" x1="0" y1="0" x2="0" y2="10" /></pattern></defs>
      <g transform={`translate(${RAND} ${RAND})`}>
        <rect className="tw-vs-platte" width={w} height={h} />
        <rect fill={`url(#${id}-abfall)`} width={w} height={h} />
        {plan.reste.filter((r) => r.verwertbar).map((r) => (
          <g key={`r${r.nr}`} className="tw-vs-rest"><rect x={r.x * m} y={r.y * m} width={r.laenge * m} height={r.breite * m} />{text(`Rest ${masstext(r.laenge, r.breite)}`, r.x * m, r.y * m, r.laenge * m, r.breite * m)}</g>
        ))}
        {plan.teile.map((t) => (
          <g key={t.nr} className="tw-vs-teil"><rect x={t.x * m} y={t.y * m} width={t.laenge * m} height={t.breite * m} />
            {text(`${t.kennung}: ${masstext(t.laenge, t.breite)}`, t.x * m, t.y * m, t.laenge * m, t.breite * m) ?? text(t.kennung, t.x * m, t.y * m, t.laenge * m, t.breite * m)}</g>
        ))}
      </g>
      <text className="tw-vs-mass" x={RAND + w / 2} y={20} fontSize={20} textAnchor="middle">{feldwert(laenge)}</text>
      <text className="tw-vs-mass" x={20} y={RAND + h / 2} fontSize={20} textAnchor="middle" transform={`rotate(-90 20 ${RAND + h / 2})`}>{feldwert(breite)}</text>
    </svg>
  )
}
