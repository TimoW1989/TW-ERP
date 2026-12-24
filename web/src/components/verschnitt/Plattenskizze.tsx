// Maßstäbliche Zeichnung einer Platte: Zuschnitte mit Zeilennummer und Maß, Lagerplatten, verwertbare Reste, Abfall und wo der Spanner greift. Was darin steht, steht auch in den Tabellen daneben;
// Zuschnitt, Lagerplatte, Rest, Abfall und Spanner unterscheiden sich zusätzlich in Rand und Schraffur, nicht nur in der Farbe.
import { useId } from 'react'
import { feldwert } from '../../lib/format'
import { MARKE_INNEN, MARKENREIHE, massstab, schrift, streifenmarken, teiltexte } from '../../lib/plattenskizze'
import { masstext, restmass, type Planklemmung, type Planrest, type Plattenplan } from '../../lib/verschnitt'

/** Platz für das Plattenmaß; am Rand oben und links kommen die Streifennummern dazu. */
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
  const m = massstab(laenge, breite)
  const [w, h] = [laenge * m, breite * m]
  const lager = plan.teile.filter((t) => t.lager).length
  const titel = `Platte ${plan.name}, ${masstext(laenge, breite)} mm: ${plan.teile.filter((t) => !t.lager).length} Zuschnitte, ${lager > 0 ? `${lager} ${lager === 1 ? 'Lagerplatte' : 'Lagerplatten'}, ` : ''}${plan.reste.filter((r) => r.verwertbar).length} verwertbare Reste`
  const marken = streifenmarken(plan, m)
  const [links, oben] = [RAND + marken.reihenLinks * MARKENREIHE, RAND + marken.reihenOben * MARKENREIHE]
  /** Der erste Text, der passt, so groß wie möglich. Passt keiner, steht das Teil unter der Zeichnung (ohneNummer). */
  const text = (texte: readonly string[], x: number, y: number, b: number, t: number) => {
    for (const s of texte) {
      const p = schrift(s, b, t)
      if (!p) continue
      const [cx, cy] = [x + b / 2, y + t / 2]
      return <text x={cx} y={cy} fontSize={p.groesse} textAnchor="middle" dominantBaseline="central" transform={p.hoch ? `rotate(-90 ${cx} ${cy})` : undefined}>{s}</text>
    }
    return null
  }
  /** Fläche eines Rests mit dem Rand, der noch daran ist. */
  const roh = (r: Planrest) => [(r.x - (r.rohLaenge - r.laenge) / 2) * m, (r.y - (r.rohBreite - r.breite) / 2) * m, r.rohLaenge * m, r.rohBreite * m] as const
  const resttexte = (r: Planrest) => { const { mass, nutzbar } = restmass(r); return [...(nutzbar === null ? [] : [`Rest ${mass}, nicht besäumt`]), `Rest ${mass}`, 'Rest'] }
  // Beschriftet wird der Spanner nur am Rand der Platte; an welcher Seite er bei jedem Schnitt hält, sagt die Schnittfolge.
  const rechts = plan.klemmungen.find((k) => k.art === 'Quer' && k.x + k.laenge >= 0.97 * laenge)
  const unten = plan.klemmungen.find((k) => k.art === 'Laengs' && k.y + k.breite >= 0.97 * breite)
  return (
    <svg className="tw-vs-skizze" viewBox={`0 0 ${w + links + (rechts ? RAND : 2)} ${h + oben + (unten ? RAND : 2)}`} role="img" aria-label={titel}>
      <defs><pattern id={`${id}-abfall`} width="10" height="10" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line className="tw-vs-schraffur" x1="0" y1="0" x2="0" y2="10" /></pattern>
        <pattern id={`${id}-lager`} width="12" height="12" patternUnits="userSpaceOnUse"><circle className="tw-vs-punkt" cx="6" cy="6" r="1.4" /></pattern></defs>
      <g transform={`translate(${links} ${oben})`}>
        <rect className="tw-vs-platte" width={w} height={h} />
        <rect fill={`url(#${id}-abfall)`} width={w} height={h} />
        {plan.reste.filter((r) => r.verwertbar).map((r) => { const [x, y, width, height] = roh(r); return <g key={`r${r.nr}`} className="tw-vs-rest"><rect {...{ x, y, width, height }} /></g> })}
        {plan.teile.map((t) => (
          <g key={t.nr} className={t.lager ? 'tw-vs-lager' : 'tw-vs-teil'}><rect x={t.x * m} y={t.y * m} width={t.laenge * m} height={t.breite * m} />
            {t.lager ? <rect style={{ fill: `url(#${id}-lager)` }} x={t.x * m} y={t.y * m} width={t.laenge * m} height={t.breite * m} /> : null}</g>
        ))}
        {/* Was der Spanner hält, reicht vom Ende des Stücks bis zur gestrichelten Linie; die kurzen Striche zeigen zur Klemmseite. */}
        {plan.klemmungen.map((k) => <path key={`${k.stufe}-${k.x}-${k.y}`} className="tw-vs-spanner" data-stufe={k.stufe} d={spannerlinie(k, m)} />)}
        {plan.reste.filter((r) => r.verwertbar).map((r) => <g key={`rt${r.nr}`}>{text(resttexte(r), ...roh(r))}</g>)}
        {plan.teile.map((t) => <g key={`t${t.nr}`}>{text(teiltexte(t), t.x * m, t.y * m, t.laenge * m, t.breite * m)}</g>)}
        {marken.innen.map((s) => <text key={`s${s.nr}`} className="tw-vs-streifen" x={s.x} y={s.y} fontSize={MARKE_INNEN} dominantBaseline="central" transform={s.hoch ? `rotate(-90 ${s.x} ${s.y})` : undefined}>S{s.nr}</text>)}
        {marken.oben.map((s) => <text key={`s${s.nr}`} className="tw-vs-streifen" x={s.x} y={-8 - s.reihe * MARKENREIHE} fontSize={13} textAnchor="middle" dominantBaseline="central">S{s.nr}</text>)}
        {marken.links.map((s) => <text key={`s${s.nr}`} className="tw-vs-streifen" x={-8 - s.reihe * MARKENREIHE} y={s.y} fontSize={13} textAnchor="middle" dominantBaseline="central" transform={`rotate(-90 ${-8 - s.reihe * MARKENREIHE} ${s.y})`}>S{s.nr}</text>)}
      </g>
      <text className="tw-vs-mass" x={links + w / 2} y={20} fontSize={20} textAnchor="middle">{feldwert(laenge)}</text>
      <text className="tw-vs-mass" x={20} y={oben + h / 2} fontSize={20} textAnchor="middle" transform={`rotate(-90 20 ${oben + h / 2})`}>{feldwert(breite)}</text>
      {rechts ? <text className="tw-vs-mass" x={links + w + 20} y={oben + h / 2} fontSize={16} textAnchor="middle" dominantBaseline="central" transform={`rotate(90 ${links + w + 20} ${oben + h / 2})`}>Spanner</text> : null}
      {unten ? <text className="tw-vs-mass" x={links + w / 2} y={oben + h + 20} fontSize={16} textAnchor="middle" dominantBaseline="central">Spanner</text> : null}
    </svg>
  )
}
