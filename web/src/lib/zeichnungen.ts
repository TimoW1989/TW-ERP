// Zeichnungen auslesen: Dateien liegen im Eingang des Moduls dms, werden einzeln gelesen und füllen Zeilen einer Teileliste oder ein Formular.
// Gelesen und bewertet wird am Server; hier steht, was davon in ein Feld kommt, was nur angeboten wird und welche Dateien zu einem Teil gehören.
import { anfrage } from './api'
import { dateischluessel, positionZuDatei, zeileAusDatei, type Position, type Positionszeile, type Zeilenfeld } from './anfragen'
import { lege, type Objektbezug } from './dokumente'
import { INDEX_OFFEN } from './vorartikel'

export type Zeichnungsfeld = 'Zeichnungsnummer' | 'Index' | 'Benennung' | 'Werkstoff' | 'Gewicht' | 'Oberflaeche' | 'Allgemeintoleranz' | 'Massstab'
/** Stelle auf der angezeigten Seite, Anteile von Breite und Höhe. */
export interface Fundstelle { seite: number; x: number; y: number; breite: number; hoehe: number }
export interface Feldwert { wert: string; verlaesslichkeit: 'Sicher' | 'Wahrscheinlich' | 'Unsicher'; herkunft: 'Text' | 'Texterkennung' | 'Dateiname' | 'Step'; fundstelle: Fundstelle | null; hinweis: string | null }
export interface Feldergebnis { feld: Zeichnungsfeld; stand: 'Gelesen' | 'LeerAufZeichnung' | 'NichtGefunden'; vorschlag: Feldwert | null; weitere: Feldwert[] }
export interface Ausleseergebnis {
  stand: 'Gelesen' | 'OhneAngaben' | 'NichtGefunden' | 'NichtUnterstuetzt' | 'Geschuetzt' | 'Beschaedigt' | 'Fehlgeschlagen' | 'NichtVerfuegbar'
  meldung: string | null
  seiten: number
  felder: Feldergebnis[]
  gewichtKg: number | null
  hinweise: string[]
  /** Ein Brief, keine Zeichnung: Er wird als Anfrage gelesen. */
  anschreiben?: boolean
}

/** Hochgeladene Datei, die noch an keinem Objekt hängt. `id` ist ihr Platz im Eingang. */
export interface Zeichnungsdatei {
  id: string
  datei: File
  stand: 'wartet' | 'laedt' | 'liest' | 'fertig' | 'fehler'
  verweis: { id: string; version: number } | null
  ergebnis: Ausleseergebnis | null
  /** Klartext, wenn nichts gelesen oder die Datei nicht angenommen wurde. */
  meldung: string | null
}

const DMS = '/api/dms'
export const eingangsbezug = (id: string): Objektbezug => ({ modul: 'dms', objektart: 'Eingang', schluessel: id })
export const seiteUrl = (v: { id: string; version: number }, seite: number) => `${DMS}/dokumente/${v.id}/versionen/${v.version}/seite/${seite}`
export const legeInEingang = async (id: string, datei: File) => { const r = await lege(eingangsbezug(id), datei); return { id: r.id, version: r.version } }
export const lies = (v: { id: string; version: number }, kunde: string | null, signal?: AbortSignal) => anfrage<Ausleseergebnis>('POST', `${DMS}/dokumente/${v.id}/versionen/${v.version}/auslesen`, { kunde }, signal)
export const verwirf = (id: string) => anfrage<void>('DELETE', `${DMS}/eingang/${id}`)
export const uebernimmDatei = (id: string, ziel: Objektbezug, kunde: string, bestaetigt: Partial<Record<Zeichnungsfeld, string>>) =>
  anfrage<{ befund: string; dateiname: string }>('POST', `${DMS}/eingang/${id}/uebernehmen`, { ...ziel, kunde, bestaetigt })

const LESBAR = /\.(pdf|png|jpe?g|step|stp)$/i
export const istZeichnungsdatei = (name: string): boolean => LESBAR.test(name)
export const istStep = (name: string): boolean => /\.(step|stp)$/i.test(name)

// ---------- Aus dem Ergebnis ins Feld ----------

export interface Angebot { wert: string; hinweis: string; fundstelle: Fundstelle | null; datei: string }
/** Was die Dateien zu einem Feld sagen. */
export interface Feldlage {
  /** Vorbelegter Wert; null = nichts, was man vorbelegen dürfte. */
  wert: string | null
  /** Warum der vorbelegte Wert angesehen werden soll; null = sicher. */
  pruefen: string | null
  /** Unsichere und widersprechende Werte: nur auf Knopfdruck. */
  angebote: Angebot[]
  fundstelle: Fundstelle | null
  /** Datei, aus der Wert und Fundstelle stammen. */
  datei: string | null
  /** Stelle in Mail oder Text, aus der der Wert stammt; leer bei Zeichnungen. */
  quelle?: string | null
}
export type Zeilenlage = Partial<Record<Zeilenfeld, Feldlage>>

const FELDER: readonly (readonly [Zeilenfeld, Zeichnungsfeld])[] = [
  ['zeichnungsnummer', 'Zeichnungsnummer'], ['index', 'Index'], ['bezeichnung', 'Benennung'], ['werkstoff', 'Werkstoff'], ['gewicht', 'Gewicht'], ['oberflaeche', 'Oberflaeche'],
]
export const zeichnungsfeld = (feld: Zeilenfeld): Zeichnungsfeld | null => FELDER.find(([z]) => z === feld)?.[1] ?? null
const ergebnisfeld = (d: Zeichnungsdatei, feld: Zeichnungsfeld) => d.ergebnis?.felder.find((f) => f.feld === feld)
const gelesen = (d: Zeichnungsdatei) => (d.ergebnis?.felder.length ?? 0) > 0
const gleich = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()

/** Angaben, die nur zur Kenntnis dienen: Sie gehen in kein Feld und keine Rechnung ein. */
export const hinweisangaben = (d: Zeichnungsdatei): string[] => [
  ...(['Allgemeintoleranz', 'Massstab'] as const).flatMap((f) => { const v = ergebnisfeld(d, f)?.vorschlag; return v ? [`${f === 'Massstab' ? 'Maßstab' : f} ${v.wert}${v.verlaesslichkeit === 'Unsicher' ? ' (unsicher)' : ''}`] : [] }),
  ...(d.ergebnis?.hinweise ?? []),
]

/** Mehrere Dateien zu einem Teil: Die Zeichnung geht dem Modell vor, sonst zählt die Reihenfolge des Ablegens. */
const geordnet = (dateien: readonly Zeichnungsdatei[]) => [...dateien].sort((a, b) => Number(istStep(a.datei.name)) - Number(istStep(b.datei.name)))

/**
 * Lage je Feld aus allen Dateien eines Teils. „Sicher“ und „Wahrscheinlich“ belegen vor, „Unsicher“ steht nur zur Wahl. Der Index wird nie
 * erraten: Fehlt er, ist „offen“ ein Vorschlag unter anderen. Ohne Lesung bleibt der Dateiname, immer mit Hinweis.
 */
export function lageAus(dateien: readonly Zeichnungsdatei[], positionen: readonly Position[] = []): Zeilenlage {
  const lage: Zeilenlage = {}
  const quellen = geordnet(dateien)
  for (const [feld, name] of FELDER) {
    const f: Feldlage = { wert: null, pruefen: null, angebote: [], fundstelle: null, datei: null }
    for (const d of quellen) {
      const e = ergebnisfeld(d, name)
      for (const v of e?.vorschlag ? [e.vorschlag, ...e.weitere] : e?.weitere ?? []) {
        // Ein Gewicht, dessen Komma nicht eindeutig ist, ist keine Vorbelegung wert.
        const taugt = v === e?.vorschlag && v.verlaesslichkeit !== 'Unsicher' && (name !== 'Gewicht' || d.ergebnis?.gewichtKg != null)
        if (taugt && f.wert === null) Object.assign(f, { wert: v.wert, pruefen: v.verlaesslichkeit === 'Sicher' ? null : v.hinweis ?? 'Bitte mit der Zeichnung vergleichen.', fundstelle: v.fundstelle, datei: d.id })
        else if (!f.angebote.some((a) => gleich(a.wert, v.wert))) f.angebote.push({ wert: v.wert, hinweis: v.hinweis ?? (v.herkunft === 'Dateiname' ? 'Steht im Dateinamen.' : 'Unsicher gelesen.'), fundstelle: v.fundstelle, datei: d.id })
      }
    }
    f.angebote = f.angebote.filter((a) => f.wert === null || !gleich(a.wert, f.wert))
    lage[feld] = f
  }

  const { zeichnungsnummer: nummer, index } = lage as Required<Zeilenlage>
  if (!quellen.some(gelesen) && quellen[0]) {
    const [datei] = quellen
    const p = positionZuDatei(datei.datei.name, positionen)
    const z = p ? { zeichnungsnummer: p.zeichnungsnummer, index: p.index } : zeileAusDatei(datei.datei.name)
    Object.assign(nummer, { wert: z.zeichnungsnummer ?? null, pruefen: 'Aus dem Dateinamen; die Zeichnung wurde nicht gelesen.', datei: datei.id })
    if (z.index) Object.assign(index, { wert: z.index, pruefen: 'Aus dem Dateinamen; die Zeichnung wurde nicht gelesen.', datei: datei.id })
  }
  // Der Dateiname nennt eine Position, die Zeichnung sagt etwas anderes oder nichts: Die Position steht zur Wahl, und der Widerspruch fällt auf.
  const benannt = quellen[0] ? positionZuDatei(quellen[0].datei.name, positionen) : null
  const widerspricht = benannt !== null && (nummer.wert === null || dateischluessel(nummer.wert) !== dateischluessel(benannt.zeichnungsnummer))
  if (widerspricht && nummer.wert !== null) nummer.pruefen = `Der Dateiname nennt Position ${benannt.position} (${benannt.zeichnungsnummer}).`
  if (widerspricht && !nummer.angebote.some((a) => dateischluessel(a.wert) === dateischluessel(benannt.zeichnungsnummer))) nummer.angebote.unshift({ wert: benannt.zeichnungsnummer, hinweis: `Position ${benannt.position} nach dem Dateinamen.`, fundstelle: null, datei: quellen[0]?.id ?? '' })
  if (index.wert === null) {
    const treffer = positionen.filter((p) => nummer.wert !== null && dateischluessel(p.zeichnungsnummer) === dateischluessel(nummer.wert))
    if (treffer.length === 1 && treffer[0] && !treffer[0].indexOffen) {
      const { index: wert, position } = treffer[0]
      // Das Modell trägt fast nie einen Index; es gehört zum Teil. Eine Zeichnung ohne lesbaren Index kann dagegen ein anderer Stand sein.
      if (quellen.every((d) => istStep(d.datei.name))) Object.assign(index, { wert, pruefen: `Index der Position ${position}; im Modell steht keiner.` })
      else if (!index.angebote.some((a) => gleich(a.wert, wert))) index.angebote.push({ wert, hinweis: `Index der Position ${position}.`, fundstelle: null, datei: quellen[0]?.id ?? '' })
    }
  }
  if (index.wert === null) {
    const leer = quellen.some((d) => ergebnisfeld(d, 'Index')?.stand === 'LeerAufZeichnung')
    const offen: Angebot = { wert: INDEX_OFFEN, hinweis: leer ? 'Das Indexfeld der Zeichnung ist leer.' : 'Kein Index gefunden.', fundstelle: null, datei: quellen[0]?.id ?? '' }
    if (leer) index.angebote.unshift(offen)
    else index.angebote.push(offen)
  }
  return lage
}

// ---------- Dateien zu Zeilen ----------

/** Zeile der Vorschau mit Dateien. `eigene`: Felder, die der Benutzer oder seine Tabelle gefüllt hat; daran ändert das Auslesen nichts. */
export interface Zeilenzusatz { dateien?: readonly string[]; eigene?: readonly Zeilenfeld[]; lage?: Zeilenlage; /** Was die Nachricht zum Teil sagt. */ text?: Zeilenlage }

const ohneOffen = (l: Feldlage | undefined): Angebot[] => (l?.angebote ?? []).filter((a) => a.wert !== INDEX_OFFEN)

/**
 * Zeichnung und Nachricht zusammen. Sagen beide dasselbe, ist es bestätigt. Widersprechen sie sich, entscheidet niemand still: Der Index bleibt leer mit
 * beiden zur Wahl; bei allem anderen steht der Wert der Zeichnung da, markiert, daneben der aus der Nachricht.
 */
function mitText(zeichnung: Zeilenlage, text: Zeilenlage): Zeilenlage {
  const lage: Zeilenlage = { ...zeichnung }
  for (const [feld, t] of Object.entries(text) as [Zeilenfeld, Feldlage][]) {
    const z = zeichnung[feld]
    const dazu = [...(t.wert !== null ? [{ wert: t.wert, hinweis: t.quelle ?? '', fundstelle: null, datei: '' }] : []), ...t.angebote]
    if (!z || (z.wert === null && ohneOffen(z).length === 0)) {
      const offen = feld === 'index' && t.wert === null ? z?.angebote ?? [{ wert: INDEX_OFFEN, hinweis: 'Die Angaben widersprechen sich.', fundstelle: null, datei: '' }] : []
      lage[feld] = { ...t, angebote: [...t.angebote, ...offen] }
    } else if (z.wert === null) {
      // Auf der Zeichnung nur unsicher gelesen: Die Nachricht entscheidet, wenn sie einen der Werte nennt.
      const bestaetigt = z.angebote.some((a) => t.wert !== null && gleichwertig(feld, a.wert, t.wert))
      lage[feld] = t.wert === null ? { ...z, angebote: [...z.angebote, ...dazu] }
        : { ...t, pruefen: bestaetigt ? t.pruefen : `${t.quelle ?? ''} Auf der Zeichnung unsicher gelesen: ${ohneOffen(z).map((a) => a.wert).join(', ')}.`.trim(), angebote: [...ohneOffen(z).filter((a) => !gleich(a.wert, t.wert ?? '')), ...t.angebote] }
    } else {
      const andere = dazu.filter((a) => !gleichwertig(feld, a.wert, z.wert ?? ''))
      if (t.wert === null || gleichwertig(feld, t.wert, z.wert)) lage[feld] = { ...z, pruefen: t.wert !== null && !z.pruefen?.startsWith('Der Dateiname') ? null : z.pruefen, angebote: [...z.angebote, ...andere], quelle: t.quelle ?? null }
      else if (feld === 'index') lage[feld] = { ...z, wert: null, pruefen: null, angebote: [{ wert: z.wert, hinweis: 'So steht es auf der Zeichnung.', fundstelle: z.fundstelle, datei: z.datei ?? '' }, ...andere, ...z.angebote] }
      else lage[feld] = { ...z, pruefen: `Zeichnung: ${z.wert}. Nachricht: ${t.wert} (${t.quelle ?? ''}).`, angebote: [...andere, ...z.angebote] }
    }
  }
  return lage
}
/** Nummern vergleichen sich ohne Trennzeichen, Werkstoffe und Namen ohne Leerzeichen. */
const gleichwertig = (feld: Zeilenfeld, a: string, b: string): boolean =>
  feld === 'zeichnungsnummer' ? dateischluessel(a) === dateischluessel(b) : gleich(a.replace(/\s+/g, ''), b.replace(/\s+/g, ''))

/** Werte und Angebote einer Zeile nach ihren Dateien neu bestimmen. */
export function belege<Z extends Zeilenzusatz & { werte: Positionszeile }>(zeile: Z, dateien: readonly Zeichnungsdatei[], positionen: readonly Position[]): Z {
  const eigene = zeile.eigene ?? []
  const eigeneDateien = dateien.filter((d) => zeile.dateien?.includes(d.id))
  const zeichnung = eigeneDateien.length > 0 || !zeile.text ? lageAus(eigeneDateien, positionen) : {}
  const lage = zeile.text ? mitText(zeichnung, zeile.text) : zeichnung
  const werte: Positionszeile = { ...zeile.werte }
  for (const feld of new Set([...FELDER.map(([f]) => f), ...(Object.keys(zeile.text ?? {}) as Zeilenfeld[])])) if (!eigene.includes(feld)) werte[feld] = lage[feld]?.wert ?? ''
  return { ...zeile, lage, werte }
}

/** Was zu einem Feld noch zur Wahl steht: auch der gelesene Wert, wenn im Feld etwas anderes eingetragen ist. */
export function angebote(lage: Feldlage | undefined, wert: string | null | undefined): Angebot[] {
  if (!lage) return []
  const alle = lage.wert === null ? lage.angebote : [{ wert: lage.wert, hinweis: lage.pruefen ?? (lage.datei === null && lage.quelle ? lage.quelle : 'So steht es auf der Zeichnung.'), fundstelle: lage.fundstelle, datei: lage.datei ?? '' }, ...lage.angebote]
  // Steht ein Index da, ist „offen“ kein Angebot mehr.
  return alle.filter((a) => !gleich(a.wert, wert ?? '') && !(wert?.trim() && a.wert === INDEX_OFFEN))
}

/** Nächstes Angebot für F4: Mehrmals drücken geht der Reihe nach durch alle Werte. */
export function naechstesAngebot(lage: Feldlage | undefined, wert: string | null | undefined): string | null {
  const alle = angebote(lage, null).map((a) => a.wert)
  if (alle.length === 0) return null
  return alle[(alle.findIndex((a) => gleich(a, wert ?? '')) + 1) % alle.length] ?? null
}

/** Fundstelle zum Wert, der im Feld steht, sonst zum ersten Angebot. */
export function stelleZu(lage: Feldlage | undefined, wert: string | null | undefined): { fundstelle: Fundstelle; datei: string } | null {
  if (!lage) return null
  const passt = [{ wert: lage.wert ?? '', fundstelle: lage.fundstelle, datei: lage.datei ?? '' }, ...lage.angebote].filter((a) => a.fundstelle !== null)
  const a = passt.find((x) => gleich(x.wert, wert ?? '')) ?? passt[0]
  return a?.fundstelle ? { fundstelle: a.fundstelle, datei: a.datei } : null
}

/** Dieses Feld braucht einen Blick: vorbelegt mit Unsicherheit und nicht geändert, oder leer mit etwas zur Wahl. */
export const zuPruefen = (lage: Feldlage | undefined, wert: string | null | undefined): boolean =>
  lage !== undefined && (wert?.trim() ? lage.pruefen !== null && lage.wert !== null && gleich(lage.wert, wert) : lage.angebote.length > 0)

const stamm = (name: string) => dateischluessel(name.replace(/\.[^.]+$/, ''))

/**
 * Zeile, zu der eine Datei gehört, oder null: gleicher Name bis auf die Endung (PDF und STEP), sonst gleiche Zeichnungsnummer mit gleichem Index. Ein
 * unsicher gelesener Wert führt zwei Zeichnungen nie zusammen: Die zweite verschwände sonst unter einem fremden Teil. Nur beim Modell genügt die Nummer.
 */
export function zeileZuDatei<Z extends Zeilenzusatz & { werte: Positionszeile }>(datei: Zeichnungsdatei, zeilen: readonly Z[], dateien: readonly Zeichnungsdatei[]): Z | null {
  const step = istStep(datei.datei.name)
  const zu = (z: Z) => dateien.filter((d) => z.dateien?.includes(d.id))
  const paar = zeilen.filter((z) => zu(z).some((d) => istStep(d.datei.name) !== step && stamm(d.datei.name) === stamm(datei.datei.name)))
  if (paar.length === 1) return paar[0] ?? null
  const lage = lageAus([datei])
  const nummern = [lage.zeichnungsnummer?.wert, ...(step ? lage.zeichnungsnummer?.angebote.map((a) => a.wert) ?? [] : [])].filter((n) => n != null).map(dateischluessel).filter(Boolean)
  const index = lage.index?.wert ?? ''
  const treffer = zeilen.filter((z) => {
    const nr = dateischluessel(z.werte.zeichnungsnummer ?? '')
    const nurModell = (z.dateien?.length ?? 0) > 0 && zu(z).every((d) => istStep(d.datei.name))
    const modellnummern = nurModell ? (z.lage?.zeichnungsnummer?.angebote ?? []).map((a) => dateischluessel(a.wert)) : []
    if (!nummern.some((n) => n === nr || modellnummern.includes(n))) return false
    return step || nurModell || gleich(z.werte.index ?? '', index) || ((z.dateien?.length ?? 0) === 0 && !z.werte.index?.trim())
  })
  if (treffer.length > 0) return treffer.length === 1 ? (treffer[0] ?? null) : null
  // Teile aus der Nachricht: Derselbe Name mit anderem Index ist dasselbe Teil mit einem Widerspruch, und ohne Nummer führt die Benennung zusammen.
  const ausText = zeilen.filter((z) => z.text && !z.dateien?.length)
  const benennung = lage.bezeichnung?.wert ?? ''
  const gemeint = nummern.length > 0 && ausText.some((z) => nummern.includes(dateischluessel(z.werte.zeichnungsnummer ?? '')))
    ? ausText.filter((z) => nummern.includes(dateischluessel(z.werte.zeichnungsnummer ?? '')))
    : ausText.filter((z) => !z.werte.zeichnungsnummer?.trim() && benennung !== '' && gleich(z.werte.bezeichnung ?? '', benennung))
  return gemeint.length === 1 ? (gemeint[0] ?? null) : null
}

/** Neue Zeile dort einreihen, wo ihre Datei in der abgelegten Reihenfolge steht; fertig werden sie durcheinander. */
export function reiheEin<Z extends Zeilenzusatz>(zeilen: readonly Z[], neu: Z, dateien: readonly Zeichnungsdatei[]): Z[] {
  const platz = (z: Z) => Math.min(...(z.dateien ?? []).map((id) => dateien.findIndex((d) => d.id === id)))
  const i = zeilen.findIndex((z) => z.dateien?.length && platz(z) > platz(neu))
  return i < 0 ? [...zeilen, neu] : [...zeilen.slice(0, i), neu, ...zeilen.slice(i)]
}

/** Bestätigte Werte für das Lernen der Lage je Kunde. „Offen“ steht nicht auf der Zeichnung. */
export const bestaetigt = (werte: Partial<Record<Zeilenfeld, string | null>>): Partial<Record<Zeichnungsfeld, string>> =>
  Object.fromEntries(FELDER.flatMap(([feld, name]) => { const w = werte[feld]?.trim(); return w && !(feld === 'index' && gleich(w, INDEX_OFFEN)) ? [[name, w]] : [] }))
