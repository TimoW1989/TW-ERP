import { useEffect, useMemo, useState } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError } from '../lib/api'
import {
  berechtigungsbaum, createRolle, deleteRolle, getBerechtigungen, getRolle, getRollen, schalte, updateRolle,
  type BerechtigungInfo, type Rolle,
} from '../lib/benutzer'
import { useDarf } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { useObjektname } from '../lib/objektname'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'

const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Rollen (PFCG): mitgelieferte zuerst, dann eigene. */
export function RollenlistePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const [liste, setListe] = useState<Rolle[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const darf = useDarf()

  useEffect(() => {
    const ctrl = new AbortController()
    getRollen(ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(text(e)) })
    return () => ctrl.abort()
  }, [])

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Rollen</h1>
          <p className="tw-objhead-sub">Berechtigungen bündeln und Benutzern je Mandant zuordnen</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'benutzer' })}>Benutzer</a>
          {darf('system.rollen.aendern') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'rolle', id: 'neu' })}>Rolle anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative">{fehler}</MessageStrip> : null}
        <section className="tw-card" aria-labelledby="pfcg-titel">
          <h2 id="pfcg-titel" className="tw-visually-hidden">Rollenliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="pfcg-titel">
            <thead>
              <tr>
                <th scope="col">Rolle</th>
                <th scope="col">Beschreibung</th>
                <th scope="col">Art</th>
                <th scope="col" className="tw-end">Berechtigungen</th>
                <th scope="col" className="tw-end">Zuordnungen</th>
              </tr>
            </thead>
            <tbody>
              {(liste ?? []).map((r) => (
                <tr key={r.id} className="tw-row-link">
                  <td><a className="tw-link" href={hrefFor({ page: 'rolle', id: r.id })}>{r.name}</a></td>
                  <td>{r.beschreibung || '–'}</td>
                  <td>{r.mitgeliefert ? <StatusBadge tone="information">Mitgeliefert</StatusBadge> : <StatusBadge tone="neutral">Eigene</StatusBadge>}</td>
                  <td className="tw-end">{r.berechtigungen.length}</td>
                  <td className="tw-end">{r.verwendungen}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

/** Rolle anlegen, kopieren oder ändern (PFCG) mit Berechtigungsbaum Modul → Gruppe → Schlüssel und Verwendungsnachweis. */
export function RollePage({ id, vorlage, onOpen }: { id: string; vorlage?: string; onOpen: (r: Route) => void }) {
  const neu = id === 'neu'
  const darf = useDarf()
  const [rolle, setRolle] = useState<Rolle | null>(null)
  const [katalog, setKatalog] = useState<BerechtigungInfo[]>([])
  const [name, setName] = useState('')
  const [beschreibung, setBeschreibung] = useState('')
  const [auswahl, setAuswahl] = useState<Set<string>>(new Set())
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  /** Geladener Stand; null, solange die Rolle bzw. Vorlage noch lädt (bis dahin nicht änderbar). */
  const [stand, setStand] = useState<string | null>(() => (neu && !vorlage ? formularstand(['', '', new Set()]) : null))
  const freigeben = useUngesichert(stand !== null && formularstand([name, beschreibung, auswahl]) !== stand)
  const baum = useMemo(() => berechtigungsbaum(katalog), [katalog])

  useEffect(() => {
    const ctrl = new AbortController()
    const fehler = (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ ok: false, text: text(e) }) }
    getBerechtigungen(ctrl.signal).then(setKatalog, fehler)
    const quelle = neu ? vorlage : id
    if (quelle) {
      getRolle(quelle, ctrl.signal).then((r) => {
        setAuswahl(new Set(r.berechtigungen))
        setStand(formularstand([neu ? `Kopie von ${r.name}` : r.name, r.beschreibung, new Set(r.berechtigungen)]))
        if (neu) {
          setName(`Kopie von ${r.name}`)
          setBeschreibung(r.beschreibung)
        } else {
          setRolle(r)
          setName(r.name)
          setBeschreibung(r.beschreibung)
        }
      }, fehler)
    }
    return () => ctrl.abort()
  }, [id, neu, vorlage])

  const schreiben = darf('system.rollen.aendern') && !rolle?.mitgeliefert && stand !== null

  const sichern = async () => {
    try {
      const e = { name: name.trim(), beschreibung: beschreibung.trim(), berechtigungen: [...auswahl], version: rolle?.version ?? 0 }
      const r = neu ? await createRolle(e) : await updateRolle(id, e)
      setRolle(r)
      setAuswahl(new Set(r.berechtigungen))
      setName(r.name)
      setBeschreibung(r.beschreibung)
      setStand(formularstand([r.name, r.beschreibung, new Set(r.berechtigungen)]))
      setFelder({})
      setMeldung({ ok: true, text: neu ? `Rolle ${r.name} angelegt.` : 'Gesichert. Die Änderung wirkt sofort für alle zugeordneten Benutzer.' })
      if (neu) onOpen({ page: 'rolle', id: r.id })
    } catch (err) {
      mitFehlerfokus(() => setFelder(err instanceof ApiError ? err.fields : {}))
      setMeldung({ ok: false, text: text(err) })
    }
  }

  const loeschen = async () => {
    if (!rolle || !(await bestaetige({ titel: `Rolle ${rolle.name} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteRolle(rolle.id, rolle.version)
      freigeben()
      meldeNachWechsel(`Rolle ${rolle.name} gelöscht.`)
      onOpen({ page: 'rollen' })
    } catch (err) {
      setMeldung({ ok: false, text: text(err) })
    }
  }

  useObjektname(neu ? null : rolle?.name)
  const fehlerName = felder.name || null

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Rolle anlegen' : `Rolle ${rolle?.name ?? ''}`}</h1>
            {rolle?.mitgeliefert ? <StatusBadge tone="information">Mitgeliefert</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub"><span className="tw-mono">PFCG</span> · {auswahl.size} Berechtigungen</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'rollen' })}>Zur Liste</a>
          {!neu && rolle && darf('system.rollen.aendern') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'rolle', id: 'neu', vorlage: rolle.id })}>Kopieren</button> : null}
          {!neu && schreiben ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Löschen</button> : null}
          {schreiben ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => void sichern()}>Sichern</button> : null}
        </div>
      </header>
      <div className="tw-objbody tw-objbody-even">
        {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {rolle?.mitgeliefert ? <MessageStrip tone="information">Mitgelieferte Rollen sind nicht änderbar; der Start gleicht sie mit den Modulen ab. Für Anpassungen „Kopieren“.</MessageStrip> : null}
        {rolle && rolle.unbekannt.length > 0 ? <MessageStrip tone="warning" title="Unbekannte Berechtigungen">{rolle.unbekannt.join(', ')} – kein installiertes Modul kennt sie; sie wirken nicht.</MessageStrip> : null}
        <Card title="Rolle" id="pfcg-kopf">
          <div className="tw-form-grid">
            <Field id="pfcg-name" label="Name" required error={fehlerName}>
              <input id="pfcg-name" className="tw-input" value={name} readOnly={!schreiben} autoComplete="off" onChange={(e) => { setName(e.target.value); setFelder({}) }} {...fieldAria('pfcg-name', fehlerName)} />
            </Field>
            <Field id="pfcg-beschreibung" label="Beschreibung">
              <input id="pfcg-beschreibung" className="tw-input" value={beschreibung} readOnly={!schreiben} autoComplete="off" onChange={(e) => setBeschreibung(e.target.value)} />
            </Field>
          </div>
        </Card>
        <Card title="Berechtigungen" id="pfcg-baum">
          {baum.map((m) => (
            <section key={m.modul} className="tw-card-section" aria-labelledby={`pfcg-m-${m.modul}`}>
              <h3 id={`pfcg-m-${m.modul}`} className="tw-group-title">{m.modulName}</h3>
              {m.gruppen.map((g) => (
                <fieldset key={g.gruppe} className="tw-fieldset">
                  <legend className="tw-label">{g.gruppe}</legend>
                  <div className="tw-checks">
                    {g.eintraege.map((b) => (
                      <label key={b.schluessel} className="tw-check" title={b.schluessel}>
                        <input type="checkbox" checked={auswahl.has(b.schluessel)} disabled={!schreiben}
                          onChange={(e) => setAuswahl(schalte(auswahl, b.schluessel, e.target.checked, katalog))} />
                        {b.bezeichnung}
                        {b.feld ? <span className="tw-caption"> (Feld)</span> : null}
                      </label>
                    ))}
                  </div>
                </fieldset>
              ))}
            </section>
          ))}
        </Card>
        {rolle && !neu ? (
          <Card title="Verwendung" id="pfcg-verwendung">
            {rolle.zuordnungen && rolle.zuordnungen.length > 0 ? (
              <table className="tw-table" aria-labelledby="pfcg-verwendung">
                <thead><tr><th scope="col">Benutzer</th><th scope="col">Name</th><th scope="col">Mandant</th></tr></thead>
                <tbody>
                  {rolle.zuordnungen.map((z) => (
                    <tr key={`${z.benutzerId}-${z.mandant}`}>
                      <td><a className="tw-link tw-mono" href={hrefFor({ page: 'benutzer-detail', id: z.benutzerId })}>{z.anmeldename}</a></td>
                      <td>{z.name}</td>
                      <td>{z.mandant}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            ) : <p className="tw-muted">{rolle.verwendungen > 0 ? `${rolle.verwendungen} Zuordnungen in Mandanten, die Sie nicht verwalten.` : 'Keinem Benutzer zugeordnet.'}</p>}
          </Card>
        ) : null}
      </div>
    </div>
  )
}
