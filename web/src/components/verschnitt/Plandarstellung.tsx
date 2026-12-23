import { feldwert, formatNumber } from '../../lib/format'
import { masstext, restgruppen, SCHNITTART, teilegruppen, type Plattenplan, type Rohzuschnitt, type Zuschnittweg } from '../../lib/verschnitt'
import { Plattenskizze } from './Plattenskizze'

/** Jede Aufteilung eines Wegs: Zeichnung, Zuschnitte und Reste, Schnittfolge. Auf dem Bildschirm ist die Schnittfolge zugeklappt, auf dem Blatt steht sie offen. */
export function Plandarstellung({ weg, zuschnitte, blatt = false }: { weg: Zuschnittweg; zuschnitte: Rohzuschnitt[]; blatt?: boolean }) {
  const Kopf = blatt ? 'h2' : 'h3'
  return (
    <>
      {weg.ergebnis.plaene.map((p) => (
        <section key={p.name} className="tw-vs-plan" aria-label={`Platte ${p.name}`}>
          <Kopf className="tw-vs-kopf">Platte {p.name}: {p.anzahl === 1 ? 'einmal' : `${formatNumber(p.anzahl, 0)}-mal`} so sägen</Kopf>
          <Plattenskizze plan={p} laenge={weg.laengeMm} breite={weg.breiteMm} />
          <div className="tw-tabelle-region">
            <table className="tw-table">
              <caption className="tw-visually-hidden">Zuschnitte und Reste je Platte {p.name}</caption>
              <thead><tr><th scope="col">Stück</th><th scope="col" className="tw-end">Länge × Breite mm</th><th scope="col" className="tw-end">je Platte</th></tr></thead>
              <tbody>
                {teilegruppen(p).map((t) => {
                  const z = zuschnitte.find((x) => String(x.zeile) === t.zeile)
                  return <tr key={t.zeile}><th scope="row">Zuschnitt {t.zeile}</th><td className="tw-end">{z ? masstext(z.laengeMm, z.breiteMm) : ''}</td><td className="tw-end">{formatNumber(t.anzahl, 0)}</td></tr>
                })}
                {restgruppen(p).map((r) => <tr key={`${r.mass}-${r.verwertbar}`}><th scope="row">{r.verwertbar ? 'Rest, verwertbar' : 'Rest, zu klein'}</th><td className="tw-end">{r.mass}</td><td className="tw-end">{r.anzahl}</td></tr>)}
              </tbody>
            </table>
          </div>
          {blatt ? <><h3>Schnittfolge</h3><Schnittfolge plan={p} /></> : <details className="tw-calc-weg"><summary>Schnittfolge: {p.schnitte.length} Schnitte je Platte</summary><Schnittfolge plan={p} /></details>}
        </section>
      ))}
    </>
  )
}

function Schnittfolge({ plan }: { plan: Plattenplan }) {
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table">
        <caption className="tw-visually-hidden">Schnittfolge Platte {plan.name}</caption>
        <thead><tr><th scope="col" className="tw-end">Nr.</th><th scope="col">Von</th><th scope="col">Richtung</th><th scope="col" className="tw-end">Anschlag mm</th><th scope="col" className="tw-end">Schnittlänge mm</th><th scope="col">Ergibt</th></tr></thead>
        <tbody>
          {plan.schnitte.map((s) => <tr key={s.nr}><td className="tw-end">{s.nr}</td><td>{s.stueck}</td><td>{SCHNITTART[s.art]}</td><td className="tw-end">{feldwert(s.anschlagMm)}</td><td className="tw-end">{feldwert(s.laengeMm)}</td><td>{s.ergebnis}</td></tr>)}
        </tbody>
      </table>
    </div>
  )
}
