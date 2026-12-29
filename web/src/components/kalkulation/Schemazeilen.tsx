import { useState } from 'react'
import type { Festbetragsbezug, Schemarolle, Zeilentyp } from '../../lib/api'
import {
  BEZUG_TEXT,
  fasseKostenartenZusammen,
  feldSchluessel,
  istGeteilt,
  KOSTENART_TEXT,
  kostenartenZurWahl,
  mitBasis,
  mitSatz,
  neueZeile,
  ROLLE_TEXT,
  ROLLEN,
  setzeTyp,
  teileKostenarten,
  verschiebe,
  ZEILENTYP_TEXT,
  ZEILENTYPEN,
  zeilenfehler,
  zeilenmerkmale,
  type SchemaZeileFormular,
} from '../../lib/schema'
import { Anzeigeknopf } from '../Anzeigeknopf'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'

const mitWert = (typ: Zeilentyp) => mitSatz(typ) || typ === 'Festbetrag'

/**
 * Zeilen eines Kalkulationsschemas: Nummer, Bezeichnung, Art, Basis und Satz in der Zeile; Kostenarten, Rolle und Optionen klappen
 * darunter auf und stehen zugeklappt als Text da. Kennt weder Seite noch Server.
 */
export function Schemazeilen({ zeilen, aendern, fehler, bearbeitbar, satzSichtbar }: {
  zeilen: SchemaZeileFormular[]
  aendern: (f: (zeilen: SchemaZeileFormular[]) => SchemaZeileFormular[]) => void
  /** Meldungen je Feld („zeilen[2].basis“), allgemeine unter „zeilen“. */
  fehler: Readonly<Record<string, string>>
  bearbeitbar: boolean
  satzSichtbar: boolean
}) {
  const [offen, setOffen] = useState<ReadonlySet<number>>(new Set())
  /** Schalter ohne geteilte Zeile: die Wahl des Benutzers; sonst folgt er dem Schema. */
  const [teilen, setTeilen] = useState(false)
  const benutzt = istGeteilt(zeilen)
  const geteilt = teilen || benutzt
  const zusammen = benutzt ? fasseKostenartenZusammen(zeilen) : zeilen
  const klappe = (key: number) => setOffen((o) => { const n = new Set(o); if (!n.delete(key)) n.add(key); return n })
  const aendere = (key: number, f: (z: SchemaZeileFormular) => SchemaZeileFormular) => aendern((zs) => zs.map((z) => (z.key === key ? f(z) : z)))
  const spalten = 6 + (satzSichtbar ? 1 : 0) + (bearbeitbar ? 1 : 0)

  return (
    <Card title="Zeilen" id="card-ks-zeilen">
      {fehler.zeilen ? <MessageStrip tone="negative" title="Schema unvollständig.">{fehler.zeilen}</MessageStrip> : null}
      <p className="tw-caption tw-caption-inset">Gerechnet wird von oben nach unten; Basis sind frühere Zeilen. Jede Kostenart steht in genau einer Zeile. ▸ zeigt Kostenarten, Rolle und Optionen.</p>
      {bearbeitbar ? (
        <div className="tw-ks-teilen">
          <label className="tw-check">
            <input type="checkbox" checked={geteilt} disabled={zusammen === null} aria-describedby="ks-teilen-hinweis"
              onChange={(e) => {
                const an = e.target.checked
                setTeilen(an)
                aendern((zs) => (an ? teileKostenarten(zs) : (fasseKostenartenZusammen(zs) ?? zs)))
              }} />
            Rüsten/Laufen teilen
          </label>
          <span id="ks-teilen-hinweis" className="tw-caption">
            {zusammen === null
              ? 'Teile stehen in verschiedenen Zeilen; zum Zusammenfassen Maschine, Lohn und Energie wieder in eine Zeile legen.'
              : 'in Maschine, Lohn und Energie, z. B. für Gemeinkosten auf den Lohn; das Ergebnis bleibt gleich'}
          </span>
        </div>
      ) : null}
      <div className="tw-tabelle-region">
        <fieldset className={bearbeitbar ? 'tw-fieldset-plain' : 'tw-fieldset-plain tw-nur-lesen'} disabled={!bearbeitbar}>
          <table className="tw-table tw-table-form tw-ks-tabelle" aria-labelledby="card-ks-zeilen">
            <colgroup>
              <col className="tw-ks-klapp" />
              <col className="tw-ks-nr" />
              <col />
              <col className="tw-ks-art" />
              <col className="tw-ks-basis" />
              {satzSichtbar ? <col className="tw-ks-satz" /> : null}
              <col className="tw-ks-merkmale" />
              {bearbeitbar ? <col className="tw-ks-aktion" /> : null}
            </colgroup>
            <thead>
              <tr>
                <th scope="col"><span className="tw-visually-hidden">Einzelheiten</span></th>
                <th scope="col">Zeile</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Art</th>
                <th scope="col">Kostenarten / Basis</th>
                {satzSichtbar ? <th scope="col" className="tw-end tw-th-eingabe">Satz</th> : null}
                <th scope="col">Rolle, Optionen</th>
                {bearbeitbar ? <th scope="col"><span className="tw-visually-hidden">Verschieben, entfernen</span></th> : null}
              </tr>
            </thead>
            <tbody>
              {zeilen.map((z, i) => (
                <Schemazeile
                  key={z.key}
                  {...{ z, bearbeitbar, satzSichtbar, geteilt, spalten, fehler }}
                  index={i}
                  letzte={i === zeilen.length - 1}
                  offen={offen.has(z.key)}
                  aendere={(f) => aendere(z.key, f)}
                  onKlappe={() => klappe(z.key)}
                  onVerschieben={(richtung) => aendern((zs) => verschiebe(zs, i, richtung))}
                  onEntfernen={() => aendern((zs) => zs.filter((y) => y.key !== z.key))}
                />
              ))}
            </tbody>
          </table>
        </fieldset>
      </div>
      {bearbeitbar ? (
        <p className="tw-card-note">
          <button type="button" className="tw-btn" onClick={() => aendern((zs) => [...zs, neueZeile(zs)])}>Zeile hinzufügen</button>
        </p>
      ) : null}
    </Card>
  )
}

function Schemazeile({ z, index: i, letzte, offen: aufgeklappt, bearbeitbar, satzSichtbar, geteilt, spalten, fehler, aendere, onKlappe, onVerschieben, onEntfernen }: {
  z: SchemaZeileFormular
  index: number
  letzte: boolean
  offen: boolean
  bearbeitbar: boolean
  satzSichtbar: boolean
  geteilt: boolean
  spalten: number
  fehler: Readonly<Record<string, string>>
  aendere: (f: (z: SchemaZeileFormular) => SchemaZeileFormular) => void
  onKlappe: () => void
  onVerschieben: (richtung: -1 | 1) => void
  onEntfernen: () => void
}) {
  const n = z.nummer || String(i + 1)
  const f = (feld: string) => (fehler[feldSchluessel(i, feld)] ? true : undefined)
  const meldungen = zeilenfehler(fehler, i)
  const wert = z.typ === 'Festbetrag' ? { name: 'Betrag €', feld: 'betragEuro', einheit: '€' } : { name: 'Satz %', feld: 'satzProzent', einheit: '%' }
  // Ein Fehler in einem zugeklappten Feld klappt die Zeile auf.
  const offen = aufgeklappt || f('kostenarten') === true || f('rolle') === true || f('bezug') === true
  return (
    <>
      <tr data-zeile={z.nummer} className={offen ? 'tw-row-main' : undefined}>
        <td>
          <Anzeigeknopf nurLesen={!bearbeitbar} className="tw-klappknopf" label={`Einzelheiten Zeile ${n}`} offen={offen} onKlick={onKlappe}>
            <span aria-hidden="true">{offen ? '▾' : '▸'}</span>
          </Anzeigeknopf>
        </td>
        <td>
          <input className="tw-input-cell tw-mono" aria-label={`Nummer Zeile ${i + 1}`} value={z.nummer} maxLength={10} aria-invalid={f('nummer')} onChange={(e) => { const t = e.target.value; aendere((x) => ({ ...x, nummer: t })) }} />
        </td>
        <td className="tw-cell-wrap">
          <input className="tw-input-cell" aria-label={`Bezeichnung Zeile ${n}`} title={z.bezeichnung || undefined} value={z.bezeichnung} maxLength={100} aria-invalid={f('bezeichnung')} onChange={(e) => { const t = e.target.value; aendere((x) => ({ ...x, bezeichnung: t })) }} />
          {meldungen.length > 0 ? <span className="tw-caption tw-cell-msg" role="note">{meldungen.join(' ')}</span> : null}
        </td>
        <td>
          <Auswahlliste zelle aria-label={`Art Zeile ${n}`} value={z.typ} onChange={(e) => { const wert = e.target.value; aendere((x) => setzeTyp(x, wert as Zeilentyp)) }} eintraege={ZEILENTYPEN.map((t) => ({ wert: t, text: ZEILENTYP_TEXT[t] }))} />
        </td>
        <td className="tw-cell-wrap">
          {mitBasis(z.typ) ? (
            <input className="tw-input-cell" aria-label={`Basis Zeile ${n}`} title={z.basis || undefined} placeholder="z. B. 10, 20" value={z.basis} aria-invalid={f('basis')} onChange={(e) => { const t = e.target.value; aendere((x) => ({ ...x, basis: t })) }} />
          ) : (
            <span className="tw-caption">
              {z.typ === 'Kostenart' ? (z.kostenarten.map((x) => KOSTENART_TEXT[x]).join(', ') || 'keine gewählt') : z.typ === 'Festbetrag' ? BEZUG_TEXT[z.bezug] : 'separat ausgewiesene Einmalkosten'}
            </span>
          )}
        </td>
        {satzSichtbar ? (
          <td>
            {mitWert(z.typ) ? (
              <input className="tw-input-cell tw-input-end" inputMode="decimal" aria-label={`${wert.name} Zeile ${n}`} title={wert.name} value={z.satz} aria-invalid={f(wert.feld)} onChange={(e) => { const t = e.target.value; aendere((x) => ({ ...x, satz: t })) }} />
            ) : null}
          </td>
        ) : null}
        <td className="tw-cell-wrap tw-caption">
          {satzSichtbar && z.typ === 'Festbetrag' ? 'Betrag in € · ' : ''}{zeilenmerkmale(z).join(' · ') || '–'}
        </td>
        {bearbeitbar ? (
          <td className="tw-nowrap">
            <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} nach oben`} disabled={i === 0} onClick={() => onVerschieben(-1)}>↑</button>
            <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} nach unten`} disabled={letzte} onClick={() => onVerschieben(1)}>↓</button>
            <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${n} entfernen`} onClick={onEntfernen}>×</button>
          </td>
        ) : null}
      </tr>
      {offen ? (
        <tr className="tw-row-sub">
          <td />
          <td colSpan={spalten - 1} className="tw-cell-wrap">
            <div className="tw-ks-details">
              {z.typ === 'Kostenart' ? (
                <fieldset className="tw-checks tw-checks-compact" aria-label={`Kostenarten Zeile ${n}`} aria-invalid={f('kostenarten')}>
                  {/* Auch ohne Schalter bleibt sichtbar, was die Zeile enthält. */}
                  {[...new Set([...kostenartenZurWahl(geteilt), ...z.kostenarten])].map((k) => (
                    <label key={k} className="tw-check tw-caption">
                      <input type="checkbox" checked={z.kostenarten.includes(k)} onChange={(e) => { const an = e.target.checked; aendere((x) => ({ ...x, kostenarten: an ? [...x.kostenarten, k] : x.kostenarten.filter((y) => y !== k) })) }} />
                      {KOSTENART_TEXT[k]}
                    </label>
                  ))}
                </fieldset>
              ) : null}
              {z.typ === 'Festbetrag' ? (
                <span className="tw-subfield">
                  Bezug
                  <Auswahlliste zelle aria-label={`Bezug Festbetrag Zeile ${n}`} value={z.bezug} onChange={(e) => { const wert = e.target.value; aendere((x) => ({ ...x, bezug: wert as Festbetragsbezug })) }} eintraege={(Object.keys(BEZUG_TEXT) as Festbetragsbezug[]).map((b) => ({ wert: b, text: BEZUG_TEXT[b] }))} />
                </span>
              ) : null}
              <span className="tw-subfield">
                Rolle
                <Auswahlliste zelle aria-label={`Rolle Zeile ${n}`} value={z.rolle} aria-invalid={f('rolle')} onChange={(e) => { const wert = e.target.value; aendere((x) => ({ ...x, rolle: wert as Schemarolle })) }} eintraege={ROLLEN.map((r) => ({ wert: r, text: ROLLE_TEXT[r] }))} />
              </span>
              {z.typ === 'Summe' ? (
                <label className="tw-check tw-caption"><input type="checkbox" checked={z.zwischensumme} onChange={(e) => { const an = e.target.checked; aendere((x) => ({ ...x, zwischensumme: an })) }} />Zwischensumme</label>
              ) : null}
              {mitWert(z.typ) ? (
                <label className="tw-check tw-caption"><input type="checkbox" checked={z.uebersteuerbar} onChange={(e) => { const an = e.target.checked; aendere((x) => ({ ...x, uebersteuerbar: an })) }} />in Kalkulation übersteuerbar</label>
              ) : null}
            </div>
          </td>
        </tr>
      ) : null}
    </>
  )
}
