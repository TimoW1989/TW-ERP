import { fehlertext } from '../lib/api'
import { Fragment, useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { sucheCharge } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { findCharge, getVerwendung, kgText, prozentText, type Charge, type Richtung, type Verwendung } from '../lib/chargen'
import { FERTIGUNGSSTATUS, getVerfolgung, mitIndex, type Verfolgung } from '../lib/fertigung'
import { formatNumber } from '../lib/format'
import { mengeText } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'

const CHARGENSPALTEN = [{ kopf: 'Charge', mono: true }, { kopf: 'Artikel' }, { kopf: 'Nicht verwendet', ende: true }]

/**
 * Verwendungsnachweis (MB56): rückwärts „woraus?“ bis zum Zukauf, vorwärts „wohin?“ bis zum letzten Zuschnitt.
 * Gesperrte Chargen und Rezyklatquellen im Baum sind markiert; abgeschnitten bei 50 Ebenen.
 */
export function VerwendungsnachweisPage({ nummer, onOpen }: { nummer?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const anzeigen = !darf('material.charge.aendern')
  const [eingabe, setEingabe] = useState(nummer ?? '')
  const [charge, setCharge] = useState<Charge | null>(null)
  const [baum, setBaum] = useState<Record<Richtung, Verwendung | null>>({ rueckwaerts: null, vorwaerts: null })
  const [fehler, setFehler] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(Boolean(nummer))

  const [adresse, setAdresse] = useState(nummer)
  if (adresse !== nummer) {
    setAdresse(nummer)
    setEingabe(nummer ?? '')
    setFehler(null)
    if (!nummer) {
      setCharge(null)
      setBaum({ rueckwaerts: null, vorwaerts: null })
    } else {
      setLaedt(true)
    }
  }

  useEffect(() => {
    if (!nummer) return
    const ctrl = new AbortController()
    ;(async () => {
      const c = await findCharge(nummer, ctrl.signal)
      if (!c) {
        setCharge(null)
        setBaum({ rueckwaerts: null, vorwaerts: null })
        setFehler(`Charge ${nummer} gibt es nicht.`)
        return
      }
      const [r, v] = await Promise.all([getVerwendung(c.id, 'rueckwaerts', ctrl.signal), getVerwendung(c.id, 'vorwaerts', ctrl.signal)])
      setCharge(c)
      setBaum({ rueckwaerts: r, vorwaerts: v })
    })().then(
      () => setLaedt(false),
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setFehler(fehlertext(e))
      },
    )
    return () => ctrl.abort()
  }, [nummer])

  const verfolge = (nr: string) => { if (nr.trim()) onOpen({ page: 'verwendung', nummer: nr.trim() }) }
  const ziel = (nr: string): Route => ({ page: 'charge', nummer: nr, nurAnzeigen: anzeigen })

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Verwendungsnachweis{charge ? ` ${charge.nummer}` : ''}</h1>
          <p className="tw-objhead-sub">
            Chargen rückwärts und vorwärts verfolgen <span className="tw-mono">MB56</span>
            {charge ? ` · ${charge.artikel} ${charge.artikelBezeichnung} · ${charge.stufeText} · ${kgText(charge.masseKg)} · Regenerat ${prozentText(charge.rezyklatAnteilProzent)}` : null}
          </p>
          <form className="tw-form-row" role="search" aria-label="Charge suchen" onSubmit={(e) => { e.preventDefault(); verfolge(eingabe) }}>
            <Field id="mb56-charge" label="Charge">
              <Auswahlliste id="mb56-charge" className="tw-auswahl-mono" freitext value={eingabe} maxLength={20} placeholder="z. B. 26-000006" onChange={(e) => setEingabe(e.target.value)} spalten={CHARGENSPALTEN} lade={sucheCharge}
                keineTreffer="Keine Charge gefunden." onUebernommen={verfolge} />
            </Field>
            <button type="submit" className="tw-btn tw-btn-emphasized">Verfolgen</button>
            {charge ? <a className="tw-btn" href={hrefFor(ziel(charge.nummer))}>Charge öffnen</a> : null}
            <a className="tw-btn tw-btn-transparent" href={hrefFor({ page: 'chargen', nurAnzeigen: anzeigen })}>Zur Chargenliste</a>
          </form>
        </div>
      </header>

      <div className="tw-objbody tw-objbody-full" aria-busy={laedt}>
        <div className="tw-col-main">
        {fehler ? <MessageStrip tone="negative" title="Nicht verfolgt.">{fehler}</MessageStrip> : null}
        {!nummer && !fehler ? <p className="tw-muted">Chargennummer eingeben: rückwärts zeigt die Herkunft bis zum Zukauf, vorwärts alle Verwendungen.</p> : null}
        {charge ? (
          <>
            <Baum titel="Rückwärts: woraus?" id="mb56-rueck" v={baum.rueckwaerts} ziel={ziel} leer="Keine Eltern-Chargen: Zukauf oder Anfangsbestand." />
            <InDerFertigung charge={charge.nummer} />
            <Baum titel="Vorwärts: wohin?" id="mb56-vor" v={baum.vorwaerts} ziel={ziel} leer="Noch nicht weiterverwendet." />
          </>
        ) : null}
        </div>
      </div>
    </div>
  )
}

/** Welche Teile, Aufträge und Kunden Material aus der Charge haben: der Weg über Zuschnitte, Reste und Fertigungslose. */
function InDerFertigung({ charge }: { charge: string }) {
  const darf = useDarf()
  const sehen = darf('fertigung.auftrag.sehen')
  const kunde = darf('fertigung.kunde.sehen')
  const [stand, setStand] = useState<{ charge: string; v: Verfolgung | null; fehler: string | null } | null>(null)
  useEffect(() => {
    if (!sehen) return
    const ctrl = new AbortController()
    getVerfolgung(charge, ctrl.signal).then((v) => setStand({ charge, v, fehler: null }), (e: unknown) => { if (!ctrl.signal.aborted) setStand({ charge, v: null, fehler: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [charge, sehen])
  if (!sehen) return null
  const s = stand?.charge === charge ? stand : null
  const auftrag = (nummer: string) => <a className="tw-link tw-mono" href={hrefFor({ page: 'fertigungsauftrag', nummer, nurAnzeigen: true })}>{nummer}</a>
  return (
    <Card title="In der Fertigung" id="mb56-fertigung">
      {s?.fehler ? <div className="tw-card-note"><MessageStrip tone="negative" title="Fertigung nicht geladen.">{s.fehler}</MessageStrip></div> : null}
      {s?.v?.entstanden ? <p className="tw-card-note">Entstanden in Fertigungsauftrag {auftrag(s.v.entstanden)}.</p> : null}
      {s?.v && s.v.reste.length > 0 ? <p className="tw-card-note">{s.v.reste.length === 1 ? 'Reststück' : 'Reststücke'} daraus: {s.v.reste.map((r, i) => <Fragment key={r}>{i > 0 ? ', ' : ''}<a className="tw-link tw-mono" href={hrefFor({ page: 'charge', nummer: r, nurAnzeigen: true })}>{r}</a></Fragment>)}</p> : null}
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-label="In der Fertigung" aria-busy={s === null}>
          <thead><tr><th scope="col">Fertigungsauftrag</th><th scope="col">Teil</th>{kunde ? <th scope="col">Kunde</th> : null}<th scope="col">Charge</th><th scope="col" className="tw-end">Eingesetzt</th><th scope="col" className="tw-end">Gut / Menge</th><th scope="col">Fertigungslos</th></tr></thead>
          <tbody>
            {s?.v?.auftraege.map((z) => (
              <tr key={`${z.nummer}/${z.charge}`}>
                <td>{auftrag(z.nummer)} <StatusBadge tone={FERTIGUNGSSTATUS[z.status].tone}>{FERTIGUNGSSTATUS[z.status].text}</StatusBadge></td>
                <td className="tw-cell-wrap">{z.bezeichnung}{z.artikel ? <span className="tw-caption tw-vo-unten">{mitIndex(z.artikel, z.index)}</span> : null}</td>
                {kunde ? <td className="tw-cell-wrap">{z.kunde ?? '–'}{z.auftrag ? <span className="tw-caption tw-vo-unten">{`Auftrag ${z.auftrag}/${z.auftragsposition ?? ''}`}</span> : null}</td> : null}
                <td className="tw-mono tw-nowrap">{z.charge}</td>
                <td className="tw-end tw-nowrap">{kgText(z.masseKg)}</td>
                <td className="tw-end tw-nowrap">{`${formatNumber(z.gut, 0)} / ${formatNumber(z.menge, 0)}`}</td>
                <td className="tw-mono tw-nowrap">{z.fertigungslos ?? '–'}</td>
              </tr>
            ))}
            {s?.v && s.v.auftraege.length === 0 ? <tr><td colSpan={kunde ? 7 : 6} className="tw-muted">In keinem Fertigungsauftrag eingesetzt.</td></tr> : null}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

function Baum({ titel, id, v, ziel, leer }: { titel: string; id: string; v: Verwendung | null; ziel: (nr: string) => Route; leer: string }) {
  return (
    <Card title={titel} id={id}>
        {v?.abgeschnitten ? <div className="tw-card-note"><MessageStrip tone="warning" title="Abgeschnitten.">Mehr als 50 Ebenen; tiefere Chargen über die letzte Charge weiterverfolgen.</MessageStrip></div> : null}
        {v && v.gesperrte.length > 0 ? <div className="tw-card-note"><MessageStrip tone="warning" title="Gesperrte Chargen im Baum.">{v.gesperrte.join(', ')}</MessageStrip></div> : null}
        {v && v.richtung === 'rueckwaerts' && v.rezyklatQuellen.length > 0 ? (
          <p className="tw-caption tw-card-note">Regeneratquellen: <span className="tw-mono">{v.rezyklatQuellen.join(', ')}</span></p>
        ) : null}
        <div className="tw-tabelle-region">
          <table className="tw-table" aria-label={titel}>
            <thead>
              <tr><th scope="col">Charge</th><th scope="col">Artikel</th><th scope="col">Stufe</th><th scope="col" className="tw-end">Bezugsmenge</th><th scope="col" className="tw-end">Bezug kg</th><th scope="col" className="tw-end">Regenerat</th></tr>
            </thead>
            <tbody>
              {v?.knoten.map((k) => {
                const quelle = v.rezyklatQuellen.includes(k.charge.nummer)
                return (
                  <tr key={k.pfad.join('/')}>
                    <th scope="row" className="tw-mono">
                      <span className="tw-baum-ebene" aria-hidden="true">{`${'\u00A0\u00A0\u00A0'.repeat(k.ebene - 1)}└\u00A0`}</span>
                      <span className="tw-visually-hidden">Ebene {k.ebene}: </span>
                      <a className="tw-link" href={hrefFor(ziel(k.charge.nummer))}>{k.charge.nummer}</a>
                      {k.charge.status === 'Gesperrt' ? <> <StatusBadge tone="warning">Gesperrt</StatusBadge></> : null}
                      {quelle ? <> <StatusBadge tone="information">Regeneratquelle</StatusBadge></> : null}
                    </th>
                    <td className="tw-cell-wrap"><span className="tw-mono">{k.charge.artikel}</span> · {k.charge.artikelBezeichnung}</td>
                    <td>{k.charge.stufeText}</td>
                    <td className="tw-end">{mengeText(k.menge)} {k.einheitAnzeige}</td>
                    <td className="tw-end">{kgText(k.masseKg)}</td>
                    <td className="tw-end">{prozentText(k.charge.rezyklatAnteilProzent)}</td>
                  </tr>
                )
              })}
              {v && v.knoten.length === 0 ? <tr><td colSpan={6} className="tw-muted">{leer}</td></tr> : null}
            </tbody>
          </table>
        </div>
    </Card>
  )
}
