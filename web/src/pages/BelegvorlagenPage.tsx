import { useCallback, useEffect, useEffectEvent, useRef, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { ApiError, fehlertext } from '../lib/api'
import {
  alsFormular, deleteLogo, deleteTextbaustein, DRUCKFELDER, getBriefkopf, getBriefkopfAenderungen, getDruckstamm, getTextbausteinAenderungen, getTextbausteine, logoUrl, logoVorpruefung, musterUrl, PLATZ, sichereTextbaustein, SPRACHE,
  UMFANG, updateBriefkopf, updateLogo, type Belegsprache, type Briefkopf, type Briefkopfformular, type Druckstamm, type Musterumfang, type Textbaustein, type Textplatz,
} from '../lib/druck'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }
type Feldfehler = Readonly<Record<string, string | undefined>>
const auswahl = (texte: Readonly<Record<string, string>>) => Object.entries(texte).map(([wert, text]) => ({ wert, text }))
const SPRACHEN = auswahl(SPRACHE)
const PLAETZE = auswahl(PLATZ)
const UMFAENGE = auswahl(UMFANG)

/**
 * Briefkopf und Textbausteine der Belege (OVT1), je Mandant. Das Programm schlägt keine Firmenangaben vor; was auf einem Beleg stehen muss,
 * prüft der Betrieb. Das Muster zeigt den gesicherten Stand mit erfundenen Positionen.
 */
export function BelegvorlagenPage() {
  const [kopf, setKopf] = useState<Briefkopf | null>(null)
  const [stamm, setStamm] = useState<Druckstamm | null>(null)
  const [texte, setTexte] = useState<Textbaustein[] | null>(null)
  const [stand, setStand] = useState(0)
  const { form, setForm, laden, geaendert } = useFormular<Briefkopfformular>(() => alsFormular(null))
  useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [offen, setOffen] = useState<{ t: Textbaustein | null } | null>(null)
  const [verlauf, setVerlauf] = useState<Textbaustein | null>(null)
  const logowahl = useRef<HTMLInputElement>(null)

  const zeige = useCallback((b: Briefkopf) => { setKopf(b); laden(alsFormular(b)) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getDruckstamm(ctrl.signal), getBriefkopf(ctrl.signal)]).then(
      ([s, b]) => { setStamm(s); zeige(b) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Briefkopf nicht geladen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
  }, [zeige])
  useEffect(() => {
    const ctrl = new AbortController()
    getTextbausteine(ctrl.signal).then(setTexte, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Textbausteine nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])

  const ausfuehren = async (titel: string, aktion: () => Promise<Meldung>) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      setMeldung(await aktion())
      setStand((s) => s + 1)
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? `${titel}: Konflikt.` : `${titel}.`, text: fehlertext(e) })
    } finally {
      setLaeuft(false)
    }
  }
  const sichern = () => {
    if (!kopf) return
    // Wer den Zusatz ändert, hat ihn geprüft.
    const alt = alsFormular(kopf)
    void ausfuehren('Nicht gesichert', async () => {
      zeige(await updateBriefkopf(form, kopf.zusatzPruefen && form.zusatz === alt.zusatz && form.zusatzEn === alt.zusatzEn, kopf.version))
      setFehler({})
      return { tone: 'positive', title: 'Briefkopf gesichert.', text: 'Er gilt für jeden Beleg ab jetzt; ausgegebene Belege bleiben, wie sie sind.' }
    })
  }
  const zusatzGeprueft = () => {
    if (!kopf) return
    void ausfuehren('Nicht gesichert', async () => {
      zeige(await updateBriefkopf(form, false, kopf.version))
      return { tone: 'positive', title: 'Zusatz geprüft.', text: 'Er steht weiter im Seitenfuß.' }
    })
  }
  // Das Logo wird sofort gesichert; Eingaben im Formular bleiben stehen.
  const neuesLogo = (datei: File | undefined) => {
    if (!datei) return
    const falsch = logoVorpruefung(datei, stamm)
    setFehler((f) => ({ ...f, logo: falsch ?? undefined }))
    if (falsch) return
    void ausfuehren('Logo nicht gesichert', async () => {
      const b = await updateLogo(datei, kopf?.logo?.version ?? 0)
      setKopf((k) => (k ? { ...k, logo: b.logo } : b))
      return { tone: 'positive', title: 'Logo gesichert.', text: datei.name }
    })
  }
  const logoWeg = async (version: number) => {
    if (!(await bestaetige({ titel: 'Logo entfernen?', text: 'Neue Belege zeigen dann nur den Namen der Firma.', aktion: 'Entfernen' }))) return
    void ausfuehren('Logo nicht entfernt', async () => {
      await deleteLogo(version)
      setKopf((k) => (k ? { ...k, logo: null } : k))
      return { tone: 'positive', title: 'Logo entfernt.', text: '' }
    })
  }
  const textWeg = async (t: Textbaustein) => {
    if (!(await bestaetige({ titel: `Textbaustein ${t.kennung} löschen?`, text: `${t.bezeichnung} (${SPRACHE[t.sprache]}). Ausgegebene Belege behalten ihren Text.`, aktion: 'Löschen' }))) return
    void ausfuehren('Nicht gelöscht', async () => {
      await deleteTextbaustein(t)
      setVerlauf(null)
      return { tone: 'positive', title: `Textbaustein ${t.kennung} gelöscht.`, text: t.bezeichnung }
    })
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !document.querySelector('dialog[open]')) { e.preventDefault(); sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  // Sprungziel aus einer Fehlermeldung (`?feld=`): einmal, sobald der Briefkopf da ist.
  const ziel = useRef(new URLSearchParams(window.location.hash.split('?')[1] ?? '').get('feld'))
  const bereit = kopf !== null
  useEffect(() => {
    if (!bereit || !ziel.current) return
    fokussiereFeld(`bv-${ziel.current}`)
    ziel.current = null
  }, [bereit])
  const vId = verlauf?.id
  const ladeVerlauf = useCallback((signal: AbortSignal) => (vId ? getTextbausteinAenderungen(vId, signal) : getBriefkopfAenderungen(signal)), [vId])

  const setze = (aenderung: Partial<Briefkopfformular>, feld: string) => { setForm((f) => ({ ...f, ...aenderung })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const mehrzeilig = (id: string, label: string, wert: string, zeilen: number, maxLength: number, onWert: (w: string) => void, hint?: string) => (
    <Field id={`bv-${id}`} label={label} error={fehler[id]} hint={hint}>
      <textarea id={`bv-${id}`} className="tw-input" rows={zeilen} maxLength={maxLength} value={wert} onChange={(e) => onWert(e.target.value)} {...fieldAria(`bv-${id}`, fehler[id], hint)} />
    </Field>
  )
  const logo = kopf?.logo ?? null

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Briefkopf und Textbausteine</h1>
          <p className="tw-objhead-sub">Gelten für alle Belege dieses Mandanten; Anschrift, Pflichtangaben und Bank stehen in den <a className="tw-link" href="#/firmendaten">Firmendaten</a>, die Angaben zum Artikel in den <a className="tw-link" href="#/belegangaben">Belegangaben</a></p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn tw-btn-emphasized" disabled={!kopf || laeuft} onClick={sichern}>Briefkopf sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <MessageStrip tone="information" title="Fachkundig prüfen.">Welche Angaben Pflicht sind, zeigt die Prüfliste in den Firmendaten. Wortlaut der Texte und Aufbewahrung legt dieses Programm nicht fest. Bitte vor dem ersten echten Beleg prüfen lassen.</MessageStrip>
        {kopf?.zusatzPruefen ? (
          <MessageStrip tone="warning" title="Früheren Seitenfuß prüfen." actions={<button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={zusatzGeprueft}>Geprüft</button>}>
            Firma, Anschrift, Register und Bank kommen jetzt aus den <a className="tw-link" href="#/firmendaten">Firmendaten (OX02)</a>. Der bisherige freie Text steht im Zusatz und kann deshalb doppelt sein. Bitte kürzen und sichern.
          </MessageStrip>
        ) : null}
        <div className="tw-bv-raster">
          <Card title="Briefkopf" id="card-bv-kopf">
            <div className="tw-frage-formular tw-form">
              <div className="tw-form-grid">
                <Field id="bv-absenderzeile" label="Absenderzeile über der Anschrift" error={fehler.absenderzeile} hint="Leer: Firma und Anschrift aus den Firmendaten">
                  <input id="bv-absenderzeile" className="tw-input" maxLength={120} autoComplete="off" value={form.absenderzeile} onChange={(e) => setze({ absenderzeile: e.target.value }, 'absenderzeile')} {...fieldAria('bv-absenderzeile', fehler.absenderzeile, 'x')} />
                </Field>
                <div className="tw-bv-logo" role="group" aria-label="Logo">
                  <span className="tw-label">Logo</span>
                  {logo ? <img src={logoUrl(logo)} alt={`Logo ${logo.dateiname}`} /> : <p className="tw-muted">Kein Logo: oben steht der Name der Firma.</p>}
                  <div className="tw-form-row">
                    <input ref={logowahl} type="file" hidden accept=".png,.jpg,.jpeg,image/png,image/jpeg" aria-label="Logodatei wählen" data-testid="bv-logo" onChange={(e) => { const d = e.target.files?.[0]; e.target.value = ''; neuesLogo(d) }} />
                    <button type="button" className="tw-btn" disabled={!kopf || laeuft} onClick={() => logowahl.current?.click()}>{logo ? 'Logo tauschen' : 'Logo wählen'}</button>
                    {logo ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={laeuft} onClick={() => void logoWeg(logo.version)}>Logo entfernen</button> : null}
                  </div>
                  {fehler.logo ? <p className="tw-msg tw-msg-error" role="alert">{fehler.logo}</p> : <p className="tw-msg">{`PNG oder JPEG, bis ${stamm?.logo.maxKante ?? 2000} Bildpunkte je Kante; wird sofort gesichert`}</p>}
                </div>
                {mehrzeilig('kopfzeilen', 'Zeilen neben dem Logo', form.kopfzeilen, 4, 300, (w) => setze({ kopfzeilen: w }, 'kopfzeilen'))}
              </div>
              <div className="tw-form-grid">
                {mehrzeilig('zusatz', 'Zusatz im Seitenfuß', form.zusatz, 5, 1300, (w) => setze({ zusatz: w }, 'zusatz'), 'Steht unter den Angaben aus den Firmendaten')}
                {mehrzeilig('zusatzEn', 'Zusatz für englische Belege', form.zusatzEn, 5, 1300, (w) => setze({ zusatzEn: w }, 'zusatzEn'), 'Nötig, sobald es einen deutschen gibt: Ohne Übersetzung gibt es keinen endgültigen englischen Beleg')}
              </div>
            </div>
          </Card>
          <Muster stand={`${kopf?.version ?? 0}-${logo?.version ?? 0}-${stand}`} ungesichert={geaendert} bereit={kopf !== null} />
        </div>
        <Card title="Textbausteine" id="card-bv-texte" actions={<button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen({ t: null })}>Textbaustein hinzufügen</button>}>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="card-bv-texte">
              <thead><tr><th scope="col">Kennung</th><th scope="col">Bezeichnung</th><th scope="col">Stelle</th><th scope="col">Sprache</th><th scope="col">Nur für Kunde</th><th scope="col">Text</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
              <tbody>
                {(texte ?? []).map((t) => {
                  const name = `${t.kennung} ${SPRACHE[t.sprache]}`
                  return (
                    <tr key={t.id}>
                      <td className="tw-mono tw-nowrap">{t.kennung}</td>
                      <td className="tw-cell-wrap">{t.bezeichnung}{t.vorgabe ? <> <StatusBadge tone="information">Vorgabe</StatusBadge></> : null}</td>
                      <td>{PLATZ[t.platz]}</td>
                      <td>{SPRACHE[t.sprache]}</td>
                      <td className="tw-cell-wrap">{t.partner ? `${t.partner} ${t.partnername ?? ''}` : '–'}</td>
                      <td className="tw-bv-text">{t.text}</td>
                      <td className="tw-end tw-nowrap">
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Änderungen ${name}`} aria-pressed={vId === t.id} onClick={() => setVerlauf(vId === t.id ? null : t)}>Änderungen</button>
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${name} ändern`} onClick={() => setOffen({ t })}>Ändern</button>
                        <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${name} löschen`} onClick={() => void textWeg(t)}>Löschen</button>
                      </td>
                    </tr>
                  )
                })}
                {texte?.length === 0 ? <tr><td colSpan={7} className="tw-muted">Noch keine.</td></tr> : null}
              </tbody>
            </table>
          </div>
        </Card>
        <p className="tw-caption">{verlauf ? `Änderungen am Textbaustein ${verlauf.kennung} (${SPRACHE[verlauf.sprache]})` : 'Änderungen an Briefkopf und Logo'}</p>
        <Aenderungen laden={ladeVerlauf} stand={`${vId ?? 'kopf'}-${stand}`} namen={DRUCKFELDER} />
      </div>
      {offen ? (
        <Textdialog t={offen.t} stamm={stamm} onAbbruch={() => setOffen(null)}
          onFertig={(t) => { setOffen(null); setMeldung({ tone: 'positive', title: `Textbaustein ${t.kennung} gesichert.`, text: t.bezeichnung }); setStand((s) => s + 1) }} />
      ) : null}
    </div>
  )
}

/** Muster-Beleg vom Server, wie ihn der Kunde bekäme; nur der gesicherte Stand. */
function Muster({ stand, ungesichert, bereit }: { stand: string; ungesichert: boolean; bereit: boolean }) {
  const [sprache, setSprache] = useState<Belegsprache>('De')
  const [umfang, setUmfang] = useState<Musterumfang>('Kurz')
  const url = musterUrl(sprache, umfang)
  return (
    <Card title="Muster-Beleg" id="card-bv-muster" className="tw-bv-muster" actions={<a className="tw-btn tw-btn-transparent" href={url} target="_blank" rel="noopener noreferrer">Eigenes Fenster</a>}>
      <div className="tw-form-row">
        <Field id="bv-umfang" label="Umfang"><Auswahlliste id="bv-umfang" value={umfang} onChange={(e) => setUmfang(e.target.value as Musterumfang)} eintraege={UMFAENGE} /></Field>
        <Field id="bv-sprache" label="Sprache"><Auswahlliste id="bv-sprache" value={sprache} onChange={(e) => setSprache(e.target.value as Belegsprache)} eintraege={SPRACHEN} /></Field>
      </div>
      <p className="tw-caption" role="status">{ungesichert ? 'Zeigt den gesicherten Stand, nicht die Eingaben links.' : 'Mit erfundenen Positionen und als Muster gekennzeichnet; wird nicht abgelegt.'}</p>
      {navigator.pdfViewerEnabled === false ? <p className="tw-muted">Dieser Browser zeigt keine PDF an. Bitte im eigenen Fenster öffnen.</p>
        : bereit ? <iframe key={`${stand}-${url}`} className="tw-bv-rahmen" title="Muster-Beleg" src={`${url}#view=FitH`} referrerPolicy="no-referrer" /> : null}
    </Card>
  )
}

function Textdialog({ t, stamm, onFertig, onAbbruch }: { t: Textbaustein | null; stamm: Druckstamm | null; onFertig: (t: Textbaustein) => void; onAbbruch: () => void }) {
  const [f, setF] = useState({ kennung: t?.kennung ?? '', platz: t?.platz ?? ('Kopf' as Textplatz), sprache: t?.sprache ?? ('De' as Belegsprache), bezeichnung: t?.bezeichnung ?? '', text: t?.text ?? '', partner: t?.partner ?? '', vorgabe: t?.vorgabe ?? false })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [sichert, setSichert] = useState(false)
  const setze = (neu: Partial<typeof f>) => { setF((x) => ({ ...x, ...neu })); setFehler((x) => ({ ...x, ...Object.fromEntries(Object.keys(neu).map((k) => [k, undefined])) })) }
  const sichern = async () => {
    if (sichert) return
    setSichert(true)
    try {
      onFertig(await sichereTextbaustein(t?.id ?? null, { ...f, vorgabe: f.vorgabe && f.platz !== 'Position', partner: f.partner || null, belegart: t?.belegart ?? stamm?.belegarten[0]?.wert ?? 'Angebot', version: t?.version ?? 0 }))
    } catch (e) {
      mitFehlerfokus(() => setFehler(e instanceof ApiError ? e.fields : {}))
      setMeldung(fehlertext(e))
      setSichert(false)
    }
  }
  const satz = stamm?.saetze.find((s) => s.platz === f.platz)
  const platzhalter = satz ? [] : (stamm?.platzhalter ?? []).map((p) => `{${p}}`)
  const werk = satz ? (f.sprache === 'De' ? satz.de : satz.en) : null
  const texthinweis = satz ? (werk ? `Ohne Baustein steht dort: „${werk}“` : 'Ohne Baustein fehlt der Satz im Beleg') : platzhalter.length > 0 ? `Platzhalter: ${platzhalter.join(' ')}` : undefined
  return (
    <Dialog id="textbaustein" formular titel={t ? `${t.kennung} ändern` : 'Textbaustein hinzufügen'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Field id="tb-kennung" label="Kennung" required error={fehler.kennung} hint={t ? 'Beim Ändern fest' : 'In beiden Sprachen gleich'}>
            <input id="tb-kennung" className="tw-input tw-mono" maxLength={20} autoComplete="off" value={f.kennung} readOnly={t !== null} data-startfokus={t ? undefined : true} aria-required="true" onChange={(e) => setze({ kennung: e.target.value })} {...fieldAria('tb-kennung', fehler.kennung, 'x')} />
          </Field>
          <Field id="tb-sprache" label="Sprache" required error={fehler.sprache}>
            <Auswahlliste id="tb-sprache" value={f.sprache} disabled={t !== null} onChange={(e) => setze({ sprache: e.target.value as Belegsprache })} eintraege={SPRACHEN} />
          </Field>
          <Field id="tb-bezeichnung" label="Bezeichnung" required error={fehler.bezeichnung}>
            <input id="tb-bezeichnung" className="tw-input" maxLength={100} autoComplete="off" value={f.bezeichnung} data-startfokus={t ? true : undefined} aria-required="true" onChange={(e) => setze({ bezeichnung: e.target.value })} {...fieldAria('tb-bezeichnung', fehler.bezeichnung)} />
          </Field>
          <Field id="tb-platz" label="Stelle im Beleg" required error={fehler.platz}>
            <Auswahlliste id="tb-platz" value={f.platz} onChange={(e) => { const platz = e.target.value as Textplatz; setze({ platz, ...(stamm?.saetze.some((s) => s.platz === platz) ? { vorgabe: true } : {}) }) }} eintraege={PLAETZE} />
          </Field>
          <Field id="tb-text" label="Text" required wide error={fehler.text} hint={texthinweis}>
            <textarea id="tb-text" className="tw-input" rows={satz ? 3 : 7} maxLength={satz ? 500 : 4000} value={f.text} aria-required="true" onChange={(e) => setze({ text: e.target.value })} {...fieldAria('tb-text', fehler.text, texthinweis)} />
          </Field>
          <Partnerwahl id="tb-partner" label="Nur für Kunde" rolle="Kunde" anlegen={false} value={f.partner} error={fehler.partner} hint="Leer: für alle" onChange={(n) => setze({ partner: n })} />
        </div>
        <div className="tw-checks">
          <label className="tw-check"><input type="checkbox" checked={f.vorgabe && f.platz !== 'Position'} disabled={f.platz === 'Position'} onChange={(e) => setze({ vorgabe: e.target.checked })} />Vorgabe: steht von selbst im neuen Beleg und löst die bisherige ab</label>
        </div>
        {fehler.vorgabe ? <p className="tw-msg tw-msg-error" role="alert">{fehler.vorgabe}</p> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}
