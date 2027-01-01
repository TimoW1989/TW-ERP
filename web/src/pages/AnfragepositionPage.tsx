import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Grunddialog } from '../components/anfrage/Positionsdialoge'
import { Positionsleiste } from '../components/anfrage/Positionsleiste'
import { Positionsliste } from '../components/anfrage/Positionsliste'
import { Zeichnungsansicht } from '../components/dokumente/Zeichnungsansicht'
import { MessageStrip } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { getAnfrage, getAnfragevorgaben, getNachkalkulation, istFremd, naechsteOffene, positionsaktion, uebernimmNachkalkulation, type Anfragemappe, type Anfragevorgaben, type Nachkalkulationsvergleich, type Positionsaktion } from '../lib/anfragen'
import { useDarf, useIch } from '../lib/berechtigungen'
import type { Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { KalkulationPage, type Positionsbezug } from './KalkulationPage'

const ZEICHNUNG = 'tw-erp.zeichnung-daneben'

/**
 * Schnellkalkulation (KA22 1000001/3): links alle Positionen, in der Mitte dieselbe Seite wie KA01/KA02, vorbelegt mit Teil und Mengen der Anfrage, rechts auf
 * Wunsch die Zeichnung. Strg+Enter sichert, kennzeichnet als kalkuliert und öffnet die nächste eigene; Alt+↑/↓ blättert, F9 zeigt die Zeichnung, F3 führt zur
 * Anfrage. Liste und Zeichnung bleiben beim Blättern stehen.
 */
export function AnfragepositionPage({ nummer, position: nr, absender, onOpen }: { absender?: string; nummer: number; position: number; onOpen: (r: Route) => void }) {
  const ich = useIch()?.benutzer.id
  const mitDokumenten = useDarf()('dms.dokument.sehen')
  const [mappe, setMappe] = useState<Anfragemappe | null>(null)
  const [vorgaben, setVorgaben] = useState<Anfragevorgaben | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [dialog, setDialog] = useState<'Rueckfrage' | 'NichtMachbar' | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  /** Gilt für alle Positionen und bleibt gemerkt: Wer nach Zeichnung kalkuliert, will sie jedes Mal sehen. */
  const [zeichnung, setZeichnung] = useState(() => window.localStorage.getItem(ZEICHNUNG) !== 'aus')
  const zeigeZeichnung = (an: boolean) => { setZeichnung(an); window.localStorage.setItem(ZEICHNUNG, an ? 'an' : 'aus') }

  const lade = useCallback((signal?: AbortSignal) => getAnfrage(nummer, signal).then((a) => { setMappe(a); setFehler(null); return a }, (e: unknown) => { if (!signal?.aborted) setFehler(fehlertext(e)); return null }), [nummer])
  useEffect(() => {
    const ctrl = new AbortController()
    void lade(ctrl.signal)
    getAnfragevorgaben('', ctrl.signal).then(setVorgaben, () => undefined)
    return () => ctrl.abort()
  }, [lade])

  const p = mappe?.positionen.find((x) => x.position === nr) ?? null
  // Mit jedem neuen Stand der Mappe neu geholt: Der Vergleich trägt die Zeilenversion der Kalkulation, die übernommen wird.
  const [vergleich, setVergleich] = useState<{ position: string; v: Nachkalkulationsvergleich } | null>(null)
  const [mappenId, vergleichbar] = [mappe?.id, p !== null && p.nachkalkulation != null && p.nachkalkulation.aenderungen.length > 0 ? p.id : null]
  useEffect(() => {
    if (!mappenId || !vergleichbar) return
    const ctrl = new AbortController()
    getNachkalkulation(mappenId, vergleichbar, ctrl.signal).then((v) => setVergleich(v ? { position: vergleichbar, v } : null), (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [mappe, mappenId, vergleichbar])
  const fremd = p !== null && istFremd(p, ich)
  const gesperrt = !mappe || !p ? null
    : mappe.status !== 'Offen' ? `Anfrage ${mappe.nummer} ist abgeschlossen.`
    : fremd ? `Diese Position bearbeitet ${p.bearbeiter ?? 'jemand anderes'}. Mit „Übernehmen“ wird sie Ihre.`
    : p.status === 'NichtMachbar' ? 'Die Position ist als nicht machbar gekennzeichnet; zum Ändern erst wieder öffnen.' : null

  /** Befehl zur Position; bei einem Konflikt zeigt die Meldung den neuen Stand gleich mit. */
  const fuehreAus = async (aktion: Positionsaktion): Promise<Anfragemappe | null> => {
    if (!mappe || !p || laeuft) return null
    setLaeuft(true)
    try {
      const neu = await positionsaktion(mappe.id, aktion, [p])
      setMappe(neu)
      setFehler(null)
      return neu
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) await lade()
      setFehler(fehlertext(e))
      return null
    } finally {
      setLaeuft(false)
    }
  }
  const weiter = (a: Anfragemappe, titel: string, text = '') => {
    const naechste = naechsteOffene(a.positionen, ich, nr)
    meldeNachWechsel(titel, [text, naechste ? '' : 'Keine weitere Position ist für Sie offen.'].filter(Boolean).join(' '))
    onOpen(naechste ? { page: 'anfrage-position', nummer, position: naechste.position } : { page: 'anfrage', nummer })
  }
  const fertig = async () => {
    // Die Mappe kennt die gerade gesicherte Kalkulation noch nicht: erst den Stand holen, dann kennzeichnen.
    const stand = await lade()
    const q = stand?.positionen.find((x) => x.position === nr)
    if (!stand || !q) return
    if (q.kalkulation === null || q.status === 'Freigegeben' || q.status === 'Kalkuliert' || istFremd(q, ich) || stand.status !== 'Offen') { weiter(stand, `Position ${nr} gesichert.`); return }
    try {
      const neu = await positionsaktion(stand.id, 'Kalkuliert', [q])
      // Eine offene Rückfrage geht vor: Der Preis steht, als kalkuliert zählt die Position erst nach der Antwort.
      const wartet = neu.positionen.find((x) => x.position === nr)?.status === 'Rueckfrage'
      weiter(neu, wartet ? `Position ${nr} gesichert, Rückfrage noch offen.` : `Position ${nr} kalkuliert.`, wartet ? 'Sie bleibt in „Rückfrage“, bis die Antwort da ist.' : '')
    } catch (e) {
      setFehler(fehlertext(e))
    }
  }
  const blaettere = (richtung: 1 | -1) => {
    const i = mappe?.positionen.findIndex((x) => x.position === nr) ?? -1
    const ziel = i < 0 ? undefined : mappe?.positionen[i + richtung]
    if (ziel) onOpen({ page: 'anfrage-position', nummer, position: ziel.position })
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    // Der Verschnittplan liegt über der Kalkulation: dort nicht weiterblättern.
    if (document.querySelector('.tw-durchgang[hidden]') && e.key !== 'F9') return
    if (e.key === 'F9' && mitDokumenten && !document.querySelector('dialog[open]')) { e.preventDefault(); zeigeZeichnung(!zeichnung); return }
    if (!e.altKey || e.ctrlKey || (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') || document.querySelector('dialog[open]')) return
    e.preventDefault()
    // Auswahllisten öffnen sich sonst mit derselben Taste.
    e.stopPropagation()
    blaettere(e.key === 'ArrowDown' ? 1 : -1)
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey, true)
    return () => window.removeEventListener('keydown', onKey, true)
  }, [])

  /** Die Kalkulationsseite führt sonst zur Liste bzw. wechselt nach dem Anlegen ihre Adresse; hier bleibt man bei der Anfrage. */
  const oeffne = useMemo(() => (r: Route) => { if (r.page === 'kalkulationen') onOpen({ page: 'anfrage', nummer }); else onOpen(r) }, [nummer, onOpen])

  if (!mappe || !p) {
    return (
      <div className="tw-listpage"><div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Position nicht geladen.">{fehler}</MessageStrip>
          : mappe ? <MessageStrip tone="negative" title={`Position ${nr} gibt es in Anfrage ${nummer} nicht.`} actions={<button type="button" className="tw-btn" onClick={() => onOpen({ page: 'anfrage', nummer })}>Zur Anfrage</button>}>Sie wurde inzwischen entfernt, oder die Nummer stimmt nicht.</MessageStrip>
          : <p className="tw-muted">Position wird geladen …</p>}
      </div></div>
    )
  }
  const bezug: Positionsbezug = {
    id: p.id,
    anfrage: mappe.nummer,
    position: p.position,
    teil: { artikel: p.artikel, index: p.index, kunde: mappe.kunde, zeichnungsnummer: p.zeichnungsnummer },
    bezeichnung: p.bezeichnung,
    staffelmengen: p.vorgabe.staffelmengen,
    hauptmenge: p.vorgabe.hauptmenge,
    preiseinheit: p.vorgabe.preiseinheit,
    schema: p.vorgabe.kalkulationsschema,
    verfahren: p.verfahren,
    oberflaeche: p.oberflaeche,
    gesperrt,
    vergleich: vergleich !== null && vergleich.position === vergleichbar ? vergleich.v : null,
    onNeueAngaben: (v) => uebernimmNachkalkulation(mappe.id, p.id, v),
    onGesichert: () => void lade(),
    onFertig: () => void fertig(),
    leiste: (
      <>
        <Positionsleiste mappe={mappe} position={p} fremd={fremd} sperre={laeuft || mappe.status !== 'Offen'} onBlaettern={blaettere} onUebernehmen={() => void fuehreAus('Uebernehmen')} onGesehen={() => void fuehreAus('Gesehen')}
          onOeffnen={() => void fuehreAus('Oeffnen')} onRueckfrage={() => setDialog('Rueckfrage')} onNichtMachbar={() => setDialog('NichtMachbar')} zeichnung={mitDokumenten ? zeichnung : null} onZeichnung={() => zeigeZeichnung(!zeichnung)} />
        {fehler ? <MessageStrip tone="negative" title="Nicht ausgeführt." onClose={() => setFehler(null)}>{fehler}</MessageStrip> : null}
      </>
    ),
  }
  return (
    <>
      <div className={mitDokumenten && zeichnung ? 'tw-schnell tw-schnell-blatt' : 'tw-schnell'}>
        <Positionsliste mappe={mappe} position={p.position} ich={ich} />
        <KalkulationPage key={p.id} nummer={p.kalkulation} position={bezug} absender={absender} onOpen={oeffne} />
        {mitDokumenten && zeichnung ? <Zeichnungsansicht artikel={p.artikel} index={p.index} onSchliessen={() => zeigeZeichnung(false)} /> : null}
      </div>
      {dialog === 'Rueckfrage' ? (
        <Grunddialog titel={`Rückfrage zu Position ${p.position}`} text="Der Vertrieb bekommt sie als Aufgabe. Kalkulieren können Sie weiter." aktion="Rückfrage stellen" feld="Frage" gruende={(vorgaben?.rueckfragegruende ?? []).filter((g) => g.kennung !== 'IndexOffen')}
          onSichern={(grund, text) => positionsaktion(mappe.id, 'Rueckfrage', [p], { grund, text })} onFertig={(a) => { setMappe(a); setDialog(null) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {dialog === 'NichtMachbar' ? (
        <Grunddialog titel={`Position ${p.position} ist nicht machbar`} text="Sie erscheint in der Staffelübersicht mit diesem Grund; der Vorartikel bleibt." aktion="Nicht machbar" negativ gruende={vorgaben?.ablehnungsgruende ?? []}
          onSichern={(grund, text) => positionsaktion(mappe.id, 'NichtMachbar', [p], { grund, text })} onFertig={(a) => { setMappe(a); setDialog(null); weiter(a, `Position ${p.position} ist als nicht machbar gekennzeichnet.`) }} onAbbruch={() => setDialog(null)} />
      ) : null}
    </>
  )
}
