import { useCallback, useEffect, useEffectEvent, useRef, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dateiannahme } from '../components/dokumente/Dateiannahme'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { legeZeugnisseAb } from '../components/pruefmittel/Dateiwahl'
import { Kalibrierformular } from '../components/pruefmittel/Kalibrierformular'
import { Scanfeld } from '../components/pruefmittel/Scanfeld'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { getDokumentstamm, type Dokumentstamm } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { formatCurrency } from '../lib/format'
import { zeitpunkt } from '../lib/protokoll'
import { URTEIL, VORGANGSSTATUS, WEG, erfasseKalibrierung, getPruefmittel, grenztext, laborkalibrierung, sperre, type Pruefmittel, type Weg } from '../lib/pruefmittel'
import {
  LEERE_SENDUNG, POSITIONSSTAND, SENDUNGSSTATUS, aendereSendung, begleitscheinUrl, brauchtZeugnis, bucheRuecklauf, getSendung, getSendungsaenderungen, kostenAus, kostenZuEingabe, sendungAus, sichereKosten, storniereSendung, versende, zeugnisvorschlag,
  type Position, type Sendung, type Sendungsform,
} from '../lib/pruefmittelversand'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean; begleitschein?: boolean }
interface Zeugnis { datei: File; /** Leer = noch nicht zugeordnet. */ pruefmittel: string }
const WEGE: readonly { wert: Weg; text: string }[] = [{ wert: 'Extern', text: 'Werkszeugnis' }, { wert: 'ExternAkkreditiert', text: 'Akkreditiert' }]

/** Eine Sendung ans Labor (PM31): im Haus zusammenstellen, versenden, Rückläufer scannen und die Zeugnisse eintragen. */
export function SendungPage({ nummer, onOpen }: { nummer: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const bearbeiten = darf('pruefmittel.sendung.bearbeiten')
  const [s, setS] = useState<Sendung | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Sendungsform>(() => LEERE_SENDUNG)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stoss, setStoss] = useState(0)
  const [zeugnisse, setZeugnisse] = useState<readonly Zeugnis[]>([])
  const [eintragen, setEintragen] = useState<{ p: Pruefmittel; position: Position } | null>(null)
  const scanfeld = useRef<HTMLInputElement>(null)
  const uebernimm = useCallback((x: Sendung) => { setS(x); laden(sendungAus(x)); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getSendung(nummer, ctrl.signal).then(uebernimm, (e: unknown) => {
      if (ctrl.signal.aborted) return
      const weg = e instanceof ApiError && e.status === 404
      setMeldung({ tone: 'negative', title: weg ? `Sendung ${nummer} gibt es nicht.` : 'Sendung nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [nummer, stoss, uebernimm])
  const entwurf = s?.status === 'Entwurf'
  const unterwegs = s?.status === 'Unterwegs'
  const aenderbar = bearbeiten && (entwurf || unterwegs)
  const freigeben = useUngesichert((geaendert && aenderbar) || zeugnisse.length > 0)

  const abgelehnt = (e: unknown, title: string) => {
    if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
    setMeldung({ tone: 'negative', title, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
  }
  /** `offen`: Der Schritt bucht etwas. Bleibt die Antwort aus, weiß hier niemand, ob es geklappt hat. */
  const tue = async (was: () => Promise<Meldung | null>, ablehnen: string, offen = false) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try { const m = await was(); if (m) setMeldung(m) } catch (e) {
      if (offen && ungewiss(e)) setMeldung({ tone: 'warning', title: 'Keine Antwort vom Server.', text: 'Vielleicht ist es gebucht. Bitte neu laden, dann steht hier der Stand.', neuLaden: true })
      else abgelehnt(e, ablehnen)
    }
    setLaeuft(false)
  }
  /** Offene Eingaben gehen vor jedem Schritt mit, der auf ihnen beruht. */
  const gesichert = async (x: Sendung): Promise<Sendung> => {
    if (!geaendert) return x
    const neu = await aendereSendung(x.nummer, x.version, form)
    uebernimm(neu)
    return neu
  }
  const sichern = () => tue(async () => { if (s) await gesichert(s); return { tone: 'positive', title: 'Gesichert.' } }, 'Nicht gesichert.')
  const versenden = () => {
    if (!s || laeuft) return
    // Das Fenster muss im Klick aufgehen; den Begleitschein bekommt es nach dem Versand.
    const fenster = window.open('', '_blank')
    void tue(async () => {
      try {
        const x = await versende(await gesichert(s))
        uebernimm(x)
        if (fenster) fenster.location.href = begleitscheinUrl(x.nummer)
        return { tone: 'positive', title: `${x.nummer} ist unterwegs.`, text: 'Den Begleitschein bitte ins Paket legen.', begleitschein: !fenster }
      } catch (e) { fenster?.close(); throw e }
    }, 'Nicht versendet.', true)
  }
  const verwerfen = async () => {
    if (!s || !(await bestaetige({ titel: `${s.nummer} verwerfen?`, text: 'Verschickt ist noch nichts. Die Prüfmittel bleiben, wie sie sind.', aktion: 'Verwerfen' }))) return
    await tue(async () => { await storniereSendung(s); freigeben(); meldeNachWechsel(`Sendung ${s.nummer} verworfen.`); onOpen({ page: 'sendungen' }); return null }, 'Nicht verworfen.', true)
  }
  const stornieren = async (position?: Position) => {
    if (!s) return
    const grund = await frageText({ titel: position ? `${position.pruefmittel} war nicht in der Sendung?` : `${s.nummer} stornieren?`, text: position ? 'Es gilt danach wieder der Stand von vor dem Versand.' : 'Für alles, was noch unterwegs ist, gilt wieder der Stand von vor dem Versand. Bereits Zurückgekommenes bleibt gebucht.', aktion: 'Stornieren', feld: 'Grund', maxLength: 300 })
    if (grund !== null) await tue(async () => { uebernimm(await storniereSendung(s, grund, position?.pruefmittel)); return { tone: 'positive', title: 'Storniert.' } }, 'Nicht storniert.', true)
  }
  const verloren = async (p: Position) => {
    if (!(await bestaetige({ titel: `${p.pruefmittel} kommt nicht zurück?`, text: 'Es gilt dann als verloren. Taucht es doch auf, einfach scannen.', aktion: 'Kommt nicht zurück' }))) return
    await tue(async () => { await sperre(p.pruefmittel, 'Verloren'); setStoss((n) => n + 1); return { tone: 'positive', title: `${p.pruefmittel} ist als verloren gemeldet.` } }, 'Nicht gemeldet.', true)
  }
  const zurueck = (pruefmittel: string) => tue(async () => {
    const r = await bucheRuecklauf(pruefmittel)
    const text = `${r.pruefmittel.nummer} ${r.schonZurueck ? 'war schon zurück gebucht' : 'ist zurück'}.`
    if (r.sendung !== nummer) { meldeNachWechsel(text, `Es gehört zu dieser Sendung, nicht zu ${nummer}.`); onOpen({ page: 'sendung', nummer: r.sendung }); return null }
    uebernimm(await getSendung(nummer))
    return { tone: r.schonZurueck ? 'information' : 'positive', title: text, text: r.pruefmittel.hindernis ? 'Es bleibt gesperrt, bis die Kalibrierung bestanden ist.' : 'Es ist wieder frei.' }
  }, 'Kein Rücklauf gebucht.', true)
  const dazu = async (pruefmittel: string) => {
    if (!s) return
    if (form.positionen.some((p) => p.pruefmittel === pruefmittel)) { setMeldung({ tone: 'information', title: `${pruefmittel} ist schon in der Sendung.` }); return }
    await tue(async () => {
      const p = await getPruefmittel(pruefmittel)
      uebernimm(await aendereSendung(s.nummer, s.version, { ...form, labor: form.labor || (p.labor ?? ''), positionen: [...form.positionen, { pruefmittel: p.nummer, weg: p.weg === 'ExternAkkreditiert' ? 'ExternAkkreditiert' : 'Extern', justieren: true }] }))
      return { tone: 'positive', title: `${p.nummer} ist in der Sendung.`, text: p.bezeichnung }
    }, `${pruefmittel} kann nicht mit.`)
  }
  const gescannt = (pruefmittel: string) => (eintragen ? undefined : entwurf ? dazu(pruefmittel) : zurueck(pruefmittel))
  const oeffneFormular = (p: Position) => tue(async () => { setEintragen({ p: await getPruefmittel(p.pruefmittel), position: p }); return null }, 'Nicht geöffnet.')
  const kalibriere = async (eingabe: object, dateien: readonly File[], abschliessen: boolean) => {
    if (!eintragen) return
    const { vorgang, pruefmittel: x } = await erfasseKalibrierung(eintragen.p.nummer, eingabe)
    const offen = await legeZeugnisseAb('Kalibriervorgang', vorgang, dateien)
    setZeugnisse((alt) => alt.filter((z) => z.pruefmittel !== x.nummer))
    setEintragen(null)
    setMeldung({ tone: offen ? 'warning' : 'positive', title: `${x.nummer}: Kalibrierung ${vorgang} ${abschliessen ? 'abgeschlossen' : 'festgehalten'}.`, text: offen ?? (abschliessen ? x.hindernis ?? (x.faelligAm ? `Frei bis ${formatDate(x.faelligAm)}.` : undefined) : 'Sie zählt, sobald sie bewertet ist.') })
    setStoss((n) => n + 1)
  }
  const nimmZeugnisse = (dateien: File[]) => setZeugnisse((alt) => [...alt, ...dateien.map((datei) => ({ datei, pruefmittel: zeugnisvorschlag(datei.name, s?.positionen.filter(brauchtZeugnis) ?? []) }))])

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen({ page: 'sendungen' }) }
    // Während ein Zeugnis eingetragen wird, gehört Strg+S dem Formular.
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !eintragen && aenderbar) { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getSendungsaenderungen(nummer, signal), [nummer])
  const setze = (feld: 'labor' | 'anschrift' | 'ruecktermin' | 'bemerkung') => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler({}) }
  const setzePosition = (p: string, teil: Partial<Sendungsform['positionen'][number]>) => setForm((f) => ({ ...f, positionen: f.positionen.map((x) => (x.pruefmittel === p ? { ...x, ...teil } : x)) }))
  const positionen = s?.positionen.filter((p) => !entwurf || form.positionen.some((x) => x.pruefmittel === p.pruefmittel)) ?? []
  const offen = s?.positionen.filter(brauchtZeugnis) ?? []
  const erfassen = darf('pruefmittel.kalibrierung.erfassen')

  return (
    <div className="tw-objpage tw-pm-versand">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{`Sendung ${nummer}`}</h1>
            {s ? <StatusBadge tone={SENDUNGSSTATUS[s.status].tone}>{SENDUNGSSTATUS[s.status].text}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{s ? <>{s.labor ?? 'Labor fehlt noch'} · {s.versandtag ? <>versendet <span data-tag>{formatDate(s.versandtag)}</span> von {s.versendetVon}</> : `zusammengestellt von ${s.erstelltVon}`}</> : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {entwurf && bearbeiten ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || positionen.length === 0} onClick={versenden}>Versenden und Begleitschein drucken</button> : null}
            {aenderbar && !eintragen ? <button type="button" className={unterwegs && geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || !geaendert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {s?.versandtag ? <a className="tw-btn" href={begleitscheinUrl(s.nummer)} target="_blank" rel="noreferrer">Begleitschein drucken</a> : null}
            {entwurf && bearbeiten ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void verwerfen()}>Verwerfen</button> : null}
            {unterwegs && bearbeiten && darf('pruefmittel.kalibrierung.abschliessen') ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void stornieren()}>Stornieren</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'sendungen' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {bearbeiten && (entwurf || unterwegs) && !eintragen ? <Scanfeld id="ps-code" label={entwurf ? 'Prüfmittel dazu: Etikett scannen' : 'Rücklauf: Etikett scannen'} feld={scanfeld} onNummer={gescannt} /> : null}
        {s ? <div className="tw-objhead-figures"><Figure label="Zurück bis" value={formatDate(s.ruecktermin)} emphasized />{s.kostenEuro === undefined || s.kostenEuro === null ? null : <Figure label="Kosten" value={formatCurrency(s.kostenEuro)} />}</div> : null}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStoss((n) => n + 1) }}>Neu laden</button> : meldung.begleitschein ? <a className="tw-btn" href={begleitscheinUrl(nummer)} target="_blank" rel="noreferrer">Begleitschein öffnen</a> : undefined}>{meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {s?.ueberfaellig ? <MessageStrip tone="negative" title="Der Rücktermin ist vorbei.">Bitte beim Labor nachfragen und den neuen Termin eintragen.</MessageStrip> : null}
          {s?.stornogrund ? <MessageStrip tone="information" title={`Storniert von ${s.storniertVon ?? ''}.`}>{s.stornogrund}</MessageStrip> : null}
          {eintragen && s ? (
            <>
              <h2 className="tw-pm-eintragen">{`Zeugnis für ${eintragen.p.nummer} ${eintragen.p.bezeichnung}`}</h2>
              <Kalibrierformular key={eintragen.p.nummer} start={laborkalibrierung(eintragen.p, s, eintragen.position.weg, eintragen.position.kostenEuro)} version={eintragen.p.version} einheit={eintragen.p.einheit} grenze={grenztext(eintragen.p)} neu
                zeugnisse={zeugnisse.filter((z) => z.pruefmittel === eintragen.p.nummer).map((z) => z.datei)} onSichern={kalibriere} onNeuLaden={async () => { const p = await getPruefmittel(eintragen.p.nummer); setEintragen((x) => x && { ...x, p }) }} onAbbrechen={() => setEintragen(null)} />
            </>
          ) : null}
          {s && !eintragen ? (
            <Card title="Prüfmittel" id="card-ps-positionen">
              {fehler.positionen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.positionen}</p> : null}
              {positionen.length === 0 ? <p className="tw-muted">Noch leer. Bitte die Etiketten scannen.</p> : (
                <div className="tw-tabelle-region">
                  <table className="tw-table" aria-labelledby="card-ps-positionen">
                    <thead><tr><th scope="col">Prüfmittel</th><th scope="col">Zeugnis</th><th scope="col">{entwurf ? 'Vor dem Versand' : 'Stand'}</th><th scope="col">{entwurf ? '' : 'Kalibrierung'}</th></tr></thead>
                    <tbody>
                      {positionen.map((p) => {
                        const f = form.positionen.find((x) => x.pruefmittel === p.pruefmittel)
                        return (
                          <tr key={p.pruefmittel}>
                            <td className="tw-cell-wrap"><a className="tw-link tw-mono" href={hrefFor({ page: 'pruefmittel', nummer: p.pruefmittel })}>{p.pruefmittel}</a><span className="tw-caption tw-vo-unten">{`${p.bezeichnung}${p.seriennummer ? ` · Seriennummer ${p.seriennummer}` : ''}`}</span></td>
                            <td className="tw-cell-wrap">
                              {entwurf && bearbeiten && f ? (
                                <span className="tw-pm-leistung">
                                  <span className="tw-control tw-control-select"><Auswahlliste aria-label={`Zeugnis für ${p.pruefmittel}`} value={f.weg} eintraege={WEGE} onChange={(e) => setzePosition(p.pruefmittel, { weg: e.target.value as Weg })} /></span>
                                  <label className="tw-check"><input type="checkbox" checked={f.justieren} onChange={(e) => setzePosition(p.pruefmittel, { justieren: e.target.checked })} />darf justieren</label>
                                </span>
                              ) : `${p.weg === 'ExternAkkreditiert' ? 'Akkreditiert' : p.weg === 'Extern' ? 'Werkszeugnis' : WEG[p.weg]}${p.justieren ? '' : ', nicht justieren'}`}
                            </td>
                            <td className="tw-cell-wrap">{entwurf ? p.hinweis ?? (p.hindernis ? p.hindernis : p.faelligAm ? `Fällig ${formatDate(p.faelligAm)}` : '–') : <><StatusBadge tone={POSITIONSSTAND[p.stand].tone}>{POSITIONSSTAND[p.stand].text}</StatusBadge>{p.zurueckAm ? <span className="tw-caption tw-vo-unten" data-tag>{zeitpunkt(p.zurueckAm)}</span> : null}</>}</td>
                            <td className="tw-cell-wrap">
                              <span className="tw-pm-schritte">
                                {entwurf && bearbeiten ? <button type="button" className="tw-link" aria-label={`Entfernen: ${p.pruefmittel}`} onClick={() => setForm((x) => ({ ...x, positionen: x.positionen.filter((y) => y.pruefmittel !== p.pruefmittel) }))}>Entfernen</button> : null}
                                {p.kalibrierung ? <a className="tw-link tw-mono" href={hrefFor({ page: 'kalibrierung', nummer: p.kalibrierung })}>{p.kalibrierung}</a> : null}
                                {p.urteil ? <StatusBadge tone={p.urteil === 'Bestanden' ? 'positive' : 'negative'}>{URTEIL[p.urteil]}</StatusBadge> : p.kalibrierstatus ? <StatusBadge tone={VORGANGSSTATUS[p.kalibrierstatus].tone}>{VORGANGSSTATUS[p.kalibrierstatus].text}</StatusBadge> : null}
                                {p.stand === 'Unterwegs' && bearbeiten ? <button type="button" className="tw-btn" disabled={laeuft} aria-label={`${p.pruefmittel} ist zurück`} onClick={() => void zurueck(p.pruefmittel)}>Ist zurück</button> : null}
                                {brauchtZeugnis(p) && erfassen ? <button type="button" className={p.stand === 'Zurueck' ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft} aria-label={`Zeugnis eintragen: ${p.pruefmittel}`} onClick={() => void oeffneFormular(p)}>Zeugnis eintragen</button> : null}
                                {p.stand === 'Unterwegs' && bearbeiten && darf('pruefmittel.pruefmittel.sperren') ? <button type="button" className="tw-link" disabled={laeuft} aria-label={`${p.pruefmittel} kommt nicht zurück`} onClick={() => void verloren(p)}>Kommt nicht zurück</button> : null}
                                {p.stand === 'Unterwegs' && (s.positionen.length > 1) && bearbeiten && darf('pruefmittel.kalibrierung.abschliessen') ? <button type="button" className="tw-link" disabled={laeuft} aria-label={`${p.pruefmittel} war nicht dabei`} onClick={() => void stornieren(p)}>War nicht dabei</button> : null}
                              </span>
                            </td>
                          </tr>
                        )
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </Card>
          ) : null}
          {offen.length > 0 && !entwurf && !eintragen && erfassen ? <Zeugniskarte offen={offen} zeugnisse={zeugnisse} setZeugnisse={setZeugnisse} onDateien={nimmZeugnisse} laeuft={laeuft} onEintragen={(p) => void oeffneFormular(p)} /> : null}
          {s && !eintragen && aenderbar ? (
            <Card title={entwurf ? 'Labor und Termin' : 'Termin'} id="card-ps-labor">
              <form className="tw-form" aria-label="Sendung" noValidate onSubmit={(e) => { e.preventDefault(); if (geaendert) void sichern() }}>
                <div className="tw-form-grid">
                  {entwurf ? <Field id="ps-labor" label="Labor" required error={fehler.labor}><input id="ps-labor" className="tw-input" autoComplete="off" maxLength={120} aria-required="true" value={form.labor} onChange={setze('labor')} {...fieldAria('ps-labor', fehler.labor)} /></Field> : null}
                  <Field id="ps-ruecktermin" label="Zurück bis" required error={fehler.ruecktermin}><input id="ps-ruecktermin" className="tw-input" type="date" aria-required="true" value={form.ruecktermin} onChange={setze('ruecktermin')} {...fieldAria('ps-ruecktermin', fehler.ruecktermin)} /></Field>
                  {entwurf ? <Field id="ps-anschrift" label="Anschrift" wide error={fehler.anschrift} hint="Steht auf dem Begleitschein und wird beim nächsten Mal vorgeschlagen"><textarea id="ps-anschrift" className="tw-input" rows={3} maxLength={400} value={form.anschrift} onChange={setze('anschrift')} {...fieldAria('ps-anschrift', fehler.anschrift, 'hint')} /></Field> : null}
                  {entwurf ? <Field id="ps-bemerkung" label="Hinweis ans Labor" wide error={fehler.bemerkung}><input id="ps-bemerkung" className="tw-input" autoComplete="off" maxLength={500} value={form.bemerkung} onChange={setze('bemerkung')} {...fieldAria('ps-bemerkung', fehler.bemerkung)} /></Field> : null}
                </div>
                <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
              </form>
            </Card>
          ) : null}
          {s ? <Aenderungen laden={ladeAenderungen} stand={`${s.nummer}-${s.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {s?.versandtag && s.status !== 'Storniert' && bearbeiten && darf('pruefmittel.kosten.sehen') && !eintragen ? <Kostenkarte key={JSON.stringify(kostenAus(s))} s={s} onFertig={(x) => { uebernimm(x); setMeldung({ tone: 'positive', title: 'Kosten gesichert.' }) }} /> : null}
          {s && !entwurf && (s.anschrift || s.bemerkung) ? <Card title="Versendet an" id="card-ps-anschrift"><p className="tw-pm-anschrift">{[s.labor, s.anschrift].filter(Boolean).join('\n')}</p>{s.bemerkung ? <p className="tw-muted">{s.bemerkung}</p> : null}</Card> : null}
        </div>
      </div>
    </div>
  )
}

/** Zeugnisse aus der E-Mail oder vom Scanner: Der Dateiname schlägt das Prüfmittel vor, eingetragen wird erst nach dem Blick eines Menschen. */
function Zeugniskarte({ offen, zeugnisse, setZeugnisse, onDateien, laeuft, onEintragen }: { offen: readonly Position[]; zeugnisse: readonly Zeugnis[]; setZeugnisse: (f: (alt: readonly Zeugnis[]) => readonly Zeugnis[]) => void; onDateien: (d: File[]) => void; laeuft: boolean; onEintragen: (p: Position) => void }) {
  const ablegen = useDarf()('dms.dokument.ablegen')
  const [stamm, setStamm] = useState<Dokumentstamm | null>(null)
  useEffect(() => {
    if (!ablegen) return
    const ctrl = new AbortController()
    getDokumentstamm(ctrl.signal).then(setStamm, () => undefined)
    return () => ctrl.abort()
  }, [ablegen])
  if (!ablegen) return null
  return (
    <Card title="Zeugnisse" id="card-ps-zeugnisse">
      <Dateiannahme id="ps-zeugnis" stamm={stamm} ueberall hinweis="Alle Zeugnisse auf einmal hierher ziehen" onDateien={onDateien}>
        {zeugnisse.length > 0 ? (
          <ul className="tw-list-plain">
            {zeugnisse.map((z, i) => {
              const p = offen.find((x) => x.pruefmittel === z.pruefmittel)
              return (
                <li key={`${z.datei.name}${i}`} className="tw-pm-zeugnis">
                  <span className="tw-pm-datei">{z.datei.name}</span>
                  <Field id={`ps-zu-${i}`} label="Gehört zu"><Auswahlliste id={`ps-zu-${i}`} leer="Bitte wählen" value={p ? z.pruefmittel : ''} eintraege={offen.map((x) => ({ wert: x.pruefmittel, text: `${x.pruefmittel} ${x.bezeichnung}` }))} onChange={(e) => { const w = e.target.value; setZeugnisse((alt) => alt.map((x) => (x === z ? { ...x, pruefmittel: w } : x))) }} /></Field>
                  <span className="tw-pm-schritte">
                    <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || !p} aria-label={`${z.datei.name} prüfen und eintragen`} onClick={() => { if (p) onEintragen(p) }}>Prüfen und eintragen</button>
                    <button type="button" className="tw-link" aria-label={`Entfernen: ${z.datei.name}`} onClick={() => setZeugnisse((alt) => alt.filter((x) => x !== z))}>Entfernen</button>
                  </span>
                </li>
              )
            })}
          </ul>
        ) : null}
      </Dateiannahme>
    </Card>
  )
}

/** Rechnung des Labors: ein Betrag, gleichmäßig verteilt, oder je Prüfmittel einzeln. */
function Kostenkarte({ s, onFertig }: { s: Sendung; onFertig: (x: Sendung) => void }) {
  const start = kostenAus(s)
  const [betraege, setBetraege] = useState<Record<string, string>>(start)
  const [gesamt, setGesamt] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const nummern = Object.keys(start)
  const einzelne = nummern.length === 1
  const geaendert = gesamt.trim() !== '' || JSON.stringify(betraege) !== JSON.stringify(start)
  useUngesichert(geaendert)
  const sichern = async () => {
    if (laeuft || !geaendert) return
    const verteilen = gesamt.trim() !== ''
    const { positionen, fehler: falsch } = kostenZuEingabe(verteilen ? { gesamt } : betraege)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    setLaeuft(true)
    setMeldung(null)
    try { onFertig(await sichereKosten(s, verteilen ? { kostenEuro: positionen[0]?.kostenEuro ?? 0 } : { positionen })); setGesamt('') } catch (e) { setMeldung(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
    setLaeuft(false)
  }
  const feld = (id: string, label: string, wert: string, setze: (w: string) => void, hint?: string) => (
    <Field key={id} id={`pk-${id}`} label={label} number unit="€" error={fehler[id]} hint={hint}>
      <input id={`pk-${id}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={15} value={wert} onChange={(e) => { setze(e.target.value); setFehler({}) }} {...fieldAria(`pk-${id}`, fehler[id], hint)} />
    </Field>
  )
  return (
    <Card title="Kosten" id="card-ps-kosten">
      <form className="tw-form" aria-label="Kosten" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Kosten nicht gesichert.">{meldung}</MessageStrip> : null}
        {einzelne ? null : feld('gesamt', 'Rechnung insgesamt', gesamt, setGesamt, 'Wird gleichmäßig verteilt')}
        {gesamt.trim() === '' ? nummern.map((n) => feld(n, n, betraege[n] ?? '', (w) => setBetraege((alt) => ({ ...alt, [n]: w })))) : null}
        <div className="tw-frage-aktionen"><button type="submit" className="tw-btn" disabled={laeuft || !geaendert}>Kosten sichern</button></div>
      </form>
    </Card>
  )
}
