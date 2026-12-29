// Gemeinsame Suchlogik aller Listen (MM03, CR01, CF03, MSC3, KA03 …): die Eingabe zerfällt in Wörter, jedes Wort muss in
// irgendeinem Feld vorkommen (UND). Groß-/Kleinschreibung, Durchmesserzeichen, Leerzeichen, × gegen x und Dezimalkomma
// gegen -punkt sind egal, Regenerat und Rezyklat dasselbe, ebenso ä und ae, ß und ss. Dieselben Regeln auf dem Server: TwErp.Kernel/Suche/Suchtext.cs; beide prüfen tests/suchfaelle.json.

/** Vergleichsform eines Textes: klein, ohne Durchmesserzeichen und Leerzeichen, × als x, Komma als Punkt. */
export const normalisiere = (text: string | number | null | undefined): string =>
  String(text ?? '').replace(/[Øø\u2300\u2205\s]/g, '').replace(/\u00D7/g, 'x').replace(/,/g, '.').toLowerCase()

/** Suchwörter in Vergleichsform, ohne leere und doppelte; „40 × 40“ bleibt ein Wort, „rund, c45“ sind zwei. */
export function suchwoerter(eingabe: string): string[] {
  const teile = eingabe.replace(/(?<=\d)\s*[xX\u00D7]\s*(?=[\dØø\u2300\u2205])/g, 'x').split(/[\s;]+|,(?!\d)|(?<!\d),/)
  return [...new Set(teile.map(normalisiere).filter(Boolean))]
}

const GLEICHBEDEUTEND = [['rezyklat', 'regenerat'], ['regenerat', 'rezyklat']] as const

const UMSCHRIFT: Record<string, string> = { ä: 'ae', ö: 'oe', ü: 'ue', ß: 'ss' }
const UMLAUT: Record<string, string> = { ...Object.fromEntries(Object.entries(UMSCHRIFT).map(([u, s]) => [s, u])), 'a\u0308': 'ä', 'o\u0308': 'ö', 'u\u0308': 'ü' }
/** „ue“ ist in „bauer“, „neue“ und „quer“ kein ü, vor einem b aber doch („geuebt“, „Teileuebersicht“); ein ß steht nur nach einem Vokal. */
const UMLAUTSTELLE = /[äöüß]|[aou]\u0308|ae|oe|(?<![aeq])ue|(?<=[ae])ue(?=b)|(?<=[aeiouyäöü]|\u0308)ss/g
const HOECHSTENS_FORMEN = 8

/**
 * Das Suchwort, wie es getippt ist, dahinter seine anderen Schreibweisen: „fraeser“ sucht auch „fräser“. Bis drei Fundstellen jede Mischung, darüber Umlaute
 * einheitlich, das ß auch nur an der ersten oder letzten Stelle („Großflächenschlüssel“, „Schlüsselgröße“); die wahrscheinlichste Form steht vorn.
 */
export function schreibweisen(wort: string): string[] {
  const stellen = (wort.match(UMLAUTSTELLE) ?? []).map((s) => UMLAUT[s] ?? s)
  if (stellen.length === 0) return [wort]
  const form = (alsUmlaut: (kurz: string, i: number, scharfes: number) => boolean) => {
    let i = 0
    let scharfe = 0
    return wort.replace(UMLAUTSTELLE, (stelle) => {
      const kurz = UMLAUT[stelle] ?? stelle
      return alsUmlaut(kurz, i++, kurz === 'ß' ? scharfe++ : -1) ? kurz : (UMSCHRIFT[kurz] ?? kurz)
    })
  }
  const letztes = stellen.filter((s) => s === 'ß').length - 1
  const [erstes, hinten, keines, jedes] = [(n: number) => n === 0, (n: number) => n === letztes, () => false, () => true]
  const formen = stellen.length <= 3
    ? Array.from({ length: 2 ** stellen.length }, (_, auswahl) => form((_kurz, i) => (auswahl & (1 << i)) !== 0))
    : [...[erstes, hinten, keines, jedes].map((s) => form((kurz, _i, n) => (kurz === 'ß' ? s(n) : true))), ...[keines, jedes, erstes, hinten].map((s) => form((kurz, _i, n) => kurz === 'ß' && s(n)))]
  // Ein getippter zusammengesetzter Umlaut (u und Trema, etwa aus einem Dateinamen) ist eine weitere Schreibweise.
  return [...new Set([wort, ...formen])].slice(0, wort.includes('\u0308') ? HOECHSTENS_FORMEN + 1 : HOECHSTENS_FORMEN)
}

/** Das Suchwort und alles, was dasselbe bedeutet; Fachwörter auch angefangen ab vier Buchstaben („rege“ sucht auch „rezyklat“). */
export const suchformen = (wort: string): string[] => mitAnderemWort(wort).flatMap(schreibweisen)

function mitAnderemWort(wort: string): string[] {
  for (const [von, nach] of GLEICHBEDEUTEND) {
    if (wort.includes(von)) return [wort, wort.replaceAll(von, nach)]
    if (wort.length >= 4 && von.startsWith(wort)) return [wort, nach]
  }
  return [wort]
}

/**
 * Steht ein Eintrag so da, wie es getippt ist? Solche Treffer kommen in Auswahllisten zuerst: „masse“ findet auch „Maße“, „Masse“ steht davor.
 * Null, wenn kein Wort eine andere Schreibweise hat.
 */
export function wieGetippt(eingabe: string): ((...felder: (string | number | null | undefined)[]) => boolean) | null {
  const woerter = suchwoerter(eingabe).filter((w) => schreibweisen(w).length > 1)
  if (woerter.length === 0) return null
  return (...felder) => {
    const norm = felder.map(normalisiere)
    return woerter.every((w) => norm.some((f) => f.includes(w)))
  }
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
