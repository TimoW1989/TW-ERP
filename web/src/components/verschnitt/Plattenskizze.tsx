// Maßstäbliche Zeichnung einer Platte: Zuschnitte mit Zeilennummer und Maß, Lagerplatten, verwertbare Reste, Abfall und wo der Spanner greift. Was darin steht, steht auch in den Tabellen daneben;
// Zuschnitt, Lagerplatte, Rest, Abfall und Spanner unterscheiden sich zusätzlich in Rand und Schraffur, nicht nur in der Farbe.
import { useId } from 'react'
import { feldwert } from '../../lib/format'
import { masstext, type Planklemmung, type Plattenplan } from '../../lib/verschnitt'

const BREITE = 1000
const HOEHE = 520
const RAND = 34

/** Gestrichelte Grenze der Klemmfläche mit Strichen zum Ende des Stücks. */
function spannerlinie(k: Planklemmung, m: number): string {
  const [x, y, b, t] = [k.x * m, k.y * m, k.laenge * m, k.breite * m]
  const quer = k.art === 'Quer'
  const lang = quer ? t : b
  const zahl = Math.max(1, Math.round(lang / 60))
  const tiefe = Math.min(12, quer ? b : t)
  const striche = Array.from({ length: zahl }, (_, i) => {
    const s = ((i + 0.5) * lang) / zahl
    return quer ? `M${x} ${y + s}h${tiefe}` : `M${x + s} ${y}v${tiefe}`
  })
  return `${quer ? `M${x} ${y}v${t}` : `M${x} ${y}h${b}`}${striche.join('')}`
}

export function Plattenskizze({ plan, laenge, breite }: { plan: Plattenplan; laenge: number; breite: number }) {
  const id = useId()
  const m = Math.min(BREITE / laenge, HOEHE / breite)
  const [w, h] = [laenge * m, breite * m]
  const lager = plan.teile.filter((t) => t.lager).length
  const titel = `Platte ${plan.name}, ${masstext(laenge, breite)} mm: ${plan.teile.filter((t) => !t.lager).length} Zuschnitte, ${lager > 0 ? `${lager} ${lager === 1 ? 'Lagerplatte' : 'Lagerplatten'}, ` : ''}${plan.reste.filter((r) => r.verwertbar).length} verwertbare Reste`
  /** Schrift so groß wie möglich; was nicht hineinpasst, bleibt weg und steht in der Tabelle. */
  const text = (s: string, x: number, y: number, b: number, t: number) => {
    const hoch = t > b
    const groesse = Math.min(20, (hoch ? t : b) / (s.length * 0.62), (hoch ? b : t) * 0.7)
    if (groesse < 9) return null
    const [cx, cy] = [x + b / 2, y + t / 2]
    return <text x={cx} y={cy} fontSize={groesse} textAnchor="middle" dominantBaseline="central" transform={hoch ? `rotate(-90 ${cx} ${cy})` : undefined}>{s}</text>
  }
  // Beschriftet wird der Spanner nur am Rand der Platte; innen sagt der Text unter der Zeichnung, welche Stufe wo geklemmt wird.
  const rechts = plan.klemmungen.find((k) => k.art === 'Quer' && k.x + k.laenge >= 0.97 * laenge)
  const unten = plan.klemmungen.find((k) => k.art === 'Laengs' && k.y + k.breite >= 0.97 * breite)
  return (
    <svg className="tw-vs-skizze" viewBox={`0 0 ${w + RAND + (rechts ? RAND : 2)} ${h + RAND + (unten ? RAND : 2)}`} role="img" aria-label={titel}>
      <defs><pattern id={`${id}-abfall`} width="10" height="10" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line className="tw-vs-schraffur" x1="0" y1="0" x2="0" y2="10" /></pattern>
        <pattern id={`${id}-lager`} width="12" height="12" patternUnits="userSpaceOnUse"><circle className="tw-vs-punkt" cx="6" cy="6" r="1.4" /></pattern></defs>
      <g transform={`translate(${RAND} ${RAND})`}>
        <rect className="tw-vs-platte" width={w} height={h} />
        <rect fill={`url(#${id}-abfall)`} width={w} height={h} />
        {plan.reste.filter((r) => r.verwertbar).map((r) => (
          <g key={`r${r.nr}`} className="tw-vs-rest"><rect x={r.x * m} y={r.y * m} width={r.laenge * m} height={r.breite * m} /></g>
        ))}
        {plan.teile.map((t) => (
          <g key={t.nr} className={t.lager ? 'tw-vs-lager' : 'tw-vs-teil'}><rect x={t.x * m} y={t.y * m} width={t.laenge * m} height={t.breite * m} />
            {t.lager ? <rect style={{ fill: `url(#${id}-lager)` }} x={t.x * m} y={t.y * m} width={t.laenge * m} height={t.breite * m} /> : null}</g>
        ))}
        {/* Was der Spanner hält, reicht vom Ende des Stücks bis zur gestrichelten Linie; die kurzen Striche zeigen zur Klemmseite. */}
        {plan.klemmungen.map((k) => <path key={`${k.stufe}-${k.x}-${k.y}`} className="tw-vs-spanner" data-stufe={k.stufe} d={spannerlinie(k, m)} />)}
        {plan.reste.filter((r) => r.verwertbar).map((r) => <g key={`rt${r.nr}`}>{text(`Rest ${masstext(r.laenge, r.breite)}`, r.x * m, r.y * m, r.laenge * m, r.breite * m)}</g>)}
        {plan.teile.map((t) => {
          const schreibe = (s: string) => text(s, t.x * m, t.y * m, t.laenge * m, t.breite * m)
          return <g key={`t${t.nr}`}>{t.lager ? schreibe(`Lager ${masstext(t.laenge, t.breite)}`) ?? schreibe('Lager') : schreibe(`${t.kennung}: ${masstext(t.laenge, t.breite)}`) ?? schreibe(t.kennung)}</g>
        })}
      </g>
      <text className="tw-vs-mass" x={RAND + w / 2} y={20} fontSize={20} textAnchor="middle">{feldwert(laenge)}</text>
      <text className="tw-vs-mass" x={20} y={RAND + h / 2} fontSize={20} textAnchor="middle" transform={`rotate(-90 20 ${RAND + h / 2})`}>{feldwert(breite)}</text>
      {rechts ? <text className="tw-vs-mass" x={RAND + w + 20} y={RAND + h / 2} fontSize={16} textAnchor="middle" dominantBaseline="central" transform={`rotate(90 ${RAND + w + 20} ${RAND + h / 2})`}>Spanner, Stufe {rechts.stufe}</text> : null}
      {unten ? <text className="tw-vs-mass" x={RAND + w / 2} y={RAND + h + 20} fontSize={16} textAnchor="middle" dominantBaseline="central">Spanner, Stufe {unten.stufe}</text> : null}
    </svg>
  )
}
