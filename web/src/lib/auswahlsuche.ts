// Auswahllisten für große Bestände (Artikel, Chargen): gesucht wird am Server, gezeigt werden die ersten Treffer (Auswahlliste `lade`).
import { useEffect, useState } from 'react'
import type { Auswahltreffer } from '../components/Auswahlliste'
import { getChargen, restText } from './chargen'
import { findArtikel, getArtikelliste, type Artikel, type Artikelfilter } from './material'

const HOECHSTENS = 20

/** Gesperrte Artikel stehen gekennzeichnet in der Liste und lassen sich nicht wählen: Wer ihre Nummer tippt, bekommt keinen anderen. */
const sucheArtikel = (filter: Artikelfilter, zellen: (a: Artikel) => string[]) => async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = await getArtikelliste({ ...filter, suche, groesse: HOECHSTENS }, signal)
  return { eintraege: l.zeilen.map((a) => ({ wert: a.nummer, text: a.nummer, zellen: a.gesperrt ? zellen(a).map((z, i) => (i === 1 ? `${z} (gesperrt)` : z)) : zellen(a), gesperrt: a.gesperrt })), treffer: l.treffer }
}

/** Freigegebene Artikel mit Chargenpflicht: Nummer, Bezeichnung, Werkstoff. */
export const sucheChargenartikel = sucheArtikel({ chargenpflichtig: true }, (a) => [a.nummer, a.bezeichnung, a.werkstoff ?? '–'])

/** Platten und Bleche, aus denen ein Standardzuschnitt gesägt wird: Nummer, Bezeichnung, Maße. */
export const suchePlatten = sucheArtikel({ art: ['Halbzeug', 'Eigenhalbzeug'], form: ['Platte', 'Blech'] }, (a) => [a.nummer, a.bezeichnung, a.masskurz])

/** Freigegebene Artikel als Material für einen Fertigungsauftrag: Nummer, Bezeichnung, Maße. */
export const sucheMaterial = sucheArtikel({}, (a) => [a.nummer, a.bezeichnung, a.masskurz])

/** Alle Artikel samt Vorartikeln: Nummer, Bezeichnung, Zeichnung (z. B. für Kundenvorgaben). */
export const sucheArtikelMitVorartikeln = sucheArtikel({ auswahl: 'MitVorartikeln' }, (a) => [a.nummer, a.bezeichnung, a.zeichnungsnummer ?? '–'])

/** Chargen, neueste zuerst: Nummer, Artikel, nicht verwendeter Rest. */
export const sucheCharge = async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = await getChargen({ suche, groesse: HOECHSTENS }, signal)
  return { eintraege: l.zeilen.map((c) => ({ wert: c.nummer, text: c.nummer, zellen: [c.nummer, `${c.artikel} · ${c.artikelBezeichnung}`, restText(c)] })), treffer: l.treffer }
}

/** Artikel zur eingetragenen Nummer (Hinweis, Form, Maße); null, solange sie leer, unvollständig oder unbekannt ist. */
export function useArtikelZu(nummer: string, aktiv = true): Artikel | null {
  const [gefunden, setGefunden] = useState<Artikel | null>(null)
  const gesucht = aktiv ? nummer.trim() : ''
  useEffect(() => {
    if (!gesucht) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      findArtikel(gesucht, ctrl.signal).then((a) => { if (!ctrl.signal.aborted) setGefunden(a) }, () => undefined)
    }, 150)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [gesucht])
  return gefunden?.nummer === gesucht ? gefunden : null
}

const schreibweise = (text: string) => text.toLowerCase().replace(/[^\p{L}\p{N}]/gu, '')

/** Vorhandene Teile dieses Kunden zum getippten Anfang einer Zeichnungsnummer: Zeichnung, Bezeichnung, Artikel. Ohne Kunden gibt es keine Vorschläge. */
export const sucheKundenteile = async (kunde: string, partner: string | null, text: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  if (text.trim().length < 2 || !kunde) return { eintraege: [], treffer: 0 }
  const l = await getArtikelliste({ auswahl: 'MitVorartikeln', suche: `${text.trim()} ${kunde}`, groesse: HOECHSTENS }, signal)
  const gleicherKunde = (a: Artikel) => (partner !== null && a.partner === partner) || a.kunde?.trim().toLowerCase() === kunde.toLowerCase()
  const eintraege = l.zeilen.filter((a) => !a.gesperrt && a.zeichnungsnummer && gleicherKunde(a) && schreibweise(a.zeichnungsnummer).includes(schreibweise(text)))
    .map((a) => ({ wert: a.zeichnungsnummer ?? '', text: a.zeichnungsnummer ?? '', zellen: [a.zeichnungsnummer ?? '', a.bezeichnung, a.nummer] }))
  return { eintraege, treffer: eintraege.length }
}
