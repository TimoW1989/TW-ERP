import { Fragment, useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Kundenpruefung } from '../components/partner/Kundenpruefung'
import { StatusBadge } from '../components/StatusBadge'
import { sucheCharge, sucheChargenartikel, useArtikelZu } from '../lib/auswahlsuche'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import {
  chargendruckUrl,
  chargenformularAus,
  chargenformularAusEltern,
  chargenformularZuEingabe,
  createCharge,
  createZeugnis,
  deleteCharge,
  deleteZeugnis,
  findCharge,
  getChargeAenderungen,
  getChargenstamm,
  kgText,
  leererBezug,
  leeresChargenformular,
  MASSE_HERKUNFT,
  prozentText,
  pruefeRezyklat,
  restText,
  updateCharge,
  updateZeugnis,
  vorschauCharge,
  type Bezug,
  type BezugFormular,
  type Charge,
  type ChargeFeldfehler,
  type ChargeEingabe,
  type ChargeFormular,
  type ChargeVorschau,
  type Chargenstamm,
  type Chargenzeugnis,
  type Rezyklatbefund,
} from '../lib/chargen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { einordnungText } from '../lib/einordnung'
import { einheitenauswahl, getArtikelStamm, mengeText, type ArtikelStamm } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { formularstand, useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
const ARTIKELSPALTEN = [{ kopf: 'Artikel', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Werkstoff', gedaempft: true }]
const CHARGENSPALTEN = [{ kopf: 'Charge', mono: true }, { kopf: 'Artikel' }, { kopf: 'Nicht verwendet', ende: true }]
const MASSFORMEN = new Set(['Platte', 'Blech', 'StangeRund', 'StangeVierkant', 'StangeSechskant', 'Flach', 'Rohr', 'RohrRechteck', 'Profil'])

/** Charge anlegen (MSC1, optional aus einer Eltern-Charge), ändern (MSC2) oder anzeigen (MSC3). Strg+S sichert, Esc verwirft nach Rückfrage, F3 zur Liste. */
export function ChargePage({ nummer, nurAnzeigen, eltern, onOpen }: { nummer: string | null; nurAnzeigen?: boolean; eltern?: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const nurLesen = Boolean(nurAnzeigen) || !darf(neu ? 'material.charge.anlegen' : 'material.charge.aendern')
  const zeugnisAendern = darf('material.zeugnis.aendern') && !nurAnzeigen
  const heute = isoDate(new Date())
  const [stamm, setStamm] = useState<Chargenstamm | null>(null)
  const [artikelStamm, setArtikelStamm] = useState<ArtikelStamm | null>(null)
  const [c, setC] = useState<Charge | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<ChargeFormular>(() => leeresChargenformular(heute))
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [vorschau, setVorschau] = useState<ChargeVorschau | null>(null)
  const [feldfehler, setFeldfehler] = useState<ChargeFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [befund, setBefund] = useState<Rezyklatbefund | null>(null)
  const [sichert, setSichert] = useState(false)
  const [laedt, setLaedt] = useState(nummer !== null || eltern !== undefined)
  const [stand, setStand] = useState(0)

  const [adresse, setAdresse] = useState({ nummer, eltern })
  if (adresse.nummer !== nummer || adresse.eltern !== eltern) {
    setAdresse({ nummer, eltern })
    setBefund(null)
    // Nach dem Anlegen wechselt nur die Adresse: die Erfolgsmeldung bleibt stehen.
    if (nummer === null || nummer !== c?.nummer) setMeldung(null)
    if (nummer === null && eltern === undefined) {
      setC(null)
      laden(leeresChargenformular(heute))
      setLaedt(false)
    } else if (nummer !== c?.nummer) {
      setLaedt(true)
    }
  }

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) }) }
    getChargenstamm(ctrl.signal).then(setStamm, fehlt)
    getArtikelStamm(ctrl.signal).then(setArtikelStamm, fehlt)
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    const ziel = nummer ?? eltern
    if (ziel === undefined) return
    const ctrl = new AbortController()
    findCharge(ziel, ctrl.signal).then(
      (x) => {
        setLaedt(false)
        if (!x) {
          setMeldung({ tone: 'negative', title: `Charge ${ziel} gibt es nicht.`, text: 'Nummer prüfen oder im Verwendungsnachweis suchen.' })
          return
        }
        if (nummer !== null) {
          setC(x)
          laden(chargenformularAus(x))
        } else {
          setC(null)
          laden(chargenformularAusEltern(x, isoDate(new Date())))
          setMeldung(x.nichtVerwendetKg > 0
            ? { tone: 'information', title: `Aus Charge ${x.nummer}.`, text: `Artikel und Bezug sind übernommen, vorgeschlagen ist der nicht verwendete Rest ${restText(x)}. Stufe, Menge und Maße der neuen Charge eintragen.` }
            : { tone: 'warning', title: `Aus Charge ${x.nummer}: nichts mehr übrig.`, text: `Die Charge ist vollständig verwendet (${kgText(x.verwendetKg)} von ${kgText(x.masseKg)}). Eine weitere Verwendung braucht eine Begründung.` })
        }
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Charge nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, eltern, stand, laden])

  const sichern = useCallback(async () => {
    if (sichert || nurLesen) return
    const { eingabe, fehler } = chargenformularZuEingabe(form, c?.version ?? 0)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const x = c ? await updateCharge(c.id, eingabe) : await createCharge(eingabe)
      setC(x)
      laden(chargenformularAus(x))
      setFeldfehler({})
      setBefund(null)
      setMeldung({ tone: 'positive', title: `Charge ${x.nummer} ${c ? 'gesichert' : 'angelegt'}.`, text: `${kgText(x.masseKg)} · Regeneratanteil ${prozentText(x.rezyklatAnteilProzent)}.` })
      if (!c) onOpen({ page: 'charge', nummer: x.nummer }, true)
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
      } else if (e instanceof ApiError && e.status === 400) {
        mitFehlerfokus(() => setFeldfehler(e.fields))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [c, form, laden, nurLesen, onOpen, sichert])

  // Vorschau: Masse, Reste der Eltern-Chargen und Hinweise rechnet der Server wie beim Sichern.
  const entwurfJson = useMemo(() => JSON.stringify(chargenformularZuEingabe(form, 0).eingabe), [form])
  const chargeId = c?.id ?? null
  const mitVorschau = !nurLesen && !laedt && form.artikel.trim() !== '' && form.eltern.some((b) => b.charge.trim() !== '')
  useEffect(() => {
    if (!mitVorschau) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      vorschauCharge(JSON.parse(entwurfJson) as ChargeEingabe, chargeId, ctrl.signal).then(setVorschau, () => { if (!ctrl.signal.aborted) setVorschau(null) })
    }, 250)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [entwurfJson, chargeId, mitVorschau])
  const hinweise = mitVorschau ? (vorschau?.hinweise ?? []) : (c?.hinweise ?? [])

  const verwerfen = async () => {
    if (!geaendert || !(await bestaetige({ titel: 'Eingaben verwerfen?', text: c ? 'Die Seite zeigt danach wieder den gesicherten Stand.' : 'Alle Eingaben auf dieser Seite gehen verloren.', aktion: 'Verwerfen' }))) return
    laden(c ? chargenformularAus(c) : leeresChargenformular(heute))
    setFeldfehler({})
  }

  const loeschen = async () => {
    if (!c || !(await bestaetige({ titel: `Charge ${c.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteCharge(c.id, c.version)
      freigeben()
      meldeNachWechsel(`Charge ${c.nummer} gelöscht.`)
      onOpen({ page: 'chargen' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }

  const pruefen = async () => {
    if (!c) return
    try {
      setBefund(await pruefeRezyklat(c.nummer))
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht geprüft.', text: fehlertext(e) })
    }
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'chargen', nurAnzeigen: nurLesen })
    } else if (e.key === 'Escape' && !nurLesen) {
      // Sonst schließt dasselbe Esc die Rückfrage gleich wieder.
      e.preventDefault()
      void verwerfen()
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof Omit<ChargeFormular, 'eltern'>) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  const setzeBezug = (i: number, feld: keyof BezugFormular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, eltern: f.eltern.map((b, j) => (j === i ? { ...b, [feld]: wert } : b)) }))
  }
  const f = (feld: string) => ({ id: `msc-${feld}`, error: feldfehler[feld] })
  const cId = c?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getChargeAenderungen(cId ?? '', signal), [cId])
  const artikel = useArtikelZu(form.artikel)
  const form2 = artikel?.form ?? null
  const mitMass = form2 !== null && MASSFORMEN.has(form2)
  const einheiten = einheitenauswahl(artikelStamm, [form.einheit, ...form.eltern.map((b) => b.einheit)])
  const zukauf = form.stufe === 'Zukauf'
  const titel = neu ? 'Charge anlegen' : c ? `Charge ${c.nummer}` : `Charge ${nummer}`
  const tcode = neu ? 'MSC1' : nurLesen ? 'MSC3' : 'MSC2'
  const eigene = c?.zeugnisse.filter((z) => !z.vonVorfahre) ?? []
  const geerbt = c?.zeugnisse.filter((z) => z.vonVorfahre) ?? []

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {c ? (c.status === 'Gesperrt' ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Frei</StatusBadge>) : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Charge anlegen' : nurLesen ? 'Charge anzeigen' : 'Charge ändern'} <span className="tw-mono">{tcode}</span>
            {c ? ` · ${c.artikel} ${c.artikelBezeichnung} · ${c.stufeText} (${c.herkunft}) · Version ${c.version} · geändert ${formatTag(c.geaendertAm)}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {c ? <a className="tw-btn" href={hrefFor({ page: 'verwendung', nummer: c.nummer })}>Verwendungsnachweis</a> : null}
            {c ? <a className="tw-btn" href={chargendruckUrl(c.id, 'aufkleber')} target="_blank" rel="noreferrer">Aufkleber drucken</a> : null}
            {c?.status === 'Gesperrt' ? <a className="tw-btn" href={chargendruckUrl(c.id, 'sperrkarte')} target="_blank" rel="noreferrer">Sperrkarte drucken</a> : null}
            {c && darf('material.charge.anlegen') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'charge-anlegen', eltern: c.nummer })}>Folgecharge anlegen</button> : null}
            {c && nurAnzeigen && darf('material.charge.aendern') ? <a className="tw-btn" href={hrefFor({ page: 'charge', nummer: c.nummer })}>Ändern</a> : null}
            {c && !nurAnzeigen && darf('material.charge.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" disabled={c.kinder.length > 0 || Boolean(c.fuehrung)} title={c.fuehrung ? `Kommt aus ${c.fuehrung}.` : c.kinder.length > 0 ? 'Charge hat Kind-Chargen; sperren statt löschen.' : undefined} onClick={() => void loeschen()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'chargen', nurAnzeigen: nurLesen })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Menge" value={c ? mengeText(c.menge) : '–'} unit={c?.einheitAnzeige} />
          <Figure label="Masse" value={c ? mengeText(c.masseKg, 3) : '–'} unit={c ? 'kg' : undefined} />
          <Figure label="Nicht verwendet" value={c ? mengeText(c.nichtVerwendeteMenge, 3) : '–'} unit={c?.einheitAnzeige} />
          <Figure label="Regeneratanteil" value={c ? mengeText(c.rezyklatAnteilProzent, 2) : '–'} unit={c ? '%' : undefined} emphasized />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {c?.status === 'Gesperrt' ? <MessageStrip tone="warning" title="Gesperrt.">{c.sperrgrund}</MessageStrip> : null}
          {c && c.gesperrteVorfahren.length > 0 ? (
            <MessageStrip tone="warning" title="Gesperrte Vorfahren.">Aus gesperrter Charge {c.gesperrteVorfahren.join(', ')}; die Sperre vererbt sich nicht, bitte prüfen.</MessageStrip>
          ) : null}
          {hinweise.map((h) => <MessageStrip key={h} tone="warning" title="Masse prüfen.">{h}</MessageStrip>)}
          {c && c.nichtVerwendetKg < 0 ? (
            <MessageStrip tone="warning" title="Charge überbucht.">{`Verwendet sind ${kgText(c.verwendetKg)} von ${kgText(c.masseKg)}, ${kgText(-c.nichtVerwendetKg)} mehr als entstanden. Bezüge der Folgechargen prüfen.`}</MessageStrip>
          ) : null}
          {nurLesen && !neu ? <MessageStrip tone="information" title="Nur Anzeige.">{nurAnzeigen ? 'Anzeige-Transaktion MSC3.' : 'Für Änderungen fehlt die Berechtigung.'}</MessageStrip> : null}
          {c?.fuehrung ? <MessageStrip tone="information" title={`Kommt aus ${c.fuehrung}.`}>Artikel, Menge, Maße und Eltern folgen dem Auftrag. Status, Zeugnisse und Texte bleiben hier änderbar.</MessageStrip> : null}
          {c && c.kinder.length > 0 && !c.fuehrung && !nurLesen ? (
            <MessageStrip tone="information" title="Charge ist verwendet.">Artikel, Menge, Maße und Eltern sind fest, solange Kind-Chargen bestehen; Status, Termine und Texte bleiben änderbar.</MessageStrip>
          ) : null}

          <form className="tw-form" aria-label="Charge" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>
              <Card title="Grunddaten" id="card-msc-grund">
                <div className="tw-form-grid">
                  <Field {...f('nummer')} label="Chargennummer" hint={neu ? 'Leer = nächste freie Nummer (JJ-NNNNNN). Später nicht änderbar.' : 'Nicht änderbar.'}>
                    <input id="msc-nummer" className="tw-input tw-mono" value={form.nummer} readOnly={!neu} maxLength={20} autoComplete="off" onChange={setze('nummer')} {...fieldAria('msc-nummer', feldfehler.nummer, 'hint')} />
                  </Field>
                  <Field {...f('artikel')} label="Artikel" required hint={artikel ? `${artikel.bezeichnung} · ${einordnungText(artikel.rezyklat)}` : 'Nur chargenpflichtige Artikel'}>
                    <Auswahlliste id="msc-artikel" className="tw-auswahl-mono" freitext value={form.artikel} maxLength={20} aria-required="true" onChange={setze('artikel')} keineTreffer="Kein chargenpflichtiger Artikel gefunden."
                      spalten={ARTIKELSPALTEN} lade={sucheChargenartikel} {...fieldAria('msc-artikel', feldfehler.artikel, 'hint')} />
                  </Field>
                  <Field {...f('stufe')} label="Stufe" required hint={stamm?.stufen.find((s) => s.wert === form.stufe)?.herkunft ? `Herkunft ${stamm.stufen.find((s) => s.wert === form.stufe)?.herkunft}` : null}>
                    <Auswahlliste id="msc-stufe" value={form.stufe} aria-required="true" onChange={setze('stufe')} eintraege={stamm?.stufen ?? []} {...fieldAria('msc-stufe', feldfehler.stufe, 'hint')} />
                  </Field>
                  {artikel?.zeichnungsteil || c?.zeichnungsteil ? (
                    <Field {...f('artikelIndex')} label="Zeichnungsindex" hint="Leer = aktueller Index; nur freigegebene">
                      <input id="msc-artikelIndex" className="tw-input tw-mono tw-input-short" value={form.artikelIndex} maxLength={10} autoComplete="off" onChange={setze('artikelIndex')} {...fieldAria('msc-artikelIndex', feldfehler.artikelIndex, 'hint')} />
                    </Field>
                  ) : null}
                  <Field {...f('menge')} label="Menge" number required>
                    <input id="msc-menge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required="true" value={form.menge} onChange={setze('menge')} {...fieldAria('msc-menge', feldfehler.menge)} />
                  </Field>
                  <Field {...f('einheit')} label="Einheit" required>
                    <Auswahlliste id="msc-einheit" value={form.einheit} aria-required="true" onChange={setze('einheit')} filter placeholder="Einheit wählen …" keineTreffer="Keine Einheit gefunden." eintraege={einheiten.map((e) => ({ wert: e.kennung, text: e.text }))} {...fieldAria('msc-einheit', feldfehler.einheit)} />
                  </Field>
                  {mitMass ? (
                    <>
                      <Field {...f('laengeMm')} label="Länge" unit="mm" number hint="Zuschnitt, Reststück, Abschnitt">
                        <input id="msc-laengeMm" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.laengeMm} onChange={setze('laengeMm')} {...fieldAria('msc-laengeMm', feldfehler.laengeMm, 'hint')} />
                      </Field>
                      {form2 === 'Platte' || form2 === 'Blech' ? (
                        <>
                          <Field {...f('breiteMm')} label="Breite" unit="mm" number>
                            <input id="msc-breiteMm" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.breiteMm} onChange={setze('breiteMm')} {...fieldAria('msc-breiteMm', feldfehler.breiteMm)} />
                          </Field>
                          <Field {...f('dickeMm')} label="Dicke" unit="mm" number hint="Leer = Dicke des Artikels">
                            <input id="msc-dickeMm" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.dickeMm} onChange={setze('dickeMm')} {...fieldAria('msc-dickeMm', feldfehler.dickeMm, 'hint')} />
                          </Field>
                        </>
                      ) : null}
                    </>
                  ) : null}
                  <Field {...f('masseKg')} label="Masse von Hand" unit="kg" number hint="Nur, wenn Maß, Dichte oder Umrechnung fehlen; sonst rechnet das System (nicht gewogen)">
                    <input id="msc-masseKg" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.masseKg} onChange={setze('masseKg')} {...fieldAria('msc-masseKg', feldfehler.masseKg, 'hint')} />
                  </Field>
                  <Field {...f('entstandenAm')} label="Entstanden am">
                    <input id="msc-entstandenAm" className="tw-input" type="date" value={form.entstandenAm} onChange={setze('entstandenAm')} {...fieldAria('msc-entstandenAm', feldfehler.entstandenAm)} />
                  </Field>
                  <Field {...f('haltbarBis')} label="Haltbar bis" hint="Bei Hilfsstoffen">
                    <input id="msc-haltbarBis" className="tw-input" type="date" value={form.haltbarBis} onChange={setze('haltbarBis')} {...fieldAria('msc-haltbarBis', feldfehler.haltbarBis, 'hint')} />
                  </Field>
                  <Field {...f('status')} label="Status">
                    <Auswahlliste id="msc-status" value={form.status} onChange={setze('status')} eintraege={[{ wert: 'Frei', text: 'Frei' }, { wert: 'Gesperrt', text: 'Gesperrt' }]} {...fieldAria('msc-status', feldfehler.status)} />
                  </Field>
                  {form.status === 'Gesperrt' ? (
                    <Field {...f('sperrgrund')} label="Sperrgrund" required wide>
                      <input id="msc-sperrgrund" className="tw-input" value={form.sperrgrund} maxLength={80} autoComplete="off" aria-required="true" onChange={setze('sperrgrund')} {...fieldAria('msc-sperrgrund', feldfehler.sperrgrund)} />
                    </Field>
                  ) : null}
                  <Field {...f('herkunftsbeleg')} label="Herkunftsbeleg" wide hint="Wareneingang, Press- oder Zuschnittauftrag">
                    <input id="msc-herkunftsbeleg" className="tw-input" value={form.herkunftsbeleg} maxLength={40} autoComplete="off" onChange={setze('herkunftsbeleg')} {...fieldAria('msc-herkunftsbeleg', feldfehler.herkunftsbeleg, 'hint')} />
                  </Field>
                </div>
              </Card>

              {zukauf ? (
                <Card title="Zukauf" id="card-msc-zukauf">
                  <div className="tw-form-grid">
                    <Field {...f('lieferant')} label="Lieferant">
                      <input id="msc-lieferant" className="tw-input" value={form.lieferant} maxLength={80} autoComplete="off" onChange={setze('lieferant')} {...fieldAria('msc-lieferant', feldfehler.lieferant)} />
                    </Field>
                    <Field {...f('lieferantenCharge')} label="Lieferantencharge">
                      <input id="msc-lieferantenCharge" className="tw-input tw-mono" value={form.lieferantenCharge} maxLength={40} autoComplete="off" onChange={setze('lieferantenCharge')} {...fieldAria('msc-lieferantenCharge', feldfehler.lieferantenCharge)} />
                    </Field>
                    <Field {...f('schmelze')} label="Schmelze" hint="Metall, aus dem Zeugnis">
                      <input id="msc-schmelze" className="tw-input tw-mono" value={form.schmelze} maxLength={40} autoComplete="off" onChange={setze('schmelze')} {...fieldAria('msc-schmelze', feldfehler.schmelze, 'hint')} />
                    </Field>
                    <Field {...f('rezyklatAnteilProzent')} label="Regeneratanteil laut Lieferant" unit="%" number hint="Leer = nach Kennzeichen des Artikels (Neuware 0 %, Regenerat 100 %)">
                      <input id="msc-rezyklatAnteilProzent" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.rezyklatAnteilProzent} onChange={setze('rezyklatAnteilProzent')} {...fieldAria('msc-rezyklatAnteilProzent', feldfehler.rezyklatAnteilProzent, 'hint')} />
                    </Field>
                  </div>
                </Card>
              ) : (
                <Card title="Eltern-Chargen" id="card-msc-eltern"
                  actions={nurLesen ? undefined : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setForm((x) => ({ ...x, eltern: [...x.eltern, leererBezug()] }))}>Eltern-Charge hinzufügen</button>}>
                  {feldfehler.eltern ? <p className="tw-msg tw-msg-error tw-card-note" role="alert">{feldfehler.eltern}</p> : null}
                  <table className="tw-table tw-table-form">
                    <caption className="tw-visually-hidden">Eltern-Chargen mit verwendeter Teilmenge</caption>
                    <thead>
                      <tr>
                        <th scope="col">Charge</th>
                        <th scope="col">Art</th>
                        <th scope="col" className="tw-end">Menge</th>
                        <th scope="col">Einheit</th>
                        <th scope="col" className="tw-end">Masse kg</th>
                        {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>}
                      </tr>
                    </thead>
                    <tbody>
                      {form.eltern.map((b, i) => {
                        const fehler = feldfehler[`eltern[${i}]`] ?? feldfehler[`eltern[${i}].charge`] ?? feldfehler[`eltern[${i}].menge`] ?? feldfehler[`eltern[${i}].masseKg`]
                        const gespeichert = c?.eltern.find((e) => e.charge.nummer === b.charge.trim() && e.art === b.art)
                        const rest = mitVorschau ? vorschau?.eltern.find((e) => e.charge === b.charge.trim() && e.art === b.art) : undefined
                        const grundFehler = feldfehler[`eltern[${i}].ueberbuchungsgrund`]
                        const mitGrund = rest?.ueberbucht || Boolean(grundFehler) || b.grund.trim() !== ''
                        return (
                          <Fragment key={i}>
                          <tr>
                            <td>
                              <Auswahlliste zelle className="tw-auswahl-mono" freitext aria-label={`Eltern-Charge ${i + 1}`} value={b.charge} maxLength={20} onChange={setzeBezug(i, 'charge')} spalten={CHARGENSPALTEN} lade={sucheCharge} keineTreffer="Keine Charge gefunden." aria-invalid={fehler ? true : undefined} />
                              {fehler ? <p className="tw-msg tw-msg-error">{fehler}</p> : null}
                            </td>
                            <td>
                              <Auswahlliste zelle aria-label={`Art ${i + 1}`} value={b.art} onChange={setzeBezug(i, 'art')} eintraege={[{ wert: 'Einsatz', text: 'Einsatz' }, { wert: 'Teilung', text: 'Teilung' }]} />
                            </td>
                            <td><input className="tw-input tw-input-cell tw-input-end" aria-label={`Menge ${i + 1}`} inputMode="decimal" value={b.menge} autoComplete="off" onChange={setzeBezug(i, 'menge')} /></td>
                            <td>
                              <Auswahlliste zelle filter aria-label={`Einheit ${i + 1}`} value={b.einheit} onChange={setzeBezug(i, 'einheit')} keineTreffer="Keine Einheit gefunden." eintraege={einheiten.map((e) => ({ wert: e.kennung, text: e.text }))} />
                            </td>
                            <td><input className="tw-input tw-input-cell tw-input-end" aria-label={`Masse ${i + 1} in kg`} inputMode="decimal" value={b.masseKg} placeholder={gespeichert ? mengeText(gespeichert.masseKg, 3) : 'berechnet'} autoComplete="off" onChange={setzeBezug(i, 'masseKg')} /></td>
                            {nurLesen ? null : (
                              <td><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Eltern-Charge ${i + 1} entfernen`} onClick={() => setForm((x) => ({ ...x, eltern: x.eltern.filter((_, j) => j !== i) }))}>Entfernen</button></td>
                            )}
                          </tr>
                          {rest || mitGrund ? (
                            <tr className="tw-row-sub">
                              <td colSpan={nurLesen ? 5 : 6}>
                                <div className="tw-subfields">
                                  {rest ? (
                                    <span className={rest.ueberbucht ? 'tw-subfield tw-msg-error' : 'tw-subfield'}>
                                      {rest.nichtVerwendetKg > 0 ? `Noch nicht verwendet: ${restText(rest)}` : 'Vollständig verwendet'}
                                      {rest.ueberbucht && rest.bezugKg !== null ? ` · ${kgText(rest.bezugKg)} sind mehr als übrig` : ''}
                                    </span>
                                  ) : null}
                                  {mitGrund ? (
                                    <label className="tw-subfield tw-subfield-wide">
                                      Grund für den Überverbrauch
                                      <input className="tw-input-cell" aria-label={`Grund für den Überverbrauch ${i + 1}`} value={b.grund} maxLength={200} autoComplete="off" placeholder="z. B. Messdifferenz" aria-invalid={grundFehler ? true : undefined} onChange={setzeBezug(i, 'grund')} />
                                    </label>
                                  ) : null}
                                </div>
                                {grundFehler ? <p className="tw-msg tw-msg-error" role="alert">{grundFehler}</p> : null}
                              </td>
                            </tr>
                          ) : null}
                          </Fragment>
                        )
                      })}
                      {form.eltern.length === 0 ? <tr><td colSpan={6} className="tw-muted">Keine Eltern-Charge. Pressung, Zuschnitt und Mahlgut entstehen aus Eltern-Chargen.</td></tr> : null}
                    </tbody>
                  </table>
                  <p className="tw-caption tw-card-note">Masse leer = aus der Menge gerechnet (Masseeinheit, anteilig an der Eltern-Charge oder Umrechnung des Artikels).</p>
                </Card>
              )}
            </fieldset>
          </form>

          {c && c.kinder.length > 0 ? <Bezugstabelle id="msc-kinder" titel="Kind-Chargen" bezuege={c.kinder} hinweis={`Verwendet: ${kgText(c.verwendetKg)} von ${kgText(c.masseKg)}. Nicht verwendet: ${restText(c)}, gerechnet als Entstehung minus Verwendung, kein Lagerbestand.`} nurAnzeigen={nurLesen} /> : null}
          {c ? <Aenderungen laden={ladeAenderungen} stand={`${c.id}-${c.version}`} /> : null}
        </div>

        <div className="tw-col-side">
          {c ? (
            <Card title="Regeneratanteil" id="card-msc-rezyklat"
              actions={<button type="button" className="tw-btn tw-btn-transparent" onClick={() => void pruefen()}>Für Abnehmer ohne Regenerat prüfen</button>}>
              <p className="tw-caption tw-card-note">Artikel: {einordnungText(c.artikelRezyklat)}{c.artikelSorte ? ` · Sorte ${c.artikelSorte}` : ''}</p>
              {c.rezyklatweg.zeilen.length > 0 ? (
                <table className="tw-table">
                  <caption className="tw-visually-hidden">Rechenweg des Regeneratanteils</caption>
                  <thead><tr><th scope="col">Eltern</th><th scope="col" className="tw-end">Masse</th><th scope="col" className="tw-end">Anteil</th><th scope="col" className="tw-end">Regenerat</th></tr></thead>
                  <tbody>
                    {c.rezyklatweg.zeilen.map((z) => (
                      <tr key={z.charge}>
                        <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'charge', nummer: z.charge, nurAnzeigen: nurLesen })}>{z.charge}</a></td>
                        <td className="tw-end">{kgText(z.masseKg)}</td>
                        <td className="tw-end">{prozentText(z.anteilProzent)}</td>
                        <td className="tw-end">{kgText(z.rezyklatKg)}</td>
                      </tr>
                    ))}
                    <tr><th scope="row">Summe</th><td className="tw-end">{kgText(c.rezyklatweg.summeMasseKg)}</td><td className="tw-end">{prozentText(c.rezyklatweg.anteilProzent)}</td><td className="tw-end">{kgText(c.rezyklatweg.summeRezyklatKg)}</td></tr>
                  </tbody>
                </table>
              ) : null}
              <p className="tw-caption tw-rechenweg tw-card-note" aria-label="Rechenweg Regeneratanteil">{c.rezyklatweg.text}</p>
              {darf('partner.stamm.sehen') && darf('material.rezyklat.pruefen') ? <div className="tw-card-note"><Kundenpruefung charge={c.nummer} /></div> : null}
              {befund ? (
                <div className="tw-card-note"><MessageStrip tone={befund.zulaessig ? 'positive' : 'negative'} title={befund.zulaessig ? 'Zulässig ohne Regenerat.' : 'Gesperrt für Abnehmer ohne Regenerat.'} onClose={() => setBefund(null)}>
                  {befund.begruendung}
                </MessageStrip></div>
              ) : null}
            </Card>
          ) : null}
          {c ? (
            <Card title="Masse" id="card-msc-masse">
              <p className="tw-caption">{MASSE_HERKUNFT[c.masseHerkunft]}</p>
              <p className="tw-caption tw-rechenweg" aria-label="Rechenweg Masse">{c.masseRechenweg}</p>
            </Card>
          ) : null}
          {c ? (
            <Zeugnisse charge={c} eigene={eigene} geerbt={geerbt} aendern={zeugnisAendern} nurAnzeigen={nurLesen}
              onGeaendert={(m) => { setMeldung(m); setStand((s) => s + 1) }} />
          ) : null}
        </div>
      </div>
    </div>
  )
}

function Bezugstabelle({ id, titel, bezuege, hinweis, nurAnzeigen }: { id: string; titel: string; bezuege: Bezug[]; hinweis?: string; nurAnzeigen: boolean }) {
  return (
    <Card title={titel} id={id}>
      <table className="tw-table">
        <caption className="tw-visually-hidden">{titel}</caption>
        <thead><tr><th scope="col">Charge</th><th scope="col">Artikel</th><th scope="col">Stufe</th><th scope="col">Art</th><th scope="col" className="tw-end">Bezug</th><th scope="col" className="tw-end">Masse</th><th scope="col" className="tw-end">Regenerat</th></tr></thead>
        <tbody>
          {bezuege.map((b) => (
            <tr key={`${b.charge.id}-${b.art}`}>
              <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'charge', nummer: b.charge.nummer, nurAnzeigen })}>{b.charge.nummer}</a>{b.charge.status === 'Gesperrt' ? <> <StatusBadge tone="warning">Gesperrt</StatusBadge></> : null}</td>
              <td className="tw-cell-wrap"><span className="tw-mono">{b.charge.artikel}</span> · {b.charge.artikelBezeichnung}</td>
              <td>{b.charge.stufeText}</td>
              <td>{b.art}</td>
              <td className="tw-end">{mengeText(b.menge)} {b.einheitAnzeige}</td>
              <td className="tw-end">{kgText(b.masseKg)}{b.ueberbuchungsgrund ? <p className="tw-caption">{`Überverbrauch: ${b.ueberbuchungsgrund}`}</p> : null}</td>
              <td className="tw-end">{prozentText(b.charge.rezyklatAnteilProzent)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {hinweis ? <p className="tw-caption tw-card-note">{hinweis}</p> : null}
    </Card>
  )
}

interface ZeugnisFormular { art: string; nummer: string; aussteller: string; datum: string; dokument: string }
const leeresZeugnis = (): ZeugnisFormular => ({ art: 'A31', nummer: '', aussteller: '', datum: '', dokument: '' })

/** Zeugnisse der Charge und der Vorfahren (3.1 vom Rundstahl am Fertigungslos); Datei folgt mit dem DMS, bis dahin ein Ablagehinweis. */
function Zeugnisse({ charge, eigene, geerbt, aendern, nurAnzeigen, onGeaendert }: {
  charge: Charge
  eigene: Chargenzeugnis[]
  geerbt: Chargenzeugnis[]
  aendern: boolean
  nurAnzeigen: boolean
  onGeaendert: (m: Meldung) => void
}) {
  const [neu, setNeu] = useState<ZeugnisFormular | null>(null)
  useUngesichert(neu !== null && formularstand(neu) !== formularstand(leeresZeugnis()))
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [arten, setArten] = useState<{ wert: string; text: string }[]>([])
  useEffect(() => {
    if (!neu || arten.length > 0) return
    const ctrl = new AbortController()
    getChargenstamm(ctrl.signal).then((s) => setArten(s.zeugnisarten), () => undefined)
    return () => ctrl.abort()
  }, [neu, arten.length])

  const anlegen = async () => {
    if (!neu) return
    try {
      const z = await createZeugnis({ art: neu.art, nummer: neu.nummer.trim(), aussteller: neu.aussteller.trim(), datum: neu.datum || null, dokument: neu.dokument.trim() || null, chargen: [charge.nummer], version: 0 })
      setNeu(null)
      setFehler({})
      onGeaendert({ tone: 'positive', title: `Zeugnis ${z.nummer} angelegt.`, text: `${z.artText} an Charge ${charge.nummer}.` })
    } catch (e) {
      mitFehlerfokus(() => setFehler(e instanceof ApiError ? { ...e.fields, '': e.message } : { '': fehlertext(e) }))
    }
  }
  const loesen = async (z: Chargenzeugnis) => {
    if (!(await bestaetige({ titel: `Zeugnis ${z.zeugnis.nummer} von Charge ${charge.nummer} lösen?`, text: z.zeugnis.chargen.length > 1 ? 'An den übrigen Chargen bleibt es.' : 'Es hängt an keiner weiteren Charge und wird gelöscht.', aktion: 'Lösen' }))) return
    try {
      const rest = z.zeugnis.chargen.filter((n) => n !== charge.nummer)
      if (rest.length === 0) await deleteZeugnis(z.zeugnis.id, z.zeugnis.version)
      else await updateZeugnis(z.zeugnis.id, { art: z.zeugnis.art, nummer: z.zeugnis.nummer, aussteller: z.zeugnis.aussteller, datum: z.zeugnis.datum, dokument: z.zeugnis.dokument, chargen: rest, version: z.zeugnis.version })
      onGeaendert({ tone: 'positive', title: `Zeugnis ${z.zeugnis.nummer} gelöst.`, text: rest.length === 0 ? 'Es hing an keiner weiteren Charge und ist gelöscht.' : `Hängt weiter an ${rest.join(', ')}.` })
    } catch (e) {
      onGeaendert({ tone: 'negative', title: 'Zeugnis nicht gelöst.', text: fehlertext(e) })
    }
  }
  const zeile = (z: Chargenzeugnis, loesbar: boolean) => (
    <li key={`${z.zeugnis.id}-${z.charge}`}>
      <strong>{z.zeugnis.artText}</strong> <span className="tw-mono">{z.zeugnis.nummer}</span> · {z.zeugnis.aussteller}
      {z.zeugnis.datum ? ` · ${formatDate(z.zeugnis.datum)}` : ''}
      {z.vonVorfahre ? <> · aus Charge <a className="tw-link tw-mono" href={hrefFor({ page: 'charge', nummer: z.charge, nurAnzeigen })}>{z.charge}</a></> : null}
      <br /><span className="tw-caption">{z.zeugnis.dokument ? `Ablage: ${z.zeugnis.dokument}` : 'Datei folgt mit dem DMS.'}</span>
      {loesbar ? <> <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" onClick={() => void loesen(z)}>Lösen</button></> : null}
    </li>
  )
  const setze = (feld: keyof ZeugnisFormular) => (e: { target: { value: string } }) => { const wert = e.target.value; setNeu((x) => (x ? { ...x, [feld]: wert } : x)) }

  return (
    <Card title="Zeugnisse" id="card-msc-zeugnisse"
      actions={aendern && !neu ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setNeu(leeresZeugnis())}>Zeugnis hinzufügen</button> : undefined}>
      {eigene.length === 0 && geerbt.length === 0 && !neu ? <p className="tw-muted">Kein Zeugnis an dieser Charge und ihren Vorfahren.</p> : null}
      {eigene.length > 0 ? <ul className="tw-list-plain" aria-label="Eigene Zeugnisse">{eigene.map((z) => zeile(z, aendern))}</ul> : null}
      {geerbt.length > 0 ? (
        <>
          <h3 className="tw-caption">Von Vorfahren</h3>
          <ul className="tw-list-plain" aria-label="Zeugnisse der Vorfahren">{geerbt.map((z) => zeile(z, false))}</ul>
        </>
      ) : null}
      {neu ? (
        <form className="tw-form" aria-label="Zeugnis hinzufügen" onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
          {fehler[''] ? <p className="tw-msg tw-msg-error" role="alert">{fehler['']}</p> : null}
          <div className="tw-form-grid">
            <Field id="msc-z-art" label="Art" required error={fehler.art}>
              <Auswahlliste id="msc-z-art" value={neu.art} onChange={setze('art')} eintraege={arten} {...fieldAria('msc-z-art', fehler.art)} />
            </Field>
            <Field id="msc-z-nummer" label="Zeugnisnummer" required error={fehler.nummer}>
              <input id="msc-z-nummer" className="tw-input tw-mono" value={neu.nummer} maxLength={40} autoComplete="off" aria-required="true" onChange={setze('nummer')} {...fieldAria('msc-z-nummer', fehler.nummer)} />
            </Field>
            <Field id="msc-z-aussteller" label="Aussteller" required error={fehler.aussteller}>
              <input id="msc-z-aussteller" className="tw-input" value={neu.aussteller} maxLength={80} autoComplete="off" aria-required="true" onChange={setze('aussteller')} {...fieldAria('msc-z-aussteller', fehler.aussteller)} />
            </Field>
            <Field id="msc-z-datum" label="Datum" error={fehler.datum}>
              <input id="msc-z-datum" className="tw-input" type="date" value={neu.datum} onChange={setze('datum')} {...fieldAria('msc-z-datum', fehler.datum)} />
            </Field>
            <Field id="msc-z-dokument" label="Ablage" wide hint="Platzhalter bis zum DMS, z. B. Ordner oder Dateiname" error={fehler.dokument}>
              <input id="msc-z-dokument" className="tw-input" value={neu.dokument} maxLength={200} autoComplete="off" onChange={setze('dokument')} {...fieldAria('msc-z-dokument', fehler.dokument, 'hint')} />
            </Field>
          </div>
          <div className="tw-form-row">
            <button type="submit" className="tw-btn tw-btn-emphasized">Zeugnis anlegen</button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setNeu(null); setFehler({}) }}>Abbrechen</button>
          </div>
        </form>
      ) : null}
    </Card>
  )
}
