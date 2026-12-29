import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { sucheArtikelMitVorartikeln } from '../../lib/auswahlsuche'
import { useDarf } from '../../lib/berechtigungen'
import { formatDate } from '../../lib/datum'
import { parseNumber, zahlmeldung } from '../../lib/format'
import { adresszeile, entferneVorgabe, sichereTeil, type Partner, type Partnerstamm, type Vorgabe } from '../../lib/partner'
import { hrefFor } from '../../lib/router'
import { frageText } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Kundenpruefung } from './Kundenpruefung'
import { Teildialog } from './Teildialog'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]

/**
 * Kundenvorgaben mit Geltung und Herkunft. Der häufigste Fall, „kein Rezyklat“ für den ganzen Kunden, ist ein Klick. Was noch kein Modul
 * prüft, steht ausdrücklich dabei.
 */
export function Vorgabenkarte({ partner: p, stamm, nurLesen, onPartner, onFehler }: {
  partner: Partner
  stamm: Partnerstamm | null
  nurLesen: boolean
  onPartner: (p: Partner, meldung: string) => void
  onFehler: (text: string) => void
}) {
  const darf = useDarf()
  const [offen, setOffen] = useState<Vorgabe | 'neu' | null>(null)
  const pflegen = !nurLesen && darf('partner.vorgabe.aendern')
  const amKunden = p.vorgaben.some((v) => v.art === 'Rezyklat' && v.geltung === 'Kunde')
  const sperreRezyklat = async () => {
    try { onPartner(await sichereTeil(p, 'vorgaben', null, { art: 'Rezyklat', wert: 'Gesperrt' }), 'Regenerat gesperrt. Das gilt ab sofort in der Regeneratprüfung.') } catch (e) { onFehler(fehlertext(e)) }
  }
  const entferne = async (v: Vorgabe) => {
    const grund = await frageText({ titel: `Vorgabe „${v.artText}: ${v.wertText}“ entfernen?`, text: v.automatisch ? 'Sie wirkt dann ab sofort nicht mehr.' : undefined, aktion: 'Entfernen', feld: 'Grund' })
    if (grund === null) return
    try { onPartner(await entferneVorgabe(p, v, grund), 'Vorgabe entfernt.') } catch (e) { onFehler(e instanceof ApiError && e.status === 409 ? `${e.message}` : fehlertext(e)) }
  }
  return (
    <Card title="Kundenvorgaben" id="card-bp-vorgaben" actions={pflegen ? (
      <span className="tw-nowrap">
        {amKunden ? null : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void sperreRezyklat()}>Regenerat sperren</button>}
        <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen('neu')}>Vorgabe hinzufügen</button>
      </span>
    ) : undefined}>
      {p.vorgaben.length === 0 ? <p className="tw-muted">Keine Vorgaben hinterlegt.</p> : (
        <ul className="tw-list-plain" aria-label="Kundenvorgaben">
          {p.vorgaben.map((v) => (
            <li key={v.id} className="tw-bp-vorgabe">
              <div>
                <strong>{`${v.artText}: ${v.wertText}`}</strong>{' '}
                {v.automatisch ? <StatusBadge tone="positive">wird geprüft</StatusBadge> : <StatusBadge tone="neutral">wirkt noch nicht automatisch</StatusBadge>}
                {v.zusatz ? <div>{v.zusatz}</div> : null}
                <div className="tw-caption">{[v.herkunft, `ab ${formatDate(v.gueltigAb)}`, v.quelle].filter(Boolean).join(' · ')}</div>
                {v.vorschlag && v.artikel ? <div className="tw-caption">{v.vorschlag} <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: v.artikel })}>Artikel öffnen</a></div> : null}
              </div>
              {pflegen ? (
                <div className="tw-nowrap">
                  <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${v.artText} ${v.herkunft} ändern`} onClick={() => setOffen(v)}>Ändern</button>
                  <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${v.artText} ${v.herkunft} entfernen`} onClick={() => void entferne(v)}>Entfernen</button>
                </div>
              ) : null}
            </li>
          ))}
        </ul>
      )}
      {darf('material.rezyklat.pruefen') && darf('material.charge.sehen') ? <div className="tw-card-note"><Kundenpruefung key={JSON.stringify(p.vorgaben)} kunde={p.nummer} adressen={p.adressen} /></div> : null}
      {offen ? <Vorgabedialog partner={p} vorgabe={offen === 'neu' ? null : offen} stamm={stamm} onAbbruch={() => setOffen(null)} onFertig={(neu) => { setOffen(null); onPartner(neu, 'Vorgabe gesichert.') }} /> : null}
    </Card>
  )
}

function Vorgabedialog({ partner: p, vorgabe: v, stamm, onFertig, onAbbruch }: { partner: Partner; vorgabe: Vorgabe | null; stamm: Partnerstamm | null; onFertig: (p: Partner) => void; onAbbruch: () => void }) {
  const [f, setF] = useState({
    art: v?.art ?? 'Rezyklat', wert: v ? v.wert.replace('.', ',') : 'Gesperrt', zusatz: v?.zusatz ?? '', geltung: v?.geltung ?? 'Kunde', lieferadresse: v?.lieferadresse ? String(v.lieferadresse) : '', artikel: v?.artikel ?? '',
    gueltigAb: v?.gueltigAb ?? '', quelle: v?.quelle ?? '',
  })
  const setze = (feld: keyof typeof f) => (e: { target: { value: string } }) => { const wert = e.target.value; setF((x) => ({ ...x, [feld]: wert })) }
  const d = stamm?.vorgaben.find((x) => x.wert === f.art)
  const adressen = p.adressen.filter((a) => (a.art === 'Liefer' || a.art === 'Haupt') && !a.nichtMehrVerwenden)
  const gewaehlt = f.wert.split(',').filter(Boolean)
  const schalte = (wert: string) => setF((x) => ({ ...x, wert: (gewaehlt.includes(wert) ? gewaehlt.filter((w) => w !== wert) : [...gewaehlt, wert]).join(',') }))
  return (
    <Teildialog id="bp-vorgabe" titel={v ? `${v.artText} ändern` : 'Vorgabe hinzufügen'} text={v ? `Gilt ${v.herkunft}.` : undefined} onAbbruch={onAbbruch} onFertig={onFertig}
      onSichern={() => {
        const falsch = d?.eingabe === 'Prozent' && f.wert.trim() && Number.isNaN(parseNumber(f.wert)) ? zahlmeldung(f.wert, 'Eine Zahl von 0 bis 100.') : null
        return falsch ? Promise.reject(new ApiError(400, falsch, { wert: falsch })) : sichereTeil(p, 'vorgaben', v?.id ?? null, {
        art: f.art, wert: f.wert, zusatz: f.zusatz, quelle: f.quelle, gueltigAb: f.gueltigAb || null, version: v?.version ?? 0,
        lieferadresse: f.geltung === 'Lieferadresse' && f.lieferadresse ? Number(f.lieferadresse) : null, artikel: f.geltung === 'Artikel' ? f.artikel : null,
        })
      }}>
      {(fehler) => (
        <>
          <div className="tw-form-grid">
            {v ? null : (
              <Field id="vg-art" label="Vorgabe" required error={fehler.art}>
                <Auswahlliste id="vg-art" value={f.art} onChange={(e) => { const wert = e.target.value; setF((x) => ({ ...x, art: wert, wert: stamm?.vorgaben.find((y) => y.wert === wert)?.werte[0]?.wert ?? '' })) }} eintraege={stamm?.vorgaben ?? []} {...fieldAria('vg-art', fehler.art)} />
              </Field>
            )}
            {d?.eingabe === 'Prozent' ? (
              <Field id="vg-wert" label={d.text} unit="%" number required error={fehler.wert}>
                <input id="vg-wert" className="tw-input tw-input-end" inputMode="decimal" value={f.wert} autoComplete="off" onChange={setze('wert')} {...fieldAria('vg-wert', fehler.wert)} />
              </Field>
            ) : d?.eingabe === 'Mehrfach' ? (
              <fieldset className="tw-fieldset">
                <legend className="tw-label">{d.text}</legend>
                <div className="tw-checks">{d.werte.map((w) => <label key={w.wert} className="tw-check"><input type="checkbox" checked={gewaehlt.includes(w.wert)} onChange={() => schalte(w.wert)} />{w.text}</label>)}</div>
                {fehler.wert ? <p className="tw-msg tw-msg-error" role="alert">{fehler.wert}</p> : null}
              </fieldset>
            ) : (
              <Field id="vg-wert" label="Wert" required error={fehler.wert}>
                <Auswahlliste id="vg-wert" value={f.wert} onChange={setze('wert')} eintraege={d?.werte ?? []} {...fieldAria('vg-wert', fehler.wert)} />
              </Field>
            )}
            {v ? null : (
              <Field id="vg-geltung" label="Gilt für" required hint="Artikel geht vor Lieferadresse, diese vor dem ganzen Kunden">
                <Auswahlliste id="vg-geltung" value={f.geltung} onChange={setze('geltung')} eintraege={[{ wert: 'Kunde', text: 'den ganzen Kunden' }, { wert: 'Lieferadresse', text: 'eine Lieferadresse', gesperrt: adressen.length === 0 }, { wert: 'Artikel', text: 'einen Artikel' }]} {...fieldAria('vg-geltung', null, 'hint')} />
              </Field>
            )}
            {!v && f.geltung === 'Lieferadresse' ? (
              <Field id="vg-lieferadresse" label="Lieferadresse" required error={fehler.lieferadresse}>
                <Auswahlliste id="vg-lieferadresse" value={f.lieferadresse} onChange={setze('lieferadresse')} eintraege={adressen.map((a) => ({ wert: String(a.nummer), text: `${a.nummer} · ${a.bezeichnung ?? adresszeile(a)}` }))} {...fieldAria('vg-lieferadresse', fehler.lieferadresse)} />
              </Field>
            ) : null}
            {!v && f.geltung === 'Artikel' ? (
              <Field id="vg-artikel" label="Artikel" required error={fehler.artikel}>
                <Auswahlliste id="vg-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={f.artikel} maxLength={40} keineTreffer="Kein Artikel gefunden." onChange={setze('artikel')} {...fieldAria('vg-artikel', fehler.artikel)} />
              </Field>
            ) : null}
            <Field id="vg-gueltigAb" label="Gültig ab" error={fehler.gueltigAb} hint={v ? undefined : 'Leer = heute'}>
              <input id="vg-gueltigAb" className="tw-input" type="date" value={f.gueltigAb} onChange={setze('gueltigAb')} {...fieldAria('vg-gueltigAb', fehler.gueltigAb, v ? undefined : 'hint')} />
            </Field>
            <Field id="vg-zusatz" label="Zusatz" wide error={fehler.zusatz}>
              <input id="vg-zusatz" className="tw-input" value={f.zusatz} maxLength={200} autoComplete="off" onChange={setze('zusatz')} {...fieldAria('vg-zusatz', fehler.zusatz)} />
            </Field>
            <Field id="vg-quelle" label="Quelle" wide error={fehler.quelle} hint="z. B. Rahmenvertrag 2026, Abschnitt 4">
              <input id="vg-quelle" className="tw-input" value={f.quelle} maxLength={200} autoComplete="off" onChange={setze('quelle')} {...fieldAria('vg-quelle', fehler.quelle, 'hint')} />
            </Field>
          </div>
          {d ? <p className="tw-caption">{d.automatisch ? `Wird geprüft in: ${d.pruefpunkt}.` : `Wirkt noch nicht automatisch, steht als Hinweis am Partner. Vorgesehen: ${d.pruefpunkt}.`}</p> : null}
        </>
      )}
    </Teildialog>
  )
}
