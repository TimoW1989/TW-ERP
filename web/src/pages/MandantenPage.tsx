import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Card } from '../components/Card'
import { Demozusatz } from '../components/Demozusatz'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, getIch, type Ich, type MandantInfo, fehlertext } from '../lib/api'
import { darf, getMandantenverwaltung, mandantAendern, mandantAnlegen } from '../lib/benutzer'
import { useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'

/**
 * Mandantenverwaltung (SCC4), nur für Systemverwalter: Mandanten anlegen, umbenennen, sperren.
 * Wer anlegt, wird dem neuen Mandanten als Administrator zugeordnet und kann im Benutzermenü wechseln.
 */
export function MandantenPage({ ich, onGeaendert }: { ich: Ich; onGeaendert: (ich: Ich) => void }) {
  const [liste, setListe] = useState<MandantInfo[] | null>(null)
  const [neu, setNeu] = useState({ nummer: '', name: '' })
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  const [bearbeitet, setBearbeitet] = useState<{ nummer: string; name: string } | null>(null)

  const nurAnsehen = ich.benutzer.demo
  useUngesichert(neu.nummer.trim() !== '' || neu.name.trim() !== '' || (bearbeitet !== null && bearbeitet.name !== liste?.find((m) => m.nummer === bearbeitet.nummer)?.name))

  const laden = useCallback((signal?: AbortSignal) => {
    getMandantenverwaltung(signal).then(setListe, (e: unknown) => {
      if (!signal?.aborted) setMeldung({ ok: false, text: fehlertext(e) })
    })
  }, [])
  useEffect(() => {
    const ctrl = new AbortController()
    laden(ctrl.signal)
    return () => ctrl.abort()
  }, [laden])

  const fehler = (e: unknown) => {
    mitFehlerfokus(() => setFelder(e instanceof ApiError ? e.fields : {}))
    setMeldung({ ok: false, text: fehlertext(e) })
  }
  // Benutzermenü (Mandant wechseln) und Liste auf den neuen Stand bringen.
  const aktualisieren = async (text: string) => {
    setMeldung({ ok: true, text })
    laden()
    onGeaendert(await getIch())
  }

  const anlegen = async (e: FormEvent) => {
    e.preventDefault()
    try {
      const m = await mandantAnlegen({ nummer: neu.nummer.trim(), name: neu.name.trim() })
      setNeu({ nummer: '', name: '' })
      setFelder({})
      await aktualisieren(`Mandant ${m.nummer} angelegt. Sie sind dort Administrator; wechseln über das Benutzermenü.`)
    } catch (err) {
      fehler(err)
    }
  }

  const aendern = async (m: MandantInfo, aenderung: { name?: string; gesperrt?: boolean }) => {
    try {
      await mandantAendern(m.nummer, { name: aenderung.name ?? m.name, gesperrt: aenderung.gesperrt ?? m.gesperrt ?? false })
      setBearbeitet(null)
      const was = aenderung.gesperrt === undefined ? 'umbenannt' : aenderung.gesperrt ? 'gesperrt' : 'entsperrt'
      await aktualisieren(`Mandant ${m.nummer} ${was}.`)
    } catch (err) {
      fehler(err)
    }
  }

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Mandanten</h1>
          <p className="tw-objhead-sub"><span className="tw-mono">SCC4</span> · Mandantenverwaltung der Installation, nur für Systemverwalter</p>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {nurAnsehen ? <MessageStrip tone="warning" title="Nur ansehen.">Demobenutzer haben bekannte Passwörter und ändern deshalb keine Mandanten. Dafür mit einem eigenen Systemverwalter anmelden.</MessageStrip> : null}
          <Card title="Mandanten" id="card-mandanten">
            <table className="tw-table" aria-labelledby="card-mandanten">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">Nummer</th>
                  <th scope="col">Name</th>
                  <th scope="col">Status</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
                </tr>
              </thead>
              <tbody>
                {liste?.map((m) => {
                  const aktiv = m.nummer === ich.mandant.nummer
                  const imEdit = bearbeitet?.nummer === m.nummer
                  return (
                    <tr key={m.nummer} aria-current={aktiv ? 'true' : undefined}>
                      <td className="tw-mono">{m.nummer}</td>
                      <td>
                        {imEdit ? (
                          <input className="tw-input-cell" aria-label={`Name Mandant ${m.nummer}`} value={bearbeitet.name} maxLength={200} autoFocus
                            onChange={(e) => setBearbeitet({ nummer: m.nummer, name: e.target.value })}
                            onKeyDown={(e) => { if (e.key === 'Enter') void aendern(m, { name: bearbeitet.name.trim() }); if (e.key === 'Escape') setBearbeitet(null) }} />
                        ) : m.name}
                      </td>
                      <td>
                        {m.gesperrt ? <StatusBadge tone="negative">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Aktiv</StatusBadge>}
                        {m.istDemo ? <> <StatusBadge tone="information">Demo</StatusBadge></> : null}
                        {aktiv ? <span className="tw-caption"> angemeldet</span> : null}
                      </td>
                      <td className="tw-end">
                        {imEdit ? (
                          <>
                            <button type="button" className="tw-btn" onClick={() => void aendern(m, { name: bearbeitet.name.trim() })}>Übernehmen</button>
                            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setBearbeitet(null)}>Abbrechen</button>
                          </>
                        ) : nurAnsehen ? null : (
                          <>
                            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setBearbeitet({ nummer: m.nummer, name: m.name })}>Umbenennen</button>
                            {aktiv ? null : (
                              <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void aendern(m, { gesperrt: !m.gesperrt })}>
                                {m.gesperrt ? 'Entsperren' : 'Sperren'}
                              </button>
                            )}
                          </>
                        )}
                      </td>
                    </tr>
                  )
                })}
                {liste === null ? <tr><td colSpan={4} className="tw-muted">Mandanten werden geladen …</td></tr> : null}
              </tbody>
            </table>
            <p className="tw-card-note tw-caption">Gesperrte Mandanten lassen keine Anmeldung zu; ihre Daten bleiben erhalten. Den angemeldeten Mandanten kann man nicht sperren.</p>
          </Card>
          {ich.mandant.istDemo && darf(ich, 'system.demo.zuruecksetzen') ? <Demozusatz key={ich.mandant.nummer} /> : null}
        </div>
        {nurAnsehen ? null : <div className="tw-col-side">
          <Card title="Mandant anlegen" id="card-mandant-neu">
            <form className="tw-form" aria-label="Mandant anlegen" onSubmit={(e) => void anlegen(e)}>
              <Field id="md-nummer" label="Nummer" required hint="1 bis 10 Ziffern oder Buchstaben, z. B. 200" error={felder.nummer || null}>
                <input id="md-nummer" className="tw-input tw-mono" value={neu.nummer} maxLength={10} autoComplete="off" aria-required="true"
                  onChange={(e) => setNeu({ ...neu, nummer: e.target.value })} {...fieldAria('md-nummer', felder.nummer || null, 'hint')} />
              </Field>
              <Field id="md-name" label="Name" required error={felder.name || null}>
                <input id="md-name" className="tw-input" value={neu.name} maxLength={200} autoComplete="off" aria-required="true"
                  onChange={(e) => setNeu({ ...neu, name: e.target.value })} {...fieldAria('md-name', felder.name || null)} />
              </Field>
              <div>
                <button type="submit" className="tw-btn tw-btn-emphasized">Mandant anlegen</button>
              </div>
            </form>
          </Card>
        </div>}
      </div>
    </div>
  )
}
