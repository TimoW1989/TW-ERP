// Neuer Artikel aus einer Auftragsposition: MM05 kennt schon alles, was im Auftrag steht, ordnet das Teil danach zu und führt zurück.
import { fehlertext } from './api'
import { getAuftrag, ordneArtikelZu, type Auftrag, type Auftragsposition } from './auftrag'
import { formatNumber } from './format'
import { leeresVorartikelformular, type VorartikelFormular } from './vorartikel'

export interface Auftragsbezug { auftrag: string; position: number }

const alsParameter = (b: Auftragsbezug) => new URLSearchParams({ auftrag: b.auftrag, position: String(b.position) }).toString()
export const neuerArtikelUrl = (b: Auftragsbezug): string => `#/vorartikel?${alsParameter(b)}`
export const freigabeUrl = (artikel: string, b: Auftragsbezug): string => `#/vorartikel/${encodeURIComponent(artikel)}?${alsParameter(b)}`

/** Aus welcher Auftragsposition die Seite geöffnet wurde; null, wenn aus keiner. */
export function auftragsbezug(hash: string): Auftragsbezug | null {
  const p = new URLSearchParams(hash.split('?')[1] ?? '')
  const [auftrag, position] = [p.get('auftrag') ?? '', p.get('position') ?? '']
  return /^\d{1,20}$/.test(auftrag) && /^[1-9]\d{0,5}$/.test(position) ? { auftrag, position: Number(position) } : null
}

/** Formular MM05 aus der Position. Das Verfahren steht im Auftrag nicht; ein fehlender Index heißt „offen“. */
export const formularAus = (a: Pick<Auftrag, 'kunde' | 'partner'>, p: Auftragsposition): VorartikelFormular => ({
  ...leeresVorartikelformular(), kunde: a.kunde, partner: a.partner, zeichnungsnummer: p.zeichnungsnummer ?? '', index: p.index ?? 'offen', bezeichnung: p.bezeichnung, werkstoff: p.werkstoff ?? '',
  kundenSachnummer: p.kundenSachnummer ?? '', oberflaeche: p.oberflaeche ?? '', gewichtKg: p.gewichtKg == null ? '' : p.gewichtKg.toLocaleString('de-DE', { maximumFractionDigits: 6, useGrouping: false }),
})

/** Menge und Text der Position, darin auch Maße: MM05 hat dafür kein Feld, bei der Freigabe werden sie gebraucht. */
export const bestelltText = (p: Auftragsposition): string => [`${formatNumber(p.menge, 0)} ${p.einheitText} ${p.bezeichnung}`, ...p.angaben, p.text].filter(Boolean).join(' · ')

export async function ladeBezug(b: Auftragsbezug, signal?: AbortSignal): Promise<{ a: Auftrag; p: Auftragsposition } | null> {
  const a = await getAuftrag(b.auftrag, signal)
  const p = a.positionen.find((x) => x.nummer === b.position)
  return p?.ohneArtikel ? { a, p } : null
}

/** Ordnet den Artikel zu, mit frischem Stand des Auftrags. Text = warum nicht; dann bleibt die Wahl im Auftrag. */
export async function ordneNeuenZu(b: Auftragsbezug, artikel: string): Promise<string | null> {
  try {
    await ordneArtikelZu(await getAuftrag(b.auftrag), b.position, artikel, null)
    return null
  } catch (e) { return fehlertext(e) }
}
