import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { abrufziel, AUFTRAGSSTATUS, liefert, mengenzahl, restText, verlaengereRahmen, type Auftrag, type Rahmenangaben, type Rahmenzeile } from '../../lib/auftrag'
import { formatDate } from '../../lib/datum'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'

/** Waren, aus denen sich gerade abrufen lässt. Ist nichts mehr übrig, geht es mit Grund trotzdem; ein stornierter Teil nicht. */
export const abrufbareWaren = (r: Rahmenangaben): Rahmenangaben['positionen'] => (r.sperre === null ? r.positionen.filter((p) => !p.storniert) : [])

/** Rest je Ware, die Abrufe dazu und, wenn es Zeit wird, das neue Ende der Laufzeit. */
export function Rahmenkarte({ a, r, abrufen, verlaengern, onVerlaengert }: { a: Auftrag; r: Rahmenangaben; abrufen: boolean; verlaengern: boolean; onVerlaengert: (x: Auftrag) => void }) {
  const mehrere = r.positionen.length > 1
  const waren = abrufen ? abrufbareWaren(r) : []
  return (
    <Card title="Rest und Abrufe" id="card-vo-rahmen">
      <div className="tw-vo-inhalt">
        {verlaengern && (r.laeuftAus || r.status === 'Abgelaufen') ? <Verlaengern a={a} r={r} onFertig={onVerlaengert} /> : null}
        <p data-tag>{`Laufzeit ${formatDate(r.von)} bis ${formatDate(r.bis)}`}</p>
        {r.sperre && a.status !== 'Erfasst' && a.status !== 'Storniert' && !a.halt ? <p className="tw-va-hinweis">{r.sperre}</p> : null}
        <div className="tw-tabelle-region">
          <table className="tw-table tw-table-umbruch" aria-label="Rest je Ware">
            <thead><tr><th scope="col" className="tw-end">Pos.</th><th scope="col">Ware</th><th scope="col" className="tw-end">Vereinbart</th><th scope="col" className="tw-end">Abgerufen</th><th scope="col" className="tw-end">Geliefert</th><th scope="col" className="tw-end">Rest</th>{mehrere && waren.length > 0 ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
            <tbody>
              {r.positionen.map((p) => (
                <tr key={p.position}>
                  <td className="tw-end">{p.position}</td>
                  <td className="tw-cell-wrap">{p.bezeichnung}{p.artikel || p.zeichnungsnummer ? <span className="tw-caption tw-vo-unten">{[p.artikel, p.zeichnungsnummer, p.index ? `Index ${p.index}` : null].filter(Boolean).join(' · ')}</span> : null}{p.storniert ? <span className="tw-caption tw-va-abweichung">storniert</span> : null}</td>
                  <td className="tw-end tw-nowrap">{mengenzahl(p.menge)} {p.einheitText}</td>
                  <td className="tw-end">{mengenzahl(p.abgerufen)}</td>
                  <td className="tw-end">{mengenzahl(p.geliefert)}</td>
                  <td className="tw-end tw-nowrap"><strong>{mengenzahl(p.rest)}</strong>{p.rest < 0 ? <span className="tw-caption tw-va-abweichung">mehr abgerufen als vereinbart</span> : null}</td>
                  {mehrere && waren.length > 0 ? <td className="tw-end">{waren.includes(p) ? <a className="tw-btn tw-btn-transparent" aria-label={`Abruf aus Position ${p.position}`} href={hrefFor(abrufziel({ rahmen: a.nummer, position: p.position }))}>Abruf</a> : null}</td> : null}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {r.abrufe.length === 0 ? <p className="tw-muted">{a.status === 'Erfasst' ? 'Abrufen lässt sich, sobald der Rahmen bestätigt ist.' : 'Noch kein Abruf.'}</p> : (
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-umbruch" aria-label="Abrufe">
              <thead><tr><th scope="col">Auftrag</th><th scope="col">Abruf</th>{mehrere ? <th scope="col" className="tw-end">Pos.</th> : null}<th scope="col">Eingang</th><th scope="col" className="tw-end">Menge</th><th scope="col" className="tw-end">Geliefert</th><th scope="col">Versand</th><th scope="col">Status</th></tr></thead>
              <tbody>
                {r.abrufe.map((x) => (
                  <tr key={x.auftrag}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: x.auftrag })}>{x.auftrag}</a></td>
                    <td className="tw-cell-wrap">{x.abrufnummer ?? '–'}</td>
                    {mehrere ? <td className="tw-end">{x.position}</td> : null}
                    <td data-tag>{formatDate(x.eingang)}</td>
                    <td className="tw-end tw-nowrap">{mengenzahl(x.menge)} {x.einheitText}</td>
                    <td className="tw-end">{mengenzahl(x.geliefert)}</td>
                    <td data-tag>{x.termin ? formatDate(x.termin) : x.wunschtermin ? `Wunsch ${formatDate(x.wunschtermin)}` : '–'}</td>
                    <td className="tw-cell-wrap"><StatusBadge tone={AUFTRAGSSTATUS[x.status].tone}>{AUFTRAGSSTATUS[x.status].text}</StatusBadge>{x.abrufgrund ? <span className="tw-caption tw-vo-unten">{`Grund: ${x.abrufgrund}`}</span> : null}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </Card>
  )
}

/** Das neue Ende ist vorbelegt: ein Klick, und der Kunde bekommt die nächste Fassung der Auftragsbestätigung. */
function Verlaengern({ a, r, onFertig }: { a: Auftrag; r: Rahmenangaben; onFertig: (x: Auftrag) => void }) {
  const [bis, setBis] = useState(r.verlaengern)
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const verlaengere = async () => {
    if (laeuft) return
    setLaeuft(true)
    setFehler(null)
    try { onFertig(await verlaengereRahmen(a, bis)) } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
    setLaeuft(false)
  }
  return (
    <MessageStrip tone="warning" title={r.status === 'Abgelaufen' ? `Der Rahmen ist am ${formatDate(r.bis)} abgelaufen.` : `Der Rahmen läuft am ${formatDate(r.bis)} aus.`}>
      Preis und Rest bleiben. Es entsteht die nächste Fassung der Auftragsbestätigung.
      {/* Kein Startfeld: Sonst verlängerte ein Enter gleich nach dem Öffnen den Vertrag. */}
      <form className="tw-vo-grund" data-kein-startfeld noValidate onSubmit={(e) => { e.preventDefault(); void verlaengere() }}>
        <Field id="vo-verlaengern" label="Verlängern bis" error={fehler}><input id="vo-verlaengern" className="tw-input" type="date" min={r.bis} value={bis} onChange={(e) => setBis(e.target.value)} {...fieldAria('vo-verlaengern', fehler)} /></Field>
        <button type="submit" className="tw-btn" disabled={laeuft}>Verlängern</button>
      </form>
    </MessageStrip>
  )
}

/** Wie der Abruf in seinen Rahmen passt; rechnet mit, während die Menge entsteht. */
export function Abrufkarte({ a }: { a: Auftrag }) {
  const x = a.abruf
  if (!x) return null
  const ware = a.positionen.find((p) => liefert(p.art))
  const menge = !ware || ware.status === 'Storniert' ? 0 : ware.menge
  const danach = x.rest - menge
  return (
    <Card title="Aus dem Rahmen" id="card-vo-abruf">
      <p><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: x.rahmen, rahmen: true })}>{`Rahmen ${x.rahmen}`}</a>{`, Position ${x.position}, `}<span data-tag>{`bis ${formatDate(x.bis)}`}</span></p>
      <dl className="tw-va-zuschlaege" aria-label="Rest im Rahmen">
        <div><dt>Vereinbart</dt><dd>{`${mengenzahl(x.menge)} ${x.einheitText}`}</dd></div>
        <div><dt>Andere Abrufe</dt><dd>{mengenzahl(x.andere)}</dd></div>
        <div><dt>Dieser Abruf</dt><dd>{menge > 0 ? mengenzahl(menge) : '–'}</dd></div>
        <div><dt>Danach übrig</dt><dd className={danach < 0 ? 'tw-va-abweichung' : undefined}><strong>{mengenzahl(danach)}</strong></dd></div>
      </dl>
      {x.mindestabruf !== null ? <p className="tw-caption">{`Je Abruf mindestens ${mengenzahl(x.mindestabruf)} ${x.einheitText}`}</p> : null}
      {x.abrufgrund && a.status !== 'Erfasst' ? <p className="tw-caption">{`Grund: ${x.abrufgrund}`}</p> : null}
    </Card>
  )
}

/** Laufende Rahmen eines Kunden mit dem Weg zum Abruf. */
export function Rahmenliste({ zeilen, abrufen }: { zeilen: readonly Rahmenzeile[]; abrufen: boolean }) {
  return (
    <ul className="tw-list-plain tw-vo-zuletzt" aria-label="Laufende Rahmen">
      {zeilen.map((r) => (
        <li key={`${r.rahmen}/${r.position}`}>
          <span>{[r.artikel ?? r.zeichnungsnummer, r.bezeichnung].filter(Boolean).join(' ')}
            <span className="tw-caption tw-vo-unten"><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: r.rahmen, rahmen: true })}>{`Rahmen ${r.rahmen}`}</a>{`: noch ${restText(r)}, `}<span data-tag>{`bis ${formatDate(r.laufzeitBis)}`}</span></span></span>
          {r.halt ? <StatusBadge tone="negative">Halt</StatusBadge> : abrufen ? <a className="tw-btn tw-btn-transparent" aria-label={`Abruf aus Rahmen ${r.rahmen}, Position ${r.position}`} href={hrefFor(abrufziel(r))}>Abruf</a> : null}
        </li>
      ))}
    </ul>
  )
}
