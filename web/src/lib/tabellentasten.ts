// Tasten in Eingabetabellen: Enter, Pfeil ab und Pfeil auf führen in dieselbe Spalte der nächsten bzw. vorigen Zeile.
// Zeilen tragen data-zeile="<Schlüssel>" (auch eine zweite, aufgeklappte Tabellenzeile), Felder data-spalte="<Name>"; weitere
// Namen dahinter sind Spalten, für die das Feld einspringt („preis tr te ms“ beim Fremdarbeitsgang).

/** Feld einer Zeile zur Spalte; fehlt sie dort, das zweite Feld der Zeile (hinter der Nummer), sonst das erste. */
export function feldInZeile(tabelle: ParentNode, zeile: string, spalte: string): HTMLElement | null {
  const alle = [...tabelle.querySelectorAll<HTMLElement>('[data-spalte]')].filter((f) => f.closest<HTMLElement>('[data-zeile]')?.dataset.zeile === zeile && !f.matches(':disabled'))
  return alle.find((f) => f.dataset.spalte?.split(' ').includes(spalte)) ?? alle[1] ?? alle[0] ?? null
}

/** Fokus mit markiertem Inhalt: die nächste Eingabe ersetzt den Wert wie nach Tab. false ohne Feld. */
export function fokussiere(feld: HTMLElement | null): boolean {
  if (!feld) return false
  feld.focus()
  if (feld instanceof HTMLInputElement || feld instanceof HTMLTextAreaElement) feld.select()
  return true
}

/** Umbrochener Text: Pfeile gehören dem Text, bis die Schreibmarke an seinem Rand steht (oder alles markiert ist). */
function imText(feld: HTMLElement, richtung: 1 | -1): boolean {
  if (!(feld instanceof HTMLTextAreaElement)) return false
  const zeilenhoehe = Number.parseFloat(getComputedStyle(feld).lineHeight) || 18
  if (feld.clientHeight < 2 * zeilenhoehe) return false
  const alles = feld.selectionStart === 0 && feld.selectionEnd === feld.value.length
  return !alles && (richtung === 1 ? feld.selectionEnd < feld.value.length : feld.selectionStart > 0)
}

/** 1 = nächste, -1 = vorige Zeile, null = die Taste führt nicht in eine andere Zeile (Knopf, Kästchen, Text, mit Umschalttaste). */
export function zeilenrichtung(e: { key: string; ctrlKey: boolean; altKey: boolean; metaKey: boolean; shiftKey: boolean; target: EventTarget | null }): 1 | -1 | null {
  if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return null
  const feld = e.target
  if (!(feld instanceof HTMLTextAreaElement || (feld instanceof HTMLInputElement && feld.type !== 'checkbox'))) return null
  if (e.key === 'Enter') return 1
  if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return null
  const richtung = e.key === 'ArrowDown' ? 1 : -1
  return imText(feld, richtung) ? null : richtung
}
