import { useEffect, useEffectEvent, useState } from 'react'
import { Card } from '../components/Card'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { Scanfeld } from '../components/pruefmittel/Scanfeld'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { formatCurrency } from '../lib/format'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { anzahl } from '../lib/pruefmittel'
import { SENDUNGSSTATUS, bucheRuecklauf, getVorschlag, kostenUrl, legeSendungAn, sendungenUrl, type Kostenseite, type Laborvorschlag, type Sendungszeile } from '../lib/pruefmittelversand'
import { hrefFor, type Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'

const ruecklauftext = (nummer: string, schonZurueck: boolean) => `${nummer} ${schonZurueck ? 'war schon zurück gebucht' : 'ist zurück'}.`

/** Prüfmittel ans Labor (PM31): zusammenstellen, was fällig ist, und Rückläufer scannen. */
export function SendungenPage({ onOpen }: { onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const bearbeiten = darf('pruefmittel.sendung.bearbeiten')
  const kosten = darf('pruefmittel.kosten.sehen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', alle: '' }, '-nummer')
  const alle = filter.alle === 'ja'
  const { liste, aktuell, fehler } = useListe<Listenseite<Sendungszeile>>(sendungenUrl({ suche: filter.suche, alle, sortierung, seite }), blaettere)
  const [vorschlag, setVorschlag] = useState<readonly Laborvorschlag[]>([])
  const [meldung, setMeldung] = useState<{ title: string; text: string; offen?: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    if (!bearbeiten) return
    const ctrl = new AbortController()
    getVorschlag(ctrl.signal).then(setVorschlag, () => undefined)
    return () => ctrl.abort()
  }, [bearbeiten])
  /** Ohne Antwort vom Server weiß hier niemand, ob gebucht ist. */
  const melde = (e: unknown, title: string, text: string, ungewissText: string) => setMeldung(ungewiss(e) ? { title: 'Keine Antwort vom Server.', text: ungewissText, offen: true } : { title, text })
  const oeffne = (nummer: string) => onOpen({ page: 'sendung', nummer })
  const legeAn = async (e: { labor?: string; nummern?: readonly string[] }) => {
    setLaeuft(true)
    try { onOpen({ page: 'sendung', nummer: (await legeSendungAn(e)).nummer }, true) } catch (x) { melde(x, 'Sendung nicht angelegt.', fehlertext(x), 'Vielleicht ist die Sendung schon angelegt. Bitte die Seite neu laden und in der Liste nachsehen.'); setLaeuft(false) }
  }
  const zurueck = async (nummer: string) => {
    try {
      const r = await bucheRuecklauf(nummer)
      meldeNachWechsel(ruecklauftext(r.pruefmittel.nummer, r.schonZurueck), 'Weitere scannen oder das Zeugnis eintragen. Bis dahin bleibt es gesperrt.')
      oeffne(r.sendung)
    } catch (e) { melde(e, 'Kein Rücklauf gebucht.', e instanceof ApiError && e.status === 404 ? `Prüfmittel ${nummer} gibt es nicht.` : fehlertext(e), 'Vielleicht ist der Rücklauf gebucht. Bitte noch einmal scannen, dann steht hier der Stand.') }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => { if (e.key === 'F3') { e.preventDefault(); onOpen({ page: 'pruefmittelliste' }) } })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const zeilen = liste?.zeilen ?? []
  return (
    <div className="tw-listpage tw-pm-versand">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Prüfmittel ans Labor</h1>
          <p className="tw-objhead-sub">Zusammenstellen, verschicken und Rückläufer scannen</p>
        </div>
        {bearbeiten ? <Scanfeld id="ps-code" label="Rücklauf: Etikett scannen" onNummer={zurueck} /> : null}
        <div className="tw-objhead-actions">
          {kosten ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittelkosten' })}>Kosten</a> : null}
          {bearbeiten ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void legeAn({})}>Leere Sendung anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.offen ? 'warning' : 'negative'} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {fehler ? <MessageStrip tone="negative" title="Sendungen nicht geladen.">{fehler}</MessageStrip> : null}
        {vorschlag.length > 0 ? (
          <Card title="Muss ans Labor" id="ps-faellig">
            <ul className="tw-list-plain">
              {vorschlag.map((v) => (
                <li key={v.labor} className="tw-pm-vorschlag">
                  <span className="tw-pm-vorschlagtext"><strong>{v.labor || 'Ohne Labor'}</strong><span className="tw-caption tw-vo-unten">{`${anzahl(v.nummern.length)}: ${v.nummern.slice(0, 6).join(', ')}${v.nummern.length > 6 ? ' …' : ''}`}</span></span>
                  <button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft} aria-label={`Sendung zusammenstellen: ${v.labor || 'Labor noch offen'}`} onClick={() => void legeAn({ labor: v.labor || undefined, nummern: v.nummern })}>Sendung zusammenstellen</button>
                </li>
              ))}
            </ul>
          </Card>
        ) : null}
        <div className="tw-filterbar" role="search" aria-label="Sendungen suchen">
          <Suchfeld id="ps-suche" placeholder="Nummer, Labor, Prüfmittel …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => oeffne(z.nummer)} />
          <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={alle} onChange={(e) => setze({ alle: e.target.checked ? 'ja' : '' })} />Auch erledigte</label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Sendungen" einzahl="Sendung" />
        </div>
        <Card title="Sendungen" id="ps-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="ps-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="labor" sortierung={sortierung} onSortiere={sortiere}>Labor</Sortierkopf>
                  <th scope="col">Versendet</th>
                  <Sortierkopf feld="ruecktermin" sortierung={sortierung} onSortiere={sortiere}>Zurück bis</Sortierkopf>
                  <th scope="col">Prüfmittel</th>
                  <th scope="col">Stand</th>
                  {kosten ? <th scope="col" className="tw-end">Kosten</th> : null}
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => oeffne(z.nummer)}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'sendung', nummer: z.nummer })} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.labor ?? '–'}</td>
                    <td data-tag>{z.versandtag ? formatDate(z.versandtag) : '–'}</td>
                    <td data-tag>{z.ueberfaellig ? <StatusBadge tone="negative">{formatDate(z.ruecktermin)}</StatusBadge> : formatDate(z.ruecktermin)}</td>
                    <td className="tw-cell-wrap">{z.offen > 0 && z.offen < z.anzahl ? `${z.anzahl}, davon ${z.offen} unterwegs` : z.anzahl}</td>
                    <td className="tw-cell-wrap"><StatusBadge tone={SENDUNGSSTATUS[z.status].tone}>{SENDUNGSSTATUS[z.status].text}</StatusBadge>{z.ohneKalibrierung > 0 ? <span className="tw-caption tw-vo-unten">{`${z.ohneKalibrierung} noch zu bewerten`}</span> : null}</td>
                    {kosten ? <td className="tw-end">{z.kostenEuro === null || z.kostenEuro === undefined ? '–' : formatCurrency(z.kostenEuro)}</td> : null}
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={kosten ? 7 : 6} leer={!filter.suche} leerText={alle ? 'Noch keine Sendung.' : 'Keine Sendung offen.'} text="Keine Sendung passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

/** Was die Kalibrierungen je Prüfmittel gekostet haben (PM31); nur mit dem Recht „Kosten sehen“. */
export function PruefmittelkostenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '' }, 'nummer')
  const { liste, aktuell, fehler } = useListe<Kostenseite>(kostenUrl({ suche: filter.suche, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kosten der Kalibrierungen</h1>
          <p className="tw-objhead-sub">{liste ? `Letzte 12 Monate ${formatCurrency(liste.kosten12MonateEuro ?? 0)}, insgesamt ${formatCurrency(liste.kostenEuro ?? 0)}` : 'Je Prüfmittel'}</p>
        </div>
        <div className="tw-objhead-actions"><a className="tw-btn" href={hrefFor({ page: 'sendungen' })}>Sendungen</a></div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Kosten nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="pk-suche" placeholder="Nummer, Bezeichnung, Labor …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen({ page: 'pruefmittel', nummer: z.nummer })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Prüfmitteln" einzahl="Prüfmittel" />
        </div>
        <Card title="Je Prüfmittel" id="pk-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="pk-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Prüfmittel</Sortierkopf>
                  <th scope="col">Labor</th>
                  <th scope="col" className="tw-end">Kalibrierungen</th>
                  <th scope="col" className="tw-end">Letzte 12 Monate</th>
                  <th scope="col" className="tw-end">Insgesamt</th>
                  <th scope="col" className="tw-end">Anschaffung</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen({ page: 'pruefmittel', nummer: z.nummer })}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'pruefmittel', nummer: z.nummer })} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.bezeichnung}</td>
                    <td className="tw-cell-wrap">{z.labor ?? '–'}</td>
                    <td className="tw-end">{z.kalibrierungen}</td>
                    <td className="tw-end">{formatCurrency(z.kosten12MonateEuro ?? 0)}</td>
                    <td className="tw-end">{formatCurrency(z.kostenEuro ?? 0)}</td>
                    <td className="tw-end">{z.anschaffungswertEuro === null || z.anschaffungswertEuro === undefined ? '–' : formatCurrency(z.anschaffungswertEuro)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={7} leer={!filter.suche} leerText="Noch keine Kosten eingetragen." text="Kein Prüfmittel passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}
