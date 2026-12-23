// Baugruppe: Unterteile als Formularzeilen, Auswahl und Stand vom Server, Kostenbausteine eines Arbeitsgangs.
import { anfrage, type Bausteineingabe, type GespeicherteKalkulation, type Kalkulationsauftrag, type Parameterdefinition, type Unterteil, type Unterteilabgleich, type Versionsstatus } from './api'
import { parseNumber } from './format'
import type { UtZeile } from './kalkulationFormular'

const KA = '/api/kalkulation'

export interface Unterteilauswahl {
  nummer: number
  versionsnummer: number
  status: Versionsstatus
  bezeichnung: string
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  kunde: string | null
  losgroesse: number
  herstellkostenJeStueck?: number | null
}

export const unterteilkennung = (u: { nummer: number; versionsnummer: number }): string => `${u.nummer}/${u.versionsnummer}`

/** `baugruppe`: Sie selbst und alles, worin sie steckt, fehlt in der Auswahl. */
export const getUnterteilauswahl = (suche: string, baugruppe: number | null, signal?: AbortSignal) =>
  anfrage<Unterteilauswahl[]>('GET', `${KA}/unterteile?suche=${encodeURIComponent(suche)}${baugruppe === null ? '' : `&baugruppe=${baugruppe}`}`, undefined, signal)
/** Heutiger Stand einer Version samt ihren Eingaben. */
export const getUnterteil = (nummer: number, version: number, signal?: AbortSignal) => anfrage<Unterteil>('GET', `${KA}/unterteile/${nummer}/${version}`, undefined, signal)

/** Kalkulation zum Getippten: „12/2“ genau diese Version, „12“ die freigegebene, sonst die in Arbeit. null, solange es keine vollständige Nummer ist. */
export async function findeUnterteil(text: string, baugruppe: number | null, signal?: AbortSignal): Promise<Unterteil | null> {
  const m = /^(\d+)(?:\/(\d+))?$/.exec(text.trim())
  if (!m) return null
  const alle = (await getUnterteilauswahl(m[1] ?? '', baugruppe, signal)).filter((u) => u.nummer === Number(m[1]) && (m[2] === undefined || u.versionsnummer === Number(m[2])))
  const wahl = alle.find((u) => u.status === 'Freigegeben') ?? alle[0]
  return wahl ? getUnterteil(wahl.nummer, wahl.versionsnummer, signal) : null
}

/** Abgleich zu einer Zeile, solange sie noch den gesicherten Stand trägt; nach einer neuen Übernahme gilt er nicht mehr. */
export function abgleichZu(z: UtZeile, gesichert: readonly Unterteil[], abgleich: readonly Unterteilabgleich[]): Unterteilabgleich | null {
  const t = z.teil
  if (!t) return null
  return abgleich.find((a) => a.nummer === t.nummer && a.versionsnummer === t.versionsnummer && gesichert[a.position]?.uebernommenAm === t.uebernommenAm) ?? null
}

/** Neuen Stand holen, die Menge bleibt. */
export const holeStand = async (z: UtZeile, a: Unterteilabgleich, signal?: AbortSignal): Promise<UtZeile> => {
  const teil = await getUnterteil(a.nummer, a.neueVersion ?? a.versionsnummer, signal)
  return { ...z, teil, nummer: unterteilkennung(teil) }
}

/** Noch nicht gesicherte Übernahmen auf den heutigen Stand (der Server hat sie als geändert abgewiesen). */
export const holeUngesicherte = (zeilen: readonly UtZeile[], gesichert: readonly Unterteil[]): Promise<UtZeile[]> =>
  Promise.all(zeilen.flatMap((z) => (z.teil && !gesichert.some((g) => g.nummer === z.teil?.nummer && g.uebernommenAm === z.teil.uebernommenAm)
    ? [getUnterteil(z.teil.nummer, z.teil.versionsnummer).then((teil) => ({ ...z, teil }))] : [])))

/** Kalkulation als Vorlage: Die Kopie übernimmt die Teile neu, also mit ihrem heutigen Stand; `neueTeile` nennt, was sich dadurch ändert. */
export async function mitHeutigenTeilen(k: GespeicherteKalkulation, signal?: AbortSignal): Promise<{ auftrag: Kalkulationsauftrag; neueTeile: string[] }> {
  const neueTeile: string[] = []
  const unterteile = await Promise.all((k.auftrag.unterteile ?? []).map(async (u, i) => {
    const a = k.unterteilabgleich?.find((x) => x.position === i)
    if (!a?.uebernehmbar) return u
    const neu = await getUnterteil(a.nummer, a.neueVersion ?? a.versionsnummer, signal)
    neueTeile.push(`${unterteilkennung(neu)} ${neu.auftrag?.bezeichnung ?? ''}`.trim())
    return { ...neu, menge: u.menge }
  }))
  return { auftrag: { ...k.auftrag, unterteile }, neueTeile }
}

/** Summe der Fertiggewichte aller Teile je Baugruppe; null, wenn eines fehlt. */
export function teilegewicht(zeilen: readonly UtZeile[]): number | null {
  let kg = 0
  for (const z of zeilen) {
    const g = z.teil?.auftrag?.fertiggewichtKg
    const menge = parseNumber(z.menge)
    if (g == null || !Number.isInteger(menge) || menge < 1) return null
    kg += g * menge
  }
  return zeilen.length === 0 ? null : Math.round(kg * 1e6) / 1e6
}

// ---------- Kostenbausteine ----------

export interface Kostenbausteininfo { typ: string; bezeichnung: string; parameter: Parameterdefinition[] }
export interface Bausteinergebnis {
  trMin: number
  teMin: number
  verbrauchJeStueckEuro?: number
  /** Rechenweg; fehlt ohne Recht auf Kosten. */
  kostenweg?: string[]
  meldungen: { schwere: 'Warnung' | 'Fehler'; text: string; parameter?: string | null }[]
  rechenbar: boolean
}
export interface Kostenbausteinvorlage { id: string; name: string; eingabe: Bausteineingabe }

/** Parameter eines Kostenbausteins, den der Kopf der Kalkulation kennt. */
export const OBERFLAECHE = 'oberflaecheM2'

export const getKostenbausteine = (signal?: AbortSignal) => anfrage<Kostenbausteininfo[]>('GET', `${KA}/kostenbausteine`, undefined, signal)
export const berechneKostenbaustein = (e: Bausteineingabe, signal?: AbortSignal) => anfrage<Bausteinergebnis>('POST', `${KA}/kostenbausteine/berechnen`, e, signal)
export const getKostenbausteinvorlagen = (signal?: AbortSignal) => anfrage<Kostenbausteinvorlage[]>('GET', `${KA}/kostenbausteine/vorlagen`, undefined, signal)
export const createKostenbausteinvorlage = (name: string, eingabe: Bausteineingabe) => anfrage<Kostenbausteinvorlage>('POST', `${KA}/kostenbausteine/vorlagen`, { name, eingabe })
