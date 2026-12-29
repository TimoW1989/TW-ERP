import { useEffect, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Plandarstellung } from '../components/verschnitt/Plandarstellung'
import { legeOhneAnfrageAn } from '../lib/angebotAnlegen'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { useHellDrucken } from '../lib/druckhell'
import { feldwert, formatNumber, formatPercent } from '../lib/format'
import { einordnungText } from '../lib/einordnung'
import { OBERFLAECHE } from '../lib/material'
import { oberflaechenvorschlag, ohneLagerplatte, positionenAusPlan, type Planaufruf } from '../lib/planaufruf'
import type { Route } from '../lib/router'
import { frageTextMitAuswahl } from '../lib/rueckfrage'
import {
  anforderungAus, berechneVerschnitt, formatAusPresse, FUGENHERKUNFT, gemerktesAufmass, getPlatten, getVerschnittstamm, gueteText, hobeltext, jePlatteText, leereZeile, leeresFormat, leeresFormular, masstext, KLEMMHERKUNFT, meldungenZuordnen, merkeAufmass, naechsterSchluessel, nutzbarText, pressformatHinweise, pressformatText, uebernahmeAus,
  type Formatformular, type Lagerwahl, type Nutzung, type Plattenangebot, type Verschnittstamm, type Zeilenformular, type Zuschnittanforderung, type Zuschnittplan, type Zuschnittweg, type Verschnittformular,
} from '../lib/verschnitt'
import { useFormular } from '../lib/ungesichert'

/** So lange nach der letzten Eingabe wird gerechnet. */
const PAUSE_MS = 400
const ZEILEN_HOECHSTENS = 30
const FORMATE_HOECHSTENS = 10

/**
 * Verschnittplan (KA31): Zuschnitte oder Fertigteile eingeben, die Lagerformate werden von selbst verglichen, der beste Plan ist gezeichnet. Speichert nichts und
 * nennt keine Preise: Der Kilopreis enthält den Verschnitt schon. Mit `aufruf` liegt sie über einer anderen Seite (Verschnittebene): vorbelegt, bei mehreren Platten mit
 * einem Blatt je Platte, und mit dem Weg zurück.
 */
export function VerschnittPage({ absender, aufruf, onZurueck, onGeaendert, onOpen }: { absender: string; aufruf?: Planaufruf; onZurueck?: () => void; onGeaendert?: (geaendert: boolean) => void; onOpen?: (r: Route) => void }) {
  const darf = useDarf()
  const { form: blaetter, setForm: setBlaetter, vorbelegen, geaendert } = useFormular<readonly Verschnittformular[]>(() => aufruf?.blaetter.map((b) => b.formular) ?? [leeresFormular()])
  const [blatt, setBlatt] = useState(0)
  const f = blaetter[blatt] ?? leeresFormular()
  const setF = (neu: (alt: Verschnittformular) => Verschnittformular) => setBlaetter((alle) => alle.map((x, i) => (i === blatt ? neu(x) : x)))
  /** Läuft gerade eine Übernahme, und woran ist die letzte gescheitert? */
  const [uebergabe, setUebergabe] = useState<{ laeuft: boolean; fehler: string | null }>({ laeuft: false, fehler: null })
  const titel = useRef<HTMLHeadingElement>(null)
  const [stamm, setStamm] = useState<Verschnittstamm | null>(null)
  const [stammfehler, setStammfehler] = useState<string | null>(null)
  const [platten, setPlatten] = useState<{ werkstoff: string; liste: Plattenangebot[] } | null>(null)
  const [antwort, setAntwort] = useState<{ frage: string; plan: Zuschnittplan | null; fehler: string | null; felder: Record<string, string> } | null>(null)
  const [gewaehlt, setGewaehlt] = useState<string | null>(null)
  const [druck, setDruck] = useState(false)
  useHellDrucken()

  useEffect(() => {
    const ctrl = new AbortController()
    getVerschnittstamm(ctrl.signal).then((s) => {
      setStamm(s)
      const einzige = s.saegen.length === 1 ? s.saegen[0]?.nummer : undefined
      const aufmass = s.vorgaben.aufmassMm === null ? gemerktesAufmass() : ''
      vorbelegen((alle) => alle.map((alt) => ({ ...alt, aufmass: alt.aufmass || aufmass, saege: alt.saege || (einzige ?? ''), zeilen: alt.zeilen.map((z) => ({ ...z, drehen: s.vorgaben.drehen })) })))
    }, (e: unknown) => { if (!ctrl.signal.aborted) setStammfehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [vorbelegen])
  useEffect(() => onGeaendert?.(geaendert), [geaendert, onGeaendert])
  // Aus einer anderen Seite: ins erste leere Feld, sonst auf die Überschrift, damit Tastatur und Vorleseprogramm hier weitermachen.
  useEffect(() => {
    const erstes = aufruf?.blaetter[0]?.formular
    if (!erstes) return
    const z = erstes.zeilen[0]
    const leer = !erstes.dicke ? 'vs-dicke' : !z?.laenge ? `vs-l-${z?.key}` : !z.breite ? `vs-b-${z.key}` : !z.menge ? `vs-m-${z.key}` : null
    const ziel = leer ? document.getElementById(leer) : titel.current
    ziel?.focus({ preventScroll: true })
    ziel?.closest('main')?.scrollTo?.({ top: 0 })
    // eslint-disable-next-line react-hooks/exhaustive-deps -- nur beim Öffnen
  }, [])
  useEffect(() => {
    if (!f.werkstoff) return
    const ctrl = new AbortController()
    getPlatten(f.werkstoff, ctrl.signal).then((liste) => setPlatten({ werkstoff: f.werkstoff, liste }), () => undefined)
    return () => ctrl.abort()
  }, [f.werkstoff])

  const { anfrage, fehler: eigene, stellen } = anforderungAus(f, stamm?.vorgaben)
  const frage = anfrage ? JSON.stringify(anfrage) : ''
  useEffect(() => {
    if (!frage) return
    const ctrl = new AbortController()
    const uhr = window.setTimeout(() => {
      berechneVerschnitt(JSON.parse(frage) as Zuschnittanforderung, ctrl.signal).then(
        (plan) => { if (!ctrl.signal.aborted) setAntwort({ frage, plan, fehler: null, felder: {} }) },
        (e: unknown) => { if (!ctrl.signal.aborted) setAntwort({ frage, plan: null, fehler: fehlertext(e), felder: e instanceof ApiError ? { ...e.fields } : {} }) })
    }, PAUSE_MS)
    return () => { window.clearTimeout(uhr); ctrl.abort() }
  }, [frage])

  const aktuell = Boolean(frage) && antwort?.frage === frage
  const gezeigt = frage ? antwort : null
  const plan = gezeigt?.plan ?? null
  const fehler: Record<string, string> = { ...(aktuell ? meldungenZuordnen(antwort.felder, stellen) : {}), ...eigene }
  const weg = plan?.wege.find((w) => wegschluessel(w) === gewaehlt) ?? plan?.wege[0] ?? null
  const fertigteil = f.nutzung === 'Fertigteil'
  const fremd = stamm !== null && f.werkstoff !== '' && !stamm.werkstoffe.some((w) => w.nummer === f.werkstoff)
  const uebernahme = aufruf?.uebernehmen && anfrage && aktuell && plan && weg ? uebernahmeAus(anfrage, plan, weg, formatDate(isoDate(new Date()))) : null
  const uebernimm = async () => {
    if (!aufruf?.uebernehmen || !uebernahme || 'grund' in uebernahme || uebergabe.laeuft) return
    setUebergabe({ laeuft: true, fehler: null })
    merkeAufmass(f.aufmass)
    try { await aufruf.uebernehmen(uebernahme) } catch (e) { setUebergabe({ laeuft: false, fehler: fehlertext(e) }) }
  }
  /** Eigenständig: die eingegebenen Zuschnitte als Angebot. Den Preis sucht die Preisfindung, der Plan nennt keinen; die Oberfläche ändert ihn und steht deshalb im Dialog. */
  const insAngebot = async () => {
    if (!anfrage?.werkstoff || !onOpen || uebergabe.laeuft) return
    const vorschlag = oberflaechenvorschlag(aktuell ? plan : null, aktuell ? weg : null)
    const angaben = await frageTextMitAuswahl({
      titel: 'Angebot für wen?', text: ['Der Name genügt; ein Stammsatz lässt sich im Angebot zuordnen.', ohneLagerplatte(anfrage, aktuell ? plan : null)].filter(Boolean).join(' '), aktion: 'Angebot anlegen', ton: 'normal', feld: 'Kunde', maxLength: 200,
      auswahl: { feld: 'Oberfläche', wert: vorschlag.wert, leer: 'noch offen', eintraege: Object.entries(OBERFLAECHE).map(([wert, text]) => ({ wert, text })), hinweis: vorschlag.grund },
    })
    if (angaben === null) return
    setUebergabe({ laeuft: true, fehler: null })
    try {
      onOpen(await legeOhneAnfrageAn({ partner: null, kunde: angaben.text, positionen: positionenAusPlan(anfrage, angaben.wahl || null) }, 'Zuschnitte aus dem Verschnittplan, Preise wie sonst; prüfen und ausgeben.'))
    } catch (e) { setUebergabe({ laeuft: false, fehler: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) }) }
  }
  const lager = platten?.werkstoff === f.werkstoff ? platten.liste : []
  const eindeutig = (werte: (string | null)[]) => [...new Set(werte.filter((x): x is string => Boolean(x)))].sort((a, b) => a.localeCompare(b, 'de'))
  const passend = lager.filter((p) => (!f.sorte || p.sorte === f.sorte) && (!f.farbe || p.farbe === f.farbe) && (!f.einordnung || p.einordnung === f.einordnung))
  const dicken = [...new Set(passend.map((p) => p.dickeMm))].sort((a, b) => a - b)

  const setze = (teil: Partial<typeof f>) => setF((alt) => ({ ...alt, ...teil }))
  const setzeZeile = (key: number, teil: Partial<Zeilenformular>) => setF((alt) => ({ ...alt, zeilen: alt.zeilen.map((z) => (z.key === key ? { ...z, ...teil } : z)) }))
  const setzeFormat = (key: number, teil: Partial<Formatformular>) => setF((alt) => ({ ...alt, formate: alt.formate.map((z) => (z.key === key ? { ...z, ...teil } : z)) }))
  const setzeLager = (artikel: string, teil: Partial<Lagerwahl>) => setF((alt) => ({ ...alt, lagerwahl: { ...alt.lagerwahl, [artikel]: { an: true, hoechstens: '', ...alt.lagerwahl[artikel], ...teil } } }))
  const gepresst = f.formate.some((z) => z.pressplatte)
  const saege = stamm?.saegen.find((s) => s.nummer === f.saege)
  const klemmvorgabe = saege?.grenzen?.klemmrandMm ?? stamm?.vorgaben.klemmrandMm
  // Fertigteile werden in der Regel beidseitig gehobelt, verkaufte Zuschnitte nicht.
  const waehleNutzung = (nutzung: Nutzung) => { if (nutzung !== f.nutzung) setze({ nutzung, hobeln: nutzung === 'Fertigteil' }) }

  const feld = (name: 'dicke' | 'plattendicke' | 'fuge' | 'aufmass' | 'abstand' | 'klemmrand', api: string, label: string, mehr: { hint?: string; required?: boolean } = {}) => (
    <Field id={`vs-${name}`} label={label} number unit="mm" required={mehr.required} error={fehler[api]} hint={mehr.hint}>
      <input id={`vs-${name}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={12} aria-required={mehr.required || undefined} value={f[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`vs-${name}`, fehler[api], mehr.hint)} />
    </Field>
  )
  /** Zelle einer Eingabetabelle; die Meldung steht darunter und ist mit dem Feld verbunden. */
  const zelle = (id: string, api: string, label: string, value: string, onChange: (t: string) => void, ganz = false) => (
    <td>
      <input id={id} className="tw-input-cell tw-input-end" inputMode={ganz ? 'numeric' : 'decimal'} data-gruppiert autoComplete="off" maxLength={12} aria-label={label} value={value} onChange={(e) => onChange(e.target.value)} {...fieldAria(id, fehler[api])} />
      {fehler[api] ? <p id={`${id}-msg`} className="tw-msg tw-msg-error" role="alert">{fehler[api]}</p> : null}
    </td>
  )

  if (druck && plan && weg) {
    return <Blatt plan={plan} weg={weg} absender={absender} werkstoff={[f.werkstoff, f.sorte, f.farbe, einordnungText(f.einordnung)].filter(Boolean).join(' ')} endstaerke={f.dicke} saege={saege ? `${saege.nummer} · ${saege.bezeichnung}` : 'keine gewählt'} hinweise={[...(stamm ? pressformatHinweise(f.formate, stamm.pressformate, plan.plattendickeMm) : []), ...weg.meldungen, ...plan.hinweise]} onZurueck={() => setDruck(false)} />
  }
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 ref={titel} tabIndex={aufruf ? -1 : undefined} className="tw-objhead-title">Verschnittplan</h1>
          <p className="tw-objhead-sub">{aufruf ? aufruf.herkunft : 'Welche Platte passt am besten, und wie wird sie gesägt?'} <span className="tw-mono">KA31</span></p>
          {uebernahme ? <p className="tw-objhead-sub" role="status">{'grund' in uebernahme ? uebernahme.grund : `Übernommen werden Rohmaß ${masstext(uebernahme.laengeMm, uebernahme.breiteMm)} × ${feldwert(uebernahme.plattendickeMm)} mm${uebernahme.endstaerkeMm === null ? '' : `, Endstärke ${feldwert(uebernahme.endstaerkeMm)} mm`}, ${uebernahme.teileJeZuschnitt === 1 ? 'ein Teil' : `${uebernahme.teileJeZuschnitt} Teile`} je Zuschnitt und ${feldwert(uebernahme.verschnittProzent)} % Verschnitt.`}</p> : null}
        </div>
        <div className="tw-objhead-actions">
          {aufruf?.uebernehmen ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!uebernahme || 'grund' in uebernahme || uebergabe.laeuft} onClick={() => void uebernimm()}>Übernehmen</button> : null}
          {!aufruf && onOpen && !fertigteil && f.werkstoff && darf('angebot.angebot.anlegen') ? <button type="button" className="tw-btn" data-hauptaktion disabled={!anfrage || !aktuell || uebergabe.laeuft} onClick={() => void insAngebot()}>Ins Angebot</button> : null}
          <button type="button" className="tw-btn" data-hauptaktion disabled={!aktuell || !weg || weg.ergebnis.hindernis !== null} onClick={() => setDruck(true)}>Druckansicht</button>
          {aufruf && onZurueck ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onZurueck}>{aufruf.zurueck} <span className="tw-btn-key" aria-hidden="true">F3</span></button> : null}
        </div>
      </header>
      <div className="tw-objbody tw-objbody-full">
        <form className="tw-form" aria-label="Bedarf" noValidate onSubmit={(e) => e.preventDefault()}>
          <Card title="Bedarf" id="card-vs-bedarf" actions={(
            <span className="tw-vk-ansicht" role="group" aria-label="Maße gelten für">
              <button type="button" className="tw-btn" aria-pressed={!fertigteil} onClick={() => waehleNutzung('Zuschnitt')}>Zuschnitte</button>
              <button type="button" className="tw-btn" aria-pressed={fertigteil} onClick={() => waehleNutzung('Fertigteil')}>Fertigteile</button>
            </span>
          )}>
            <div className="tw-vs-inhalt">
            {uebergabe.fehler ? <MessageStrip tone="negative" title={aufruf ? 'Nicht übernommen.' : 'Angebot nicht angelegt.'}>{uebergabe.fehler}</MessageStrip> : null}
            {aufruf && aufruf.blaetter.length > 1 ? (
              <span className="tw-vk-ansicht" role="group" aria-label="Platte">
                {aufruf.blaetter.map((b, i) => <button key={i} type="button" className="tw-btn" aria-pressed={i === blatt} onClick={() => { setBlatt(i); setGewaehlt(null) }}>{b.name}</button>)}
              </span>
            ) : null}
            {aufruf?.blaetter[blatt]?.hinweise.map((h) => <p key={h} className="tw-caption">{h}</p>)}
            {fremd ? <MessageStrip tone="warning" title={`Kein Verschnittplan für ${f.werkstoff}.`}>Geplant werden bisher nur Platten aus Kunststoff.</MessageStrip> : null}
            {stammfehler ? <MessageStrip tone="negative" title="Auswahl nicht geladen.">{stammfehler}</MessageStrip> : null}
            <div className="tw-form-grid tw-form-grid-4">
              <Field id="vs-werkstoff" label="Werkstoff" error={fehler.werkstoff} hint="leer = nur Formate von Hand">
                <Auswahlliste id="vs-werkstoff" filter leer="ohne" value={f.werkstoff} onChange={(e) => setze({ werkstoff: e.target.value, sorte: '', farbe: '', einordnung: '', lagerwahl: {} })}
                  eintraege={(stamm?.werkstoffe ?? []).map((w) => ({ wert: w.nummer, text: w.nummer, suche: w.bezeichnung }))} {...fieldAria('vs-werkstoff', fehler.werkstoff, 'h')} />
              </Field>
              <Field id="vs-sorte" label="Sorte"><Auswahlliste id="vs-sorte" leer="alle" disabled={lager.length === 0} value={f.sorte} onChange={(e) => setze({ sorte: e.target.value })} eintraege={eindeutig(lager.map((p) => p.sorte)).map((x) => ({ wert: x, text: x }))} /></Field>
              <Field id="vs-farbe" label="Farbe"><Auswahlliste id="vs-farbe" leer="alle" disabled={lager.length === 0} value={f.farbe} onChange={(e) => setze({ farbe: e.target.value })} eintraege={eindeutig(lager.map((p) => p.farbe)).map((x) => ({ wert: x, text: x }))} /></Field>
              {f.einordnung || eindeutig(lager.map((p) => p.einordnung ?? null)).length > 1 ? <Field id="vs-einordnung" label="Einordnung"><Auswahlliste id="vs-einordnung" leer="alle" value={f.einordnung} onChange={(e) => setze({ einordnung: e.target.value })} eintraege={eindeutig([...lager.map((p) => p.einordnung ?? null), f.einordnung]).map((x) => ({ wert: x, text: einordnungText(x) }))} /></Field> : null}
              {feld('dicke', 'dickeMm', 'Endstärke', { required: true, hint: dicken.length > 0 ? `Platten: ${dicken.map((d) => feldwert(d)).join(', ')} mm` : undefined })}
              {fertigteil ? feld('aufmass', 'aufmassMm', 'Aufmaß je Seite', { hint: vorgabetext(stamm?.vorgaben.aufmassMm) }) : null}
              {fertigteil ? feld('abstand', 'teileabstandMm', 'Abstand zwischen Teilen', { hint: `${vorgabetext(stamm?.vorgaben.teileabstandMm)}; nur bei mehreren je Zuschnitt` }) : null}
            </div>
            <label className="tw-check"><input type="checkbox" checked={f.hobeln} onChange={(e) => setze({ hobeln: e.target.checked })} />Beide Seiten hobeln</label>
            <div className="tw-tabelle-region">
              <table className="tw-table tw-table-form tw-vs-eingabe">
                <caption className="tw-visually-hidden">{fertigteil ? 'Fertigteile' : 'Zuschnitte'}</caption>
                <thead><tr>
                  <th scope="col">Nr.</th><th scope="col" className="tw-end">{fertigteil ? 'Fertiglänge' : 'Länge'} mm</th><th scope="col" className="tw-end">{fertigteil ? 'Fertigbreite' : 'Breite'} mm</th><th scope="col" className="tw-end">Menge</th>
                  {fertigteil ? <th scope="col" className="tw-end">Teile je Zuschnitt</th> : null}
                  <th scope="col">Drehen erlaubt</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
                </tr></thead>
                <tbody>
                  {f.zeilen.map((z, i) => (
                    <tr key={z.key}>
                      <th scope="row">{i + 1}</th>
                      {zelle(`vs-l-${z.key}`, `zeilen[${i}].laengeMm`, `Länge, Zeile ${i + 1}`, z.laenge, (laenge) => setzeZeile(z.key, { laenge }))}
                      {zelle(`vs-b-${z.key}`, `zeilen[${i}].breiteMm`, `Breite, Zeile ${i + 1}`, z.breite, (breite) => setzeZeile(z.key, { breite }))}
                      {zelle(`vs-m-${z.key}`, `zeilen[${i}].menge`, `Menge, Zeile ${i + 1}`, z.menge, (menge) => setzeZeile(z.key, { menge }), true)}
                      {fertigteil ? zelle(`vs-t-${z.key}`, `zeilen[${i}].teileJeZuschnitt`, `Teile je Zuschnitt, Zeile ${i + 1}`, z.teile, (teile) => setzeZeile(z.key, { teile }), true) : null}
                      <td><input type="checkbox" aria-label={`Drehen erlaubt, Zeile ${i + 1}`} checked={z.drehen} onChange={(e) => setzeZeile(z.key, { drehen: e.target.checked })} /></td>
                      <td>{f.zeilen.length > 1 ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${i + 1} entfernen`} onClick={() => setze({ zeilen: f.zeilen.filter((x) => x.key !== z.key) })}>Entfernen</button> : null}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {fehler.zeilen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.zeilen}</p> : null}
            <button type="button" className="tw-btn" disabled={f.zeilen.length >= ZEILEN_HOECHSTENS} onClick={() => setze({ zeilen: [...f.zeilen, leereZeile(naechsterSchluessel(f.zeilen), stamm?.vorgaben.drehen ?? true)] })}>Zeile hinzufügen</button>
            <details className="tw-calc-weg">
              <summary>Pressplatte, eigenes Format, Säge, Fuge, Plattendicke</summary>
              <div className="tw-form-grid tw-form-grid-4">
                <Field id="vs-saege" label="Säge" error={fehler.saege} hint={stamm && stamm.saegen.length === 0 ? 'Kein Arbeitsplatz mit Technologie Sägen' : 'Ihre Grenzen und ihr Klemmrand stehen am Arbeitsplatz (CR02)'}>
                  <Auswahlliste id="vs-saege" leer="keine gewählt" value={f.saege} onChange={(e) => setze({ saege: e.target.value })} eintraege={(stamm?.saegen ?? []).map((s) => ({ wert: s.nummer, text: `${s.nummer} · ${s.bezeichnung}` }))} {...fieldAria('vs-saege', fehler.saege, 'h')} />
                </Field>
                {feld('fuge', 'fugeMm', 'Schnittfuge', { hint: 'leer = Vorgabe aus OMB2' })}
                {feld('klemmrand', 'klemmrandMm', 'Klemmrand', { hint: `Platz für den Spanner; ${vorgabetext(klemmvorgabe)}` })}
                {feld('plattendicke', 'plattendickeMm', 'Plattendicke', { hint: 'leer = dünnste passende' })}
              </div>
              <h3>Eigene Formate</h3>
              <p className="tw-caption">Pressplatten (Maß vor dem Besäumen) und Reststücke in der Plattendicke dieses Plans. Ohne Anzahl gilt: so viele wie nötig. Eigene Reste gehen vor, wenn sie reichen.</p>
              {f.formate.length > 0 ? (
                <div className="tw-tabelle-region">
                  <table className="tw-table tw-table-form tw-vs-eingabe">
                    <caption className="tw-visually-hidden">Eigene Formate</caption>
                    <thead><tr><th scope="col" className="tw-end">Länge mm</th><th scope="col" className="tw-end">Breite mm</th><th scope="col" className="tw-end">Besäumrand mm</th><th scope="col" className="tw-end">Anzahl</th><th scope="col">Pressplatte</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th></tr></thead>
                    <tbody>
                      {f.formate.map((z, i) => (
                        <tr key={z.key}>
                          {zelle(`vs-fl-${z.key}`, `formate[${i}].laengeMm`, `Länge, Format ${i + 1}`, z.laenge, (laenge) => setzeFormat(z.key, { laenge }))}
                          {zelle(`vs-fb-${z.key}`, `formate[${i}].breiteMm`, `Breite, Format ${i + 1}`, z.breite, (breite) => setzeFormat(z.key, { breite }))}
                          {zelle(`vs-fr-${z.key}`, `formate[${i}].besaeumrandMm`, `Besäumrand, Format ${i + 1}`, z.rand, (rand) => setzeFormat(z.key, { rand }))}
                          {zelle(`vs-fa-${z.key}`, `formate[${i}].anzahl`, `Anzahl, Format ${i + 1}`, z.anzahl, (anzahl) => setzeFormat(z.key, { anzahl }), true)}
                          <td><input type="checkbox" aria-label={`Pressplatte, Format ${i + 1}`} checked={z.pressplatte} onChange={(e) => setzeFormat(z.key, { pressplatte: e.target.checked })} /></td>
                          <td><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Format ${i + 1} entfernen`} onClick={() => setze({ formate: f.formate.filter((x) => x.key !== z.key) })}>Entfernen</button></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : null}
              <button type="button" className="tw-btn" disabled={f.formate.length >= FORMATE_HOECHSTENS} onClick={() => setze({ formate: [...f.formate, leeresFormat(naechsterSchluessel(f.formate))] })}>Format hinzufügen</button>
              {stamm && stamm.pressformate.length > 0 ? (
                <Field id="vs-pressformat" label="Pressformat übernehmen" hint="aus den gepflegten Pressformen; steht danach in der Tabelle">
                  <Auswahlliste id="vs-pressformat" placeholder="wählen" value="" disabled={f.formate.length >= FORMATE_HOECHSTENS} {...fieldAria('vs-pressformat', null, 'h')} eintraege={stamm.pressformate.map((p) => ({ wert: p.form, text: pressformatText(p) }))}
                    onChange={(e) => { const wert = e.target.value; const p = stamm.pressformate.find((x) => x.form === wert); if (p) setze({ formate: [...f.formate, formatAusPresse(naechsterSchluessel(f.formate), p)] }) }} />
                </Field>
              ) : null}
            </details>
            {gepresst ? (
              <div className="tw-vs-inhalt" role="group" aria-label="Freier Platz auf der Pressplatte">
                <p className="tw-caption">Pressplatten verlieren den Besäumrand an jeder Seite: leer = {feldwert(stamm?.vorgaben.pressrandMm ?? null)} mm (OMB2), 0 = nicht besäumen.</p>
                <label className="tw-check"><input type="checkbox" checked={f.auffuellen} onChange={(e) => setze({ auffuellen: e.target.checked })} />Mit Lagerplatten auffüllen</label>
                {f.auffuellen && plan && plan.lagerformate.length > 0 ? (
                  <div className="tw-tabelle-region">
                    <table className="tw-table tw-table-form tw-vs-eingabe">
                      <caption className="tw-visually-hidden">Lagerplatten zum Auffüllen</caption>
                      <thead><tr><th scope="col">Mitschneiden</th><th scope="col">Artikel</th><th scope="col" className="tw-end">Maß mm</th><th scope="col" className="tw-end">Höchstens Stück</th></tr></thead>
                      <tbody>
                        {plan.lagerformate.map((l) => {
                          const wahl = f.lagerwahl[l.artikel] ?? { an: true, hoechstens: '' }
                          return (
                            <tr key={l.artikel}>
                              <td><input type="checkbox" aria-label={`Lagerplatte ${l.artikel} mitschneiden`} checked={wahl.an} onChange={(e) => setzeLager(l.artikel, { an: e.target.checked })} /></td>
                              <th scope="row">{l.artikel}</th><td className="tw-end">{masstext(l.laengeMm, l.breiteMm)}</td>
                              {zelle(`vs-lg-${l.artikel}`, `lagergrenzen.${l.artikel}`, `Höchstens, Lagerplatte ${l.artikel}`, wahl.hoechstens, (hoechstens) => setzeLager(l.artikel, { hoechstens }), true)}
                            </tr>
                          )
                        })}
                      </tbody>
                    </table>
                  </div>
                ) : null}
              </div>
            ) : null}
            {plan && stamm ? pressformatHinweise(f.formate, stamm.pressformate, plan.plattendickeMm).map((h) => <MessageStrip key={h} tone="warning" title="Zu diesem Format passt die Dicke nicht.">{h}</MessageStrip>) : null}
            </div>
          </Card>
        </form>
        <div className="tw-form" aria-live="polite" aria-busy={Boolean(frage) && !aktuell}>
          {!frage ? <p className="tw-muted">Werkstoff, Endstärke, Maße und Menge eingeben; der Plan erscheint von selbst.</p> : null}
          {frage && !gezeigt ? <p className="tw-muted">Wird gerechnet …</p> : null}
          {aktuell && gezeigt?.fehler ? <MessageStrip tone="negative" title="Kein Plan.">{Object.values(gezeigt.felder).join(' ') || gezeigt.fehler}</MessageStrip> : null}
          {plan ? <Vergleich plan={plan} weg={weg} fertigteil={fertigteil} uebernahme={Boolean(aufruf?.uebernehmen)} onWaehlen={(w) => setGewaehlt(wegschluessel(w))} /> : null}
          {plan && weg && weg.ergebnis.hindernis === null ? (
            <Card title={`Plan ${weg.name} mm`} id="card-vs-plan">
              <div className="tw-vs-inhalt">
              <p><strong>{gueteText(weg.ergebnis)}</strong> {jePlatteText(weg.ergebnis)}</p>
              {weg.meldungen.map((m) => <MessageStrip key={m} tone={/^(Der Rest reicht|Mit .* Besäumrand)/.test(m) ? 'information' : 'warning'} title="Hinweis.">{m}</MessageStrip>)}
              <Plandarstellung weg={weg} zuschnitte={plan.zuschnitte} klemmrandMm={plan.klemmrand.mm} fugeMm={plan.fugeMm} />
              </div>
            </Card>
          ) : null}
        </div>
      </div>
    </div>
  )
}

const wegschluessel = (w: Zuschnittweg) => `${w.vonHand}|${w.name}|${w.besaeumrandMm}|${w.anzahl ?? ''}`
const flaechentext = (mm2: number) => `${formatNumber(mm2 / 1e6, 3)} m²`
const vorgabetext = (n: number | null | undefined) => (n == null ? 'keine Vorgabe in OMB2' : `leer = ${feldwert(n)} mm`)
const rohtext = (z: Zuschnittplan['zuschnitte'][number]) => `Zeile ${z.zeile}: ${masstext(z.laengeMm, z.breiteMm)} mm, ${formatNumber(z.stueck, 0)} Stück${z.anordnung ? ` mit je ${z.anordnung} Teilen` : ''}${z.ueberzaehlig > 0 ? `, ${z.ueberzaehlig === 1 ? 'ein Teil' : `${z.ueberzaehlig} Teile`} über` : ''}`

function Vergleich({ plan, weg, fertigteil, uebernahme, onWaehlen }: { plan: Zuschnittplan; weg: Zuschnittweg | null; fertigteil: boolean; uebernahme: boolean; onWaehlen: (w: Zuschnittweg) => void }) {
  const hobeln = hobeltext(plan)
  const mitLager = plan.wege.some((w) => w.lager.length > 0)
  return (
    <Card title="Formate im Vergleich" id="card-vs-vergleich">
      <div className="tw-vs-inhalt">
      <p>Plattendicke <strong>{feldwert(plan.plattendickeMm)} mm</strong> ({plan.dickenwahl}), Schnittfuge <strong>{feldwert(plan.fugeMm)} mm</strong> ({FUGENHERKUNFT[plan.fugenherkunft]}), Klemmrand <strong>{feldwert(plan.klemmrand.mm)} mm</strong> ({KLEMMHERKUNFT[plan.klemmrand.herkunft]}).{hobeln ? ` ${hobeln}` : ''}</p>
      {fertigteil ? <div><h3>Rohmaße</h3><ul className="tw-vs-roh">{plan.zuschnitte.map((z) => <li key={z.zeile}>{rohtext(z)}</li>)}</ul></div> : null}
      {plan.hinweise.map((h) => <p key={h} className="tw-caption">{h}</p>)}
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-labelledby="card-vs-vergleich">
          <thead><tr>
            <th scope="col">Format mm</th><th scope="col" className="tw-end">Platten</th><th scope="col" className="tw-end">Zuschnitte</th>{mitLager ? <th scope="col" className="tw-end">Lagerplatten</th> : null}<th scope="col" className="tw-end">Rest verwertbar</th><th scope="col" className="tw-end">Abfall</th>
            <th scope="col" className="tw-end">Schnitte</th><th scope="col">Bemerkung</th><th scope="col"><span className="tw-visually-hidden">Plan</span></th>
          </tr></thead>
          <tbody>
            {plan.wege.map((w) => {
              const e = w.ergebnis
              const anteil = (x: number) => formatPercent(e.flaechen.einsatz > 0 ? (x / e.flaechen.einsatz) * 100 : 0)
              return (
                <tr key={wegschluessel(w)}>
                  <th scope="row">{w.name}{w.empfohlen ? <> <StatusBadge tone="positive">empfohlen</StatusBadge></> : null}<span className="tw-caption tw-va-herkunft">{w.pressplatte ? 'Pressplatte' : w.vonHand ? 'eigenes Format' : w.artikel.length === 1 ? `Artikel ${w.artikel[0]?.artikel ?? ''}` : `${w.artikel.length} Artikel`}{w.plattenmasseKg === null ? '' : `, ${formatNumber(w.plattenmasseKg, 1)} kg`}{w.besaeumrandMm > 0 ? `, ${nutzbarText(w)}` : ''}</span></th>
                  {e.hindernis === null ? (
                    <><td className="tw-end">{formatNumber(e.platten, 0)}</td><td className="tw-end">{formatPercent(w.ausbeuteProzent)}</td>{mitLager ? <td className="tw-end">{formatPercent(w.lagerProzent)}</td> : null}<td className="tw-end">{anteil(e.flaechen.reste)}</td><td className="tw-end">{anteil(e.flaechen.abfall)}<span className="tw-caption tw-va-herkunft">{flaechentext(e.flaechen.abfall)}{e.flaechen.rand > 0 ? `, davon Rand ${flaechentext(e.flaechen.rand)}` : ''}</span></td><td className="tw-end">{formatNumber(e.schnitte, 0)}</td>
                      <td className="tw-cell-wrap">{e.fehlmenge > 0 ? `${formatNumber(e.fehlmenge, 0)} Zuschnitte fehlen` : ''}</td></>
                  ) : <>{mitLager ? <td className="tw-end">–</td> : null}<td className="tw-end">–</td><td className="tw-end">–</td><td className="tw-end">–</td><td className="tw-end">–</td><td className="tw-end">–</td><td className="tw-cell-wrap">{e.hindernis}</td></>}
                  <td>{e.hindernis === null ? <button type="button" className="tw-btn tw-btn-transparent" aria-pressed={w === weg} aria-label={`Plan zeigen: ${w.name}`} onClick={() => onWaehlen(w)}>Plan zeigen</button> : null}</td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <p className="tw-caption">Empfohlen ist die kleinste Abfallfläche in m², nicht der kleinste Anteil: Auf einer großen Platte ist derselbe Anteil mehr Abfall. Bei fast gleicher Fläche zählt, wofür weniger Platte eingesetzt wird. {mitLager ? 'Lagerplatten sind kein Abfall, ändern aber die Empfehlung nicht. ' : ''}{uebernahme ? `Beim Übernehmen geht der Abfall als Verschnitt in die Kalkulation${mitLager ? ', nach Fläche geteilt zwischen Zuschnitten und Lagerplatten' : ''}; verwertbare Reste zählen nicht dazu.` : 'Am Preis ändert der Plan nichts: Der Kilopreis enthält den Verschnitt schon.'}</p>
      </div>
    </Card>
  )
}

/** Blatt für die Säge: Plan mit Maßen und offener Schnittfolge. */
function Blatt({ plan, weg, absender, werkstoff, endstaerke, saege, hinweise, onZurueck }: { plan: Zuschnittplan; weg: Zuschnittweg; absender: string; werkstoff: string; endstaerke: string; saege: string; /** Alles, was auf der Seite als Warnung oder Hinweis steht: Wer sägt, hat nur das Blatt. */ hinweise: readonly string[]; onZurueck: () => void }) {
  return (
    <div className="tw-listpage tw-vk-druckseite">
      <div className="tw-objhead-actions tw-objhead-actions-start tw-nicht-drucken">
        <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => window.print()}>Drucken</button>
        <button type="button" className="tw-btn" onClick={onZurueck}>Zurück zur Eingabe</button>
      </div>
      <article className="tw-vk-blatt tw-vs-blatt" aria-labelledby="vs-druck-titel">
        <header>
          <p className="tw-vk-absender">{absender}</p>
          <h1 id="vs-druck-titel">Verschnittplan</h1>
          <p>{werkstoff ? <>{werkstoff}, Endstärke {endstaerke} mm<br /></> : null}{formatNumber(weg.ergebnis.platten, 0)} × Platte {weg.name} × {feldwert(plan.plattendickeMm)} mm{weg.artikel.length === 1 ? ` (Artikel ${weg.artikel[0]?.artikel ?? ''})` : ''}<br />Säge: {saege}<br />Schnittfuge {feldwert(plan.fugeMm)} mm, Klemmrand {feldwert(plan.klemmrand.mm)} mm ({KLEMMHERKUNFT[plan.klemmrand.herkunft]}{plan.klemmrand.herkunft === 'VonHand' ? ` statt ${feldwert(plan.klemmrand.vorgabeMm)} mm` : ''})</p>
          <p>Stand {formatDate(isoDate(new Date()))}</p>
          {weg.ergebnis.fehlmenge > 0 ? <p className="tw-vk-ungueltig">Unvollständig: {formatNumber(weg.ergebnis.fehlmenge, 0)} Zuschnitte fehlen</p> : null}
          <ul className="tw-vs-roh">{plan.zuschnitte.map((z) => <li key={z.zeile}>{rohtext(z)}</li>)}</ul>
          {hobeltext(plan) ? <p>{hobeltext(plan)}</p> : null}
        </header>
        {hinweise.length > 0 ? (
          <section aria-labelledby="vs-druck-hinweise">
            <h2 id="vs-druck-hinweise" className="tw-vs-kopf">Bitte beachten</h2>
            <ul className="tw-vs-roh">{hinweise.map((h) => <li key={h}>{h}</li>)}</ul>
          </section>
        ) : null}
        <Plandarstellung weg={weg} zuschnitte={plan.zuschnitte} klemmrandMm={plan.klemmrand.mm} fugeMm={plan.fugeMm} blatt />
      </article>
    </div>
  )
}
