import { Fragment, useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Staffeltabelle } from '../components/preise/Staffeltabelle'
import { ApiError, fehlertext } from '../lib/api'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { parseNumber, zahlmeldung } from '../lib/format'
import { BASISWAHL, type Feldfehler, type Preisbasis } from '../lib/preise'
import {
  aenderungText, fuehreSammelaenderungAus, getSammelauswahl, getSammellaeufe, getSammelvorschau, getSammelzeilen, gibLaufFrei, nimmLaufZurueck,
  type Aenderungsart, type Sammelauftrag, type Sammelkandidat, type Sammellauf, type Sammelliste, type Sammelzeile,
} from '../lib/preispflege'
import { hrefFor } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'

const ARTEN = [{ wert: 'Prozent', text: 'um Prozent' }, { wert: 'Betrag', text: 'um einen Betrag' }]
const listen = (n: number) => (n === 1 ? 'eine Liste' : `${n} Listen`)
const gilt = (kunde: string | null, name: string | null) => (kunde ? `${kunde} ${name ?? ''}` : 'alle Kunden')

/**
 * Sammeländerung (VK15): Listen wählen, Prozent oder Betrag, Vorschau alt/neu, ausführen. Es entstehen Entwürfe; bis zur Freigabe ändert sich kein Preis,
 * und der ganze Lauf lässt sich zurücknehmen.
 */
export function PreiseAendernPage() {
  const [kandidaten, setKandidaten] = useState<Sammelkandidat[] | null>(null)
  const [laeufe, setLaeufe] = useState<Sammellauf[]>([])
  const [stand, setStand] = useState(0)
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [suche, setSuche] = useState('')
  const [f, setF] = useState({ art: 'Prozent' as Aenderungsart, wert: '', einheit: 'KG' as Preisbasis, gueltigAb: '', gueltigBis: '' })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [vorschau, setVorschau] = useState<{ auftrag: Sammelauftrag; listen: Sammelliste[] } | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getSammelauswahl(ctrl.signal).then(setKandidaten, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Preislisten nicht geladen.', text: fehlertext(e) }) })
    getSammellaeufe(ctrl.signal).then(setLaeufe, () => undefined)
    return () => ctrl.abort()
  }, [stand])

  /** Jede Änderung an Auswahl oder Wert macht die Vorschau ungültig: Ausgeführt wird nur, was zu sehen war. */
  const setze = (teil: Partial<typeof f>) => { setF((x) => ({ ...x, ...teil })); setVorschau(null); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !(k in teil)))) }
  const waehle = (nummern: ReadonlySet<string>) => { setGewaehlt(nummern); setVorschau(null); setFehler((x) => ({ ...x, listen: undefined })) }
  const waehlbar = (kandidaten ?? []).filter((k) => k.entwurf === null)
  const gezeigt = (kandidaten ?? []).filter((k) => `${k.nummer} ${k.bezeichnung} ${gilt(k.kunde, k.kundenname)}`.toLowerCase().includes(suche.trim().toLowerCase()))
  const alle = gezeigt.filter((k) => k.entwurf === null)
  const alleAn = alle.length > 0 && alle.every((k) => gewaehlt.has(k.nummer))
  const einmal = async (titel: string, tu: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try { await tu() } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      else setMeldung({ tone: 'negative', title: titel, text: fehlertext(e) })
      if (e instanceof ApiError && e.status === 409) { setVorschau(null); setStand((s) => s + 1) }
    } finally { setLaeuft(false) }
  }
  const zeigeVorschau = () => einmal('Keine Vorschau.', async () => {
    const wert = parseNumber(f.wert)
    const falsch: Record<string, string> = {}
    if (Number.isNaN(wert)) falsch.wert = zahlmeldung(f.wert, 'Bitte den Wert angeben, zum Senken mit Minus.')
    if (!f.gueltigAb) falsch.gueltigAb = 'Bitte den ersten Tag der neuen Preise angeben.'
    if (gewaehlt.size === 0) falsch.listen = 'Mindestens eine Liste wählen.'
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    const auftrag: Sammelauftrag = { listen: [...gewaehlt].map((nummer) => ({ nummer })), art: f.art, wert, einheit: f.art === 'Betrag' ? f.einheit : null, gueltigAb: f.gueltigAb, gueltigBis: f.gueltigBis || null }
    const ergebnis = await getSammelvorschau(auftrag)
    setMeldung(null)
    setVorschau({ auftrag: { ...auftrag, listen: ergebnis.map((l) => ({ nummer: l.nummer, version: l.version })) }, listen: ergebnis })
  })
  const fuehreAus = () => einmal('Nichts angelegt.', async () => {
    if (!vorschau) return
    const l = await fuehreSammelaenderungAus(vorschau.auftrag)
    setMeldung({ tone: 'positive', title: `${l.offen === 1 ? 'Ein Entwurf' : `${l.offen} Entwürfe`} angelegt.`, text: 'Bis zur Freigabe gelten die alten Preise. Unten lässt sich der Lauf freigeben oder zurücknehmen.' })
    setGewaehlt(new Set())
    setVorschau(null)
    setStand((s) => s + 1)
  })
  const nimmZurueck = (l: Sammellauf) => einmal('Nicht zurückgenommen.', async () => {
    const zusatz = `${l.bearbeitet > 0 ? ` ${l.bearbeitet === 1 ? 'Einer davon wurde' : `${l.bearbeitet} davon wurden`} seitdem von Hand geändert; das geht mit verloren.` : ''}${l.freigegeben > 0 ? ` Schon freigegebene (${l.freigegeben}) bleiben gültig.` : ''}`
    if (!(await bestaetige({ titel: `${l.offen === 1 ? 'Einen Entwurf' : `${l.offen} Entwürfe`} löschen?`, text: `Sammeländerung ${aenderungText(l)} ab ${formatDate(l.gueltigAb)}.${zusatz}`, aktion: 'Zurücknehmen' }))) return
    await nimmLaufZurueck(l)
    setMeldung({ tone: 'positive', title: 'Sammeländerung zurückgenommen.', text: 'Die Entwürfe sind gelöscht, die bisherigen Preise gelten weiter.' })
    setStand((s) => s + 1)
  })
  const gebeFrei = (l: Sammellauf) => einmal('Nicht freigegeben.', async () => {
    if (!(await bestaetige({ titel: `${l.offen === 1 ? 'Einen Entwurf' : `${l.offen} Entwürfe`} freigeben?`, text: `Die Preise ${aenderungText(l)} gelten dann ab ${formatDate(l.gueltigAb)}. Danach lassen sie sich nicht mehr ändern.`, aktion: 'Freigeben', ton: 'normal' }))) return
    await gibLaufFrei(l)
    setMeldung({ tone: 'positive', title: `${listen(l.offen)[0]?.toUpperCase() ?? ''}${listen(l.offen).slice(1)} freigegeben.`, text: `Die neuen Preise gelten ab ${formatDate(l.gueltigAb)}.` })
    setStand((s) => s + 1)
  })
  const hindernisse = vorschau?.listen.filter((l) => l.hindernis !== null).length ?? 0

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Preise ändern</h1>
          <p className="tw-objhead-sub">Viele Listen auf einmal; es entstehen Entwürfe, vor der Freigabe ändert sich kein Preis <span className="tw-mono">VK15</span></p>
        </div>
        <div className="tw-objhead-actions"><a className="tw-btn" href={hrefFor({ page: 'preislisten' })}>Preislisten</a></div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <form className="tw-form" aria-label="Sammeländerung" noValidate onSubmit={(e) => { e.preventDefault(); void zeigeVorschau() }}>
          <Card title="Änderung" id="card-sa-wert">
            <div className="tw-form-grid tw-vk-sammel">
              <Field id="sa-art" label="Preise ändern" error={fehler.art}><Auswahlliste id="sa-art" value={f.art} eintraege={ARTEN} onChange={(e) => setze({ art: e.target.value as Aenderungsart })} {...fieldAria('sa-art', fehler.art)} /></Field>
              <Field id="sa-wert" label="Wert" number unit={f.art === 'Prozent' ? '%' : '€'} required error={fehler.wert} hint="mit Minus senken">
                <input id="sa-wert" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={12} aria-required value={f.wert} onChange={(e) => setze({ wert: e.target.value })} {...fieldAria('sa-wert', fehler.wert, 'h')} />
              </Field>
              {f.art === 'Betrag' ? <Field id="sa-einheit" label="je" error={fehler.einheit} hint="andere Zeilen bleiben gleich"><Auswahlliste id="sa-einheit" value={f.einheit} eintraege={BASISWAHL} onChange={(e) => setze({ einheit: e.target.value as Preisbasis })} {...fieldAria('sa-einheit', fehler.einheit, 'h')} /></Field> : null}
              <Field id="sa-ab" label="Gültig ab" required error={fehler.gueltigAb} hint="frühestens heute">
                <input id="sa-ab" className="tw-input" type="date" min={isoDate(new Date())} aria-required value={f.gueltigAb} onChange={(e) => setze({ gueltigAb: e.target.value })} {...fieldAria('sa-ab', fehler.gueltigAb, 'h')} />
              </Field>
              <Field id="sa-bis" label="Gültig bis" error={fehler.gueltigBis} hint="leer = Ende jeder Liste bleibt">
                <input id="sa-bis" className="tw-input" type="date" value={f.gueltigBis} onChange={(e) => setze({ gueltigBis: e.target.value })} {...fieldAria('sa-bis', fehler.gueltigBis, 'h')} />
              </Field>
            </div>
          </Card>
          <Card title="Preislisten" id="card-sa-listen" actions={<span className="tw-caption" role="status">{gewaehlt.size} von {waehlbar.length} gewählt</span>}>
            <div className="tw-filterbar tw-vk-suche">
              <div className="tw-field"><label htmlFor="sa-suche" className="tw-label">Suchen</label><div className="tw-control"><input id="sa-suche" className="tw-input" type="search" autoComplete="off" placeholder="Nummer, Bezeichnung oder Kunde" value={suche} onChange={(e) => setSuche(e.target.value)} /></div></div>
            </div>
            {fehler.listen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.listen}</p> : null}
            <div className="tw-tabelle-region tw-im-region">
              <table className="tw-table" aria-labelledby="card-sa-listen">
                <thead>
                  <tr>
                    <th scope="col"><input type="checkbox" aria-label="Alle angezeigten wählen" checked={alleAn} disabled={alle.length === 0} onChange={() => waehle(alleAn ? new Set([...gewaehlt].filter((n) => !alle.some((k) => k.nummer === n))) : new Set([...gewaehlt, ...alle.map((k) => k.nummer)]))} /></th>
                    <th scope="col">Nummer</th><th scope="col">Bezeichnung</th><th scope="col">Gilt für</th><th scope="col">Preise seit</th><th scope="col">Gültig bis</th><th scope="col" className="tw-end">Zeilen</th>
                  </tr>
                </thead>
                <tbody>
                  {gezeigt.map((k) => (
                    <tr key={k.nummer}>
                      <td><input type="checkbox" aria-label={`${k.nummer} wählen`} disabled={k.entwurf !== null} checked={gewaehlt.has(k.nummer)} onChange={() => waehle(new Set(gewaehlt.has(k.nummer) ? [...gewaehlt].filter((n) => n !== k.nummer) : [...gewaehlt, k.nummer]))} /></td>
                      <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'preisliste', nummer: k.nummer, version: k.entwurf ?? k.version })}>{k.nummer}/{k.version}</a></td>
                      <td className="tw-cell-wrap">{k.bezeichnung}{k.entwurf === null ? null : <span className="tw-caption tw-vk-offen">Entwurf {k.entwurf} ist offen, erst freigeben oder löschen</span>}</td>
                      <td className="tw-cell-wrap">{gilt(k.kunde, k.kundenname)}</td>
                      <td>{formatDate(k.seit)}</td>
                      <td>{k.gueltigBis ? formatDate(k.gueltigBis) : 'offen'}</td>
                      <td className="tw-end">{k.zeilen}</td>
                    </tr>
                  ))}
                  {kandidaten && gezeigt.length === 0 ? <tr><td colSpan={7} className="tw-muted">{kandidaten.length === 0 ? 'Keine freigegebene Preisliste.' : 'Keine Liste passt zur Suche.'}</td></tr> : null}
                </tbody>
              </table>
            </div>
          </Card>
          <div><button type="submit" className={`tw-btn${vorschau ? '' : ' tw-btn-emphasized'}`} disabled={laeuft}>Vorschau</button></div>
        </form>
        {vorschau ? (
          <Card title={`Vorschau: ${aenderungText(vorschau.auftrag)} ab ${formatDate(vorschau.auftrag.gueltigAb)}`} id="card-sa-vorschau" actions={<button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || hindernisse > 0} onClick={() => void fuehreAus()}>{laeuft ? 'Bitte warten …' : vorschau.listen.length === 1 ? 'Entwurf anlegen' : `${vorschau.listen.length} Entwürfe anlegen`}</button>}>
            {hindernisse > 0 ? <p className="tw-card-note tw-msg tw-msg-error" role="alert">{hindernisse === 1 ? 'Eine Liste lässt' : `${hindernisse} Listen lassen`} sich so nicht ändern. Abwählen oder die Angaben anpassen.</p> : null}
            <Vorschautabelle key={JSON.stringify(vorschau.auftrag)} auftrag={vorschau.auftrag} listen={vorschau.listen} />
          </Card>
        ) : null}
        {laeufe.length > 0 ? (
          <Card title="Letzte Sammeländerungen" id="card-sa-laeufe">
            <div className="tw-tabelle-region">
              <table className="tw-table" aria-labelledby="card-sa-laeufe">
                <thead><tr><th scope="col">Angelegt</th><th scope="col">Änderung</th><th scope="col">Gültig ab</th><th scope="col">Listen</th><th scope="col">Stand</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th></tr></thead>
                <tbody>
                  {laeufe.map((l) => (
                    <tr key={l.id}>
                      <td data-geaendert>{formatTag(l.erstelltAm)} {l.erstelltVon}</td>
                      <td className="tw-nowrap">{aenderungText(l)}</td>
                      <td>{formatDate(l.gueltigAb)}</td>
                      <td>{l.listen}</td>
                      <td>{l.offen > 0 ? <StatusBadge tone="information">{`${l.offen} im Entwurf`}</StatusBadge> : null}{l.freigegeben > 0 ? <> <StatusBadge tone="positive">{`${l.freigegeben} freigegeben`}</StatusBadge></> : null}{l.offen === 0 && l.freigegeben === 0 ? <StatusBadge tone="neutral">zurückgenommen</StatusBadge> : null}</td>
                      <td className="tw-end tw-nowrap">
                        {l.offen > 0 ? (
                          <>
                            <button type="button" className="tw-btn" disabled={laeuft} aria-label={`Freigeben, ${aenderungText(l)} ab ${formatDate(l.gueltigAb)}`} onClick={() => void gebeFrei(l)}>Freigeben</button>{' '}
                            <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} aria-label={`Zurücknehmen, ${aenderungText(l)} ab ${formatDate(l.gueltigAb)}`} onClick={() => void nimmZurueck(l)}>Zurücknehmen</button>
                          </>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ) : null}
      </div>
    </div>
  )
}

/** Je Liste eine Zeile; aufgeklappt jede Preiszeile alt und neu. Bei nur einer Liste steht das gleich da. */
function Vorschautabelle({ auftrag, listen: satz }: { auftrag: Sammelauftrag; listen: Sammelliste[] }) {
  const [offen, setOffen] = useState<string | null>(satz.length === 1 ? (satz[0]?.nummer ?? null) : null)
  const [zeilen, setZeilen] = useState<{ nummer: string; zeilen: Sammelzeile[] } | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    if (!offen) return
    const ctrl = new AbortController()
    getSammelzeilen(offen, auftrag, ctrl.signal).then((z) => { setFehler(null); setZeilen({ nummer: offen, zeilen: z }) }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [offen, auftrag])
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table" aria-labelledby="card-sa-vorschau">
        <thead><tr><th scope="col">Liste</th><th scope="col">Gilt für</th><th scope="col">Neu gültig bis</th><th scope="col" className="tw-end">Geändert</th><th scope="col">Hinweis</th></tr></thead>
        <tbody>
          {satz.map((l) => (
            <Fragment key={l.nummer}>
              <tr>
                <td><button type="button" className="tw-link" aria-expanded={offen === l.nummer} disabled={l.version === 0} onClick={() => setOffen(offen === l.nummer ? null : l.nummer)}>{l.nummer}/{l.version} {l.bezeichnung}</button></td>
                <td className="tw-cell-wrap">{gilt(l.kunde, l.kundenname)}</td>
                <td>{l.gueltigBisNeu ? formatDate(l.gueltigBisNeu) : 'offen'}</td>
                <td className="tw-end">{l.betroffen} von {l.zeilen}</td>
                <td className="tw-cell-wrap">{l.hindernis ? <span className="tw-msg tw-msg-error">{l.hindernis}</span> : l.gleich > 0 ? `${l.gleich === 1 ? 'Ein Preis bleibt' : `${l.gleich} Preise bleiben`} durch das Runden gleich.` : '–'}</td>
              </tr>
              {offen === l.nummer ? (
                <tr>
                  <td colSpan={5}>
                    {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
                    {zeilen?.nummer === l.nummer ? (
                      <table className="tw-table" aria-label={`Preise alt und neu, ${l.nummer}`}>
                        <thead><tr><th scope="col" className="tw-end">Zeile</th><th scope="col">Material oder Artikel</th><th scope="col">Alt</th><th scope="col">Neu</th></tr></thead>
                        <tbody>
                          {zeilen.zeilen.map((z) => (
                            <tr key={z.nr}>
                              <td className="tw-end">{z.nr}</td>
                              <td className="tw-cell-wrap">{z.text}</td>
                              <td><Staffeltabelle staffel={z.alt} basis={z.basis} preismenge={z.preismenge} waehrung={l.waehrung} /></td>
                              <td>{z.fehler ? <span className="tw-msg tw-msg-error">{z.fehler}</span> : z.betroffen ? <Staffeltabelle staffel={z.neu} basis={z.basis} preismenge={z.preismenge} waehrung={l.waehrung} /> : <span className="tw-muted">unverändert</span>}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    ) : null}
                  </td>
                </tr>
              ) : null}
            </Fragment>
          ))}
        </tbody>
      </table>
    </div>
  )
}
