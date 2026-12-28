// „Angebot anlegen“ aus Anfrage (KA22), Liste (VA21) und Preisauskunft (VK33): ein Klick. Gibt es zur Anfrage schon ein laufendes Angebot, fragt die Seite nach.
import { createAngebot, createOhneAnfrage, getAngebote, type AngebotZeile, type OhneAnfrage, type PositionEingabe } from './angebot'
import { ApiError } from './api'
import type { Preisfrage } from './preise'
import type { Route } from './router'
import { bestaetige } from './rueckfrage'
import { meldeNachWechsel } from './seitenmeldung'

/** Laufendes Angebot zur Anfrage (neuestes zuerst) oder null. */
export const laufendesAngebot = async (anfrage: number, signal?: AbortSignal): Promise<AngebotZeile | null> =>
  (await getAngebote({ anfrage, groesse: 50 }, signal)).zeilen.find((a) => a.status !== 'Abgeloest' && a.status !== 'Verworfen') ?? null

/** Legt an und gibt die Zielseite zurück; null, wenn der Benutzer kein zweites Angebot will. Fehler des Servers gehen an den Aufrufer. */
export async function legeAngebotAn(anfrage: number): Promise<Route | null> {
  const da = await laufendesAngebot(anfrage)
  if (da && !(await bestaetige({ titel: `Zweites Angebot zu Anfrage ${anfrage}?`, text: `Angebot ${da.nummer}/${da.versionsnummer} läuft schon. Für geänderte Preise oder Mengen dort eine neue Version anlegen.`, aktion: 'Trotzdem anlegen', ton: 'normal' }))) return null
  const a = await createAngebot(anfrage, da !== null)
  meldeNachWechsel(`Angebot ${a.nummer} angelegt.`, 'Aus den freigegebenen Kalkulationen; prüfen und ausgeben.')
  return { page: 'angebot', nummer: a.nummer, version: a.versionsnummer }
}

/** Angebot ohne Anfrage, für den Kunden am Telefon. */
export async function legeOhneAnfrageAn(e: OhneAnfrage, hinweis: string): Promise<Route> {
  const a = await createOhneAnfrage(e)
  meldeNachWechsel(`Angebot ${a.nummer} angelegt.`, hinweis)
  return { page: 'angebot', nummer: a.nummer, version: a.versionsnummer }
}

/** Angebot aus einer freigegebenen Kalkulation. Ist sie schon angeboten oder gehört sie zu einer Anfrage, fragt der Server zurück; null = doch nicht. */
export async function legeAusKalkulationAn(kalkulation: number, kunde: { partner: string | null; name: string | null }): Promise<Route | null> {
  const e: OhneAnfrage = { partner: kunde.partner, kunde: kunde.partner ? null : kunde.name, positionen: [], kalkulation }
  const hinweis = `Mit den Preisen aus Kalkulation ${kalkulation}; prüfen und ausgeben.`
  try { return await legeOhneAnfrageAn(e, hinweis) } catch (x) {
    if (!(x instanceof ApiError) || x.status !== 409 || x.warnungen.length === 0) throw x
    if (!(await bestaetige({ titel: 'Trotzdem ein neues Angebot?', text: x.message, aktion: 'Trotzdem anlegen', ton: 'normal' }))) return null
    return legeOhneAnfrageAn({ ...e, trotzdem: true }, hinweis)
  }
}

const PREISEINHEITEN: readonly number[] = [1, 10, 100, 1000]
/**
 * Frage der Preisauskunft als Angebotsposition. Bei mehreren Teilen je Zuschnitt ist die Menge die der Zuschnitte; wie viele Teile daraus
 * werden, steht als Text dabei.
 */
export function positionAus(f: Preisfrage, zuschnitte: number | null): Partial<PositionEingabe> {
  const preiseinheit = f.preismenge !== null && PREISEINHEITEN.includes(f.preismenge) ? f.preismenge : null
  const menge = (wert: number) => [{ id: null, menge: wert, einheit: f.einheit, preiseinheit, preis: null, nachlass: null }]
  const z = f.zuschnitt
  if (!z) return { art: 'Artikel', artikel: f.artikel, mengen: menge(f.menge) }
  const mehrere = z.teileJeZuschnitt > 1
  return {
    art: 'Zuschnitt', werkstoff: z.werkstoff, sorte: z.sorte, farbe: z.farbe, rezyklat: z.rezyklat, oberflaeche: z.oberflaeche, kante: z.kante, laengeMm: z.laengeMm, breiteMm: z.breiteMm, staerkeMm: z.staerkeMm, ausgangsdickeMm: z.ausgangsdickeMm,
    dickentoleranzMm: z.dickentoleranzMm, dickentoleranzMinusMm: z.dickentoleranzMinusMm, text: mehrere ? `Je Zuschnitt ${z.teileJeZuschnitt} Teile` : null, mengen: menge(mehrere ? (zuschnitte ?? Math.ceil(f.menge / z.teileJeZuschnitt)) : f.menge),
  }
}
