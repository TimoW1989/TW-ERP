import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Einsatzpreisdialog } from '../components/preise/Einsatzpreisdialog'
import { useStamm } from '../components/preise/Preiszeilen'
import { Uebernahmekarte } from '../components/preise/Uebernahmekarte'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { einsatzpreiseUrl, getEinsatzpreisAenderungen, getUebernahme, loescheEinsatzpreis, materialtext, type Einsatzpreis, type Uebernahmestand } from '../lib/einsatzpreise'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { geldText, jeText, STAND, type Listenstand } from '../lib/preise'
import { hrefFor } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'

const STAENDE = (['Gueltig', 'Kuenftig', 'Abgelaufen', 'Abgeloest'] as Listenstand[]).map((s) => ({ wert: s, text: STAND[s].text }))

/** Materialpreise im Einkauf (VK16): Damit rechnet die Kalkulation. Mit Verkaufspreisen haben sie nichts zu tun und erscheinen dort nirgends. */
export function MaterialpreisePage() {
  const darf = useDarf()
  const aendern = darf('preise.einsatz.aendern')
  const { werkstoffe, formen } = useStamm()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', stand: '' }, 'material')
  const [stand, setStand] = useState(0)
  const { liste, aktuell, fehler } = useListe<Listenseite<Einsatzpreis>>(einsatzpreiseUrl({ ...filter, sortierung, seite }), blaettere, { stand })
  const [uebernahme, setUebernahme] = useState<Uebernahmestand | null>(null)
  const [dialog, setDialog] = useState<{ vorlage: Einsatzpreis | null; berichtigen: boolean } | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [verlauf, setVerlauf] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getUebernahme(ctrl.signal).then(setUebernahme, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Stand der Übernahme nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])
  const ladeVerlauf = useCallback((signal: AbortSignal) => getEinsatzpreisAenderungen(verlauf ?? '', signal), [verlauf])
  const neuLaden = () => setStand((n) => n + 1)
  const zeilen = liste?.zeilen ?? []
  const pflege = aendern && uebernahme !== null && !uebernahme.offen
  const loesche = async (z: Einsatzpreis) => {
    if (!(await bestaetige({ titel: 'Materialpreis löschen?', text: `${materialtext(z, formen)}, gültig ab ${formatDate(z.gueltigAb)}. Kalkulationen behalten ihren Preis. Gab es davor einen Preis für dasselbe Material, gilt der wieder.`, aktion: 'Löschen' }))) return
    try {
      await loescheEinsatzpreis(z)
      setVerlauf(null)
      setMeldung({ tone: 'positive', title: 'Materialpreis gelöscht.', text: materialtext(z, formen) })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
    neuLaden()
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Materialpreise</h1>
          <p className="tw-objhead-sub">Einkaufspreise, mit denen die Kalkulation das Material rechnet; nie auf Belegen für Kunden</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('kalkulation.richtpreis.sehen') ? <a className="tw-link" href={hrefFor({ page: 'richtpreise' })}>Bisherige Richtpreise</a> : null}
          {pflege ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => setDialog({ vorlage: null, berichtigen: false })}>Materialpreis anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Materialpreise nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {uebernahme ? <Uebernahmekarte stand={uebernahme} aendern={aendern} onVeraltet={neuLaden} onStand={(s) => {
          setUebernahme(s)
          setMeldung(s.offen ? { tone: 'positive', title: 'Übernahme zurückgenommen.', text: 'Es gelten wieder die bisherigen Richtpreise.' } : { tone: 'positive', title: 'Richtpreise übernommen.', text: 'Die Kalkulation rechnet mit denselben Preisen weiter; gepflegt werden sie jetzt hier.' })
          neuLaden()
        }} /> : null}
        {uebernahme?.offen ? null : (
          <>
            <div className="tw-filterbar" role="search">
              <Suchfeld id="ep-suche" placeholder="Werkstoff, Artikel oder Bemerkung" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => setVerlauf(z.id)} />
              <div className="tw-field">
                <label htmlFor="ep-stand" className="tw-label">Stand</label>
                <div className="tw-control tw-control-select"><Auswahlliste id="ep-stand" leer="Aktuelle" value={filter.stand} onChange={(e) => setze({ stand: e.target.value })} eintraege={STAENDE} /></div>
              </div>
              <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Materialpreisen" einzahl="Materialpreis" />
            </div>
            <section className="tw-card" aria-labelledby="ep-liste-titel">
              <h2 id="ep-liste-titel" className="tw-visually-hidden">Materialpreise</h2>
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-labelledby="ep-liste-titel" aria-busy={!aktuell}>
                  <thead>
                    <tr>
                      <Sortierkopf feld="material" sortierung={sortierung} onSortiere={sortiere}>Material</Sortierkopf>
                      <th scope="col">Bezeichnung</th>
                      <th scope="col" className="tw-end">Preis</th>
                      <Sortierkopf feld="gueltigAb" sortierung={sortierung} onSortiere={sortiere}>Gültig ab</Sortierkopf>
                      <Sortierkopf feld="gueltigBis" sortierung={sortierung} onSortiere={sortiere}>Gültig bis</Sortierkopf>
                      <th scope="col">Stand</th>
                      <th scope="col">Bemerkung</th>
                      <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
                    </tr>
                  </thead>
                  <tbody>
                    {zeilen.map((z) => {
                      const name = `${materialtext(z, formen)} ab ${formatDate(z.gueltigAb)}`
                      return (
                        <tr key={z.id}>
                          <td className="tw-cell-wrap">{z.artikel ? 'Artikel ' : ''}{materialtext(z, formen)}</td>
                          <td className="tw-cell-wrap">{z.bezeichnung ?? 'nicht mehr im Stamm'}</td>
                          <td className="tw-end tw-nowrap">{`${geldText(z.preis, 'EUR')} je ${jeText(z.preismenge, z.einheit)}`}</td>
                          <td>{formatDate(z.gueltigAb)}</td>
                          <td>{z.giltBis ? formatDate(z.giltBis) : 'offen'}{z.giltBis !== z.gueltigBis ? <span className="tw-caption tw-va-offenwert">dann neuer Preis</span> : null}</td>
                          <td className="tw-nowrap"><StatusBadge tone={STAND[z.stand].tone}>{STAND[z.stand].text}</StatusBadge></td>
                          <td className="tw-cell-wrap">{z.bemerkung ?? ''}</td>
                          <td>
                            <div className="tw-form-row tw-nowrap">
                            {pflege ? (
                              <>
                                <button type="button" className="tw-link" aria-label={`Neuer Preis, ${name}`} onClick={() => setDialog({ vorlage: z, berichtigen: false })}>Neuer Preis</button>
                                <button type="button" className="tw-link" aria-label={`Berichtigen, ${name}`} onClick={() => setDialog({ vorlage: z, berichtigen: true })}>Berichtigen</button>
                                <button type="button" className="tw-link" aria-label={`Löschen, ${name}`} onClick={() => void loesche(z)}>Löschen</button>
                              </>
                            ) : null}
                            <button type="button" className="tw-link" aria-label={`Verlauf, ${name}`} aria-pressed={verlauf === z.id} onClick={() => setVerlauf((v) => (v === z.id ? null : z.id))}>Verlauf</button>
                            </div>
                          </td>
                        </tr>
                      )
                    })}
                    {liste && zeilen.length === 0 ? <KeineTreffer spalten={8} leer={liste.gesamt === 0} leerText="Noch keine Materialpreise." text="Kein Materialpreis passt zu Suche und Stand." onZuruecksetzen={() => zuruecksetzen()} /> : null}
                  </tbody>
                </table>
              </div>
              <Seitenwahl liste={liste} onSeite={blaettere} />
            </section>
          </>
        )}
        {verlauf ? <Aenderungen laden={ladeVerlauf} stand={`${verlauf}-${stand}`} /> : null}
      </div>
      {dialog ? <Einsatzpreisdialog {...dialog} werkstoffe={werkstoffe} formen={formen} onAbbruch={() => setDialog(null)} onFertig={(z) => {
        setDialog(null)
        setMeldung({ tone: 'positive', title: 'Materialpreis gesichert.', text: `${materialtext(z, formen)}: ${geldText(z.preis, 'EUR')} je ${jeText(z.preismenge, z.einheit)} ab ${formatDate(z.gueltigAb)}.` })
        neuLaden()
      }} /> : null}
    </div>
  )
}
