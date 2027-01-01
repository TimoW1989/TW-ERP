import { useEffect, useState } from 'react'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { addDays, formatDate, formatTag, isoDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { beurteile, getPersonen, MASSNAHMENART, MASSNAHMENSTATUS, massnahmenschritt, REKLAMATION, sichereMassnahme, type Massnahme, type Reklamation } from '../../lib/qualitaet'
import { bestaetige } from '../../lib/rueckfrage'

export type Schritt = (was: (r: Reklamation) => Promise<Reklamation>, titel: string, ablehnen: string) => Promise<boolean>
const ARTEN = Object.entries(MASSNAHMENART).map(([wert, text]) => ({ wert, text }))

/** Maßnahmen mit Verantwortlichem und Frist; jede ist für die Person eine Aufgabe, und wenn es vereinbart ist, prüft später jemand die Wirkung. */
export function Massnahmenkarte({ r, nurAnzeigen, laeuft, tue, onNeu }: { r: Reklamation; nurAnzeigen: boolean; laeuft: boolean; tue: Schritt; /** Neuer Stand aus einem Dialog. */ onNeu: (r: Reklamation, titel: string) => void }) {
  const offen = r.status === 'Offen' && !nurAnzeigen
  const bearbeiten = useDarf()(REKLAMATION) && offen
  const [dialog, setDialog] = useState<{ m: Massnahme | null } | null>(null)
  const [pruefen, setPruefen] = useState<Massnahme | null>(null)
  const entfalle = async (m: Massnahme) => {
    if (await bestaetige({ titel: `Maßnahme ${m.nr} entfällt?`, text: 'Sie bleibt als entfallen stehen, die Aufgabe dazu verschwindet.', aktion: 'Entfällt' })) await tue((x) => massnahmenschritt(x, m.nr, 'entfallen'), `Maßnahme ${m.nr} entfällt.`, 'Nicht geändert.')
  }
  return (
    <Card title="Maßnahmen" id="card-qr-massnahmen" actions={bearbeiten ? <button type="button" className="tw-btn" onClick={() => setDialog({ m: null })}>Maßnahme hinzufügen</button> : undefined}>
      {r.massnahmen.length === 0 ? <p className="tw-muted">Noch keine. Mit einer Sofortmaßnahme beginnen, z. B. Bestand prüfen.</p> : (
        <ul className="tw-list-plain tw-qm-entscheide">
          {r.massnahmen.map((m) => (
            <li key={m.nr}>
              <div className="tw-qm-entscheid">
                <strong>{`${m.nr}. ${MASSNAHMENART[m.art]}`}</strong>
                <StatusBadge tone={m.ueberfaellig ? 'negative' : MASSNAHMENSTATUS[m.status].tone}>{m.ueberfaellig ? `${MASSNAHMENSTATUS[m.status].text}, überfällig` : MASSNAHMENSTATUS[m.status].text}</StatusBadge>
                {m.status === 'Offen' && offen && (bearbeiten || m.mir) ? <button type="button" className={m.mir ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft} aria-label={`Maßnahme ${m.nr} erledigt`} onClick={() => void tue((x) => massnahmenschritt(x, m.nr, 'erledigt'), `Maßnahme ${m.nr} ist erledigt.`, 'Nicht gemeldet.')}>Erledigt</button> : null}
                {m.status === 'Offen' && bearbeiten ? <><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Maßnahme ${m.nr} ändern`} onClick={() => setDialog({ m })}>Ändern</button><button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`Maßnahme ${m.nr} entfällt`} onClick={() => void entfalle(m)}>Entfällt</button></> : null}
                {m.status === 'Pruefen' && bearbeiten ? <button type="button" className="tw-btn" disabled={laeuft} aria-label={`Wirkung von Maßnahme ${m.nr} eintragen`} onClick={() => setPruefen(m)}>Hat sie gewirkt?</button> : null}
              </div>
              <p className="tw-of-text">{m.text}</p>
              {m.pruefergebnis ? <p className="tw-of-text">{`Wirkung: ${m.pruefergebnis}`}</p> : null}
              <p className="tw-caption">{[
                m.erledigtAm ? `erledigt ${formatTag(m.erledigtAm)}${m.erledigtVon ? ` von ${m.erledigtVon}` : ''}` : `${m.person ?? 'niemand'}, bis ${formatDate(m.frist)}`,
                m.geprueftAm ? `geprüft ${formatTag(m.geprueftAm)}${m.geprueftVon ? ` von ${m.geprueftVon}` : ''}` : m.pruefenAm && m.status !== 'Entfallen' ? `Wirkung prüfen ab ${formatDate(m.pruefenAm)}` : null,
              ].filter(Boolean).join(' · ')}</p>
            </li>
          ))}
        </ul>
      )}
      {dialog ? <Massnahmendialog r={r} m={dialog.m} onAbbruch={() => setDialog(null)} onFertig={(x, titel) => { setDialog(null); onNeu(x, titel) }} /> : null}
      {pruefen ? <Pruefdialog r={r} m={pruefen} onAbbruch={() => setPruefen(null)} onFertig={(x, titel) => { setPruefen(null); onNeu(x, titel) }} /> : null}
    </Card>
  )
}

interface Dialogeigenschaften { r: Reklamation; onFertig: (r: Reklamation, titel: string) => void; onAbbruch: () => void }

function Massnahmendialog({ r, m, onFertig, onAbbruch }: Dialogeigenschaften & { m: Massnahme | null }) {
  const [form, setForm] = useState(() => ({ art: m?.art ?? (r.massnahmen.some((x) => x.art === 'Sofort') ? 'Abstellen' : 'Sofort') as string, text: m?.text ?? '', person: m?.personId ?? '', frist: m?.frist ?? '', pruefenAm: m?.pruefenAm ?? '' }))
  const [personen, setPersonen] = useState<readonly { wert: string; text: string }[]>([])
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getPersonen(ctrl.signal).then((p) => setPersonen(p.map((x) => ({ wert: x.id, text: x.name }))), (e: unknown) => { if (!ctrl.signal.aborted) setMeldung(fehlertext(e)) })
    return () => ctrl.abort()
  }, [])
  const setze = (teil: Partial<typeof form>) => { setForm((f) => ({ ...f, ...teil })); setFehler({}) }
  const pruefbar = form.art !== 'Sofort'
  const sichern = async () => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      onFertig(await sichereMassnahme(r, m?.nr ?? null, { art: form.art, text: form.text.trim(), person: form.person || null, frist: form.frist || null, pruefenAm: pruefbar ? form.pruefenAm || null : null }), m ? `Maßnahme ${m.nr} geändert.` : 'Maßnahme angelegt.')
    } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
      else setMeldung(fehlertext(e))
      setLaeuft(false)
    }
  }
  // Wer erst beim Speichern ein Datum für die Prüfung sucht, vergisst sie: Vorschlag aus der Einstellung, sobald die Frist steht.
  const setzeFrist = (frist: string) => setze({ frist, ...(!m && frist ? { pruefenAm: addDays(frist, r.wirksamkeitTage) } : {}) })
  return (
    <Dialog id="qr-massnahme" formular titel={m ? `Maßnahme ${m.nr} ändern` : 'Maßnahme hinzufügen'} onAbbruch={onAbbruch}>
      <form className="tw-form" aria-label="Maßnahme" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Field id="qr-m-text" label="Was ist zu tun?" required wide error={fehler.text}><textarea id="qr-m-text" data-startfokus className="tw-input tw-qm-text" rows={2} maxLength={2000} aria-required="true" value={form.text} onChange={(e) => setze({ text: e.target.value })} {...fieldAria('qr-m-text', fehler.text)} /></Field>
          <Field id="qr-m-art" label="Wozu" error={fehler.art}><Auswahlliste id="qr-m-art" value={form.art} eintraege={ARTEN} onChange={(e) => setze({ art: e.target.value })} {...fieldAria('qr-m-art', fehler.art)} /></Field>
          <Field id="qr-m-person" label="Wer" required error={fehler.person}><Auswahlliste id="qr-m-person" filter leer="Bitte wählen" keineTreffer="Niemand gefunden." value={form.person} eintraege={m?.personId && !personen.some((p) => p.wert === m.personId) ? [{ wert: m.personId, text: m.person ?? '' }, ...personen] : personen} onChange={(e) => setze({ person: e.target.value })} {...fieldAria('qr-m-person', fehler.person)} /></Field>
          <Field id="qr-m-frist" label="Bis" required error={fehler.frist}><input id="qr-m-frist" className="tw-input" type="date" min={m ? undefined : isoDate(new Date())} aria-required="true" value={form.frist} onChange={(e) => setzeFrist(e.target.value)} {...fieldAria('qr-m-frist', fehler.frist)} /></Field>
          {pruefbar ? <Field id="qr-m-pruefen" label="Wirkung prüfen ab" error={fehler.pruefenAm} hint="Leer heißt: nicht prüfen"><input id="qr-m-pruefen" className="tw-input" type="date" value={form.pruefenAm} onChange={(e) => setze({ pruefenAm: e.target.value })} {...fieldAria('qr-m-pruefen', fehler.pruefenAm, 'hint')} /></Field> : null}
        </div>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button></div>
      </form>
    </Dialog>
  )
}

function Pruefdialog({ r, m, onFertig, onAbbruch }: Dialogeigenschaften & { m: Massnahme }) {
  const [ergebnis, setErgebnis] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async (wirksam: boolean) => {
    if (laeuft) return
    if (!ergebnis.trim()) { setFehler('Bitte kurz schreiben, woran Sie das sehen.'); document.getElementById('qr-wirkung')?.focus(); return }
    setLaeuft(true)
    setMeldung(null)
    try { onFertig(await beurteile(r, m.nr, wirksam, ergebnis.trim()), wirksam ? `Maßnahme ${m.nr} hat gewirkt.` : `Maßnahme ${m.nr} hat nicht gewirkt. Bitte eine andere anlegen.`) } catch (e) { setMeldung(fehlertext(e)); setLaeuft(false) }
  }
  return (
    <Dialog id="qr-pruefen" formular titel={`Hat Maßnahme ${m.nr} gewirkt?`} text={m.text} onAbbruch={onAbbruch}>
      <div className="tw-form">
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <Field id="qr-wirkung" label="Woran sehen Sie das?" required wide error={fehler}><textarea id="qr-wirkung" data-startfokus className="tw-input tw-qm-text" rows={2} maxLength={2000} aria-required="true" placeholder="z. B. drei Lose ohne Fehler geprüft" value={ergebnis} onChange={(e) => { setErgebnis(e.target.value); setFehler(null) }} {...fieldAria('qr-wirkung', fehler)} /></Field>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sichern(false)}>Nein</button><button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void sichern(true)}>Ja, sie wirkt</button></div>
      </div>
    </Dialog>
  )
}
