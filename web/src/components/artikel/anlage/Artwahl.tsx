import { vorlagenZu } from '../../../lib/artikelanlage'
import type { Artikel, ArtikelFeldfehler, ArtikelFormular, Artikelvorlagen } from '../../../lib/material'
import { Card } from '../../Card'
import { MessageStrip } from '../../MessageStrip'

/**
 * Schritt 1: Artikelart als neun Kacheln (Klick oder Taste 1–9), danach die Vorlage. Am Vorartikel steht die Art mit seiner Nummer
 * fest, nur die Vorlage ist noch wählbar.
 */
export function Artwahl({ vorlagen, form, fehler, vorartikel, onArt, onVorlage }: {
  vorlagen: Artikelvorlagen | null
  form: ArtikelFormular
  fehler: ArtikelFeldfehler
  vorartikel: Artikel | null
  onArt: (art: string) => void
  onVorlage: (kennung: string) => void
}) {
  const passende = vorlagenZu(vorlagen, form.art)
  const art = vorlagen?.arten.find((a) => a.art === form.art)
  return (
    <>
      {vorartikel ? null : (
        <section aria-labelledby="aa-frage">
          <h2 id="aa-frage" className="tw-group-title">Was möchten Sie anlegen?</h2>
          <ul className="tw-tiles tw-tiles-art" aria-label="Artikelart">
            {vorlagen?.arten.map((a) => (
              <li key={a.art}>
                <button type="button" className="tw-tile" data-art={a.art} aria-pressed={form.art === a.art} aria-keyshortcuts={String(a.ziffer)} onClick={() => onArt(a.art)}>
                  <span className="tw-tile-kopf">
                    <span className="tw-tile-title">{a.bezeichnung}</span>
                    <span className="tw-tile-key" aria-hidden="true">{a.ziffer}</span>
                  </span>
                  <span className="tw-tile-sub">{a.beschreibung}</span>
                  <span className="tw-tile-foot">
                    <span className="tw-visually-hidden">{`Die Nummer beginnt mit ${a.ziffer}.`}</span>
                    <span aria-hidden="true">wird vergeben: <span className="tw-mono">{`${a.ziffer}xxxxxxx`}</span></span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </section>
      )}
      {fehler.art ? <MessageStrip tone="negative">{fehler.art}</MessageStrip> : null}
      {art ? (
        <Card title={vorartikel ? 'Welches Verfahren?' : `${art.bezeichnung}: was genau?`} id="card-aa-vorlage">
          <div className="tw-form">
            <div className="tw-form-row" role="group" aria-label="Vorlage">
              {passende.map((v) => (
                <button key={v.kennung} type="button" className="tw-btn" data-vorlage={v.kennung} aria-pressed={form.vorlage === v.kennung} onClick={() => onVorlage(v.kennung)}>{v.bezeichnung}</button>
              ))}
            </div>
            <p className="tw-msg">
              Danach richtet sich, welche Angaben gefragt werden. {vorartikel ? 'Mit der Freigabe steht das Verfahren fest.' : 'Nach dem Anlegen steht beides fest, die Nummer hängt daran.'}
            </p>
          </div>
        </Card>
      ) : null}
      {fehler.vorlage ? <MessageStrip tone="negative">{fehler.vorlage}</MessageStrip> : null}
      {form.art === 'Standardzuschnitt' ? (
        <MessageStrip tone="information" title="Nur für wiederkehrende Maße.">Ein einmaliger Zuschnitt nach Kundenmaß ist kein Artikel, sondern eine Position auf dem Plattenartikel.</MessageStrip>
      ) : null}
      {form.art === '' ? <p className="tw-caption">Mit den Tasten 1 bis 9 wählen Sie direkt. Die erste Ziffer der Artikelnummer folgt aus der Artikelart.</p> : null}
    </>
  )
}
