import { useEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent } from 'react'
import { flushSync } from 'react-dom'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatDate } from '../../lib/datum'
import { PUNKTURTEIL, abweichungstext, entferneNormal, messtext, nachkommastellen, temperaturvorgabe, verwirfProtokoll, vorzeichen, type Entscheidung, type Messsitzung } from '../../lib/messprotokoll'
import { ART, ausserHaus, auswahl, etikettenUrl, getPruefmittel, getVorgang, messbereich, type Messpunkt, type Normal, type Pruefmittel, type Wert } from '../../lib/pruefmittel'
import { hrefFor } from '../../lib/router'
import { bestaetige } from '../../lib/rueckfrage'
import { useUngesichert } from '../../lib/ungesichert'
import { Auswahlliste } from '../Auswahlliste'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Verwerfdialog } from './Sperrdialoge'

const feldId = (feld: string) => `mp-${feld}`
const fokus = (feld: string) => document.getElementById(feldId(feld))?.focus()

export function Geraet({ p }: { p: Pick<Pruefmittel, 'nummer' | 'bezeichnung' | 'seriennummer' | 'faelligAm' | 'einheit' | 'messbereichVon' | 'messbereichBis'> }) {
  return (
    <div>
      <h2 id="mp-titel" className="tw-rm-titel">{p.bezeichnung}</h2>
      <p><a className="tw-link tw-mono" href={hrefFor({ page: 'pruefmittel', nummer: p.nummer })}>{p.nummer}</a>{[messbereich(p), p.seriennummer ? `Seriennummer ${p.seriennummer}` : ''].filter(Boolean).map((t) => ` · ${t}`).join('')}{p.faelligAm ? <span data-tag>{` · fällig ${formatDate(p.faelligAm)}`}</span> : null}</p>
    </div>
  )
}

/** Offenes Messprotokoll: Normale, Temperatur, je Messpunkt eine Zahl, dann einreichen oder abschließen. */
export function Messkarte({ p, sitzung, zumScan }: { p: Pruefmittel; sitzung: Messsitzung; zumScan: () => void }) {
  const darf = useDarf()
  const bewerten = darf('pruefmittel.kalibrierung.abschliessen')
  const { a, form, stand, fehler, laeuft, ohneVerbindung, konflikt, ablehnung, verdraengt } = useSyncExternalStore(sitzung.abonniere, sitzung.stand)
  const { vorgang: v } = a
  const protokoll = a.protokoll
  const [holt, setHolt] = useState(false)
  const [ladefehler, setLadefehler] = useState<string | null>(null)
  const [verwirft, setVerwirft] = useState(false)
  const hauptknopf = useRef<HTMLButtonElement>(null)
  useUngesichert(sitzung.ungesichert)
  useEffect(() => { window.addEventListener('online', sitzung.weiter); return () => window.removeEventListener('online', sitzung.weiter) }, [sitzung])
  const punkte = protokoll?.punkte ?? []
  const zuWarmOderKalt = protokoll !== null && protokoll.temperatur !== null && form.temperatur === stand.temperatur && (protokoll.temperatur < (protokoll.temperaturVon ?? -Infinity) || protokoll.temperatur > (protokoll.temperaturBis ?? Infinity))
  const mitTemperatur = protokoll !== null && (protokoll.temperaturVon ?? protokoll.temperaturBis) !== null
  const justiert = form.justiert === 'ja'
  const spalte = justiert ? 'hinterlassen' : 'vorgefunden'
  const misst = v.status === 'InArbeit'
  const normaleDa = protokoll !== null && protokoll.normale.length > 0 && protokoll.gefordert.every((g) => g.vorhanden)
  /** Reihenfolge der Eingabetaste. */
  const felder = [...(mitTemperatur ? ['temperatur'] : []), ...punkte.map((x) => `${spalte}${x.nr}`)]
  const leer = felder.find((f) => !form[f])
  const einstieg = misst ? (normaleDa ? leer : 'scan') : undefined
  const gestartet = useRef('')
  useEffect(() => {
    // Nur nach dem Öffnen, dem letzten Normal und dem Justieren; sonst bleibt der Fokus, wo gerade gearbeitet wird.
    const lage = `${misst}${normaleDa}${justiert}`
    if (gestartet.current === lage) return
    gestartet.current = lage
    if (einstieg === 'scan') zumScan()
    else if (einstieg) fokus(einstieg)
  })
  const gesamt = justiert ? protokoll?.hinterlassen : protokoll?.vorgefunden
  const fehlt = protokoll?.fehlt ?? []
  /** Eingetippt, aber noch nicht beurteilt. */
  const ungesichert = misst && sitzung.ungesichert
  const letzter = useRef(false)
  useEffect(() => {
    // Nach dem letzten Wert liegt der Fokus auf dem Abschluss, aber nur, wenn alles da und gut ist.
    if (!letzter.current || laeuft || ungesichert) return
    letzter.current = false
    if (fehlt.length === 0 && gesamt === 'Bestanden') hauptknopf.current?.focus()
  })
  if (!protokoll) return null
  const stellen = Math.max(nachkommastellen(p.aufloesung), ...punkte.map((x) => nachkommastellen(x.soll)))

  const taste = (feld: string) => (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return
    e.preventDefault()
    const naechstes = felder[felder.indexOf(feld) + 1]
    if (naechstes) { fokus(naechstes); return }
    letzter.current = true
    e.currentTarget.blur()
  }
  const ladeNeu = async () => {
    setHolt(true)
    try { sitzung.ladeNeu(await getVorgang(sitzung.nummer)); setLadefehler(null) } catch (e) { setLadefehler(fehlertext(e)) }
    setHolt(false)
  }
  const nimmWeg = (n: Normal) => { sitzung.tue(() => entferneNormal(sitzung.nummer, n.nummer)).catch((e: unknown) => setLadefehler(fehlertext(e))) }
  const wirfWeg = (e?: Entscheidung) => sitzung.tue(() => verwirfProtokoll(sitzung.nummer, sitzung.stand().a.vorgang.version, e))
  const verwirf = async () => {
    if (durchgefallen && !a.gesperrt) { setVerwirft(true); return }
    if (!(await bestaetige({ titel: 'Messprotokoll verwerfen?', text: `Die Messwerte zählen dann nicht. Sie bleiben als storniert im Verlauf stehen.${a.gesperrt ? ' Das Prüfmittel bleibt gesperrt.' : ''}`, aktion: 'Verwerfen' }))) return
    // Das Urteil zum letzten Wert kann noch unterwegs gewesen sein: Dann verlangt der Server die Entscheidung.
    wirfWeg().catch((e: unknown) => { if (e instanceof ApiError && e.fields.sperren) setVerwirft(true); else setLadefehler(fehlertext(e)) })
  }
  const dochNicht = async () => {
    // Ein Fehltipp mit Handschuhen soll keine gemessene Spalte kosten.
    if (punkte.some((x) => form[`hinterlassen${x.nr}`]) && !(await bestaetige({ titel: 'Doch nicht justiert?', text: 'Die Werte nach dem Justieren werden gelöscht. Die vorgefundenen bleiben.', aktion: 'Werte löschen' }))) return
    sitzung.justiere(false)
  }
  const alleGemessen = punkte.every((x) => (justiert ? x.hinterlassen : x.vorgefunden) !== null)
  const durchgefallen = protokoll.vorgefunden !== null && protokoll.vorgefunden !== 'Bestanden'
  const entscheiden = bewerten && alleGemessen && gesamt === 'NichtEindeutig'
  const gut = gesamt === 'Bestanden' || (entscheiden && Boolean(form.entscheidungsgrund?.trim()))
  // Wie am Server: Was zum Labor muss, lässt sich hier nur zwischenprüfen; eine Erstprüfung gibt es nur, solange es noch nie gegolten hat.
  const anlaesse = ANLAESSE.filter((x) => (ausserHaus(p.weg) ? x.wert === 'Zwischenpruefung' : x.wert !== 'Erstpruefung' || p.faelligAm === null))
  const text = (feld: string, label: string, max: number) => (
    <label className="tw-rm-feld tw-rm-breit">{label}<input id={feldId(feld)} className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={max} aria-invalid={fehler[feld] ? true : undefined} value={form[feld] ?? ''} onChange={(e) => sitzung.setze(feld, e.target.value)} onBlur={() => sitzung.verlasse(feld)} />{fehler[feld] ? <span className="tw-msg tw-msg-error" role="alert">{fehler[feld]}</span> : null}</label>
  )
  const zahl = (feld: string, label: string) => (
    <label className="tw-rm-feld">{label}<input id={feldId(feld)} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" data-ungruppiert autoComplete="off" maxLength={12} aria-invalid={fehler[feld] ? true : undefined} value={form[feld] ?? ''} onFocus={(e) => e.target.select()} onChange={(e) => sitzung.setze(feld, e.target.value)} onBlur={() => sitzung.verlasse(feld)} />{fehler[feld] ? <span className="tw-msg tw-msg-error" role="alert">{fehler[feld]}</span> : null}</label>
  )
  if (v.status === 'Abgeschlossen' || v.status === 'Storniert') return <Ergebnis p={p} nummer={v.nummer} storniert={v.status === 'Storniert'} bestanden={v.hinterlassen === 'Bestanden'} justiert={protokoll.justiert} zumScan={zumScan} />
  return (
    <>
      {ohneVerbindung ? <MessageStrip tone="warning" title="Keine Verbindung zum Server." actions={<button type="button" className="tw-btn tw-rm-knopf" onClick={sitzung.weiter}>Jetzt senden</button>}>Weiter messen geht. Die Werte liegen auf diesem Gerät und gehen hinaus, sobald der Server antwortet.</MessageStrip> : null}
      {konflikt ? <MessageStrip tone="negative" title="Das Protokoll ist inzwischen geändert worden." actions={<button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={holt} onClick={() => void ladeNeu()}>Neu laden</button>}>Vielleicht an einem anderen Gerät. Ihre Eingaben bleiben, wo dort nichts anderes steht.</MessageStrip> : null}
      {ablehnung ?? ladefehler ? <MessageStrip tone="negative" title="Nicht übernommen." onClose={() => { sitzung.quittiere(); setLadefehler(null) }}>{ablehnung ?? ladefehler}</MessageStrip> : null}
      {verdraengt.length > 0 ? <MessageStrip tone="warning" title="Anderer Wert schon eingetragen." onClose={() => sitzung.quittiere()}>{`Hier gilt, was am anderen Gerät steht: ${verdraengt.map(feldname).join(', ')}. Bitte ansehen.`}</MessageStrip> : null}
      <section className="tw-card tw-rm-karte" aria-labelledby="mp-titel">
        <div className="tw-rm-kopf">
          <Geraet p={p} />
          <div className="tw-mp-stand"><StatusBadge tone={misst ? 'information' : 'warning'}>{misst ? 'Wird gemessen' : 'Wartet auf die Bewertung'}</StatusBadge><span className="tw-caption">{ohneVerbindung ? 'noch nicht gesendet' : laeuft ? 'wird gesichert …' : Object.keys(fehler).length > 0 ? 'Eingabe prüfen' : ungesichert ? 'noch nicht gesichert' : 'alles gesichert'}</span></div>
        </div>
        <div className="tw-rm-gang">
          <h3>Normale</h3>
          <ul className="tw-list-plain tw-mp-normale">
            {protokoll.normale.map((n) => (
              <li key={n.nummer}>
                <span className="tw-rm-zeilentitel"><strong>{n.bezeichnung}</strong><span>{[n.nummer, n.zeugnisnummer ? `Zeugnis ${n.zeugnisnummer}` : n.kalibrierung].join(' · ')}{n.gueltigBis ? <span data-tag>{` · bis ${formatDate(n.gueltigBis)}`}</span> : null}</span>{n.hindernis ? <span className="tw-msg tw-msg-error" role="alert">{n.hindernis} {punkte.some((x) => x.vorgefunden) ? `${misst ? '' : 'Zuerst „Weiter messen“ antippen. '}Bitte das Protokoll verwerfen und mit einem anderen Normal neu messen.` : 'Bitte ein anderes scannen und dieses entfernen.'}</span> : null}</span>
                {misst ? <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" aria-label={`Normal ${n.nummer} entfernen`} onClick={() => nimmWeg(n)}>Entfernen</button> : null}
              </li>
            ))}
          </ul>
          {misst && !normaleDa ? <p className="tw-rm-frage">{`Noch scannen: ${protokoll.gefordert.filter((g) => !g.vorhanden).map((g) => g.bezeichnung).join(', ') || 'das Normal, gegen das gemessen wird'}`}</p> : null}
        </div>
        <div className="tw-rm-gang">
          <h3>{justiert ? 'Nach dem Justieren messen' : 'Messen'}</h3>
          <div className="tw-rm-form">
            {mitTemperatur ? (
              <div className="tw-mp-zeile">
                <label htmlFor="mp-temperatur" className="tw-mp-soll"><strong>Temperatur</strong><span className="tw-caption">{temperaturvorgabe(protokoll.temperaturVon, protokoll.temperaturBis)}</span></label>
                <input id="mp-temperatur" className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" data-ungruppiert enterKeyHint="next" autoComplete="off" maxLength={12} readOnly={!misst} aria-invalid={fehler.temperatur ? true : undefined} aria-describedby="mp-temperatur-einheit" value={form.temperatur ?? ''}
                  onFocus={(e) => e.target.select()} onChange={(e) => sitzung.setze('temperatur', e.target.value)} onBlur={() => sitzung.verlasse('temperatur')} onKeyDown={taste('temperatur')} />
                <div id="mp-temperatur-einheit" className="tw-mp-urteil" role="status">°C{zuWarmOderKalt ? <StatusBadge tone="warning">Außerhalb der Vorgabe</StatusBadge> : null}{fehler.temperatur ? <span className="tw-msg tw-msg-error">{fehler.temperatur}</span> : null}</div>
              </div>
            ) : null}
            <ol className="tw-list-plain tw-mp-punkte" aria-label="Messpunkte">
              {punkte.map((x) => <Punkt key={x.nr} x={x} einheit={v.einheit ?? ''} stellen={stellen} feld={`${spalte}${x.nr}`} justiert={justiert} form={form} stand={stand} fehler={fehler} ohneVerbindung={ohneVerbindung} readOnly={!misst} sitzung={sitzung} onTaste={taste} />)}
            </ol>
          </div>
        </div>
        {protokoll.hinweise.length > 0 && (protokoll.temperatur !== null || punkte.some((x) => x.vorgefunden)) ? <MessageStrip tone="warning" title="Bitte beachten.">{protokoll.hinweise.join(' ')}</MessageStrip> : null}
        {misst && durchgefallen && !justiert && alleGemessen ? (
          <div className="tw-mp-justieren"><p className="tw-rm-frage">Lässt es sich justieren? Dann justieren und alles noch einmal messen.</p><button type="button" className="tw-btn tw-rm-knopf" onClick={() => sitzung.justiere(true)}>Justiert</button></div>
        ) : null}
        {durchgefallen && v.art !== 'Erstpruefung' && (justiert || alleGemessen) ? text('rueckwirkung', 'Was ist mit den Teilen, die seit der letzten guten Kalibrierung damit geprüft worden sind?', 500) : null}
        {entscheiden ? text('entscheidungsgrund', 'Nicht eindeutig gilt als nicht bestanden. Trotzdem bestanden, weil:', 300) : null}
        {misst ? (
          <details className="tw-rm-andere" open={['art', 'pruefer', 'feuchte', 'messunsicherheit', 'bemerkung'].some((k) => fehler[k]) || undefined}>
            <summary>Mehr Angaben</summary>
            <div className="tw-rm-form">
              <div className="tw-rm-mengen">
                <div className="tw-field tw-rm-platz"><label htmlFor="mp-art" className="tw-label">Anlass</label><div className="tw-control tw-control-select"><Auswahlliste id="mp-art" wirktSofort eintraege={anlaesse} value={form.art ?? ''} onChange={(e) => sitzung.aendere('art', e.target.value)} /></div>{fehler.art ? <span className="tw-msg tw-msg-error" role="alert">{fehler.art}</span> : null}</div>
                {zahl('messunsicherheit', `Messunsicherheit in ${v.einheit ?? ''}`)}
                {zahl('feuchte', `Luftfeuchte in %${protokoll.feuchteBis === null ? '' : ` (bis ${messtext(protokoll.feuchteBis)})`}`)}
              </div>
              {text('pruefer', 'Gemessen von', 80)}
              {text('bemerkung', 'Bemerkung', 500)}
            </div>
          </details>
        ) : null}
        <div className="tw-rm-gang">
          <h3 className="tw-mp-gesamt">Ergebnis {gesamt && alleGemessen ? <StatusBadge tone={gut ? 'positive' : PUNKTURTEIL[gesamt].tone}>{gut ? 'Bestanden' : PUNKTURTEIL[gesamt].text}</StatusBadge> : null}</h3>
          {a.gesperrt ? <MessageStrip tone="warning" title="Das Prüfmittel ist gesperrt.">{`Es bleibt gesperrt, bis die Kalibrierung bestanden und abgeschlossen ist.${bewerten ? '' : ' Abschließen kann der Prüfmittelbeauftragte.'}`}</MessageStrip> : null}
          {fehlt.length > 0 ? <p>{fehlt.join(' ')}</p> : gut || a.gesperrt ? null : <p>So darf niemand damit messen: Das Prüfmittel ist danach gesperrt.</p>}
          <div className="tw-rm-knoepfe">
            {misst || bewerten ? <button ref={hauptknopf} type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={konflikt || (fehlt.length > 0 && !ungesichert && !laeuft)} onClick={() => sitzung.schliesse(bewerten ? 'Abschliessen' : 'Einreichen')}>{bewerten ? 'Abschließen' : 'Zur Bewertung geben'}</button> : null}
            {misst ? null : <button type="button" className="tw-btn tw-rm-knopf" disabled={konflikt} onClick={() => sitzung.schliesse('Messen')}>Weiter messen</button>}
            {misst && justiert ? <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => void dochNicht()}>Doch nicht justiert</button> : null}
            {misst ? <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" disabled={konflikt} onClick={() => void verwirf()}>Verwerfen</button> : null}
          </div>
        </div>
      </section>
      {verwirft ? <Verwerfdialog p={p} verwirf={wirfWeg} onFertig={() => setVerwirft(false)} onAbbruch={() => setVerwirft(false)} /> : null}
    </>
  )
}
const ANLAESSE = auswahl(ART)
const FELDNAMEN: Readonly<Record<string, string>> = { temperatur: 'Temperatur', feuchte: 'Luftfeuchte', messunsicherheit: 'Messunsicherheit', art: 'Anlass', pruefer: 'Gemessen von', justiert: 'Justiert', rueckwirkung: 'Teile', bemerkung: 'Bemerkung', entscheidungsgrund: 'Begründung' }
const feldname = (feld: string) => FELDNAMEN[feld] ?? feld.replace(/^(vorgefunden|hinterlassen)/, 'Messpunkt ')

/** Ein Messpunkt: Soll und Grenze, das Feld, dahinter sofort Abweichung und Urteil. Nach dem Justieren steht der vorgefundene Wert fest darunter. */
function Punkt({ x, einheit, stellen, feld, justiert, form, stand, fehler, ohneVerbindung, readOnly, sitzung, onTaste }: {
  x: Messpunkt
  einheit: string
  stellen: number
  feld: string
  justiert: boolean
  form: Readonly<Record<string, string>>
  stand: Readonly<Record<string, string>>
  fehler: Readonly<Record<string, string>>
  ohneVerbindung: boolean
  readOnly: boolean
  sitzung: Messsitzung
  onTaste: (feld: string) => (e: KeyboardEvent<HTMLInputElement>) => void
}) {
  const wert = justiert ? x.hinterlassen : x.vorgefunden
  const soll = `${messtext(x.soll, stellen)}\u00A0${einheit}`
  const geaendert = form[feld] !== stand[feld]
  const wechsle = () => {
    const eingabe = document.getElementById(feldId(feld)) as HTMLInputElement
    eingabe.focus()
    flushSync(() => sitzung.setze(feld, vorzeichen(eingabe.value)))
    // Weitertippen hängt an, statt das Minus zu überschreiben.
    eingabe.setSelectionRange(eingabe.value.length, eingabe.value.length)
  }
  return (
    <li className="tw-mp-zeile" data-urteil={(!geaendert && wert?.urteil) || undefined}>
      <label htmlFor={feldId(feld)} className="tw-mp-soll"><span className="tw-label">{x.text ?? `Messpunkt ${x.nr}`}</span><strong>{soll}</strong><span className="tw-caption">{`± ${messtext(x.grenze, stellen)}`}</span></label>
      <div className="tw-mp-wert">
        <input id={feldId(feld)} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" data-ungruppiert enterKeyHint="next" autoComplete="off" maxLength={14} readOnly={readOnly} aria-invalid={fehler[feld] ? true : undefined} aria-describedby={`${feldId(feld)}-urteil`} value={form[feld] ?? ''}
          onFocus={(e) => e.target.select()} onChange={(e) => sitzung.setze(feld, e.target.value)} onBlur={() => sitzung.verlasse(feld)} onKeyDown={onTaste(feld)} />
        {/* Der Druck nimmt dem Feld den Fokus nicht: Sonst ginge der Wert erst mit dem falschen Vorzeichen hinaus. */}
        {readOnly ? null : <button type="button" className="tw-btn tw-rm-knopf tw-mp-vorzeichen" aria-label={`Vorzeichen wechseln, ${x.text ?? `Messpunkt ${x.nr}`}`} onMouseDown={(e) => e.preventDefault()} onClick={wechsle}>±</button>}
      </div>
      <div id={`${feldId(feld)}-urteil`} className="tw-mp-urteil" role="status">
        {fehler[feld] ? <span className="tw-msg tw-msg-error">{fehler[feld]}</span> : geaendert ? <span className="tw-muted">{ohneVerbindung ? 'wird später beurteilt' : ''}</span> : wert ? <Urteil w={wert} einheit={einheit} stellen={stellen} /> : null}
      </div>
      {justiert && x.vorgefunden ? <p className="tw-mp-vorher">{`Vorgefunden ${messtext(x.vorgefunden.ist, stellen)} (${abweichungstext(x.vorgefunden.abweichung, stellen)}), ${PUNKTURTEIL[x.vorgefunden.urteil].text.toLowerCase()}`}</p> : null}
    </li>
  )
}

function Urteil({ w, einheit, stellen }: { w: Wert; einheit: string; stellen: number }) {
  return (
    <>
      <StatusBadge tone={PUNKTURTEIL[w.urteil].tone}>{PUNKTURTEIL[w.urteil].text}</StatusBadge>
      <span className="tw-mp-abweichung">{`${abweichungstext(w.abweichung, stellen)}\u00A0${einheit} · ${messtext(w.auslastung)}\u00A0% der Grenze`}</span>
      {w.pruefen ? <span className="tw-msg tw-msg-error">Weit daneben. Vertippt?</span> : null}
    </>
  )
}

/** Fertig: was jetzt gilt, das Etikett dazu und der Weg zum nächsten. */
function Ergebnis({ p: vorher, nummer, storniert, bestanden, justiert, zumScan }: { p: Pruefmittel; nummer: string; storniert: boolean; bestanden: boolean; justiert: boolean; zumScan: () => void }) {
  const [p, setP] = useState<Pruefmittel | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getPruefmittel(vorher.nummer, ctrl.signal).then(setP, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    zumScan()
    return () => ctrl.abort()
  }, [vorher.nummer, zumScan])
  const titel = storniert ? 'Protokoll verworfen.' : bestanden ? `Bestanden${justiert ? ' nach dem Justieren' : ''}.` : 'Nicht bestanden.'
  return (
    <section className="tw-card tw-rm-karte" aria-labelledby="mp-titel">
      <Geraet p={{ ...vorher, faelligAm: null }} />
      <MessageStrip tone={storniert ? 'information' : bestanden ? 'positive' : 'negative'} title={titel}>{fehler ?? (p === null ? '' : p.hindernis ?? (p.faelligAm ? `Frei bis ${formatDate(p.faelligAm)}.` : 'Frei.'))}</MessageStrip>
      <div className="tw-rm-knoepfe">
        {storniert ? null : <a className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" href={etikettenUrl([vorher.nummer])} target="_blank" rel="noreferrer">Etikett drucken</a>}
        <a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'kalibrierung', nummer })}>Nachweis ansehen</a>
      </div>
      <p>Für das nächste Prüfmittel einfach das Etikett scannen.</p>
    </section>
  )
}
