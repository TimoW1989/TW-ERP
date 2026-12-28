import { useCallback, useRef, useState } from 'react'
import { getKalkulationen, type KalkulationUebersicht } from '../../lib/api'
import { VERSIONSSTATUS } from '../../lib/kalkulationsteil'
import { useOffeneEingabe } from '../../lib/offeneEingabe'
import { hrefFor } from '../../lib/router'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Field, fieldAria } from '../Field'

const HOECHSTENS = 20
const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Teil' }, { kopf: 'Artikel' }, { kopf: 'Kunde' }, { kopf: 'Stand', gedaempft: true }]
export type GewaehlteKalkulation = Pick<KalkulationUebersicht, 'nummer' | 'bezeichnung' | 'kunde'>

/** Kalkulation nach Nummer, Teil, Artikel, Zeichnung oder Kunde suchen. Wählbar ist nur, was freigegeben ist; wer eine andere nennt, liest, was fehlt. */
export function Kalkulationswahl({ id, label, wert, onWahl, hint }: { id: string; label: string; wert: GewaehlteKalkulation | null; onWahl: (k: GewaehlteKalkulation | null) => void; hint?: string }) {
  const treffer = useRef(new Map<string, KalkulationUebersicht>())
  const [text, setText] = useState('')
  const [genannt, setGenannt] = useState<KalkulationUebersicht | null>(null)
  const [sucht, setSucht] = useState(false)
  const lade = useCallback(async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const l = await getKalkulationen({ suche, groesse: HOECHSTENS }, signal)
    treffer.current = new Map(l.zeilen.map((k) => [String(k.nummer), k]))
    setGenannt(l.zeilen.find((k) => String(k.nummer) === suche.trim()) ?? null)
    return {
      eintraege: l.zeilen.map((k) => ({
        wert: String(k.nummer), text: String(k.nummer), suche: k.bezeichnung, gesperrt: k.freigegebeneVersion === null,
        zellen: [String(k.nummer), k.bezeichnung, [k.artikel ?? k.zeichnungsnummer, k.index].filter(Boolean).join(' ') || '–', k.kunde ?? '–', k.freigegebeneVersion === null ? VERSIONSSTATUS[k.status] : `Version ${k.freigegebeneVersion} frei`],
      })), treffer: l.treffer,
    }
  }, [])
  const waehle = (eingabe: string): boolean => {
    const k = treffer.current.get(eingabe.trim())
    if (!k || k.freigegebeneVersion === null) return false
    setText('')
    onWahl({ nummer: k.nummer, bezeichnung: k.bezeichnung, kunde: k.kunde })
    return true
  }
  const tippe = (eingabe: string) => {
    if (waehle(eingabe)) return
    setText(eingabe)
    if (wert) onWahl(null)
  }
  const offen = wert === null && text.trim() !== ''
  // Halb Getipptes hält das Sichern an, statt still ohne Kalkulation weiterzugehen.
  const rahmen = useRef<HTMLSpanElement>(null)
  const [angehalten, setAngehalten] = useState<string | null>(null)
  useOffeneEingabe(rahmen, offen && !sucht, () => { setAngehalten(text); return true })
  const zu = offen && genannt?.freigegebeneVersion === null && String(genannt.nummer) === text.trim() ? genannt : null
  const fehler = zu ? `Kalkulation ${zu.nummer} ist ${zu.status === 'Verworfen' ? 'verworfen' : 'in Arbeit'}. ${zu.status === 'Verworfen' ? 'Erst eine neue Version anlegen und freigeben.' : zu.artikel === null ? 'Erst einen Artikel oder Vorartikel eintragen und freigeben.' : 'Erst freigeben.'}` : offen && !sucht && angehalten === text ? `„${text.trim()}“ ist keine gewählte Kalkulation: aus der Liste wählen oder das Feld leeren.` : undefined
  const meldung = fehler ?? (offen ? (sucht ? 'Wird gesucht …' : 'Noch keine Kalkulation gewählt.') : hint)
  return (
    <Field id={id} label={label} error={fehler} hint={meldung} extra={zu ? <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: zu.nummer })}>Kalkulation {zu.nummer} öffnen</a> : undefined}>
      <span ref={rahmen} className="tw-auswahl" onFocusCapture={(e) => { if (e.target instanceof HTMLInputElement) e.target.select() }}>
        <Auswahlliste id={id} freitext lade={lade} value={wert ? `${wert.nummer} ${wert.bezeichnung}` : text} onChange={(e) => tippe(e.target.value)} onUebernommen={(w) => void waehle(w)} onGefunden={(w) => void waehle(w)} onSucht={setSucht} spalten={SPALTEN} maxLength={80}
          placeholder="Nummer, Teil oder Artikel" keineTreffer="Keine Kalkulation gefunden." {...fieldAria(id, fehler, meldung)} />
      </span>
    </Field>
  )
}
