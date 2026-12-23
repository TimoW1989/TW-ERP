import { useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Seitenwahl, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { fehlertext } from '../lib/api'
import { formatTag } from '../lib/datum'
import {
  dublettenUrl, ersetzeDublette, getVerwendung, keinDuplikat, merkmaleText, nimmEntscheidZurueck, verwendungszeilen,
  type Dublettenansicht, type Dublettengruppe, type Dublettenliste, type Gruppenartikel, type Gruppenpaar,
} from '../lib/dubletten'
import { useListe, useListenzustand } from '../lib/listen'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { hrefFor } from '../lib/router'

interface Meldung { tone: Tone; title: string; text: string }

const paareText = (n: number) => (n === 1 ? '1 Paar' : `${n} Paare`)

/**
 * Mögliche Dubletten im Bestand (MM07). Je Paar entscheidet der Benutzer: einen Artikel sperren und durch den anderen ersetzen oder „kein
 * Duplikat“ mit Grund. Zusammengelegt wird nie; eine Entscheidung gilt, bis sich ein Merkmal ändert.
 */
export function DublettenPage() {
  const { filter, setze, seite, blaettere } = useListenzustand({ suche: '', ansicht: 'Offen', stufe: '' })
  const ansicht = filter.ansicht as Dublettenansicht
  const [stand, setStand] = useState(0)
  const { liste, aktuell, fehler } = useListe<Dublettenliste>(dublettenUrl(filter.suche, ansicht, filter.stufe, '', seite), blaettere, { stand, ansicht })
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)

  const ausfuehren = async (aktion: () => Promise<Meldung | null>) => {
    if (arbeitet) return
    setArbeitet(true)
    try {
      const m = await aktion()
      if (!m) return
      setMeldung(m)
      setStand((s) => s + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: fehlertext(e) })
    } finally {
      setArbeitet(false)
    }
  }
  const ersetze = (weg: Gruppenartikel, gilt: Gruppenartikel) => void ausfuehren(async () => {
    const zeilen = verwendungszeilen(await getVerwendung(weg.nummer))
    if (!(await bestaetige({
      titel: `Artikel ${weg.nummer} sperren, ${gilt.nummer} gilt?`, aktion: 'Sperren und ersetzen',
      text: zeilen.length ? `Neue Vorgänge nehmen ${gilt.nummer} ${gilt.bezeichnung}. Was es schon gibt, bleibt bei ${weg.nummer}:` : `Neue Vorgänge nehmen ${gilt.nummer} ${gilt.bezeichnung}. ${weg.nummer} wird nirgends verwendet.`,
      liste: zeilen.length ? { titel: `Hier wird ${weg.nummer} verwendet`, zeilen } : undefined,
    }))) return null
    await ersetzeDublette(weg, gilt.nummer)
    return { tone: 'positive', title: `Artikel ${weg.nummer} ist gesperrt und durch ${gilt.nummer} ersetzt.`, text: 'Bei der Anlage wird der Nachfolger vorgeschlagen.' }
  })
  const unterscheide = (a: Gruppenartikel, b: Gruppenartikel) => void ausfuehren(async () => {
    const grund = await frageText({ titel: `${a.nummer} und ${b.nummer}: kein Duplikat`, text: 'Das Paar erscheint erst wieder, wenn sich an einem der beiden ein Merkmal ändert.', aktion: 'Merken', ton: 'normal', feld: 'Worin sie sich unterscheiden', hinweis: 'z. B. andere Festigkeit', maxLength: 200 })
    if (grund === null) return null
    await keinDuplikat(a, b, grund)
    return { tone: 'positive', title: `${a.nummer} und ${b.nummer} sind kein Duplikat.`, text: grund }
  })
  const zurueck = (p: Gruppenpaar) => void ausfuehren(async () => {
    await nimmEntscheidZurueck(p.entscheid ?? '')
    return { tone: 'positive', title: `${p.a} und ${p.b} sind wieder offen.`, text: '' }
  })

  const gruppen = liste?.zeilen ?? []
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Mögliche Dubletten</h1>
          <p className="tw-objhead-sub">Artikel, die derselbe sein können. Entschieden wird je Paar, von selbst ändert sich nichts.</p>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Liste nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {liste && liste.inArbeit > 0 ? (
          <MessageStrip tone="information" title={`${liste.inArbeit} Artikel sind noch nicht verglichen.`} actions={<button type="button" className="tw-btn" onClick={() => setStand((s) => s + 1)}>Aktualisieren</button>}>Das läuft im Hintergrund weiter.</MessageStrip>
        ) : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="du-suche" placeholder="Nummer, Bezeichnung, Zeichnung, Werkstoff …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={gruppen} aktuell={aktuell} onOeffne={(g) => document.getElementById(`du-${g.nummer}`)?.querySelector<HTMLElement>('button')?.focus()} />
          <div className="tw-field">
            <label htmlFor="du-ansicht" className="tw-label">Ansicht</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="du-ansicht" value={ansicht} onChange={(e) => setze({ ansicht: e.target.value })} eintraege={[
                { wert: 'Offen', text: `Offen${liste ? ` (${paareText(liste.offenePaare)})` : ''}` }, { wert: 'KeinDuplikat', text: `Kein Duplikat${liste ? ` (${paareText(liste.keinDuplikat)})` : ''}` },
              ]} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="du-stufe" className="tw-label">Übereinstimmung</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="du-stufe" value={filter.stufe} onChange={(e) => setze({ stufe: e.target.value })} leer="Alle" eintraege={[{ wert: 'sicher', text: 'Sicher gleich' }, { wert: 'wahrscheinlich', text: 'Nur wahrscheinlich' }]} />
            </div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Gruppen" einzahl="Gruppe" />
        </div>
        <div aria-busy={!aktuell} className="tw-du-gruppen">
          {gruppen.map((g) => <Gruppe key={g.nummer} g={g} arbeitet={arbeitet} onErsetze={ersetze} onUnterscheide={unterscheide} onZurueck={zurueck} />)}
          {liste && gruppen.length === 0 ? (
            <section className="tw-card"><p className="tw-card-note tw-muted">{liste.gesamt > 0 ? 'Keine Gruppe passt zur Suche.' : ansicht === 'Offen' ? 'Keine möglichen Dubletten.' : 'Noch kein Paar unterschieden.'}</p></section>
          ) : null}
        </div>
        <Seitenwahl liste={liste} onSeite={blaettere} />
      </div>
    </div>
  )
}

function Gruppe({ g, arbeitet, onErsetze, onUnterscheide, onZurueck }: {
  g: Dublettengruppe
  arbeitet: boolean
  onErsetze: (weg: Gruppenartikel, gilt: Gruppenartikel) => void
  onUnterscheide: (a: Gruppenartikel, b: Gruppenartikel) => void
  onZurueck: (p: Gruppenpaar) => void
}) {
  const je = new Map(g.artikel.map((a) => [a.nummer, a]))
  const id = `du-${g.nummer}`
  return (
    <section className="tw-card" id={id} aria-labelledby={`${id}-titel`}>
      <div className="tw-card-head">
        <h2 className="tw-card-title tw-du-titel" id={`${id}-titel`}>{`${g.nummer} ${g.artikel[0]?.bezeichnung ?? ''}`} <StatusBadge tone={g.sicher ? 'warning' : 'neutral'}>{g.sicher ? 'sicher gleich' : 'wahrscheinlich'}</StatusBadge></h2>
      </div>
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby={`${id}-titel`}>
          <thead><tr><th scope="col" className="tw-col-key">Artikel</th><th scope="col">Bezeichnung</th><th scope="col">Merkmale</th><th scope="col">Zeichnung</th><th scope="col">Kunde</th><th scope="col">Status</th><th scope="col">Angelegt</th></tr></thead>
          <tbody>
            {g.artikel.map((a) => (
              <tr key={a.nummer}>
                <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'artikel', nummer: a.nummer })}>{a.nummer}</a></td>
                <td className="tw-cell-wrap">{a.bezeichnung}{a.dublettengrund ? <span className="tw-an-zusatz">{a.dublettengrund}</span> : null}</td>
                <td className="tw-cell-wrap">{merkmaleText(a)}</td>
                <td className="tw-mono">{[a.zeichnungsnummer, a.zeichnungsindex].filter(Boolean).join(' ') || '–'}</td>
                <td className="tw-cell-wrap">{a.kunde ?? '–'}</td>
                <td>{a.gesperrt ? <StatusBadge tone="warning">gesperrt</StatusBadge> : a.status === 'Freigegeben' ? 'freigegeben' : a.status}</td>
                <td>{formatTag(a.erstelltAm)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <ul className="tw-du-paare" aria-label={`Paare der Gruppe ${g.nummer}`}>
        {g.paare.map((p) => {
          const a = je.get(p.a)
          const b = je.get(p.b)
          if (!a || !b) return null
          return (
            <li key={`${p.a}-${p.b}`}>
              <div>
                <span className="tw-mono">{`${p.a} / ${p.b}`}</span> <StatusBadge tone={p.sicher ? 'warning' : 'neutral'}>{p.sicher ? 'sicher' : 'wahrscheinlich'}</StatusBadge>
                <span className="tw-an-zusatz">{p.grund}</span>
                {p.entscheid ? <span className="tw-an-zusatz">{`Kein Duplikat: ${p.entscheidgrund ?? ''}${p.entschiedenVon ? ` (${p.entschiedenVon}, ${formatTag(p.entschiedenAm ?? '')})` : ''}`}</span> : null}
              </div>
              <div className="tw-form-row">
                {p.entscheid ? <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`${p.a} und ${p.b} wieder prüfen`} onClick={() => onZurueck(p)}>Wieder prüfen</button> : (
                  <>
                    <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`${p.a} gilt, ${p.b} sperren`} onClick={() => onErsetze(b, a)}>{`${p.a} gilt`}</button>
                    <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`${p.b} gilt, ${p.a} sperren`} onClick={() => onErsetze(a, b)}>{`${p.b} gilt`}</button>
                    <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`${p.a} und ${p.b} sind kein Duplikat`} onClick={() => onUnterscheide(a, b)}>Kein Duplikat</button>
                  </>
                )}
              </div>
            </li>
          )
        })}
      </ul>
    </section>
  )
}
