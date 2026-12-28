import { useState } from 'react'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { Card } from '../components/Card'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { Kalkulationswahl, type GewaehlteKalkulation } from '../components/angebot/Kalkulationswahl'
import { legeAngebotAn, legeAusKalkulationAn, legeOhneAnfrageAn } from '../lib/angebotAnlegen'
import { anfragenUrl, type Anfragezeile } from '../lib/anfragen'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'

/** Angebot anlegen (VA21): aus einer offenen Anfrage mit einem Klick, oder ohne Anfrage nur mit dem Kunden. */
export function AngebotAnlegenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '' }, '')
  const { liste, aktuell, fehler } = useListe<Listenseite<Anfragezeile>>(anfragenUrl({ ...filter, status: 'Offen', sortierung, seite }), blaettere)
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeilen = liste?.zeilen ?? []
  const [kunde, setKunde] = useState({ partner: '', name: '' })
  const [kalkulation, setKalkulation] = useState<GewaehlteKalkulation | null>(null)
  const mitKalkulation = useDarf()('kalkulation.kalkulation.sehen')
  const bereit = Boolean(kunde.partner || kunde.name || kalkulation?.kunde)
  const legeAn = async (tu: () => Promise<Route | null>) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      const ziel = await tu()
      if (ziel) { onOpen(ziel); return }
    } catch (e) { setMeldung(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
    setLaeuft(false)
  }
  const lege = (a: Anfragezeile) => legeAn(() => legeAngebotAn(a.nummer))
  const ohneAnfrage = () => legeAn(() => kalkulation ? legeAusKalkulationAn(kalkulation.nummer, { partner: kunde.partner || null, name: kunde.name || null }) : legeOhneAnfrageAn({ partner: kunde.partner || null, kunde: kunde.partner ? null : kunde.name, positionen: [] }, 'Zuschnitt, Lagerartikel oder freie Position hinzufügen.'))
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Angebot anlegen</h1>
          <p className="tw-objhead-sub">Aus einer Anfrage mit allen Positionen und Preisen, oder ohne Anfrage für den Kunden am Telefon und aus einer Kalkulation</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'angebote' })}>Angebote</button>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Anfragen nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone="negative" title="Angebot nicht angelegt." onClose={() => setMeldung(null)}>{meldung}</MessageStrip> : null}
        <Card title="Ohne Anfrage" id="card-va-ohne">
          <form className="tw-va-ohne" noValidate onSubmit={(e) => { e.preventDefault(); if (bereit) void ohneAnfrage() }}>
            <Partnerwahl id="va-ohne-kunde" label="Kunde" rolle="Kunde" value={kunde.partner} hint={kalkulation?.kunde ? `Leer: „${kalkulation.kunde}“ aus der Kalkulation` : 'Wählen oder nur den Namen eintippen'} onChange={(partner) => setKunde((k) => ({ ...k, partner }))} onText={(name) => setKunde((k) => ({ ...k, name }))} />
            {mitKalkulation ? <Kalkulationswahl id="va-ohne-kalkulation" label="Kalkulation (optional)" wert={kalkulation} onWahl={setKalkulation} hint="Freigegebene Kalkulation ohne Anfrage" /> : null}
            <button type="submit" className="tw-btn" disabled={laeuft || !bereit}>Ohne Anfrage anlegen</button>
          </form>
        </Card>
        <div className="tw-filterbar" role="search">
          <Suchfeld id="va-anfrage" placeholder="Anfrage, Kunde oder Referenz" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => void lege(a)} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Anfragen" einzahl="Anfrage" />
        </div>
        <section className="tw-card" aria-labelledby="va-anlegen-titel">
          <h2 id="va-anlegen-titel" className="tw-visually-hidden">Offene Anfragen</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va-anlegen-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Anfrage</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <th scope="col">Referenz</th>
                  <Sortierkopf feld="angebotsfrist" sortierung={sortierung} onSortiere={sortiere}>Angebot bis</Sortierkopf>
                  <th scope="col">Kalkuliert</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.id}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'anfrage', nummer: a.nummer })}>{a.nummer}</a></td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-cell-wrap">{a.kundenreferenz ?? '–'}</td>
                    <td>{a.angebotsfrist ? formatDate(a.angebotsfrist) : '–'}</td>
                    <td>{`${a.fertig} von ${a.positionen}`}</td>
                    <td className="tw-end"><button type="button" className="tw-btn" disabled={laeuft || a.fertig === 0} title={a.fertig === 0 ? 'Noch keine Position kalkuliert' : undefined} aria-label={`Angebot anlegen zu Anfrage ${a.nummer}`} onClick={() => void lege(a)}>Angebot anlegen</button></td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={6} leer={liste.gesamt === 0 || !filter.suche.trim()} leerText={liste.gesamt === 0 ? 'Noch keine Anfrage. Ohne Anfrage geht es oben mit dem Kunden.' : 'Keine offene Anfrage. Ohne Anfrage geht es oben mit dem Kunden.'} text="Keine offene Anfrage passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
    </div>
  )
}
