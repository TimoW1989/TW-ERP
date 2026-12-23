import { useEffect, useState, type KeyboardEvent } from 'react'
import { einordnungText } from '../../../lib/einordnung'
import { feldregel, getWerkstoffvorschlaege, werkstoffeZu, zahlText, type Werkstoff, type Werkstoffvorschlag } from '../../../lib/material'
import { hrefFor } from '../../../lib/router'
import { sucher } from '../../../lib/suche'
import { Card } from '../../Card'
import { Field } from '../../Field'
import { MessageStrip } from '../../MessageStrip'
import { Artikelfeld, werkstoffVon, type Feldkontext } from '../Artikelfelder'

/** Werkstoffe zur Suche: nicht gesperrte, bei Pressplatte, Granulat … nur Kunststoffe. */
export function waehlbareWerkstoffe(liste: readonly Werkstoff[], suche: string, nurKunststoff: boolean): Werkstoff[] {
  const trifft = sucher(suche)
  return liste.filter((w) => !w.gesperrt && (!nurKunststoff || w.art === 'Kunststoff') && trifft(w.nummer, w.bezeichnung, w.kurzname, w.werkstoffnummer, w.art, w.norm))
}

const ersterInListe = (von: HTMLElement) => von.closest('.tw-card')?.querySelector<HTMLElement>('[data-werkstoff]')

/**
 * Schritt 2: Werkstoff aus dem Stamm, dann Sorte und Farbe, dazu was der Werkstoff mitbringt. Nach der Wahl schrumpft die Liste auf
 * die gewählte Zeile, damit Sorte und Farbe gleich darunter stehen.
 */
export function Werkstoffwahl({ k, darfAnlegen, onWerkstoff }: { k: Feldkontext; darfAnlegen: boolean; onWerkstoff: (nummer: string) => void }) {
  const [suche, setSuche] = useState('')
  const gewaehlt = werkstoffVon(k)
  const pflicht = feldregel(k.vorlage, 'werkstoff') === 'Pflicht'
  const nurKunststoff = k.vorlage?.nurKunststoff ?? false
  const treffer = waehlbareWerkstoffe(k.werkstoffe, suche, nurKunststoff)
  const zeilen = gewaehlt ? [gewaehlt] : treffer

  const waehle = (w: Werkstoff) => { setSuche(''); onWerkstoff(w.nummer) }
  /** Enter nimmt den genauen oder einzigen Treffer, Pfeil ab geht in die Liste. */
  const inSuche = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      ersterInListe(e.currentTarget)?.focus()
    } else if (e.key === 'Enter' && !e.ctrlKey && suche.trim()) {
      e.preventDefault()
      const genau = werkstoffeZu(treffer, suche)
      const w = genau.length === 1 ? genau[0] : treffer.length === 1 ? treffer[0] : undefined
      if (w) waehle(w)
      else ersterInListe(e.currentTarget)?.focus()
    }
  }
  const inListe = (e: KeyboardEvent<HTMLElement>) => {
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    e.preventDefault()
    const alle = [...e.currentTarget.querySelectorAll<HTMLElement>('[data-werkstoff]')]
    const i = alle.indexOf(document.activeElement as HTMLElement) + (e.key === 'ArrowDown' ? 1 : -1)
    if (i < 0) document.getElementById('aa-werkstoffsuche')?.focus()
    else alle[i]?.focus()
  }
  const hatFeld = (feld: string) => feldregel(k.vorlage, feld) !== 'Entfaellt'
  const mitSorte = hatFeld('sorte') && gewaehlt !== undefined && (gewaehlt.art === 'Kunststoff' || gewaehlt.sorten.length > 0)
  // Pulverlack und Masterbatch haben oft nur eine Farbe, keinen Werkstoff.
  const nurFarbe = !mitSorte && hatFeld('farbe') && !pflicht
  const einordnung = hatFeld('rezyklat') && (gewaehlt?.art === 'Kunststoff' || k.form.vorlage === 'mahlgut') ? (k.vorschau?.rezyklat ?? null) : null
  const folgtAus = k.form.vorlage === 'mahlgut' ? 'Mahlgut ist immer 100 % Regenerat' : k.form.sorte.trim() ? 'Folgt aus der Sorte' : 'Folgt aus der Sorte, noch keine gewählt'

  // Vorartikel: Text der Zeichnung mit passenden Werkstoffen, solange noch keiner zugeordnet ist.
  const laut = k.artikel?.werkstoffText ?? null
  const [vorschlaege, setVorschlaege] = useState<Werkstoffvorschlag[]>([])
  useEffect(() => {
    if (!laut) return
    const ctrl = new AbortController()
    getWerkstoffvorschlaege(laut, ctrl.signal).then(setVorschlaege, () => undefined)
    return () => ctrl.abort()
  }, [laut])

  return (
    <>
      {laut ? (
        <MessageStrip tone="information" title={`Auf der Zeichnung steht „${laut}“.`} actions={gewaehlt ? undefined : vorschlaege.map((v) => (
          <button key={v.nummer} type="button" className="tw-btn" onClick={() => onWerkstoff(v.nummer)}>{`${v.nummer} ${v.bezeichnung} wählen`}</button>
        ))}>{gewaehlt ? 'Der Text bleibt am Artikel stehen.' : vorschlaege.length ? 'Passend aus dem Stamm:' : 'Im Stamm passt nichts dazu; unten suchen oder den Werkstoff anlegen lassen.'}</MessageStrip>
      ) : null}
      {pflicht ? null : (
        <MessageStrip tone="information" title="Freiwillig.">{`${k.vorlage?.bezeichnung ?? 'Dieser Artikel'} kommt auch ohne Werkstoff aus, dann einfach „Weiter“.`}</MessageStrip>
      )}
      <Card title={pflicht ? 'Werkstoff' : 'Werkstoff (freiwillig)'} id="card-aa-werkstoff" actions={gewaehlt ? (
        <button type="button" id="aa-werkstoff-aendern" className="tw-btn" onClick={() => onWerkstoff('')}>Anderen Werkstoff wählen</button>
      ) : (
        <div className="tw-control tw-control-search">
          <input id="aa-werkstoffsuche" className="tw-input" type="search" autoComplete="off" aria-label="Werkstoff suchen" aria-invalid={k.fehler.werkstoff ? true : undefined} aria-describedby={k.fehler.werkstoff ? 'aa-werkstoff-fehler' : undefined}
            placeholder="z. B. C45, PE 1000, 1.4301" value={suche} onChange={(e) => setSuche(e.target.value)} onKeyDown={inSuche} />
        </div>
      )}>
        <div className="tw-tabelle-region">
          <table className="tw-table" aria-labelledby="card-aa-werkstoff" onKeyDown={inListe}>
            <thead>
              <tr>
                <th scope="col">Nummer</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Üblicher Name</th>
                <th scope="col">Art</th>
                <th scope="col" className="tw-end">Dichte g/cm³</th>
              </tr>
            </thead>
            <tbody>
              {zeilen.map((w) => (
                <tr key={w.id} className={gewaehlt ? 'tw-row-selected' : 'tw-row-link'} onClick={gewaehlt ? undefined : () => waehle(w)}>
                  <td className="tw-mono">
                    {gewaehlt ? w.nummer : (
                      <button type="button" className="tw-link" data-werkstoff={w.nummer} aria-label={`Werkstoff ${w.nummer} ${w.bezeichnung} wählen`} onClick={(e) => { e.stopPropagation(); waehle(w) }}>{w.nummer}</button>
                    )}
                  </td>
                  <td>{w.bezeichnung}</td>
                  <td>{w.kurzname ?? '–'}</td>
                  <td>{w.art}</td>
                  <td className="tw-end">{zahlText(w.dichteGcm3)}</td>
                </tr>
              ))}
              {zeilen.length === 0 ? (
                <tr>
                  <td colSpan={5} className="tw-muted">
                    {k.werkstoffe.length === 0 ? 'Noch keine Werkstoffe im Stamm.'
                      : nurKunststoff && waehlbareWerkstoffe(k.werkstoffe, suche, false).length > 0 ? `${k.vorlage?.bezeichnung ?? 'Diese Vorlage'} gibt es nur aus Kunststoff.` : 'Kein Werkstoff passt zur Suche.'}{' '}
                    {suche ? <button type="button" className="tw-link" onClick={() => setSuche('')}>Suche leeren</button> : null}
                  </td>
                </tr>
              ) : null}
            </tbody>
          </table>
        </div>
        {gewaehlt ? null : (
          <p className="tw-caption tw-card-note">
            {`${treffer.length} ${treffer.length === 1 ? 'Werkstoff' : 'Werkstoffe'}${nurKunststoff ? ', nur Kunststoffe' : ''}. Fehlt einer? `}
            {darfAnlegen ? <a className="tw-link" href={hrefFor({ page: 'werkstoff-anlegen' })} target="_blank" rel="noreferrer">Werkstoff in neuem Fenster anlegen</a> : 'Anlegen dürfen ihn Kalkulation und Arbeitsvorbereitung.'}
          </p>
        )}
      </Card>
      {k.fehler.werkstoff ? <div id="aa-werkstoff-fehler"><MessageStrip tone="negative">{k.fehler.werkstoff}</MessageStrip></div> : null}

      {mitSorte || nurFarbe ? (
        <Card title={mitSorte ? 'Sorte und Farbe' : 'Farbe'} id="card-aa-sorte">
          <div className="tw-form-grid">
            {mitSorte ? <Artikelfeld name="sorte" k={k} /> : null}
            <Artikelfeld name="farbe" k={k} />
          </div>
          {mitSorte && gewaehlt?.art === 'Kunststoff' ? <p className="tw-caption tw-card-note">REIN heißt Neuware ohne Regeneratanteil. Jede andere Sorte ist Regenerat, außer der Sortenstamm kennzeichnet sie als Neuware.</p> : null}
        </Card>
      ) : null}
      {k.fehler.rezyklat ? <MessageStrip tone="negative">{k.fehler.rezyklat}</MessageStrip> : null}

      {gewaehlt ? (
        <Card title="Aus dem Werkstoff übernommen" id="card-aa-uebernommen">
          <div className="tw-form-grid">
            <Uebernommen id="aa-dichte" label="Dichte" unit="g/cm³" wert={zahlText(gewaehlt.dichteGcm3)} hint="Mit den Maßen ergibt sie das Gewicht" />
            <Uebernommen id="aa-zerspanung" label="Zerspanungsgruppe" wert={gewaehlt.zerspanungsgruppe ? `${gewaehlt.zerspanungsgruppe} · ${gewaehlt.zerspanungsgruppeBezeichnung ?? ''}` : 'keine'} hint="Vorschlag für die Detailkalkulation" />
            {hatFeld('chargenpflichtig') ? (
              <Uebernommen id="aa-charge" label="Chargenpflicht" wert={k.vorschau ? (k.vorschau.chargenpflichtig ? 'Ja' : 'Nein') : '…'} hint={k.form.chargenpflicht ? 'Von Hand gesetzt' : 'Vorschlag, im nächsten Schritt änderbar'} />
            ) : null}
            {einordnung ? (
              <Uebernommen id="aa-rezyklat" label="Neuware / Regenerat" wert={k.form.sorte.trim() || k.form.vorlage === 'mahlgut' || feldregel(k.vorlage, 'sorte') !== 'Pflicht' ? einordnungText(einordnung) : '–'} hint={folgtAus} />
            ) : null}
          </div>
        </Card>
      ) : null}
      {einordnung && einordnung !== 'Neuware' ? (
        <MessageStrip tone="warning" title={`${einordnungText(einordnung)}.`}>Für Kunden mit der Vorgabe „kein Regenerat“ ist dieser Artikel gesperrt.</MessageStrip>
      ) : null}
    </>
  )
}

/** Übernommener Wert als schreibgeschütztes Feld. */
function Uebernommen({ id, label, wert, unit, hint }: { id: string; label: string; wert: string; unit?: string; hint: string }) {
  return (
    <Field id={id} label={label} unit={unit} hint={hint}>
      <input id={id} className="tw-input" readOnly tabIndex={-1} value={wert} aria-describedby={`${id}-msg`} />
    </Field>
  )
}
