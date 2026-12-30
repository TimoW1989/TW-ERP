import { useState, type ReactNode } from 'react'
import { Card } from '../components/Card'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { abweichungstext, blendeAus, blendeEin, holeNach, mitIndex, ohneAuftragUrl, type Fehlseite, type Fehlzeile, type Positionswahl } from '../lib/fertigung'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'

interface Meldung { tone: Tone; title: string; inhalt?: ReactNode; aktion?: ReactNode }
/** Ab so vielen angelegten klappt die Aufzählung zu; was nicht ging, steht immer offen da. */
const OFFEN_BIS = 10

const bezug = (z: Positionswahl) => `${z.auftrag}/${z.auftragsposition}`
const viele = (n: number) => (n === 1 ? '1 Position' : `${formatNumber(n, 0)} Positionen`)

/** CO05, Ansicht „Kundenaufträge ohne Fertigungsauftrag“: Fehlende gemeinsam anlegen; was mit Papier läuft oder zugekauft wird, ausblenden. */
export function OhneFertigungsauftragPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const anlegen = darf('fertigung.auftrag.anlegen')
  const kunde = darf('fertigung.kunde.sehen')
  const oeffnen = kunde && darf('auftrag.auftrag.sehen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ ansicht: '', suche: '', ausgeblendet: '', frei: '', abweichend: '' }, 'termin')
  const ausgeblendet = filter.ausgeblendet === 'true'
  const abweichend = !ausgeblendet && filter.abweichend === 'true'
  const frei = !ausgeblendet && !abweichend && filter.frei === 'true'
  const [stand, setStand] = useState(0)
  const { liste, aktuell, fehler } = useListe<Fehlseite>(ohneAuftragUrl({ suche: filter.suche, ausgeblendet, frei, abweichend, sortierung, seite }), blaettere, { stand, ansicht: `${filter.ausgeblendet}/${filter.frei}/${filter.abweichend}` })
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeilen = liste?.zeilen ?? []
  // Ohne das Recht auf den Kunden fehlt der Kundenauftrag; dann gibt es auch nichts zu wählen.
  const waehlbar = anlegen && !abweichend ? zeilen.flatMap((z) => (z.auftrag && z.auftragsposition ? [{ auftrag: z.auftrag, auftragsposition: z.auftragsposition, bezeichnung: z.bezeichnung }] : [])) : []
  const markiert = waehlbar.filter((z) => gewaehlt.has(bezug(z)))
  const waehle = (wahl: readonly Positionswahl[], an: boolean) => setGewaehlt((alt) => { const neu = new Set(alt); for (const z of wahl) { if (an) neu.add(bezug(z)); else neu.delete(bezug(z)) } return neu })
  const tue = async (was: () => Promise<Meldung>, gescheitert: string) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      setMeldung(await was())
      setGewaehlt(new Set())
    } catch (e) {
      setMeldung({ tone: 'negative', title: gescheitert, inhalt: fehlertext(e) })
    }
    // Auch nach einem Fehler neu laden: Ein Teil kann schon angelegt sein.
    setStand((s) => s + 1)
    setLaeuft(false)
  }
  const holeMarkierteNach = () => tue(async () => {
    const teil = new Map(markiert.map((z) => [bezug(z), z.bezeichnung]))
    const { positionen } = await holeNach(markiert)
    const neu = positionen.filter((p) => p.angelegt.length > 0)
    const nicht = positionen.filter((p) => p.angelegt.length === 0)
    const anzahl = neu.reduce((n, p) => n + p.angelegt.length, 0)
    const angelegte = neu.map((p) => <li key={bezug(p)}>{bezug(p)} {teil.get(bezug(p))}: {p.angelegt.map((n) => <a key={n} className="tw-link tw-mono tw-fa-nummer" href={hrefFor({ page: 'fertigungsauftrag', nummer: n })}>{n}</a>)}{p.angerechnet?.map((x) => ` · ${formatNumber(x.menge, 0)} Stück deckt schon ${x.nummer}`)}</li>)
    return {
      tone: nicht.length > 0 ? 'warning' : 'positive',
      title: `${anzahl === 0 ? 'Nichts angelegt.' : anzahl === 1 ? '1 Fertigungsauftrag angelegt.' : `${formatNumber(anzahl, 0)} Fertigungsaufträge angelegt.`}${nicht.length > 0 && anzahl > 0 ? ` ${viele(nicht.length)} nicht.` : ''}`,
      inhalt: <>
        {nicht.length > 0 ? <ul className="tw-vo-hinweise">{nicht.map((p) => <li key={bezug(p)}>{bezug(p)} {teil.get(bezug(p))}: {p.grund}</li>)}</ul> : null}
        {neu.length > OFFEN_BIS ? <details><summary>Angelegte zeigen</summary><ul className="tw-vo-hinweise">{angelegte}</ul></details> : neu.length > 0 ? <ul className="tw-vo-hinweise">{angelegte}</ul> : null}
      </>,
      aktion: anzahl > 0 ? <a className="tw-btn" href={`${hrefFor({ page: 'fertigungsauftraege' })}?status=Angelegt`}>Prüfen und freigeben</a> : undefined,
    }
  }, 'Nicht alles angelegt.')
  const setzeAusgeblendet = (wahl: readonly Positionswahl[], aus: boolean) => tue(async () => {
    await (aus ? blendeAus : blendeEin)(wahl)
    return {
      tone: 'positive', title: aus ? `${viele(wahl.length)} ausgeblendet.` : `${viele(wahl.length)} wieder in der Liste.`,
      inhalt: aus ? 'Dafür entsteht auch von selbst kein Fertigungsauftrag mehr.' : null,
      aktion: aus ? <button type="button" className="tw-btn" onClick={() => void setzeAusgeblendet(wahl, false)}>Rückgängig</button> : undefined,
    }
  }, 'Nicht geändert.')
  const spalten = (waehlbar.length > 0 ? 1 : 0) + (kunde ? 1 : 0) + (ausgeblendet || abweichend ? 1 : 0) + 3
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kundenaufträge ohne Fertigungsauftrag</h1>
          <p className="tw-objhead-sub">Bestätigte Positionen, von denen noch etwas zu liefern ist</p>
        </div>
        <div className="tw-objhead-actions">
          {anlegen && !ausgeblendet && !abweichend ? <>
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || markiert.length === 0} onClick={() => void holeMarkierteNach()}>{laeuft ? 'Wird angelegt …' : `Fertigungsaufträge anlegen${markiert.length > 0 ? ` (${formatNumber(markiert.length, 0)})` : ''}`}</button>
            <button type="button" className="tw-btn" disabled={laeuft || markiert.length === 0} onClick={() => void setzeAusgeblendet(markiert, true)}>Kein Fertigungsauftrag nötig</button>
          </> : null}
          {anlegen && ausgeblendet ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || markiert.length === 0} onClick={() => void setzeAusgeblendet(markiert, false)}>Wieder in die Liste</button> : null}
          <a className="tw-btn" href={hrefFor({ page: 'fertigungsauftraege' })}>Fertigungsaufträge</a>
        </div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.aktion}>{meldung.inhalt}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Liste nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-fa-schalter" role="group" aria-label="Auswahl">
          {([['Fehlt', !frei && !ausgeblendet && !abweichend, liste?.offen, {}], ['Freie Teile', frei, liste?.frei, { frei: 'true' }], ['Menge weicht ab', abweichend, liste?.abweichend, { abweichend: 'true' }], ['Ausgeblendet', ausgeblendet, liste?.ausgeblendet, { ausgeblendet: 'true' }]] as const).map(([text, an, zahl, ziel]) => <button key={text} type="button" className="tw-btn" aria-pressed={an} onClick={() => setze({ frei: '', ausgeblendet: '', abweichend: '', ...ziel })}>{text} <span className="tw-fa-zahl">{formatNumber(zahl ?? 0, 0)}</span></button>)}
        </div>
        {frei && zeilen.length > 0 ? <MessageStrip tone="information" title="Gefertigt oder zugekauft?">{`Diese Teile stehen ohne Artikel im Auftrag, das Programm weiß es nicht.${anlegen ? ' Zugekauftes ankreuzen und „Kein Fertigungsauftrag nötig“.' : ''}`}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="fo-suche" placeholder={kunde ? 'Teil, Kunde oder Kundenauftrag' : 'Teil'} value={filter.suche} onChange={(suche) => setze({ suche })} treffer={oeffnen ? zeilen : []} aktuell={aktuell} onOeffne={(z: Fehlzeile) => { if (z.auftrag) onOpen({ page: 'auftrag', nummer: z.auftrag, nurAnzeigen: true }) }} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Positionen" einzahl="Position" />
        </div>
        <Card title="Positionen" id="fo-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table tw-fa-liste" aria-labelledby="fo-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  {waehlbar.length > 0 ? <th scope="col" className="tw-fa-wahl"><input type="checkbox" aria-label="Alle auf dieser Seite auswählen" checked={markiert.length === waehlbar.length} onChange={(e) => waehle(waehlbar, e.target.checked)} /></th> : null}
                  {kunde ? <th scope="col">Kundenauftrag</th> : null}
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Teil</Sortierkopf>
                  <Sortierkopf feld="rest" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>{abweichend ? 'Bestellt' : 'Rest'}</Sortierkopf>
                  <Sortierkopf feld="termin" sortierung={sortierung} onSortiere={sortiere}>Zugesagt</Sortierkopf>
                  {ausgeblendet ? <th scope="col">Ausgeblendet</th> : null}
                  {abweichend ? <th scope="col">Eingeplant</th> : null}
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z, i) => {
                  const wahl = z.auftrag && z.auftragsposition ? { auftrag: z.auftrag, auftragsposition: z.auftragsposition } : null
                  return (
                    <tr key={wahl ? bezug(wahl) : i}>
                      {waehlbar.length > 0 && wahl ? <td className="tw-fa-wahl"><input type="checkbox" aria-label={`Position ${bezug(wahl)} auswählen`} checked={gewaehlt.has(bezug(wahl))} onChange={(e) => waehle([wahl], e.target.checked)} /></td> : null}
                      {kunde ? <td className="tw-cell-wrap">{wahl && oeffnen ? <a className="tw-link tw-mono" href={hrefFor({ page: 'auftrag', nummer: wahl.auftrag, nurAnzeigen: true })}>{bezug(wahl)}</a> : <span className="tw-mono">{wahl ? bezug(wahl) : ''}</span>}<span className="tw-caption tw-vo-unten">{z.kunde}</span></td> : null}
                      <td className="tw-cell-wrap">{z.bezeichnung}{z.halt ? <> <StatusBadge tone="negative">Halt</StatusBadge></> : null}<span className="tw-caption tw-vo-unten">{mitIndex(z.artikel, z.index)}</span></td>
                      <td className="tw-end tw-nowrap">{abweichend ? formatNumber(z.menge, Number.isInteger(z.menge) ? 0 : 3) : formatNumber(z.rest, Number.isInteger(z.rest) ? 0 : 3)}{z.einheit === 'STK' ? null : ` ${z.einheit}`}{abweichend || z.rest === z.menge ? null : <span className="tw-caption tw-vo-unten">von {formatNumber(z.menge, Number.isInteger(z.menge) ? 0 : 3)}</span>}</td>
                      <td data-tag>{z.termin ? formatDate(z.termin) : 'offen'}</td>
                      {ausgeblendet ? <td className="tw-cell-wrap">{z.ausgeblendetVon}<span className="tw-caption tw-vo-unten">{z.ausgeblendetAm ? zeitpunkt(z.ausgeblendetAm) : ''}</span></td> : null}
                      {abweichend ? <td className="tw-cell-wrap">{abweichungstext(z.abweichung)}<span className="tw-vo-unten">{z.fertigungsauftraege.map((n) => <a key={n} className="tw-link tw-mono tw-fa-nummer" href={hrefFor({ page: 'fertigungsauftrag', nummer: n })}>{n}</a>)}</span></td> : null}
                    </tr>
                  )
                })}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={spalten} leer={!filter.suche} leerText={abweichend ? 'Überall ist so viel eingeplant wie bestellt.' : ausgeblendet ? 'Es ist nichts ausgeblendet.' : frei ? 'Es wartet kein freies Teil auf eine Entscheidung.' : 'Zu keiner offenen Position fehlt ein Fertigungsauftrag. Hier ist nichts zu tun.'} text="Keine Position passt zur Suche." onZuruecksetzen={() => zuruecksetzen({ ansicht: 'ohne', ausgeblendet: filter.ausgeblendet, frei: filter.frei, abweichend: filter.abweichend })} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}
