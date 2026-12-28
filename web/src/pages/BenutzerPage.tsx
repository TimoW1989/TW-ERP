import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Suchfeld, Trefferzahl } from '../components/Liste'
import { Anmeldungen } from '../components/Anmeldungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, type MandantInfo, fehlertext } from '../lib/api'
import {
  createBenutzer, deleteBenutzer, entsperren, getBenutzer, getBenutzerliste, getRollen, getVerwalteteMandanten, setzePasswort, updateBenutzer,
  type Benutzer, type BenutzerEingabe, type Rolle,
} from '../lib/benutzer'
import { useDarf, useIch } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'
import { sucher } from '../lib/suche'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { useObjektname } from '../lib/objektname'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'

const zeit = (iso: string | null) => (iso ? new Date(iso).toLocaleString('de-DE', { dateStyle: 'short', timeStyle: 'short' }) : '–')

export function benutzerStatus(b: Pick<Benutzer, 'aktiv' | 'gesperrt' | 'passwortWechselNoetig'>): { text: string; ton: 'positive' | 'negative' | 'warning' | 'neutral' } {
  if (!b.aktiv) return { text: 'Deaktiviert', ton: 'neutral' }
  if (b.gesperrt) return { text: 'Gesperrt', ton: 'negative' }
  if (b.passwortWechselNoetig) return { text: 'Startpasswort', ton: 'warning' }
  return { text: 'Aktiv', ton: 'positive' }
}

/** Benutzer (SU01): Liste aller Benutzer der Mandanten, die man verwaltet. */
export function BenutzerlistePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const [liste, setListe] = useState<Benutzer[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const darf = useDarf()

  useEffect(() => {
    const ctrl = new AbortController()
    getBenutzerliste(ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [])

  const sichtbar = useMemo(() => {
    const trifft = sucher(suche)
    return (liste ?? []).filter((b) => trifft(b.anmeldename, b.name))
  }, [liste, suche])

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Benutzer</h1>
          <p className="tw-objhead-sub">Anmeldung, Mandanten und Rollen</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'rollen' })}>Rollen</a>
          {darf('system.benutzer.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'benutzer-detail', id: 'neu' })}>Benutzer anlegen</button>
          ) : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="su01-suche" placeholder="Anmeldename oder Name" value={suche} onChange={setSuche} treffer={sichtbar} onOeffne={(b) => onOpen({ page: 'benutzer-detail', id: b.id })} />
          <Trefferzahl sichtbar={sichtbar.length} gesamt={liste?.length ?? null} mehrzahl="Benutzern" einzahl="Benutzer" />
        </div>
        <section className="tw-card" aria-labelledby="su01-titel">
          <h2 id="su01-titel" className="tw-visually-hidden">Benutzerliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="su01-titel">
            <thead>
              <tr>
                <th scope="col">Anmeldename</th>
                <th scope="col">Name</th>
                <th scope="col">Rollen je Mandant</th>
                <th scope="col">Status</th>
                <th scope="col">Letzte Anmeldung</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((b) => {
                const st = benutzerStatus(b)
                return (
                  <tr key={b.id} className="tw-row-link">
                    <td><a className="tw-link tw-mono" href={hrefFor({ page: 'benutzer-detail', id: b.id })}>{b.anmeldename}</a></td>
                    <td>{b.name}{b.systemverwalter ? <span className="tw-caption"> · Systemverwalter</span> : null}</td>
                    <td>{b.mandanten.map((m) => `${m.nummer}: ${m.rollen.map((r) => r.name).join(', ') || 'keine Rolle'}`).join(' · ') || '–'}</td>
                    <td><StatusBadge tone={st.ton}>{st.text}</StatusBadge></td>
                    <td>{zeit(b.letzteAnmeldung)}</td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

interface Formular { anmeldename: string; name: string; email: string; telefon: string; startpasswort: string; aktiv: boolean; systemverwalter: boolean; standardMandant: string; rollen: Record<string, string[]> }

const LEER: Formular = { anmeldename: '', name: '', email: '', telefon: '', startpasswort: '', aktiv: true, systemverwalter: false, standardMandant: '', rollen: {} }

function ausBenutzer(b: Benutzer): Formular {
  return {
    anmeldename: b.anmeldename, name: b.name, email: b.email ?? '', telefon: b.telefon ?? '', startpasswort: '', aktiv: b.aktiv, systemverwalter: b.systemverwalter,
    standardMandant: b.standardMandant ?? '', rollen: Object.fromEntries(b.mandanten.map((m) => [m.nummer, m.rollen.map((r) => r.id)])),
  }
}

/** Zugeordnete Mandanten ohne Rolle: Dort meldet sich der Benutzer an und darf nichts. */
export const ohneRolle = (rollen: Record<string, readonly unknown[]>): string[] => Object.keys(rollen).filter((n) => rollen[n]?.length === 0).sort()

/** Eingabe für den Server: nur Mandanten, die man sieht; ein Mandant ohne Rolle bleibt zugeordnet. */
export function benutzerEingabe(f: Formular, version: number, neu: boolean): BenutzerEingabe {
  return {
    anmeldename: neu ? f.anmeldename.trim() : undefined,
    name: f.name.trim(),
    email: f.email.trim() || null,
    telefon: f.telefon.trim() || null,
    startpasswort: neu ? f.startpasswort : undefined,
    aktiv: f.aktiv,
    systemverwalter: f.systemverwalter,
    standardMandant: f.standardMandant || null,
    mandanten: Object.entries(f.rollen).map(([nummer, rollen]) => ({ nummer, rollen })),
    version,
  }
}

/** Benutzer anlegen oder ändern (SU01): Stammdaten, Mandanten mit Rollen, Passwort setzen, entsperren, löschen. */
export function BenutzerPage({ id, onOpen }: { id: string; onOpen: (r: Route) => void }) {
  const neu = id === 'neu'
  const ich = useIch()
  const darf = useDarf()
  const [benutzer, setBenutzer] = useState<Benutzer | null>(null)
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<Formular>(() => LEER)
  const [mandanten, setMandanten] = useState<MandantInfo[]>([])
  const [rollen, setRollen] = useState<Rolle[]>([])
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  const [passwort, setPasswort] = useState('')
  // Erst nach dem Laden änderbar: sonst überschriebe die Antwort des Servers frühe Eingaben.
  const schreiben = darf(neu ? 'system.benutzer.anlegen' : 'system.benutzer.aendern') && (neu || benutzer !== null)
  const freigeben = useUngesichert(geaendert || passwort !== '')

  useEffect(() => {
    const ctrl = new AbortController()
    const fehler = (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ ok: false, text: fehlertext(e) }) }
    getVerwalteteMandanten(ctrl.signal).then((m) => {
      setMandanten(m)
      const einziger = m.length === 1 ? m[0]?.nummer : undefined
      // Nur einen Mandanten zum Verwalten: gleich zuordnen (Eingaben, die schon gemacht sind, bleiben).
      if (neu && einziger) vorbelegen((f) => (Object.keys(f.rollen).length ? f : { ...f, rollen: { [einziger]: [] }, standardMandant: f.standardMandant || einziger }))
    }, fehler)
    getRollen(ctrl.signal).then(setRollen, fehler)
    if (!neu) getBenutzer(id, ctrl.signal).then((b) => { setBenutzer(b); laden(ausBenutzer(b)) }, fehler)
    return () => ctrl.abort()
  }, [id, neu, laden, vorbelegen])

  const setze = <K extends keyof Formular>(k: K, v: Formular[K]) => { setForm({ ...form, [k]: v }); setFelder({ ...felder, [k]: '' }) }
  const zugeordnet = (nummer: string) => nummer in form.rollen
  const mandantSchalten = (nummer: string, an: boolean) => {
    const r = { ...form.rollen }
    if (an) r[nummer] = []
    else delete r[nummer]
    setForm({ ...form, rollen: r, standardMandant: !an && form.standardMandant === nummer ? '' : form.standardMandant })
  }
  const rolleSchalten = (nummer: string, rolle: string, an: boolean) => {
    const alt = form.rollen[nummer] ?? []
    setForm({ ...form, rollen: { ...form.rollen, [nummer]: an ? [...alt, rolle] : alt.filter((x) => x !== rolle) } })
  }

  const fehlerAnzeigen = (e: unknown) => {
    mitFehlerfokus(() => setFelder(e instanceof ApiError ? e.fields : {}))
    setMeldung({ ok: false, text: fehlertext(e) })
  }

  const sichern = async () => {
    try {
      const b = neu ? await createBenutzer(benutzerEingabe(form, 0, true)) : await updateBenutzer(id, benutzerEingabe(form, benutzer?.version ?? 0, false))
      setBenutzer(b)
      laden(ausBenutzer(b))
      setFelder({})
      setMeldung({ ok: true, text: neu ? `Benutzer ${b.anmeldename} angelegt. Beim ersten Anmelden muss er ein eigenes Passwort vergeben.` : 'Gesichert.' })
      if (neu) onOpen({ page: 'benutzer-detail', id: b.id })
    } catch (e) {
      fehlerAnzeigen(e)
    }
  }

  const loeschen = async () => {
    if (!benutzer || !(await bestaetige({ titel: `Benutzer ${benutzer.anmeldename} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteBenutzer(benutzer.id, benutzer.version)
      freigeben()
      meldeNachWechsel(`Benutzer ${benutzer.anmeldename} gelöscht.`)
      onOpen({ page: 'benutzer' })
    } catch (e) {
      fehlerAnzeigen(e)
    }
  }

  const passwortSetzen = async () => {
    if (!benutzer) return
    try {
      const b = await setzePasswort(benutzer.id, passwort)
      setBenutzer(b)
      setPasswort('')
      setFelder({})
      setMeldung({ ok: true, text: 'Startpasswort gesetzt. Der Benutzer muss es beim nächsten Anmelden ändern.' })
    } catch (e) {
      fehlerAnzeigen(e)
    }
  }

  const entsperre = async () => {
    if (!benutzer) return
    try {
      const b = await entsperren(benutzer.id)
      setBenutzer(b)
      setMeldung({ ok: true, text: 'Entsperrt.' })
    } catch (e) {
      fehlerAnzeigen(e)
    }
  }

  useObjektname(benutzer?.anmeldename)
  const st = benutzer ? benutzerStatus(benutzer) : null
  const rollenlos = ohneRolle(form.rollen)
  const feldFehler = (k: string) => felder[k] || null

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Benutzer anlegen' : `Benutzer ${benutzer?.anmeldename ?? ''}`}</h1>
            {st ? <StatusBadge tone={st.ton}>{st.text}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            <span className="tw-mono">SU01</span>
            {benutzer ? ` · letzte Anmeldung ${zeit(benutzer.letzteAnmeldung)}${benutzer.demo ? ' · Demobenutzer' : ''}` : ''}
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'benutzer' })}>Zur Liste</a>
          {!neu && benutzer && darf('system.benutzer.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Löschen</button> : null}
          {schreiben ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => void sichern()}>Sichern</button> : null}
        </div>
      </header>
      <div className="tw-objbody tw-objbody-even">
        {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Stammdaten" id="su01-stamm">
          <div className="tw-form-grid">
            <Field id="su01-anmeldename" label="Anmeldename" required error={feldFehler('anmeldename')} hint={neu ? 'Buchstaben, Ziffern, Punkt, Bindestrich; nicht änderbar.' : null}>
              <input id="su01-anmeldename" className="tw-input tw-mono" value={form.anmeldename} readOnly={!neu} autoComplete="off" autoCapitalize="none" spellCheck={false}
                onChange={(e) => setze('anmeldename', e.target.value)} {...fieldAria('su01-anmeldename', feldFehler('anmeldename'), neu ? 'x' : null)} />
            </Field>
            <Field id="su01-name" label="Name" required error={feldFehler('name')}>
              <input id="su01-name" className="tw-input" value={form.name} readOnly={!schreiben} autoComplete="off" onChange={(e) => setze('name', e.target.value)} {...fieldAria('su01-name', feldFehler('name'))} />
            </Field>
            <Field id="su01-telefon" label="Durchwahl" error={feldFehler('telefon')} hint="Steht mit der E-Mail auf Angeboten">
              <input id="su01-telefon" className="tw-input" type="tel" maxLength={40} value={form.telefon} readOnly={!schreiben} autoComplete="off" onChange={(e) => setze('telefon', e.target.value)} {...fieldAria('su01-telefon', feldFehler('telefon'), 'hint')} />
            </Field>
            <Field id="su01-email" label="E-Mail" error={feldFehler('email')}>
              <input id="su01-email" className="tw-input" type="email" value={form.email} readOnly={!schreiben} autoComplete="off" onChange={(e) => setze('email', e.target.value)} {...fieldAria('su01-email', feldFehler('email'))} />
            </Field>
            {neu ? (
              <Field id="su01-start" label="Startpasswort" required error={feldFehler('startpasswort')} hint="Mindestens 12 Zeichen; der Benutzer ändert es beim ersten Anmelden.">
                <input id="su01-start" className="tw-input" type="password" value={form.startpasswort} autoComplete="new-password" onChange={(e) => setze('startpasswort', e.target.value)} {...fieldAria('su01-start', feldFehler('startpasswort'), 'x')} />
              </Field>
            ) : null}
            <Field id="su01-standard" label="Standardmandant" error={feldFehler('standardMandant')}>
              <Auswahlliste id="su01-standard" value={form.standardMandant} disabled={!schreiben} onChange={(e) => setze('standardMandant', e.target.value)} leer="(erster zugeordneter)" eintraege={Object.keys(form.rollen).sort().map((n) => ({ wert: n, text: n }))} />
            </Field>
            <fieldset className="tw-fieldset">
              <legend className="tw-label">Status</legend>
              <div className="tw-checks">
                <label className="tw-check"><input type="checkbox" checked={form.aktiv} disabled={!schreiben} onChange={(e) => setze('aktiv', e.target.checked)} /> Aktiv</label>
                {ich?.benutzer.systemverwalter && !ich.benutzer.demo ? (
                  <label className="tw-check"><input type="checkbox" checked={form.systemverwalter} disabled={!schreiben} onChange={(e) => setze('systemverwalter', e.target.checked)} /> Systemverwalter (alle Mandanten)</label>
                ) : null}
              </div>
            </fieldset>
          </div>
        </Card>
        <Card title="Mandanten und Rollen" id="su01-rollen">
          {mandanten.length === 0 ? <p className="tw-muted">Keine Mandanten zum Verwalten.</p> : null}
          {mandanten.map((m) => (
            <fieldset key={m.nummer} className="tw-fieldset tw-card-section">
              <legend className="tw-label">
                <label className="tw-check">
                  <input type="checkbox" checked={zugeordnet(m.nummer)} disabled={!schreiben} onChange={(e) => mandantSchalten(m.nummer, e.target.checked)} />
                  Mandant {m.nummer} · {m.name}
                </label>
              </legend>
              {zugeordnet(m.nummer) ? (
                <div className="tw-checks" role="group" aria-label={`Rollen im Mandanten ${m.nummer}`}>
                  {rollen.map((r) => (
                    <label key={r.id} className="tw-check" title={r.beschreibung}>
                      <input type="checkbox" checked={form.rollen[m.nummer]?.includes(r.id) ?? false} disabled={!schreiben}
                        onChange={(e) => rolleSchalten(m.nummer, r.id, e.target.checked)} />
                      {r.name}
                    </label>
                  ))}
                </div>
              ) : null}
            </fieldset>
          ))}
          {(neu || benutzer) && form.aktiv && (rollenlos.length > 0 || Object.keys(form.rollen).length === 0) ? (
            <MessageStrip tone="warning" title="Ohne Rolle keine Rechte.">
              {rollenlos.length > 0
                ? `Im Mandanten ${rollenlos.join(', ')} ist keine Rolle gewählt: Der Benutzer kann sich anmelden, sieht dort aber nichts.`
                : 'Kein Mandant ist zugeordnet: Der Benutzer kann sich nicht anmelden.'}
            </MessageStrip>
          ) : null}
          {feldFehler('mandanten') ? <p className="tw-msg tw-msg-error" role="alert">{feldFehler('mandanten')}</p> : null}
        </Card>
        {!neu && benutzer && darf('system.benutzer.aendern') ? (
          <Card title="Passwort und Sperre" id="su01-passwort">
            <form className="tw-form-row" onSubmit={(e) => { e.preventDefault(); void passwortSetzen() }}>
              <Field id="su01-neupw" label="Neues Startpasswort" error={feldFehler('passwort')}>
                <input id="su01-neupw" className="tw-input" type="password" value={passwort} autoComplete="new-password" onChange={(e) => setPasswort(e.target.value)} {...fieldAria('su01-neupw', feldFehler('passwort'))} />
              </Field>
              <button type="submit" className="tw-btn">Passwort setzen</button>
              {benutzer.gesperrt ? <button type="button" className="tw-btn" onClick={() => void entsperre()}>Entsperren</button> : null}
            </form>
            {benutzer.gesperrt && benutzer.gesperrtBis ? <p className="tw-caption">Gesperrt bis {zeit(benutzer.gesperrtBis)} nach zu vielen Fehlversuchen.</p> : null}
          </Card>
        ) : null}
        {!neu && benutzer && darf('system.protokoll.sehen') ? <Anmeldungen benutzerId={benutzer.id} /> : null}
      </div>
    </div>
  )
}
