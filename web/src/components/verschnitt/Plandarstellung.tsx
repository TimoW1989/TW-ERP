import { feldwert, formatNumber, formatPercent } from '../../lib/format'
import {
  anschlagregel, ergibtText, flaechenzeilen, lagergruppen, masstext, nutzbarText, restgruppen, SCHNITTART, spannerText, stueckText, teilegruppen, vorherText, type Plattenplan, type Rohzuschnitt, type Zuschnittweg,
} from '../../lib/verschnitt'
import { massstab, ohneNummer } from '../../lib/plattenskizze'
import { Plattenskizze } from './Plattenskizze'

/** Jede Aufteilung eines Wegs: Zeichnung, Zuschnitte und Reste, Schnittfolge. Auf dem Bildschirm ist die Schnittfolge zugeklappt, auf dem Blatt steht sie offen. */
export function Plandarstellung({ weg, zuschnitte, klemmrandMm, fugeMm, blatt = false }: { weg: Zuschnittweg; zuschnitte: Rohzuschnitt[]; klemmrandMm: number; fugeMm: number; blatt?: boolean }) {
  const Kopf = blatt ? 'h2' : 'h3'
  return (
    <>
      {weg.besaeumrandMm > 0 ? <p>Rohmaß {weg.name} mm, {nutzbarText(weg)}.</p> : null}
      {weg.pressplatte ? <Flaechen weg={weg} kopf={Kopf} /> : null}
      {weg.lager.length > 0 ? <Lagerliste weg={weg} kopf={Kopf} /> : null}
      {weg.ergebnis.plaene.map((p) => (
        <section key={p.name} className="tw-vs-plan" aria-label={`Platte ${p.name}`}>
          <Kopf className="tw-vs-kopf">Platte {p.name}: {p.anzahl === 1 ? 'einmal' : `${formatNumber(p.anzahl, 0)}-mal`} so sägen</Kopf>
          <Plattenskizze plan={p} laenge={weg.laengeMm} breite={weg.breiteMm} />
          <Legende plan={p} klemmrandMm={klemmrandMm} m={massstab(weg.laengeMm, weg.breiteMm)} />
          <div className="tw-tabelle-region">
            <table className="tw-table">
              <caption className="tw-visually-hidden">Zuschnitte und Reste je Platte {p.name}</caption>
              <thead><tr><th scope="col">Stück</th><th scope="col" className="tw-end">Länge × Breite mm</th><th scope="col" className="tw-end">je Platte</th></tr></thead>
              <tbody>
                {teilegruppen(p).map((t) => {
                  const z = zuschnitte.find((x) => String(x.zeile) === t.zeile)
                  return <tr key={t.zeile}><th scope="row">Zuschnitt {t.zeile}</th><td className="tw-end">{z ? masstext(z.laengeMm, z.breiteMm) : ''}</td><td className="tw-end">{formatNumber(t.anzahl, 0)}</td></tr>
                })}
                {lagergruppen(p).map((l) => <tr key={l.artikel}><th scope="row">Lagerplatte {l.artikel}</th><td className="tw-end">{l.mass}</td><td className="tw-end">{formatNumber(l.anzahl, 0)}</td></tr>)}
                {restgruppen(p).map((r) => <tr key={`${r.mass}-${r.nutzbar}-${r.verwertbar}`}><th scope="row">{r.verwertbar ? 'Rest, verwertbar' : 'Rest, zu klein'}{r.nutzbar === null ? null : `, nicht besäumt (nutzbar ${r.nutzbar})`}</th><td className="tw-end">{r.mass}</td><td className="tw-end">{r.anzahl}</td></tr>)}
              </tbody>
            </table>
          </div>
          {blatt ? <><h3>Schnittfolge</h3><Schnittfolge plan={p} regel={anschlagregel(fugeMm, weg.besaeumrandMm)} /></> : <details className="tw-calc-weg"><summary>Schnittfolge: {p.schnitte.length} {p.schnitte.length === 1 ? 'Schnitt' : 'Schnitte'} je Platte</summary><Schnittfolge plan={p} regel={anschlagregel(fugeMm, weg.besaeumrandMm)} /></details>}
        </section>
      ))}
    </>
  )
}

/** Wohin die eingesetzte Fläche geht. */
function Flaechen({ weg, kopf: Kopf }: { weg: Zuschnittweg; kopf: 'h2' | 'h3' }) {
  const f = weg.ergebnis.flaechen
  const titel = `Fläche, ${weg.ergebnis.platten === 1 ? 'eine Pressplatte' : `${formatNumber(weg.ergebnis.platten, 0)} Pressplatten`}`
  return (
    <section aria-label={titel}>
      <Kopf className="tw-vs-kopf">{titel}</Kopf>
      <div className="tw-tabelle-region">
        <table className="tw-table">
          <caption className="tw-visually-hidden">{titel}</caption>
          <thead><tr><th scope="col">Anteil</th><th scope="col" className="tw-end">m²</th><th scope="col" className="tw-end">Prozent</th></tr></thead>
          <tbody>{flaechenzeilen(f).map((z) => <tr key={z.name}><th scope="row">{z.name}</th><td className="tw-end">{formatNumber(z.mm2 / 1e6, 3)}</td><td className="tw-end">{formatPercent(f.einsatz > 0 ? (z.mm2 / f.einsatz) * 100 : 0)}</td></tr>)}</tbody>
        </table>
      </div>
    </section>
  )
}

function Lagerliste({ weg, kopf: Kopf }: { weg: Zuschnittweg; kopf: 'h2' | 'h3' }) {
  return (
    <section aria-label="Fürs Lager mitgefertigt">
      <Kopf className="tw-vs-kopf">Fürs Lager mitgefertigt</Kopf>
      <div className="tw-tabelle-region">
        <table className="tw-table">
          <caption className="tw-visually-hidden">Fürs Lager mitgefertigt</caption>
          <thead><tr><th scope="col">Artikel</th><th scope="col">Bezeichnung</th><th scope="col" className="tw-end">Maß mm</th><th scope="col" className="tw-end">Anzahl</th><th scope="col" className="tw-end">kg</th></tr></thead>
          <tbody>
            {weg.lager.map((l) => (
              <tr key={l.artikel}><th scope="row">{l.artikel}</th><td className="tw-cell-wrap">{l.bezeichnung}</td><td className="tw-end">{masstext(l.laengeMm, l.breiteMm)} × {feldwert(l.dickeMm)}</td><td className="tw-end">{formatNumber(l.anzahl, 0)}</td><td className="tw-end">{l.kg === null ? '–' : formatNumber(l.kg, 1)}</td></tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="tw-caption">Kein Verschnitt und nicht im Preis des Kunden. Die Einlagerung wird noch nicht von selbst angelegt, bitte weitergeben.</p>
    </section>
  )
}

/** Was in der Zeichnung gestrichelt, abgekürzt oder zu klein für eine Nummer ist. */
function Legende({ plan, klemmrandMm, m }: { plan: Plattenplan; klemmrandMm: number; m: number }) {
  const ohne = ohneNummer(plan, m)
  const saetze = [
    plan.klemmungen.length > 0 ? `Gestrichelt: Platz für den Spanner, ${feldwert(klemmrandMm)} mm. An welcher Seite er bei jedem Schnitt hält, steht in der Schnittfolge.` : null,
    plan.streifen.length > 0 ? 'S1, S2 …: Streifen der Schnittfolge.' : null,
  ].filter(Boolean)
  return (
    <>
      {saetze.length > 0 ? <p className="tw-caption">{saetze.join(' ')}</p> : null}
      {ohne.length > 0 ? <p className="tw-caption">In der Zeichnung zu klein für eine Nummer: {ohne.join('; ')}.</p> : null}
    </>
  )
}

/** „Streifen 1“ bricht auf dem Blatt nicht um. */
const ungetrennt = (t: string) => t.replace(/(Streifen|Zuschnitt) (?=\d)/g, '$1\u00a0')

function Schnittfolge({ plan, regel }: { plan: Plattenplan; regel: string }) {
  return (
    <>
      <p className="tw-caption">Länge, Breite und Seiten gelten wie in der Zeichnung. {regel} „Bleibt im Spanner“ ist das Maß dahinter und die Seite, an der er hält.</p>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-vs-folge">
          <caption className="tw-visually-hidden">Schnittfolge Platte {plan.name}</caption>
          <thead><tr><th scope="col" className="tw-end">Nr.</th><th scope="col">Stück</th><th scope="col" className="tw-end">Länge × Breite mm</th><th scope="col">Vorher</th><th scope="col">Richtung</th><th scope="col" className="tw-end">Anschlag mm</th><th scope="col" className="tw-end">Schnittlänge mm</th><th scope="col">Fällt ab</th><th scope="col" className="tw-end">Bleibt im Spanner mm</th></tr></thead>
          <tbody>
            {plan.schnitte.map((s) => <tr key={s.nr}><td className="tw-end">{s.nr}</td><td className="tw-cell-wrap">{ungetrennt(s.stueck)}</td><td className="tw-end">{stueckText(s)}</td><td className="tw-cell-wrap">{vorherText(s)}</td><td>{SCHNITTART[s.art]}</td><td className="tw-end">{feldwert(s.anschlagMm)}</td><td className="tw-end">{feldwert(s.laengeMm)}</td><td className="tw-cell-wrap">{ungetrennt(ergibtText(s))}</td><td className="tw-end">{spannerText(s)}</td></tr>)}
          </tbody>
        </table>
      </div>
    </>
  )
}
