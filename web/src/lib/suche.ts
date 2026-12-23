// Gemeinsame Suchlogik aller Listen (MM03, CR01, CF03, MSC3, KA03 …): die Eingabe zerfällt in Wörter, jedes Wort muss in
// irgendeinem Feld vorkommen (UND). Groß-/Kleinschreibung, Durchmesserzeichen, Leerzeichen, × gegen x und Dezimalkomma
// gegen -punkt sind egal, Regenerat und Rezyklat dasselbe. Dieselben Regeln auf dem Server: TwErp.Kernel/Suche/Suchtext.cs; beide prüfen tests/suchfaelle.json.

/** Vergleichsform eines Textes: klein, ohne Durchmesserzeichen und Leerzeichen, × als x, Komma als Punkt. */
export const normalisiere = (text: string | number | null | undefined): string =>
  String(text ?? '').replace(/[Øø\u2300\u2205\s]/g, '').replace(/\u00D7/g, 'x').replace(/,/g, '.').toLowerCase()

/** Suchwörter in Vergleichsform, ohne leere und doppelte; „40 × 40“ bleibt ein Wort, „rund, c45“ sind zwei. */
export function suchwoerter(eingabe: string): string[] {
  const teile = eingabe.replace(/(?<=\d)\s*[xX\u00D7]\s*(?=[\dØø\u2300\u2205])/g, 'x').split(/[\s;]+|,(?!\d)|(?<!\d),/)
  return [...new Set(teile.map(normalisiere).filter(Boolean))]
}

const GLEICHBEDEUTEND = [['rezyklat', 'regenerat'], ['regenerat', 'rezyklat']] as const

/** Das Suchwort und sein gleichbedeutendes; auch ein angefangenes ab vier Buchstaben („rege“ sucht auch „rezyklat“). */
export function suchformen(wort: string): string[] {
  for (const [von, nach] of GLEICHBEDEUTEND) {
    if (wort.includes(von)) return [wort, wort.replaceAll(von, nach)]
    if (wort.length >= 4 && von.startsWith(wort)) return [wort, nach]
  }
  return [wort]
}

/** Prüfer für eine Liste: kommt jedes Wort der Eingabe in mindestens einem Feld vor? Eine leere Eingabe trifft alles. */
export function sucher(eingabe: string): (...felder: (string | number | null | undefined)[]) => boolean {
  const woerter = suchwoerter(eingabe).map(suchformen)
  return (...felder) => {
    if (woerter.length === 0) return true
    const norm = felder.map(normalisiere)
    return woerter.every((formen) => norm.some((f) => formen.some((w) => f.includes(w))))
  }
}
