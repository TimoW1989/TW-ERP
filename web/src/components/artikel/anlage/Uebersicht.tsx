import type { ReactNode } from 'react'
import { angaben, bildetBezeichnung, gewicht, hatWerkstoffschritt, knapp, type Angabe, type Schritt } from '../../../lib/artikelanlage'
import { anzeigeEinheit, feldregel, mengeText, zahlText, type Artikelart, type Dublette, type Nummernvorschau } from '../../../lib/material'
import { hrefFor } from '../../../lib/router'
import { Card } from '../../Card'
import { MessageStrip } from '../../MessageStrip'
import { StatusBadge } from '../../StatusBadge'
import { werkstoffVon, type Feldkontext } from '../Artikelfelder'

type Zeile = [name: string, wert: ReactNode] | null | false | undefined | ''

/** Zweispaltige Übersicht „Name – Wert“ in einer Karte. */
function Wertetabelle({ id, zeilen }: { id: string; zeilen: readonly Zeile[] }) {
  return (
    <table className="tw-table tw-wertetabelle" aria-labelledby={id}>
      <tbody>{zeilen.map((z) => (z ? <tr key={z[0]}><th scope="row">{z[0]}</th><td>{z[1]}</td></tr> : null))}</tbody>
    </table>
  )
}
const zeile = (a: Angabe): Zeile => [a.name, a.mono ? <span className="tw-mono">{a.wert}</span> : a.wert]

export interface Anlagestand {
  k: Feldkontext
  art: Artikelart | undefined
  nummer: Nummernvorschau | null
}
/** Bezeichnung, wie sie gesichert würde: eigene oder Vorschlag. */
export const bezeichnungVon = (k: Feldkontext): string => k.form.bezeichnung.trim() || (k.vorschau?.bezeichnungsvorschlag ?? '')

/** Neuware oder Rezyklat, sobald es feststeht: bei Kunststoff aus der Sorte, beim Zuschnitt aus der Platte. */
export function einordnungVon(k: Feldkontext): string | null {
  const steht = k.form.vorlage === 'mahlgut' || k.form.ausgangsartikel.trim() !== '' || (k.form.sorte.trim() !== '' && werkstoffVon(k)?.art === 'Kunststoff')
  return steht && feldregel(k.vorlage, 'rezyklat') !== 'Entfaellt' ? (k.vorschau?.rezyklat ?? null) : null
}

function werkstoffzeilen({ k }: Anlagestand): Zeile[] {
  const w = werkstoffVon(k)
  const platte = k.platten.find((x) => x.nummer === k.form.ausgangsartikel.trim())
  const sorte = platte ? [platte.sorte, platte.farbe] : [k.form.sorte.trim(), k.form.farbe.trim()]
  const einordnung = einordnungVon(k)
  return [
    w ? ['Werkstoff', `${w.nummer} · ${w.bezeichnung}`] : platte ? ['Werkstoff', `${platte.werkstoff ?? '–'}, von Platte ${platte.nummer}`] : null,
    sorte.some(Boolean) && ['Sorte / Farbe', sorte.map((x) => x || '–').join(' / ')],
    einordnung && ['Neuware / Rezyklat', <StatusBadge key="r" tone={einordnung === 'Neuware' ? 'positive' : 'warning'}>{einordnung}</StatusBadge>],
    k.vorschau && k.vorschau.dichteWirksam > 0 && ['Dichte', `${zahlText(k.vorschau.dichteWirksam)} g/cm³ (${k.form.dichteGcm3.trim() ? 'Artikel' : 'Werkstoff'})`],
    w?.zerspanungsgruppe && ['Zerspanungsgruppe', `${w.zerspanungsgruppe} · ${w.zerspanungsgruppeBezeichnung ?? ''}`],
  ]
}

const chargenzeile = (k: Feldkontext): Zeile => k.vorlage && k.vorschau && feldregel(k.vorlage, 'chargenpflichtig') !== 'Entfaellt' && ['Chargenpflicht', k.vorschau.chargenpflichtig ? 'ja' : 'nein']
function gewichtszeile(k: Feldkontext): Zeile {
  const g = gewicht(k.vorschau, k.form.lagereinheit, k.stamm)
  return g && ['Gewicht', `${g.label.replace(' (Lager)', '')} = ${mengeText(g.kg)} kg`]
}

/** Nummer, solange sie nicht vergeben ist: „3xxxxxxx“, für Screenreader „beginnt mit 3“. */
export function Nummernmuster({ ziffer }: { ziffer: number }) {
  return <span className="tw-mono"><span className="tw-visually-hidden">{`beginnt mit ${ziffer}`}</span><span aria-hidden="true">{`${ziffer}xxxxxxx`}</span></span>
}

/** Rechte Spalte aller Schritte: der Artikel, wie er mit den bisherigen Angaben entstünde. */
export function Vorschaukarte({ stand }: { stand: Anlagestand }) {
  const { k, art, nummer } = stand
  const naechste = nummer?.nummer === null ? 'Der Nummernkreis ist voll; der Administrator erweitert ihn in SNRO.'
    : nummer ? [`voraussichtlich ${nummer.nummer}`, knapp(nummer.frei, nummer.warnung)].filter(Boolean).join(', ') : 'vergibt das System beim Sichern'
  return (
    <Card title={k.artikel ? 'Vorartikel (Vorschau)' : 'Artikel (Vorschau)'} id="card-aa-vorschau">
      <Wertetabelle id="card-aa-vorschau" zeilen={[
        ['Nummer', k.artikel ? <span className="tw-mono">{k.artikel.nummer}</span>
          : art ? <><Nummernmuster ziffer={art.ziffer} /><span className="tw-calc-note">{naechste}</span></> : <span className="tw-muted">folgt aus der Artikelart</span>],
        ['Artikelart', art ? `${art.ziffer} · ${art.bezeichnung}${k.vorlage ? ` · ${k.vorlage.bezeichnung}` : ''}` : '–'],
        ['Bezeichnung', bezeichnungVon(k) || <span className="tw-muted">{bildetBezeichnung(k.vorlage) ? 'entsteht aus den Angaben' : 'fehlt noch'}</span>],
        ...werkstoffzeilen(stand),
        ...angaben(k.form, k.vorlage, k.stamm).map(zeile),
        gewichtszeile(k),
        chargenzeile(k),
      ]} />
    </Card>
  )
}

/** Schritt 4 und Ansicht nach dem Anlegen: alles in vier Gruppen, je Gruppe zurück zum Schritt. */
export function Zusammenfassung({ stand, nummer, onSchritt }: { stand: Anlagestand; nummer: string | null; onSchritt?: (s: Schritt) => void }) {
  const { k, art } = stand
  const { form, stamm } = k
  const einheit = (e: string) => (e ? anzeigeEinheit(stamm, e) : 'wie Lager')
  const aendern = (s: Schritt, was: string) => (onSchritt ? <button type="button" className="tw-link" onClick={() => onSchritt(s)}>Ändern<span className="tw-visually-hidden">{`: ${was}`}</span></button> : undefined)
  const merkmale = angaben(form, k.vorlage, stamm)
  const werkstoff = werkstoffzeilen(stand)
  return (
    <div className="tw-uebersicht">
      <Card title="Art und Bezeichnung" id="card-az-art" actions={aendern(0, 'Art und Vorlage')}>
        <Wertetabelle id="card-az-art" zeilen={[
          ['Artikelart', art ? `${art.ziffer} · ${art.bezeichnung}` : '–'],
          ['Vorlage', k.vorlage?.bezeichnung ?? '–'],
          ['Nummer', nummer ? <strong className="tw-mono">{nummer}</strong> : art ? <>wird beim Sichern vergeben, <Nummernmuster ziffer={art.ziffer} /></> : '–'],
          ['Bezeichnung', <strong key="b">{bezeichnungVon(k) || '–'}</strong>],
        ]} />
      </Card>
      <Card title="Werkstoff" id="card-az-werkstoff" actions={aendern(hatWerkstoffschritt(k.vorlage) ? 1 : 2, 'Werkstoff')}>
        <Wertetabelle id="card-az-werkstoff" zeilen={werkstoff.some(Boolean) ? werkstoff : [['Werkstoff', 'keiner']]} />
      </Card>
      <Card title="Angaben" id="card-az-angaben" actions={aendern(2, 'Angaben')}>
        <Wertetabelle id="card-az-angaben" zeilen={merkmale.length ? merkmale.map(zeile) : [['Angaben', 'keine']]} />
      </Card>
      <Card title="Einheiten und Kennzeichen" id="card-az-einheiten" actions={aendern(2, 'Einheiten')}>
        <Wertetabelle id="card-az-einheiten" zeilen={[
          ['Basis / Lager', `${anzeigeEinheit(stamm, form.basiseinheit)} / ${form.art === 'Dienstleistung' ? 'nie im Lager' : anzeigeEinheit(stamm, form.lagereinheit)}`],
          feldregel(k.vorlage, 'einkaufseinheit') !== 'Entfaellt' && ['Einkauf', einheit(form.einkaufseinheit)],
          ['Verkauf', form.art === 'Dienstleistung' && !form.verkaufseinheit ? 'wie Basis' : einheit(form.verkaufseinheit)],
          gewichtszeile(k),
          chargenzeile(k),
        ]} />
      </Card>
    </div>
  )
}

/** Mögliche Dublette: Hinweis mit Link in einem neuen Fenster, die Eingaben bleiben. */
export function Dublettenhinweis({ dubletten }: { dubletten: readonly Dublette[] }) {
  if (dubletten.length === 0) return null
  return (
    <MessageStrip tone="warning" title={dubletten.length === 1 ? 'Den Artikel gibt es vielleicht schon.' : 'Diese Artikel gibt es vielleicht schon.'}>
      Anlegen geht trotzdem.
      <ul className="tw-punkte">
        {dubletten.map((d) => (
          <li key={d.nummer}>
            <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: d.nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">{d.nummer}<span className="tw-visually-hidden"> (neues Fenster)</span></a>
            {` ${d.bezeichnung} (${[d.grund, d.gesperrt ? 'gesperrt' : '', d.status === 'Vorartikel' ? 'Vorartikel' : ''].filter(Boolean).join(', ')})`}
          </li>
        ))}
      </ul>
    </MessageStrip>
  )
}
