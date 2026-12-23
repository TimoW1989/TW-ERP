import { useEffect, useMemo, useState } from 'react'
import { ApiError, fehlertext, type Bausteineingabe } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatNumber, parseNumber, zahlmeldung } from '../../lib/format'
import { feldwert, type AgZeile } from '../../lib/kalkulationFormular'
import { frageText } from '../../lib/rueckfrage'
import { berechneKostenbaustein, createKostenbausteinvorlage, getKostenbausteinvorlagen, OBERFLAECHE, type Bausteinergebnis, type Kostenbausteininfo, type Kostenbausteinvorlage } from '../../lib/unterteile'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

/**
 * Kostenbaustein eines Arbeitsgangs (z. B. Pulverbeschichtung): rechnet am Server aus wenigen Angaben tr, te und Verbrauch je Stück und trägt sie auf
 * Knopfdruck ein. Die Maske zeichnet er aus der Beschreibung des Bausteins; benannte Vorlagen füllen alles außer der Oberfläche des Teils.
 */
export function Bausteindialog({ info, zeile, oberflaeche, onUebernehmen, onAbbrechen }: {
  info: Kostenbausteininfo
  zeile: AgZeile
  /** Oberfläche aus dem Kopf der Kalkulation, wie eingegeben. */
  oberflaeche: string
  onUebernehmen: (eingabe: Bausteineingabe, ergebnis: Bausteinergebnis) => void
  onAbbrechen: () => void
}) {
  const darf = useDarf()
  const bisher = zeile.baustein?.typ === info.typ ? zeile.baustein.werte : null
  const texte = (werte: Readonly<Record<string, number | null>>): Record<string, string> => Object.fromEntries(info.parameter.map((p) => [p.name, feldwert(werte[p.name])]))
  // Die Fläche im Kopf gilt; eine hinterlegte ältere stünde sonst still daneben.
  const [werte, setWerte] = useState<Record<string, string>>(() => ({ ...texte(bisher ?? {}), ...(oberflaeche.trim() ? { [OBERFLAECHE]: oberflaeche.trim() } : {}) }))
  const [vorlagen, setVorlagen] = useState<Kostenbausteinvorlage[]>([])
  const [vorlage, setVorlage] = useState('')
  const [gerechnet, setGerechnet] = useState<{ stand: string; ergebnis: Bausteinergebnis | null; fehler: string | null } | null>(null)
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  const vorlagenSehen = darf('kalkulation.vorlagen.sehen')
  useEffect(() => {
    if (!vorlagenSehen) return
    const ctrl = new AbortController()
    getKostenbausteinvorlagen(ctrl.signal).then((l) => setVorlagen(l.filter((v) => v.eingabe.typ === info.typ)), () => undefined)
    return () => ctrl.abort()
  }, [vorlagenSehen, info.typ])

  const zahl = (name: string) => { const t = werte[name] ?? ''; return t.trim() ? parseNumber(t) : null }
  const ungueltig = info.parameter.filter((p) => Number.isNaN(zahl(p.name) ?? 0)).map((p) => p.name)
  const eingabe: Bausteineingabe = { typ: info.typ, werte: Object.fromEntries(info.parameter.map((p) => [p.name, zahl(p.name)])) }
  const stand = ungueltig.length > 0 ? '' : JSON.stringify(eingabe)
  useEffect(() => {
    if (!stand) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      berechneKostenbaustein(JSON.parse(stand) as Bausteineingabe, ctrl.signal).then((ergebnis) => setGerechnet({ stand, ergebnis, fehler: null }), (e: unknown) => { if (!ctrl.signal.aborted) setGerechnet({ stand, ergebnis: null, fehler: fehlertext(e) }) })
    }, 200)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [stand])

  const e = stand ? (gerechnet?.ergebnis ?? null) : null
  /** Übernommen wird nur, was zu genau diesen Eingaben gerechnet ist. */
  const fertig = e?.rechenbar === true && gerechnet?.stand === stand ? e : null
  const gruppen = useMemo(() => [...new Set(info.parameter.map((p) => p.gruppe))], [info])
  const setze = (name: string, wert: string) => setWerte((w) => ({ ...w, [name]: wert }))
  const feldmeldung = (name: string) => (ungueltig.includes(name) ? zahlmeldung(werte[name], 'Keine Zahl.') : (werte[name] ?? '').trim() ? e?.meldungen.find((m) => m.schwere === 'Fehler' && m.parameter === name)?.text : undefined)
  const offen = e?.meldungen.filter((m) => !(m.parameter && feldmeldung(m.parameter))) ?? []

  const waehle = (id: string) => {
    setVorlage(id)
    const v = vorlagen.find((x) => x.id === id)
    if (v) setWerte((w) => ({ ...texte(v.eingabe.werte), [OBERFLAECHE]: w[OBERFLAECHE] ?? '' }))
  }
  const sichereVorlage = async () => {
    const name = await frageText({ titel: `Vorlage ${info.bezeichnung}`, text: 'Alle Angaben außer der Oberfläche; sie steht danach in jeder Kalkulation zur Wahl.', aktion: 'Sichern', ton: 'normal', feld: 'Bezeichnung', hinweis: 'z. B. RAL 7016 Feinstruktur', maxLength: 80 })
    if (name === null) return
    try {
      const v = await createKostenbausteinvorlage(name, eingabe)
      setVorlagen((l) => [...l, v].sort((a, b) => a.name.localeCompare(b.name, 'de')))
      setVorlage(v.id)
      setMeldung({ ok: true, text: `Vorlage „${v.name}“ gesichert.` })
    } catch (x) {
      setMeldung({ ok: false, text: x instanceof ApiError ? (Object.values(x.fields)[0] ?? x.message) : fehlertext(x) })
    }
  }
  return (
    <Dialog id="ka-baustein" formular titel={`${info.bezeichnung}, Arbeitsgang ${zeile.nummer}`} onAbbruch={onAbbrechen}>
      <form className="tw-form" noValidate onSubmit={(x) => { x.preventDefault(); if (fertig) onUebernehmen(eingabe, fertig) }}>
        {vorlagen.length > 0 ? (
          <Field id="kb-vorlage" label="Vorlage">
            <Auswahlliste id="kb-vorlage" value={vorlage} leer="ohne Vorlage" onChange={(x) => waehle(x.target.value)} eintraege={vorlagen.map((v) => ({ wert: v.id, text: v.name }))} />
          </Field>
        ) : null}
        {gruppen.map((g) => (
          <fieldset key={g} className="tw-kb-gruppe">
            <legend className="tw-label">{g}</legend>
            {info.parameter.filter((p) => p.gruppe === g).map((p, i) => {
              const id = `kb-${p.name}`
              if (p.typ === 'Schalter') {
                return <label key={p.name} className="tw-check" htmlFor={id}><input id={id} type="checkbox" checked={werte[p.name] === '1'} onChange={(x) => setze(p.name, x.target.checked ? '1' : '0')} />{p.bezeichnung}</label>
              }
              return (
                <Field key={p.name} id={id} label={p.bezeichnung} unit={p.einheit ?? undefined} number required={p.standard === null && !p.optional} error={feldmeldung(p.name)} hint={p.hinweis}>
                  <input id={id} data-startfokus={g === gruppen[0] && i === (werte[OBERFLAECHE] ? 1 : 0) || undefined} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" placeholder={p.standard === null ? undefined : feldwert(p.standard)} value={werte[p.name] ?? ''}
                    onFocus={(x) => x.target.select()} onChange={(x) => setze(p.name, x.target.value)} {...fieldAria(id, feldmeldung(p.name), p.hinweis)} />
                </Field>
              )
            })}
          </fieldset>
        ))}
        {gerechnet?.fehler ? <MessageStrip tone="negative" title="Nicht gerechnet.">{gerechnet.fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} title={meldung.ok ? 'Vorlage' : 'Vorlage nicht gesichert.'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <div role="status" className="tw-kb-ergebnis">
          {e?.rechenbar ? (
            <>
              <strong>{`tr ${formatNumber(e.trMin)} min · te ${feldwert(e.teMin)} min${e.verbrauchJeStueckEuro === undefined ? '' : ` · Verbrauch ${formatNumber(e.verbrauchJeStueckEuro, 4)} € je Stk`}`}</strong>
              {e.kostenweg ? <ul className="tw-caption">{e.kostenweg.map((t) => <li key={t}>{t}</li>)}</ul> : null}
            </>
          ) : null}
          {offen.length > 0 ? <p className="tw-caption">{offen.map((m) => m.text).join(' ')}</p> : null}
        </div>
        <div className="tw-frage-aktionen">
          {darf('kalkulation.vorlagen.aendern') ? <button type="button" className="tw-btn tw-btn-transparent" disabled={!fertig} onClick={() => void sichereVorlage()}>Als Vorlage sichern …</button> : null}
          <button type="button" className="tw-btn" onClick={onAbbrechen}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={!fertig}>In den Arbeitsgang übernehmen</button>
        </div>
      </form>
    </Dialog>
  )
}
