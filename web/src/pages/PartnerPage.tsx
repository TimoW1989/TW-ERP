import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { Menueknopf } from '../components/Menueknopf'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Adressenkarte } from '../components/partner/Adressenkarte'
import { Ansprechpartnerkarte } from '../components/partner/Ansprechpartnerkarte'
import { Dublettenhinweis } from '../components/partner/Dublettenhinweis'
import { Rollenkarte } from '../components/partner/Rollenkarte'
import { Sperrenkarte } from '../components/partner/Sperrenkarte'
import { Kundenauftragskarte } from '../components/auftrag/Kundenauftragskarte'
import { Kundenpreiskarte } from '../components/preise/Kundenpreiskarte'
import { Vorgabenkarte } from '../components/partner/Vorgabenkarte'
import { ApiError, anfrage, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import { partnerbezug } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import {
  aktiviereRolle, deletePartner, getBedingungen, getBetreuer, getPartner, getPartnerAenderungen, leereRolle, leeresPartnerformular, partnerformularAus, partnerformularZuEingabe, PARTNERROLLEN, rollenText, SPERRE, textZu,
  type Bedingung, type Feldfehler, type Partner, type PartnerFormular, type Partnerrolle, type RolleFormular,
} from '../lib/partner'
import { usePartnerstamm } from '../lib/partnerstamm'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
type Textfeld = Exclude<{ [K in keyof PartnerFormular]: PartnerFormular[K] extends string ? K : never }[keyof PartnerFormular], never>

/**
 * Partner ändern (BP02) und anzeigen (BP03). Kopf und Rollen sichert Strg+S; Adressen, Ansprechpartner, Vorgaben, Sperren und Dokumente
 * sichern sofort und für sich. Felder ohne Feldrecht fehlen.
 */
export function PartnerPage({ nummer, nurAnzeigen, onOpen }: { nummer: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const stamm = usePartnerstamm()
  const nurLesen = Boolean(nurAnzeigen) || !darf('partner.stamm.aendern')
  const kontakte = darf('partner.ansprechpartner.sehen')
  const konditionen = darf('partner.konditionen.sehen')
  const [p, setP] = useState<Partner | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<PartnerFormular>(leeresPartnerformular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)
  const [stand, setStand] = useState(0)
  const [bedingungen, setBedingungen] = useState<Bedingung[]>([])
  const [betreuer, setBetreuer] = useState<{ id: string; name: string }[]>([])

  useEffect(() => {
    const ctrl = new AbortController()
    getPartner(nummer, ctrl.signal).then(
      (x) => { setP(x); laden(partnerformularAus(x)); setFehler({}) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Partner ${nummer} gibt es nicht.` : 'Partner nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer, stand, laden])
  useEffect(() => {
    const ctrl = new AbortController()
    if (konditionen) getBedingungen(ctrl.signal).then(setBedingungen, () => undefined)
    if (!nurLesen) getBetreuer(ctrl.signal).then(setBetreuer, () => undefined)
    return () => ctrl.abort()
  }, [konditionen, nurLesen])

  /** Ein Teil (Adresse, Sperre …) ist gesichert: Stand übernehmen, offene Eingaben im Kopf bleiben. */
  const teilGesichert = (neu: Partner, text: string) => {
    setP(neu)
    if (!geaendert) laden(partnerformularAus(neu))
    setMeldung({ tone: 'positive', title: text, text: `${neu.nummer} ${neu.kurzname}` })
  }
  const teilFehler = (text: string) => setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text })

  const sichern = useCallback(async () => {
    if (!p || sichert || nurLesen) return
    const { eingabe, fehler: hier } = partnerformularZuEingabe(form, p.version)
    if (Object.keys(hier).length > 0) {
      mitFehlerfokus(() => setFehler(hier))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(hier).join(' ') })
      return
    }
    setSichert(true)
    try {
      const neu = await anfrage<Partner>('PUT', `/api/partner/${p.id}`, eingabe)
      setP(neu)
      laden(partnerformularAus(neu))
      setFehler({})
      setMeldung({ tone: 'positive', title: `Partner ${neu.nummer} gesichert.`, text: neu.name })
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Nicht gesichert: Konflikt.' : 'Nicht gesichert.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally {
      setSichert(false)
    }
  }, [form, laden, nurLesen, p, sichert])

  const aktiviere = async (rolle: Partnerrolle) => {
    if (!p) return
    try {
      const neu = await aktiviereRolle(p, rolle)
      setP(neu)
      laden(partnerformularAus(neu))
      setMeldung({ tone: 'positive', title: rolle === 'Kunde' ? `${neu.kurzname} ist jetzt Kunde.` : `${neu.kurzname} ist als ${rolle} aktiv.`, text: `Die Nummer bleibt ${neu.nummer}.` })
    } catch (e) {
      setMeldung({ tone: e instanceof ApiError && e.status === 400 ? 'warning' : 'negative', title: 'Noch nicht möglich.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
  }
  const loesche = async () => {
    if (!p || !(await bestaetige({ titel: `Partner ${p.nummer} löschen?`, text: `${p.name} mit Adressen, Ansprechpartnern und Vorgaben. Das lässt sich nicht rückgängig machen.`, aktion: 'Löschen' }))) return
    try {
      await deletePartner(p.id, p.version)
      freigeben()
      meldeNachWechsel(`Partner ${p.nummer} gelöscht.`)
      onOpen({ page: 'partnerliste' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }

  const liste: Route = { page: 'partnerliste', ...(nurAnzeigen ? { nurAnzeigen } : {}) }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: Textfeld) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (fehler[feld]) setFehler((x) => ({ ...x, [feld]: undefined }))
  }
  const aendereRolle = (rolle: Partnerrolle, teil: Partial<RolleFormular>) => setForm((f) => ({ ...f, rollen: f.rollen.map((r) => (r.rolle === rolle ? { ...r, ...teil } : r)) }))
  const feld = (name: Textfeld, label: string, max: number, mehr: { hint?: string; wide?: boolean; required?: boolean } = {}) => (
    <Field id={`bp-${name}`} label={label} wide={mehr.wide} required={mehr.required} error={fehler[name]} hint={mehr.hint}>
      <input id={`bp-${name}`} className="tw-input" value={form[name]} maxLength={max} autoComplete="off" aria-required={mehr.required || undefined} onChange={setze(name)} {...fieldAria(`bp-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const wahl = (name: Textfeld, label: string, eintraege: { wert: string; text: string }[], mehr: { leer?: string; filter?: boolean; hint?: string } = {}) => (
    <Field id={`bp-${name}`} label={label} error={fehler[name]} hint={mehr.hint}>
      <Auswahlliste id={`bp-${name}`} leer={mehr.leer} filter={mehr.filter} value={form[name]} onChange={setze(name)} eintraege={eintraege} {...fieldAria(`bp-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const pId = p?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getPartnerAenderungen(pId ?? '', signal), [pId])
  const land = stamm?.laender.find((l) => l.wert === form.land)
  const freieRollen = PARTNERROLLEN.filter((r) => !form.rollen.some((x) => x.rolle === r))
  // Ein Betreuer, den es nicht mehr gibt, bleibt sichtbar.
  const betreuerliste = p?.betreuerId && !betreuer.some((b) => b.id === p.betreuerId) ? [{ id: p.betreuerId, name: p.betreuer ?? '–' }, ...betreuer] : betreuer
  const namensaenderung = p !== null && (form.name !== p.name || form.ustIdNr !== (p.ustIdNr ?? '') || form.eMail !== (p.eMail ?? '') || form.telefon !== (p.telefon ?? ''))

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{p ? `${p.nummer} ${p.name}` : `Partner ${nummer}`}</h1>
            {p?.sperren.filter((s) => s.wirksam).map((s) => <StatusBadge key={s.id} tone="negative">{SPERRE[s.art]}</StatusBadge>)}
            {p?.vorgaben.some((v) => v.art === 'Rezyklat' && v.geltung === 'Kunde' && v.wert === 'Gesperrt') ? <StatusBadge tone="warning">kein Regenerat</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {nurLesen ? 'Partner anzeigen' : 'Partner ändern'} <span className="tw-mono">{nurLesen ? 'BP03' : 'BP02'}</span>
            {p ? ` · ${rollenText(p.rollen)}${p.betreuer ? ` · Betreuer ${p.betreuer}` : ''} · geändert ${formatTag(p.geaendertAm)}` : null}
            {p?.telefon ? <> · <a className="tw-link" href={`tel:${p.telefon.replace(/[^\d+]/g, '')}`}>{p.telefon}</a></> : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : <button type="button" className="tw-btn tw-btn-emphasized" disabled={!p || sichert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>}
            {p && nurAnzeigen && darf('partner.stamm.aendern') ? <a className="tw-btn" href={hrefFor({ page: 'partner', nummer: p.nummer })}>Ändern</a> : null}
            {p && !nurLesen && freieRollen.length > 0 ? <Menueknopf text="Rolle hinzufügen" eintraege={freieRollen.map((r) => ({ wert: r, text: r }))} onWahl={(r) => setForm((f) => ({ ...f, rollen: [...f.rollen, leereRolle(r as Partnerrolle)] }))} /> : null}
            {p && !nurLesen && darf('partner.stamm.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loesche()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip>
          ) : null}
          {nurLesen && !nurAnzeigen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}
          {p ? (
            <>
              <Ansprechpartnerkarte partner={p} stamm={stamm} nurLesen={nurLesen} onPartner={teilGesichert} onFehler={teilFehler} />
              <Adressenkarte partner={p} stamm={stamm} nurLesen={nurLesen} onPartner={teilGesichert} />
              <form className="tw-form" aria-label="Partner" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
                <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen}>
                  {fehler.rollen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.rollen}</p> : null}
                  {form.rollen.map((r, i) => (
                    <Rollenkarte key={r.rolle} index={i} form={r} rolle={p.rollen.find((x) => x.rolle === r.rolle)} stamm={stamm} bedingungen={bedingungen} mindestwertStandard={p.mindestauftragswertStandardEuro} fehler={fehler} ungesichert={geaendert} nurLesen={nurLesen}
                      onAendern={(teil) => aendereRolle(r.rolle, teil)} onEntfernen={() => setForm((f) => ({ ...f, rollen: f.rollen.filter((x) => x.rolle !== r.rolle) }))} onAktivieren={() => void aktiviere(r.rolle)} />
                  ))}
                  <Card title="Firma" id="card-bp-firma">
                    <div className="tw-form-grid">
                      {feld('name', 'Name', 80, { required: true, wide: true })}
                      {feld('name2', 'Namenszusatz', 80)}
                      {feld('kurzname', 'Kurzname', 30, { hint: 'Für Listen; leer = aus dem Namen' })}
                      {kontakte ? feld('telefon', 'Telefon (Zentrale)', 40) : null}
                      {kontakte ? feld('eMail', 'E-Mail (allgemein)', 120) : null}
                      {wahl('land', 'Land', stamm?.laender ?? [], { filter: true })}
                      {wahl('sprache', 'Belegsprache', stamm?.sprachen ?? [], { leer: `${textZu(stamm?.sprachen, land?.sprache ?? p.spracheWirksam)} (aus dem Land)` })}
                      {wahl('waehrung', 'Währung', (stamm?.waehrungen ?? []).map((w) => ({ wert: w, text: w })))}
                      {wahl('betreuerId', 'Betreuer', betreuerliste.map((b) => ({ wert: b.id, text: b.name })), { leer: '–', filter: true })}
                      {feld('bemerkung', 'Bemerkung', 1000, { wide: true })}
                    </div>
                    {namensaenderung && !nurLesen ? <div className="tw-card-note"><Dublettenhinweis anfrage={{ name: form.name, ort: p.adressen[0]?.ort ?? '', land: form.land, ustIdNr: form.ustIdNr, eMail: form.eMail, telefon: form.telefon, ohne: p.id }} /></div> : null}
                  </Card>
                  {konditionen ? (
                    <Card title="Steuern und Buchhaltung" id="card-bp-steuern">
                      <div className="tw-form-grid">
                        {feld('ustIdNr', 'USt-IdNr.', 20, { hint: 'Geprüft werden Aufbau und, wo eindeutig, die Prüfziffer' })}
                        {feld('steuernummer', 'Steuernummer', 20)}
                        {wahl('steuerfall', 'Steuerfall', stamm?.steuerfaelle ?? [], { leer: p.steuerfallWirksam && !p.steuerfall ? `${textZu(stamm?.steuerfaelle, p.steuerfallWirksam)} (Vorschlag)` : p.steuerfall ? 'nach Land und USt-IdNr.' : 'offen, USt-IdNr. fehlt', hint: 'Vorschlag aus Land und USt-IdNr.' })}
                        {fehler.dublettengrund || form.dublettengrund ? feld('dublettengrund', 'Grund für einen zweiten Satz', 200) : null}
                        {form.rollen.some((r) => r.rolle === 'Kunde') ? feld('debitorennummer', 'Debitorennummer', 15) : null}
                        {form.rollen.some((r) => r.rolle !== 'Kunde') ? feld('kreditorennummer', 'Kreditorennummer', 15) : null}
                      </div>
                    </Card>
                  ) : null}
                </fieldset>
              </form>
              <Aenderungen laden={ladeAenderungen} stand={JSON.stringify([p.version, p.adressen.map((a) => a.version), p.ansprechpartner?.map((a) => a.version), p.sperren.length, p.vorgaben.map((v) => [v.id, v.version])])} />
            </>
          ) : null}
        </div>
        <div className="tw-col-side">
          {p ? (
            <>
              {p.rollen.some((r) => r.rolle === 'Kunde') ? <Vorgabenkarte partner={p} stamm={stamm} nurLesen={nurLesen} onPartner={teilGesichert} onFehler={teilFehler} /> : null}
              {p.rollen.some((r) => r.rolle === 'Kunde') && darf('auftrag.auftrag.sehen') ? <Kundenauftragskarte nummer={p.nummer} /> : null}
              {p.rollen.some((r) => r.rolle === 'Kunde') && darf('preise.liste.sehen') ? <Kundenpreiskarte nummer={p.nummer} /> : null}
              <Sperrenkarte partner={p} stamm={stamm} nurLesen={Boolean(nurAnzeigen)} onPartner={teilGesichert} onFehler={teilFehler} />
              {konditionen ? <Dokumentekarte objekt={partnerbezug(p.nummer)} nurLesen={nurLesen} /> : null}
            </>
          ) : null}
        </div>
      </div>
    </div>
  )
}
