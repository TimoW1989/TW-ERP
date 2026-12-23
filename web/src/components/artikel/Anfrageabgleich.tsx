import { fehlertext } from '../../lib/api'
import { useState } from 'react'
import { ABWEICHUNG, updateVorartikel, type VorartikelAntwort, type VorartikelBerichtigung } from '../../lib/vorartikel'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'


/**
 * Was nach dem Erfassen noch eine Entscheidung braucht: Angaben der Anfrage, die vom bekannten Artikel abweichen (vorhanden/neu), und
 * passende Werkstoffe zum Text der Zeichnung. Ohne Klick bleibt der Artikel, wie er ist.
 */
export function Anfrageabgleich({ antwort, onGeaendert }: { antwort: VorartikelAntwort; onGeaendert: () => void }) {
  const [stand, setStand] = useState(antwort)
  const [arbeitet, setArbeitet] = useState(false)
  const [fehler, setFehler] = useState<string | null>(null)
  const { abweichungen, werkstoffvorschlaege } = stand
  if (abweichungen.length === 0 && werkstoffvorschlaege.length === 0) return null

  const uebernehme = async (felder: Omit<VorartikelBerichtigung, 'version'>, erledigt: string) => {
    if (arbeitet) return
    setArbeitet(true)
    setFehler(null)
    try {
      const r = await updateVorartikel(stand.id, { version: stand.version, ...felder })
      setStand((s) => ({ ...s, version: r.version, werkstoffvorschlaege: r.werkstoffvorschlaege, abweichungen: s.abweichungen.filter((a) => a.feld !== erledigt) }))
      onGeaendert()
    } catch (e) {
      setFehler(fehlertext(e))
    } finally {
      setArbeitet(false)
    }
  }
  const uebernehmbar = (a: VorartikelAntwort['abweichungen'][number]) => stand.berichtigbar && a.uebernehmbar
  const gruende = [
    stand.status === 'Freigegeben' ? 'Der Artikel ist freigegeben; ändern kann ihn die Arbeitsvorbereitung (MM02).'
      : stand.gesperrt ? 'Der Artikel ist gesperrt; erst die Sperre aufheben.'
        : !stand.berichtigbar ? 'Übernehmen kann, wer den Vorartikel erfasst hat, die Kalkulation oder die Arbeitsvorbereitung.'
          : abweichungen.some((a) => !a.uebernehmbar) ? 'Das Verfahren gehört zu einer anderen Artikelart und damit zu einem anderen Nummernkreis; dafür die Arbeitsvorbereitung fragen.' : null,
  ].filter(Boolean)

  return (
    <>
      {fehler ? <MessageStrip tone="negative" title="Nicht übernommen.">{fehler}</MessageStrip> : null}
      {abweichungen.length ? (
        <Card title={`Anfrage weicht von Artikel ${stand.artikel} ab`} id="card-va-abweichung">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="card-va-abweichung">
              <thead>
                <tr>
                  <th scope="col">Angabe</th>
                  <th scope="col">Vorhanden</th>
                  <th scope="col">Neu aus der Anfrage</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {abweichungen.map((a) => (
                  <tr key={a.feld}>
                    <th scope="row">{ABWEICHUNG[a.feld]}</th>
                    <td className="tw-cell-wrap">{a.vorhanden ?? <span className="tw-muted">noch leer</span>}</td>
                    <td className="tw-cell-wrap">{a.neu}</td>
                    <td className="tw-end">
                      {uebernehmbar(a) ? <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`${ABWEICHUNG[a.feld]} ${a.neu} übernehmen`} onClick={() => void uebernehme(a.feld === 'gewicht' ? { gewichtKg: Number(a.wert) } : { [a.feld]: a.wert }, a.feld)}>Übernehmen</button> : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="tw-caption tw-card-note">{['Am Artikel wurde nichts geändert.', ...gruende].join(' ')}</p>
        </Card>
      ) : null}
      {/* Weicht der Werkstoff ab, ist erst zu klären, welcher gilt. */}
      {werkstoffvorschlaege.length && stand.berichtigbar && !abweichungen.some((a) => a.feld === 'werkstoff') ? (
        <MessageStrip tone="information" title={`Werkstoff von Artikel ${stand.artikel} ist noch offen.`} actions={werkstoffvorschlaege.map((v) => (
          <button key={v.nummer} type="button" className="tw-btn" disabled={arbeitet} onClick={() => void uebernehme({ werkstoffNummer: v.nummer }, 'werkstoff-vorschlag')}>{`${v.nummer} ${v.bezeichnung} zuordnen`}</button>
        ))}>Der Text der Zeichnung ist gespeichert. Zuordnen geht jetzt oder später in der Kalkulation und der Arbeitsvorbereitung.</MessageStrip>
      ) : null}
    </>
  )
}
