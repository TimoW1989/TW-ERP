import { Fragment, useState } from 'react'
import { dauer, GANGSTATUS, mengentext, neuerGang, neuerSchluessel, stueck, type Fertigungsauftrag, type Gang, type Gangform } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'
import { formatTag } from '../../lib/datum'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Werkzeuglistenverweis } from '../werkzeuge/Werkzeuglistenverweis'

type Fehler = Readonly<Record<string, string>>

/** Mengen und Zeiten eines Arbeitsgangs in Worten. */
function Verlauf({ g }: { g: Gang }) {
  const mengen = mengentext(g.mengen)
  const soll = g.sollGemeldetMin ?? g.sollMin
  return (
    <>
      <StatusBadge tone={GANGSTATUS[g.status].tone}>{GANGSTATUS[g.status].text}</StatusBadge>
      {mengen ? <span className="tw-vo-unten">{mengen}</span> : null}
      {g.laeuftSeit ? <span className="tw-caption tw-vo-unten">{`seit ${formatTag(g.laeuftSeit)}, ${new Date(g.laeuftSeit).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' })}`}</span> : null}
      {g.istMin > 0 ? <span className="tw-caption tw-vo-unten">{`Ist ${dauer(g.istMin)}${soll === undefined ? '' : `, Soll ${dauer(soll)}`}${g.abweichungProzent == null ? '' : ` (${g.abweichungProzent > 0 ? '+' : ''}${formatNumber(g.abweichungProzent, 0)}\u00A0%)`}`}</span> : null}
    </>
  )
}

/** Arbeitsgänge im Fertigungsauftrag: die Kopie des Arbeitsplans, die für diesen Auftrag gilt. */
export function Gaengetabelle({ a, gaenge, fehler, nurLesen, zeiten, klaeren, onAendern, onKlaeren, onUebernehmen, gesperrt }: {
  a: Fertigungsauftrag
  gaenge: readonly Gangform[]
  fehler: Fehler
  nurLesen: boolean
  zeiten: boolean
  klaeren: boolean
  onAendern: (f: (alt: Gangform[]) => Gangform[]) => void
  onKlaeren: (g: Gang) => void
  /** Fehlt, wenn es keinen früheren Auftrag des Teils gibt. */
  onUebernehmen?: () => void
  /** Ungesichertes ginge beim Übernehmen verloren. */
  gesperrt: boolean
}) {
  const [offen, setOffen] = useState<ReadonlySet<string>>(new Set())
  const stand = new Map(a.arbeitsgaenge.map((g) => [g.id, g]))
  const setze = (key: string, teil: Partial<Gangform>) => onAendern((alt) => alt.map((g) => (g.key === key ? { ...g, ...teil } : g)))
  const schalte = (key: string) => setOffen((alt) => { const neu = new Set(alt); if (!neu.delete(key)) neu.add(key); return neu })
  const fuegeEin = (nach: number) => { const neu = neuerGang(neuerSchluessel()); onAendern((alt) => [...alt.slice(0, nach + 1), neu, ...alt.slice(nach + 1)]); setOffen((alt) => new Set(alt)) }
  const spalten = 5 + (zeiten ? 2 : 0)
  return (
    <>
      {fehler.arbeitsgaenge ? <MessageStrip tone="negative">{fehler.arbeitsgaenge}</MessageStrip> : null}
      <div className="tw-tabelle-region">
        <table className={`tw-table tw-table-form tw-fa-gaenge${nurLesen ? ' tw-fa-lesen' : ''}`} aria-label="Arbeitsgänge">
          <thead>
            <tr><th scope="col" className="tw-fa-nr">Nr.</th><th scope="col">Arbeitsgang</th><th scope="col" className="tw-fa-platz">Arbeitsplatz</th>
              {zeiten ? <><th scope="col" className="tw-end tw-fa-zeit">Rüsten min</th><th scope="col" className="tw-end tw-fa-zeit">Stück min</th></> : null}
              <th scope="col" className="tw-fa-verlauf">Stand</th><th scope="col" className="tw-fa-aktion"><span className="tw-visually-hidden">Aktion</span></th></tr>
          </thead>
          <tbody>
            {gaenge.map((g, i) => {
              const s = g.id ? stand.get(g.id) : undefined
              const fest = nurLesen || (s !== undefined && s.status !== 'Offen' && s.status !== 'Entfallen')
              const name = g.nummer ? `Arbeitsgang ${g.nummer}` : 'neuer Arbeitsgang'
              const meldungen = Object.entries(fehler).filter(([k]) => k.startsWith(`arbeitsgaenge[${i}].`))
              const falsch = (feld: string) => (`arbeitsgaenge[${i}].${feld}` in fehler ? true : undefined)
              const text = (feld: 'bezeichnung' | 'arbeitsplatz' | 'ruestzeitMin' | 'stueckzeitMin' | 'teileJeEinheit' | 'lieferzeitAt' | 'programm' | 'werkzeugliste' | 'pruefmitteltyp', label: string, max: number, zahl = false, gesperrt = nurLesen) => (
                <input className={`tw-input-cell${zahl ? ' tw-input-end' : ''}`} aria-label={`${label}, ${name}`} aria-invalid={falsch(feld)} inputMode={zahl ? 'decimal' : undefined} autoComplete="off" maxLength={max} readOnly={gesperrt} value={g[feld]} onChange={(e) => setze(g.key, { [feld]: e.target.value })} />
              )
              const haken = (feld: 'mannlos' | 'fremd' | 'personErfassen', label: string, gesperrt = nurLesen) => <label className="tw-check"><input type="checkbox" disabled={gesperrt} checked={g[feld]} onChange={(e) => setze(g.key, { [feld]: e.target.checked })} />{label}</label>
              return (
                <Fragment key={g.key}>
                  <tr className={g.entfaellt ? 'tw-fa-entfaellt' : undefined}>
                    <td className="tw-mono">{g.nummer || 'neu'}</td>
                    <td className="tw-cell-wrap">{nurLesen ? <>{g.bezeichnung}{s?.programm ? <span className="tw-caption tw-vo-unten">{`Programm ${s.programm}`}</span> : null}</> : text('bezeichnung', 'Bezeichnung', 200)}</td>
                    <td className="tw-cell-wrap">{g.fremd ? 'außer Haus' : nurLesen ? g.arbeitsplatz || '–' : text('arbeitsplatz', 'Arbeitsplatz', 20)}{s?.platz && s.arbeitsplatz === g.arbeitsplatz ? <span className="tw-caption tw-vo-unten">{s.platz}</span> : null}</td>
                    {zeiten ? <><td className="tw-end">{fest ? g.ruestzeitMin : text('ruestzeitMin', 'Rüstzeit in Minuten', 12, true)}</td><td className="tw-end">{fest ? g.stueckzeitMin : text('stueckzeitMin', 'Stückzeit in Minuten', 12, true)}</td></> : null}
                    <td className="tw-cell-wrap">{s ? <Verlauf g={s} /> : null}{klaeren && s && s.mengen.klaerung > 0 ? <button type="button" className="tw-btn tw-fa-klaeren" onClick={() => onKlaeren(s)}>{`${stueck(s.mengen.klaerung)} klären …`}</button> : null}</td>
                    <td className="tw-end tw-nowrap">
                      <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={offen.has(g.key)} aria-label={`${offen.has(g.key) ? 'Weniger' : 'Mehr'}, ${name}`} onClick={() => schalte(g.key)}>{offen.has(g.key) ? 'Weniger' : 'Mehr'}</button>
                      {nurLesen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Arbeitsgang nach ${g.nummer || 'dem neuen'} einfügen`} title="Arbeitsgang danach einfügen" onClick={() => fuegeEin(i)}>+</button>}
                      {fest ? null : g.id === null || a.status === 'Angelegt'
                        ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${name} löschen`} title="Löschen" onClick={() => onAendern((alt) => alt.filter((x) => x.key !== g.key))}>×</button>
                        : <button type="button" className="tw-btn tw-btn-transparent" aria-label={g.entfaellt ? `Doch nötig: ${name}` : `Entfällt: ${name}`} onClick={() => setze(g.key, { entfaellt: !g.entfaellt })}>{g.entfaellt ? 'Doch' : 'Entfällt'}</button>}
                    </td>
                  </tr>
                  {offen.has(g.key) ? (
                    <tr className="tw-row-sub"><td /><td colSpan={spalten - 1}>
                      <div className="tw-fa-mehr">
                        <label className="tw-label">Programm{text('programm', 'Programm', 100)}</label>
                        <label className="tw-label">Werkzeugliste{text('werkzeugliste', 'Werkzeugliste', 40)}</label>
                        <label className="tw-label">Prüfmittel{text('pruefmitteltyp', 'Prüfmittel', 40)}</label>
                        <label className="tw-label">Teile je Aufspannung{text('teileJeEinheit', 'Teile je Aufspannung', 8, true, fest)}</label>
                        {g.fremd ? <label className="tw-label">Lieferzeit in Arbeitstagen{text('lieferzeitAt', 'Lieferzeit in Arbeitstagen', 4, true)}</label> : null}
                      </div>
                      <div className="tw-checks tw-fa-haken">
                        {haken('mannlos', 'läuft ohne Bediener weiter')}{haken('fremd', 'außer Haus', fest)}{haken('personErfassen', 'Name der Person erfassen')}
                      </div>
                      {g.werkzeugliste ? <Werkzeuglistenverweis nummer={g.werkzeugliste} vorsatz="Öffnen: " ohneText /> : null}
                      {s?.werkzeuge ? <p className="tw-caption tw-caption-start">{`Werkzeuge laut Kalkulation: ${s.werkzeuge}`}</p> : null}
                    </td></tr>
                  ) : null}
                  {meldungen.length > 0 ? <tr className="tw-row-sub"><td /><td colSpan={spalten - 1}><span className="tw-cell-msg" role="alert">{meldungen.map(([, t]) => t).join(' ')}</span></td></tr> : null}
                </Fragment>
              )
            })}
            {gaenge.length === 0 ? <tr><td colSpan={spalten} className="tw-muted">Es gibt noch keinen Arbeitsgang. Ohne ihn lässt sich der Auftrag nicht freigeben.</td></tr> : null}
          </tbody>
        </table>
      </div>
      {nurLesen ? null : <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => fuegeEin(gaenge.length - 1)}>Arbeitsgang anfügen</button>{onUebernehmen ? <> <button type="button" className="tw-btn" disabled={gesperrt} onClick={onUebernehmen}>Arbeitsplan übernehmen aus …</button></> : null}</p>}
    </>
  )
}
