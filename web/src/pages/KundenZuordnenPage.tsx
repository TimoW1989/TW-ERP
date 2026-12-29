import { useEffect, useState } from 'react'
import { Card } from '../components/Card'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Partnerwahl, Schnellanlage } from '../components/partner/Partnerwahl'
import { StatusBadge } from '../components/StatusBadge'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import type { Artikel } from '../lib/material'
import { getArtikelliste } from '../lib/material'
import { ortText } from '../lib/partner'
import { bestaetige } from '../lib/rueckfrage'
import { hrefFor } from '../lib/router'
import {
  ersetzeArtikel, fuehreZuordnungAus, fundstellenText, getLaeufe, getZuordnungsliste, getZuordnungsvorschau, LAUFSTATUS, mitEindeutigen, nimmLaufZurueck, textschluessel, zuordnungenAus,
  type Freitextgruppe, type Konflikt, type Lauf, type Zuordnungsliste, type Zuordnungsvorschau,
} from '../lib/ueberfuehrung'
import { useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }
type Wahl = Readonly<Record<string, string>>
const anzahlText = (n: number, einzahl: string, mehrzahl: string) => `${n} ${n === 1 ? einzahl : mehrzahl}`

/**
 * Kunden- und Lieferantennamen aus Belegen dem Partnerstamm zuordnen (BP09). Links die Schreibweisen, in der Mitte Vorschläge mit Grund, rechts die Entscheidung.
 * Erst die Vorschau zeigt, was sich ändert; ausgeführt wird nur auf Knopfdruck, und jeder Lauf lässt sich zurücknehmen.
 */
export function KundenZuordnenPage() {
  const [liste, setListe] = useState<Zuordnungsliste | null>(null)
  const [laeufe, setLaeufe] = useState<Lauf[]>([])
  const [stand, setStand] = useState(0)
  const [wahl, setWahl] = useState<Wahl>({})
  const [vorschau, setVorschau] = useState<{ zu: Wahl; v: Zuordnungsvorschau } | null>(null)
  const [neu, setNeu] = useState<Freitextgruppe | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  const anlegen = useDarf()('partner.stamm.anlegen')

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getZuordnungsliste(ctrl.signal), getLaeufe(ctrl.signal)]).then(
      ([l, r]) => { if (!ctrl.signal.aborted) { setListe(l); setLaeufe(r) } },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Liste nicht geladen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
  }, [stand])

  const zeilen = liste ? zuordnungenAus(liste, wahl) : []
  useUngesichert(zeilen.length > 0)
  const eindeutige = liste ? Object.keys(mitEindeutigen(liste, wahl)).length - zeilen.length : 0
  const v = vorschau?.zu === wahl ? vorschau.v : null

  const arbeite = async (was: () => Promise<void>, titel: string) => {
    if (arbeitet) return
    setArbeitet(true)
    try { await was() } catch (e) { setMeldung({ tone: 'negative', title: titel, text: fehlertext(e) }) } finally { setArbeitet(false) }
  }
  const zeigeVorschau = (danach: Meldung | null = null) => arbeite(async () => {
    const ergebnis = await getZuordnungsvorschau(zeilen)
    setVorschau({ zu: wahl, v: ergebnis })
    setMeldung(danach)
    window.requestAnimationFrame(() => document.getElementById('card-zu-vorschau')?.scrollIntoView({ block: 'nearest' }))
  }, 'Keine Vorschau.')
  const ausfuehren = () => arbeite(async () => {
    const r = await fuehreZuordnungAus(zeilen)
    setMeldung({ tone: r.offen.length > 0 ? 'warning' : 'positive', title: `${anzahlText(r.objekte, 'Objekt', 'Objekte')} zugeordnet.`, text: r.offen.length > 0 ? `${anzahlText(r.offen.length, 'Schreibweise ist', 'Schreibweisen sind')} noch offen, dort gibt es ein Teil zweimal.` : 'Unten unter „Läufe“ lässt sich das zurücknehmen.' })
    setVorschau(null)
    setWahl({})
    setStand((s) => s + 1)
  }, 'Nicht zugeordnet.')
  const zurueck = async (l: Lauf) => {
    if (!(await bestaetige({ titel: 'Zuordnung zurücknehmen?', text: `${anzahlText(l.objekte, 'Objekt trägt', 'Objekte tragen')} danach wieder nur den Namen als Text. Was seitdem jemand von Hand geändert hat, bleibt.`, aktion: 'Zurücknehmen' }))) return
    await arbeite(async () => {
      await nimmLaufZurueck(l)
      setMeldung({ tone: 'positive', title: 'Zuordnung zurückgenommen.', text: 'Die Schreibweisen stehen wieder in der Liste.' })
      setVorschau(null)
      setStand((s) => s + 1)
    }, 'Nicht zurückgenommen.')
  }
  /** Partner für alle Schreibweisen der Gruppe; einzelne lassen sich danach abwählen. */
  const waehle = (g: Freitextgruppe, partner: string) => setWahl((w) => ({ ...w, ...Object.fromEntries(g.texte.map((t) => [textschluessel(t), partner])) }))

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Partner zuordnen</h1>
          <p className="tw-objhead-sub">{liste === null ? 'Wird geladen …' : liste.objekte === 0 ? 'Alle Belege nennen Kunden und Lieferanten mit Partnernummer' : `${anzahlText(liste.schreibweisen, 'Schreibweise', 'Schreibweisen')} an ${anzahlText(liste.objekte, 'Objekt', 'Objekten')} ohne Partnernummer`}</p>
        </div>
        <div className="tw-objhead-actions">
          {eindeutige > 0 && liste ? <button type="button" className="tw-btn" onClick={() => setWahl((w) => mitEindeutigen(liste, w))}>{`Eindeutige Vorschläge übernehmen (${eindeutige})`}</button> : null}
          <button type="button" className={`tw-btn${v ? '' : ' tw-btn-emphasized'}`} disabled={zeilen.length === 0 || arbeitet} onClick={() => void zeigeVorschau()}>Vorschau</button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {v ? <Vorschau v={v} arbeitet={arbeitet} onAusfuehren={() => void ausfuehren()} onGeklaert={(text) => void zeigeVorschau({ tone: 'positive', title: 'Geklärt.', text })} onFehler={(text) => setMeldung({ tone: 'negative', title: 'Nicht ersetzt.', text })} /> : null}
        {liste ? (
          <Card title="Schreibweisen" id="card-zu-liste">
            {liste.gruppen.length === 0 ? <p className="tw-card-note tw-muted">Nichts offen. Neue Erfassungen über die Auswahl aus dem Partnerstamm tragen die Partnernummer gleich.</p> : (
              <ul className="tw-zu-liste">
                {liste.gruppen.map((g) => <Gruppe key={`${g.bezug}-${g.schluessel}`} g={g} wahl={wahl} setWahl={setWahl} onWahl={(p) => waehle(g, p)} onNeu={anlegen ? () => setNeu(g) : undefined} />)}
              </ul>
            )}
          </Card>
        ) : null}
        {laeufe.length > 0 ? <Laeufe laeufe={laeufe} arbeitet={arbeitet} onZurueck={(l) => void zurueck(l)} /> : null}
      </div>
      {neu ? <Schnellanlage name={neu.texte[0]?.text ?? ''} rolle={neu.bezug} onAbbruch={() => setNeu(null)} onFertig={(p) => { waehle(neu, p.nummer); setNeu(null) }} /> : null}
    </div>
  )
}

function Gruppe({ g, wahl, setWahl, onWahl, onNeu }: { g: Freitextgruppe; wahl: Wahl; setWahl: (f: (w: Wahl) => Wahl) => void; onWahl: (partner: string) => void; onNeu?: () => void }) {
  const partner = g.texte.map((t) => wahl[textschluessel(t)]).find(Boolean) ?? ''
  const id = `zu-${g.texte[0]?.text.replace(/\W+/g, '-') ?? ''}`
  return (
    <li className="tw-zu-gruppe">
      <ul className="tw-zu-texte" aria-label="Schreibweisen">
        {g.texte.map((t) => {
          const k = textschluessel(t)
          const angaben = <><span className="tw-zu-name">{t.text}</span><br /><span className="tw-caption">{t.bezug === 'Lieferant' ? 'Lieferant · ' : ''}{fundstellenText(t.fundstellen)}{t.fundstellen[0]?.beispiele.length ? `, z. B. ${t.fundstellen[0].beispiele.slice(0, 3).join(', ')}` : ''}</span></>
          return (
            <li key={k}>
              {partner && g.texte.length > 1
                ? <label className="tw-check"><input type="checkbox" checked={wahl[k] === partner} onChange={(e) => { const angehakt = e.target.checked; setWahl((w) => ({ ...w, [k]: angehakt ? partner : '' })) }} /><span>{angaben}</span></label>
                : <div>{angaben}</div>}
            </li>
          )
        })}
      </ul>
      {g.vorschlaege.length > 0 ? (
        <ul className="tw-zu-vorschlaege" aria-label={`Vorschläge für ${g.texte[0]?.text ?? ''}`}>
          {g.vorschlaege.map((s) => (
            <li key={s.nummer} className="tw-zu-vorschlag">
              <button type="button" className="tw-btn" aria-pressed={partner === s.nummer} aria-label={`${s.nummer} ${s.name} zuordnen`} onClick={() => onWahl(partner === s.nummer ? '' : s.nummer)}>{s.nummer}</button>
              <span><a className="tw-link" href={hrefFor({ page: 'partner', nummer: s.nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">{s.name}</a>, {ortText(s)}<br /><span className="tw-caption">{s.grund}{s.eindeutig ? ' · eindeutig' : ''}</span></span>
            </li>
          ))}
        </ul>
      ) : <p className="tw-caption">Kein ähnlicher Partner im Stamm</p>}
      <div>
        <Partnerwahl id={id} label={`Partner für „${g.texte[0]?.text ?? ''}“`} rolle={g.bezug} value={partner} anlegen={onNeu !== undefined} onChange={onWahl} />
        {onNeu && !partner ? <button type="button" className="tw-link" onClick={onNeu}>Daraus einen neuen Partner anlegen</button> : null}
      </div>
    </li>
  )
}

function Vorschau({ v, arbeitet, onAusfuehren, onGeklaert, onFehler }: { v: Zuordnungsvorschau; arbeitet: boolean; onAusfuehren: () => void; onGeklaert: (text: string) => void; onFehler: (text: string) => void }) {
  const konflikte = [...new Map(v.zeilen.flatMap((z) => z.konflikte).map((k) => [k.objekte.join(), k])).values()]
  return (
    <Card title={`Vorschau: ${anzahlText(v.objekte, 'Objekt bekommt', 'Objekte bekommen')} eine Partnernummer`} id="card-zu-vorschau"
      actions={<button type="button" className="tw-btn tw-btn-emphasized" disabled={v.ausfuehrbar === 0 || arbeitet} onClick={onAusfuehren}>{`${anzahlText(v.ausfuehrbar, 'Schreibweise', 'Schreibweisen')} zuordnen`}</button>}>
      <p className="tw-card-note tw-caption">Der Name am Beleg bleibt stehen, die Partnernummer kommt dazu. Freigegebene Kalkulationen ändern sich nicht.</p>
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby="card-zu-vorschau">
          <thead><tr><th scope="col">Schreibweise</th><th scope="col">Partner</th><th scope="col">Was sich ändert</th><th scope="col">Stand</th></tr></thead>
          <tbody>
            {v.zeilen.map((z) => (
              <tr key={textschluessel(z)}>
                <td className="tw-cell-wrap">{z.text}{z.bezug === 'Lieferant' ? <span className="tw-caption"> Lieferant</span> : null}</td>
                <td className="tw-cell-wrap"><span className="tw-mono">{z.partner}</span> {z.partnername}</td>
                <td className="tw-cell-wrap">{fundstellenText(z.fundstellen)}</td>
                <td>{z.konflikte.length > 0 ? <StatusBadge tone="negative">erst klären</StatusBadge> : <StatusBadge tone="positive">bereit</StatusBadge>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {konflikte.map((k) => <Konfliktloesung key={k.objekte.join()} k={k} onGeklaert={onGeklaert} onFehler={onFehler} />)}
    </Card>
  )
}

/** Ein Teil, zwei Artikel: Beide stehen nebeneinander, ein Mensch wählt den gültigen. Der andere wird gesperrt und verweist auf ihn. */
function Konfliktloesung({ k, onGeklaert, onFehler }: { k: Konflikt; onGeklaert: (text: string) => void; onFehler: (text: string) => void }) {
  const aendern = useDarf()('material.artikel.aendern')
  const [artikel, setArtikel] = useState<Artikel[] | null>(null)
  const nummern = k.objekte.join(',')
  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelliste({ nummern: nummern.split(',') }, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setArtikel(l.zeilen) }, () => undefined)
    return () => ctrl.abort()
  }, [nummern])
  const gilt = async (a: Artikel) => {
    const andere = (artikel ?? []).filter((x) => x.nummer !== a.nummer)
    const wen = andere.map((x) => x.nummer).join(', ')
    if (!(await bestaetige({ titel: `Artikel ${a.nummer} gilt?`, text: `Artikel ${wen} wird gesperrt und verweist auf ${a.nummer}. Seine Kalkulationen und Dokumente bleiben lesbar, nichts wird zusammengelegt.`, aktion: `${wen} sperren` }))) return
    try {
      for (const x of andere) await ersetzeArtikel(x.id, a.nummer, x.version)
      onGeklaert(`Artikel ${wen} ist gesperrt, es gilt ${a.nummer}.`)
    } catch (e) { onFehler(fehlertext(e)) }
  }
  return (
    <section className="tw-zu-konflikt" aria-label={`Konflikt ${k.objekte.join(' und ')}`}>
      <p>{k.grund}</p>
      <div className="tw-zu-artikel">
        {(artikel ?? []).map((a) => (
          <div key={a.id} className="tw-zu-seite">
            <span><a className="tw-link tw-mono" href={hrefFor({ page: 'artikel', nummer: a.nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">{a.nummer}</a> {a.bezeichnung}</span>
            <span className="tw-caption">{[a.status === 'Freigegeben' ? 'freigegeben' : a.status, `Zeichnung ${a.zeichnungsnummer ?? '–'}`, `Index ${a.indizes.map((i) => i.index).join(', ') || '–'}`, a.gesperrt ? 'gesperrt' : null].filter(Boolean).join(' · ')}</span>
            <span className="tw-caption">{`Kunde „${a.kunde ?? ''}“ · geändert ${formatTag(a.geaendertAm)}`}</span>
            {aendern && !a.gesperrt && a.status !== 'Archiviert' ? <button type="button" className="tw-btn" onClick={() => void gilt(a)}>{`${a.nummer} gilt`}</button> : null}
          </div>
        ))}
      </div>
      {aendern ? null : <p className="tw-caption">Klären kann das, wer Artikel ändern darf (Arbeitsvorbereitung, Kalkulation).</p>}
    </section>
  )
}

function Laeufe({ laeufe, arbeitet, onZurueck }: { laeufe: Lauf[]; arbeitet: boolean; onZurueck: (l: Lauf) => void }) {
  return (
    <Card title="Läufe" id="card-zu-laeufe">
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby="card-zu-laeufe">
          <thead><tr><th scope="col">Ausgeführt</th><th scope="col">Zuordnungen</th><th scope="col" className="tw-end">Objekte</th><th scope="col">Stand</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
          <tbody>
            {laeufe.map((l) => (
              <tr key={l.id}>
                <td data-geaendert>{`${formatTag(l.ausgefuehrtAm)} ${l.ausgefuehrtVon}`}</td>
                <td className="tw-cell-wrap">{l.zeilen.slice(0, 5).map((z) => `${z.text} → ${z.partner}`).join('; ')}{l.zeilen.length > 5 ? ` und ${l.zeilen.length - 5} weitere` : ''}</td>
                <td className="tw-end">{l.objekte}</td>
                <td><StatusBadge tone={l.status === 'Ausgefuehrt' ? 'positive' : l.status === 'Unvollstaendig' ? 'negative' : 'neutral'}>{LAUFSTATUS[l.status]}</StatusBadge></td>
                <td className="tw-end">{l.ruecknehmbar ? <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} onClick={() => onZurueck(l)}>Zurücknehmen</button> : null}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}
