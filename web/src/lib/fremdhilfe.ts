// Preise aus KA12 in der Kalkulation: Arten laden, zur gewählten Art den günstigsten gültigen Preis eintragen, andere zur Wahl stellen.
import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState, type Dispatch, type SetStateAction } from 'react'
import type { Fremdhilfe } from '../components/kalkulation/Arbeitsgangzeile'
import { fehlertext } from './api'
import { getFremdleistungen, getFremdvorschlag, type Fremdangebot, type Fremdbedarf, type Fremdleistungsart, type Fremdvorschlag } from './fremdleistungen'
import { parseNumber } from './format'
import { parseStaffel, uebernimmFremdpreis, type AgZeile, type KalkulationsFormular } from './kalkulationFormular'

/** Bedarf aus dem Formular; null, solange die Losgröße fehlt. */
export function fremdbedarf(f: Pick<KalkulationsFormular, 'losgroesse' | 'einstellteile' | 'ausschuss' | 'fertiggewicht' | 'oberflaeche' | 'staffel'>): Fremdbedarf | null {
  const zahl = (t: string) => { const n = parseNumber(t); return t.trim() && !Number.isNaN(n) && n > 0 ? n : null }
  const losgroesse = zahl(f.losgroesse)
  return losgroesse === null || !Number.isInteger(losgroesse) ? null
    : { losgroesse, einstellteile: Math.round(zahl(f.einstellteile) ?? 0), ausschussProzent: zahl(f.ausschuss) ?? 0, fertiggewichtKg: zahl(f.fertiggewicht), oberflaecheM2: zahl(f.oberflaeche), staffelmengen: parseStaffel(f.staffel) }
}

const OHNE_LOS = 'Für den Preis fehlt noch die Losgröße.'

/** `hilfe` ist undefined ohne Recht oder ohne gepflegte Arten: Dann bleibt der Fremdarbeitsgang frei einzutragen. */
export function useFremdhilfe(aktiv: boolean, form: KalkulationsFormular, setForm: Dispatch<SetStateAction<KalkulationsFormular>>) {
  const [arten, setArten] = useState<Fremdleistungsart[]>([])
  const [vorschlaege, setVorschlaege] = useState<Readonly<Record<number, Fremdvorschlag>>>({})
  useEffect(() => {
    if (!aktiv) return
    const ctrl = new AbortController()
    getFremdleistungen(ctrl.signal).then(setArten, () => undefined)
    return () => ctrl.abort()
  }, [aktiv])

  const aendere = useCallback((key: number, f: (z: AgZeile) => AgZeile) => setForm((x) => ({ ...x, arbeitsgaenge: x.arbeitsgaenge.map((z) => (z.key === key ? f(z) : z)) })), [setForm])
  const bedarf = useMemo(() => fremdbedarf(form), [form])
  /** Laufende Nummer je Zeile: Überholt eine spätere Abfrage, zählt die frühere Antwort nicht mehr. */
  const abfrage = useRef<Record<number, number>>({})
  /** Von selbst eingetragene Preise, zu deren Vergleich etwas fehlte (Gewicht, Fläche): je Zeile die Quelle und was fehlte. */
  const vorlaeufig = useRef<Record<number, { quelle: string | null | undefined; gewicht: boolean; flaeche: boolean }>>({})
  /** Preise holen; mit `uebernehmen` trägt der beste sich ein, solange die Zeile noch dieselbe Art hat. */
  const hole = useCallback(async (key: number, art: string, uebernehmen: boolean) => {
    const bezeichnung = arten.find((a) => a.kennung === art)?.bezeichnung ?? art
    const ohne = (kostenweg: string): Fremdvorschlag => ({ art, bezeichnung, angebote: [], kostenweg, andereMengen: [] })
    const nr = (abfrage.current[key] ?? 0) + 1
    abfrage.current[key] = nr
    const v = bedarf ? await getFremdvorschlag(art, bedarf).catch((e: unknown) => ohne(`Preise nicht geladen: ${fehlertext(e)}`)) : ohne(OHNE_LOS)
    if (abfrage.current[key] !== nr) return
    setVorschlaege((alt) => ({ ...alt, [key]: v }))
    const bester = v.angebote.find((a) => a.fremd)?.fremd
    if (uebernehmen && bester) vorlaeufig.current[key] = { quelle: bester.preisquelle, gewicht: bedarf?.fertiggewichtKg == null, flaeche: bedarf?.oberflaecheM2 == null }
    if (uebernehmen && bester) aendere(key, (z) => (z.fremd?.art === art ? uebernimmFremdpreis(z, bester) : z))
  }, [arten, bedarf, aendere])

  // Losgröße, Gewicht oder Fläche kommen oft erst nach der Art (Artikel lädt noch, von Hand nachgetragen). Dann holt sich die Zeile ihren Preis, wenn keiner dasteht
  // oder ihrer ohne diese Angabe verglichen war. Eine vollständige oder eigene Wahl bleibt stehen, nur die Begründung daneben wird neu.
  const stand = JSON.stringify(bedarf)
  const holeOffene = useEffectEvent(() => {
    for (const z of form.arbeitsgaenge) {
      if (!z.fremd?.art) continue
      const v = vorlaeufig.current[z.key]
      const nachgereicht = v !== undefined && z.fremd.quelle?.id === v.quelle && ((v.gewicht && bedarf?.fertiggewichtKg != null) || (v.flaeche && bedarf?.oberflaecheM2 != null))
      const offen = !z.fremd.quelle && !z.fremd.preis.trim()
      if (offen || nachgereicht || vorschlaege[z.key]) void hole(z.key, z.fremd.art, offen || nachgereicht)
    }
  })
  useEffect(() => {
    if (!aktiv || stand === 'null') return
    const t = setTimeout(() => holeOffene(), 400)
    return () => clearTimeout(t)
  }, [aktiv, stand])

  const waehleArt = useCallback((key: number, art: string) => {
    const neu = arten.find((a) => a.kennung === art)?.bezeichnung
    aendere(key, (z) => {
      const vorige = arten.find((a) => a.kennung === z.fremd?.art)?.bezeichnung
      return z.fremd ? { ...z, bezeichnung: neu && (!z.bezeichnung.trim() || z.bezeichnung === vorige) ? neu : z.bezeichnung, fremd: { ...z.fremd, art, quelle: null } } : z
    })
    if (art) void hole(key, art, true)
  }, [arten, aendere, hole])

  const hilfe = useMemo<Fremdhilfe | undefined>(() => (arten.length === 0 ? undefined : {
    arten,
    vorschlaege,
    onArt: waehleArt,
    onVergleichen: (key) => { const art = form.arbeitsgaenge.find((z) => z.key === key)?.fremd?.art; if (art) void hole(key, art, false) },
    onAngebot: (key: number, a: Fremdangebot) => { const f = a.fremd; delete vorlaeufig.current[key]; if (f) aendere(key, (z) => uebernimmFremdpreis(z, f)) },
  }), [arten, vorschlaege, waehleArt, form.arbeitsgaenge, hole, aendere])
  /** Fremdarbeitsgänge einer übernommenen Folge: Die Art steht, der Preis fehlt noch. */
  const ergaenzePreise = useCallback((zeilen: readonly AgZeile[]) => { for (const z of zeilen) if (z.fremd?.art && !z.fremd.quelle) void hole(z.key, z.fremd.art, true) }, [hole])
  return { hilfe, ergaenzePreise }
}
