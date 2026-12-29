import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState, type ClipboardEvent as ReactClipboardEvent } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dateiannahme } from '../components/dokumente/Dateiannahme'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Figure } from '../components/Figure'
import { Menueknopf } from '../components/Menueknopf'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Dateizuordnung, type Dateiziel } from '../components/anfrage/Dateizuordnung'
import { Fortschrittsbalken, fortschrittText } from '../components/anfrage/Fortschrittsbalken'
import { Kopfkarte } from '../components/anfrage/Kopfkarte'
import { Listenvorschau, vorschauzeilen, type Vorschauzeile } from '../components/anfrage/Listenvorschau'
import { Grunddialog, Positionsdialog, Textdialog } from '../components/anfrage/Positionsdialoge'
import { Nachkalkulationsdialog } from '../components/anfrage/Nachkalkulationsdialog'
import { Positionstabelle, type Positionsbefehl } from '../components/anfrage/Positionstabelle'
import { Sammeldialog } from '../components/anfrage/Sammeldialog'
import { ApiError, fehlertext, getSchemaAuswahl, type SchemaAuswahl } from '../lib/api'
import {
  ANFRAGESTATUS,
  ANFRAGETON,
  aenderungstext,
  anfragebezug,
  createAnfrage,
  dekodiere,
  deleteAnfrage,
  fristText,
  getAnfrage,
  anfrageprotokoll,
  getAnfrageAenderungen,
  getAnfragevorgaben,
  getZustaendige,
  istFremd,
  istTabellendatei,
  kopfAus,
  kopfEingabe,
  leererKopf,
  liesTabelle,
  naechsteOffene,
  neuNachzukalkulieren,
  nimmNachkalkulationZurueck,
  positionsaktion,
  positionZuDatei,
  reicheIndexNach,
  schliesseAb,
  uebernimmZeilen,
  updateAnfrage,
  zeileAusDatei,
  zeitenText,
  type Anfragemappe,
  type Anfragespalte,
  type Anfragevorgaben,
  type Kopfformular,
  type Position,
  type Positionszeile,
  type Tabelle,
  type Uebernahme,
  type Zeilendatei,
  type Zustaendiger,
} from '../lib/anfragen'
import type { AngebotZeile } from '../lib/angebot'
import { laufendesAngebot, legeAngebotAn } from '../lib/angebotAnlegen'
import { useDarf, useIch } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { bilanzText, getDokumentstamm, indexbezug, leereBilanz, legeAlle, vorpruefung, type Ablagebilanz, type Dokumentstamm } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { neueVersion } from '../lib/kalkulationsteil'
import { getArtikelvorlagen } from '../lib/material'
import { useZeichnungslauf } from '../lib/zeichnungslauf'
import { belege, istZeichnungsdatei, reiheEin, zeileZuDatei } from '../lib/zeichnungen'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; liste?: string[]; neuLaden?: boolean }
interface Vorschau { /** Eingefügter Text; leer bei Zeilen aus Einzelerfassung oder Dateien. */ text: string; tabelle: Tabelle | null; zeilen: Vorschauzeile[] }
type Dialogart = { art: 'Angaben' | 'Rueckfrage' | 'Antwort' | 'Index' | 'NichtMachbar'; position: Position } | { art: 'Verloren' | 'Abgelehnt' } | { art: 'Sammel' | 'Nachkalkulation'; positionen: Position[] }

const ZEILENFELDER = ['zeichnungsnummer', 'index', 'bezeichnung', 'werkstoff', 'gewicht', 'oberflaeche'] as const
const KEINE_ZEILEN: Vorschauzeile[] = []
const LEERE_ZEILE = { zeichnungsnummer: '', index: '', bezeichnung: '', werkstoff: '' }

/**
 * Anfrage anlegen (KA21), bearbeiten (KA22) und anzeigen (KA23): Kopf mit Vorgaben, Teileliste einfügen (Strg+V, CSV, einzeln, Dateien), Positionen mit Stand
 * und Bearbeiter. Strg+S sichert den Kopf, Strg+Enter übernimmt die Vorschau, F8 öffnet die nächste offene Position, Strg+B weist die gewählten Positionen zu,
 * F3 führt zur Liste.
 */
export function AnfragePage({ nummer, nurAnzeigen = false, onOpen }: { nummer: number | null; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const ich = useIch()?.benutzer.id
  const pflegen = darf('kalkulation.anfrage.aendern') && !nurAnzeigen
  const kalkulieren = darf('kalkulation.kalkulation.aendern') && darf('kalkulation.kalkulation.anlegen') && !nurAnzeigen
  const ablegen = darf('dms.dokument.ablegen') && pflegen
  const mitDokumenten = darf('dms.dokument.sehen')
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<Kopfformular>(leererKopf)
  const [mappe, setMappe] = useState<Anfragemappe | null>(null)
  /** Zeilenversion des Kopfs, zu dem das Formular gehört: Positionen ändern sie nicht, ein Kollege am Kopf schon. */
  const [kopfVersion, setKopfVersion] = useState(0)
  const [vorgaben, setVorgaben] = useState<Anfragevorgaben | null>(null)
  const [personen, setPersonen] = useState<Zustaendiger[]>([])
  const [schemata, setSchemata] = useState<SchemaAuswahl[]>([])
  const [verfahren, setVerfahren] = useState<{ wert: string; text: string }[]>([])
  const [dokumentstamm, setDokumentstamm] = useState<Dokumentstamm | null>(null)
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [vorschau, setVorschau] = useState<Vorschau | null>(null)
  /** Die Vorschau ist geprüft und ohne offene Stelle. */
  const [vorschauBereit, setVorschauBereit] = useState(false)
  const [einzeln, setEinzeln] = useState<Required<typeof LEERE_ZEILE>>(LEERE_ZEILE)
  const [dateien, setDateien] = useState<Dateiziel[]>([])
  /** Gelesene Datei zu ihrer Zeile, oder eine neue Zeile aus ihr. Neu gelesene (Kunde inzwischen bekannt) frischen ihre Zeile auf. */
  const lauf = useZeichnungslauf((d, alle) => setVorschau((v) => {
    const positionen = mappe?.positionen ?? []
    const zeilen = v?.zeilen ?? []
    const hier = zeilen.find((z) => z.dateien?.includes(d.id)) ?? zeileZuDatei(d, zeilen, alle)
    const mit = (z: Vorschauzeile): Vorschauzeile => belege({
      ...z, dateien: [...new Set([...(z.dateien ?? []), d.id])],
      // Was aus der Liste des Kunden kommt, gilt; die Zeichnung füllt nur die Lücken und zeigt Abweichungen.
      eigene: z.dateien ? z.eigene ?? [] : ZEILENFELDER.filter((f) => z.werte[f]?.trim()),
    }, alle, positionen)
    const [neu] = hier ? [] : vorschauzeilen([{}]).map(mit)
    return { text: v?.text ?? '', tabelle: v?.tabelle ?? null, zeilen: neu ? reiheEin(zeilen, neu, alle) : zeilen.map((z) => (z === hier ? mit(z) : z)) }
  }))
  const gelesenFuer = useRef('')
  const [dateilauf, setDateilauf] = useState<string | null>(null)
  const [dokumentzaehler, setDokumentzaehler] = useState(0)
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [filter, setFilter] = useState<{ meine: boolean; ohne: boolean }>({ meine: false, ohne: false })
  const [dialog, setDialog] = useState<Dialogart | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [herkunft, setHerkunft] = useState<string | null>(null)

  const [angebot, setAngebot] = useState<AngebotZeile | null>(null)
  const angeboteSehen = darf('angebot.angebot.sehen')
  const mappennummer = mappe?.nummer ?? null
  useEffect(() => {
    if (mappennummer === null || !angeboteSehen) return
    const ctrl = new AbortController()
    laufendesAngebot(mappennummer, ctrl.signal).then(setAngebot, () => undefined)
    return () => ctrl.abort()
  }, [mappennummer, angeboteSehen])

  const offen = mappe === null || mappe.status === 'Offen'
  // Solange eine vorhandene Anfrage lädt, ist nichts eingebbar: Es ginge mit dem Laden verloren.
  const bearbeitbar = pflegen && offen && (nummer === null || mappe !== null)
  const [ohneZeichnung, setOhneZeichnung] = useState(false)
  const einzelnOffen = Object.values(einzeln).some((w) => w.trim())
  /** Getippte Teileliste; gelesen wird sie erst mit dem Knopf oder Strg+Enter. */
  const [getippt, setGetippt] = useState('')
  const ungesichert = geaendert || vorschau !== null || dateien.length > 0 || lauf.dateien.length > 0 || einzelnOffen || getippt.trim() !== ''
  const freigeben = useUngesichert(ungesichert && bearbeitbar, nummer)

  const zeige = useCallback((a: Anfragemappe, kopf: boolean) => {
    setMappe(a)
    setGewaehlt((alt) => new Set([...alt].filter((id) => a.positionen.some((p) => p.id === id))))
    if (!kopf) return
    laden(kopfAus(a))
    setKopfVersion(a.version)
    setFehler({})
  }, [laden])

  const lade = useCallback((signal?: AbortSignal) => {
    if (nummer === null) return
    getAnfrage(nummer, signal).then((a) => zeige(a, true), (e: unknown) => { if (!signal?.aborted) setMeldung({ tone: 'negative', title: 'Anfrage nicht geladen.', text: fehlertext(e) }) })
  }, [nummer, zeige])
  const geladen = mappe?.nummer ?? null
  useEffect(() => {
    if (nummer === null || nummer === geladen) return
    const ctrl = new AbortController()
    lade(ctrl.signal)
    return () => ctrl.abort()
  }, [nummer, geladen, lade])

  const artikelSehen = darf('material.artikel.sehen')
  useEffect(() => {
    const ctrl = new AbortController()
    getAnfragevorgaben('', ctrl.signal).then(setVorgaben, () => undefined)
    getSchemaAuswahl(ctrl.signal).then(setSchemata, () => undefined)
    getZustaendige(ctrl.signal).then((l) => {
      setPersonen(l)
      // Wer die Anfrage anlegt, ist im Regelfall zuständig: der Vertrieb für den Vertrieb, sonst für die Kalkulation.
      const selbst = l.find((p) => p.id === ich)
      if (nummer === null && selbst) vorbelegen((f) => (f.vertriebId || f.kalkulatorId ? f : selbst.kalkulation ? { ...f, kalkulatorId: selbst.id } : { ...f, vertriebId: selbst.id }))
    }, () => undefined)
    if (artikelSehen) getArtikelvorlagen(ctrl.signal).then((v) => setVerfahren(v.vorlagen.filter((x) => x.vorartikel).map((x) => ({ wert: x.kennung, text: x.bezeichnung }))), () => undefined)
    if (ablegen) getDokumentstamm(ctrl.signal).then(setDokumentstamm, () => undefined)
    return () => ctrl.abort()
    // Nur beim Öffnen: Ein Wechsel der Adresse nach dem Anlegen lädt die Auswahllisten nicht neu.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [artikelSehen, ablegen, ich, vorbelegen])
  const verfahrenstexte = useMemo(() => new Map(verfahren.map((v) => [v.wert, v.text])), [verfahren])

  const aendere = useCallback((teil: Partial<Kopfformular>) => {
    setForm((f) => ({ ...f, ...teil }))
    const namen = Object.keys(teil).map((k) => (k === 'staffel' ? 'staffelmengen' : k === 'schema' ? 'kalkulationsschema' : k))
    setFehler((alt) => (namen.some((n) => alt[n]) ? Object.fromEntries(Object.entries(alt).filter(([k]) => !namen.includes(k))) : alt))
  }, [setForm])

  /** So merkt sich das Auslesen den Kunden: Nummer, sonst Name. */
  const kundenschluessel = form.partner ?? form.kunde.trim()
  /** Kunde steht: Mengen seiner letzten Anfrage vorbelegen, solange noch keine eingetragen sind; schon gelesene Zeichnungen mit seinen gelernten Lagen ansehen. */
  const holeKundenvorgaben = () => {
    const kunde = form.kunde.trim()
    if (kundenschluessel && kundenschluessel !== gelesenFuer.current) {
      gelesenFuer.current = kundenschluessel
      for (const d of lauf.dateien) if (d.stand === 'fertig') void lauf.liesNeu(d, kundenschluessel)
    }
    if (nummer !== null || !kunde || form.staffel.trim() || form.hauptmenge.trim()) return
    getAnfragevorgaben(kunde).then((v) => {
      if (v.aus === null) return
      setForm((f) => (f.kunde.trim() !== kunde || f.staffel.trim() || f.hauptmenge.trim() ? f : { ...f, staffel: v.vorgabe.staffelmengen.join(' '), hauptmenge: String(v.vorgabe.hauptmenge), preiseinheit: v.vorgabe.preiseinheit }))
      setHerkunft(`Mengen wie in Anfrage ${v.aus}`)
    }, () => undefined)
  }

  // ---------- Sichern ----------

  const gescheitert = (titel: string, e: unknown) => {
    const konflikt = e instanceof ApiError && e.status === 409
    if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
    setMeldung({ tone: 'negative', title: titel, text: fehlertext(e), neuLaden: konflikt && nummer !== null })
  }
  const melde = (r: Uebernahme, neu: boolean) => {
    const teile = [
      r.angelegt === 1 ? 'Eine Position angelegt.' : r.angelegt > 0 ? `${r.angelegt} Positionen angelegt.` : null,
      r.nachgereicht > 0 ? `${r.nachgereicht === 1 ? 'Ein Index' : `${r.nachgereicht} Indizes`} nachgereicht.` : null,
      r.uebersprungen > 0 ? `${r.uebersprungen} übersprungen, sie ${r.uebersprungen === 1 ? 'stand' : 'standen'} schon da.` : null,
      r.abgelegt > 0 ? `${r.abgelegt === 1 ? 'Eine Datei hängt' : `${r.abgelegt} Dateien hängen`} am Artikel.` : null,
    ].filter(Boolean).join(' ')
    setMeldung({ tone: r.nichtAbgelegt.length > 0 ? 'warning' : r.hinweise.length > 0 ? 'information' : 'positive', title: neu ? `Anfrage ${r.anfrage.nummer} angelegt.` : 'Liste übernommen.', text: teile, liste: [...r.nichtAbgelegt.map((d) => d.text), ...r.hinweise.map((h) => `Pos. ${h.position}: ${h.text}`)] })
  }

  /** Hat das Sichern kalkulierte Positionen betroffen, fragt die Seite einmal nach; reine Texte lösen nichts aus. */
  const frageNach = (vorher: Anfragemappe, neu: Anfragemappe) => {
    const betroffen = neuNachzukalkulieren(vorher, neu)
    setDialog(betroffen.length > 0 ? { art: 'Nachkalkulation', positionen: betroffen } : null)
  }

  /** Kopf und Vorschau zusammen: Eine neue Anfrage entsteht mit ihren Positionen oder gar nicht. */
  const sichern = async (mitVorschau: boolean) => {
    if (laeuft || !bearbeitbar) return
    const { kopf, fehler: offeneFelder } = kopfEingabe(form)
    if (!kopf) {
      mitFehlerfokus(() => setFehler(offeneFelder))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(offeneFelder).join(' ') })
      return
    }
    const zeilen: Positionszeile[] = mitVorschau ? (vorschau?.zeilen.map((z) => z.werte) ?? []) : []
    const mitgegeben: Zeilendatei[] = mitVorschau ? (vorschau?.zeilen.flatMap((z, i) => (z.dateien ?? []).map((id) => ({ eingang: id, zeile: i, dateiname: lauf.dateien.find((d) => d.id === id)?.datei.name ?? '' }))) ?? []) : []
    /** Nur was mitging: Eine Zeichnung, die währenddessen dazukam, bleibt zum Übernehmen stehen. */
    const leereVorschau = () => setVorschau((v) => {
      const rest = v?.zeilen.filter((z) => !vorschau?.zeilen.some((x) => x.key === z.key)) ?? []
      return rest.length > 0 ? { text: '', tabelle: null, zeilen: rest } : null
    })
    /** Was der Server nicht ablegen konnte, steht danach zur Zuordnung von Hand; alles andere ist aus dem Eingang heraus. */
    const raeume = (r: Uebernahme) => {
      const offen = r.nichtAbgelegt.map((d) => d.eingang)
      const zurueck = lauf.dateien.filter((d) => offen.includes(d.id)).map((d) => d.datei)
      lauf.entferne(mitgegeben.map((d) => d.eingang).filter((id) => !offen.includes(id)), true)
      lauf.entferne(offen)
      const rest = verteilt([...dateien, ...zurueck.map((datei) => ({ datei, ziel: '', erkannt: false }))], r.anfrage)
      setDateien(rest)
      return rest
    }
    setLaeuft(true)
    try {
      if (!mappe) {
        const r = await createAnfrage(kopf, zeilen, mitgegeben)
        zeige(r.anfrage, true)
        if (mitVorschau) leereVorschau()
        const rest = raeume(r)
        melde(r, true)
        // Kopf und Positionen sind gesichert; was noch zuzuordnen ist, bleibt auf derselben Seite stehen.
        freigeben()
        onOpen({ page: 'anfrage', nummer: r.anfrage.nummer }, true)
        // Anschreiben und Mails waren schon zugeordnet; ihnen fehlte nur die Anfrage.
        const allgemein = rest.filter((d) => d.ziel === 'anfrage')
        if (allgemein.length > 0) await legeAb(r.anfrage, allgemein, true)
        return
      }
      if (geaendert) {
        const neu = await updateAnfrage({ id: mappe.id, version: kopfVersion }, kopf)
        zeige(neu, true)
        if (!mitVorschau) setMeldung({ tone: 'positive', title: 'Anfrage gesichert.', text: '' })
        frageNach(mappe, neu)
      }
      if (mitVorschau) {
        const r = await uebernimmZeilen(mappe.id, zeilen, mitgegeben)
        zeige(r.anfrage, false)
        leereVorschau()
        raeume(r)
        setDokumentzaehler((n) => n + 1)
        melde(r, false)
      }
    } catch (e) {
      gescheitert('Nicht gesichert.', e)
    } finally {
      setLaeuft(false)
    }
  }

  const mitListe = vorschau !== null || lauf.dateien.length > 0
  /** Neue Anfrage: Kopf und Vorschau gehen zusammen, mit dem Knopf im Kopf, Strg+S oder Strg+Enter. */
  const lege = () => {
    if (mitListe && !vorschauBereit) {
      setMeldung({ tone: 'warning', title: 'Noch nicht angelegt.', text: 'Die Vorschau wird noch geprüft oder hat eine offene Stelle. Zeilen berichtigen oder weglassen, dann noch einmal.' })
      return
    }
    void sichern(mitListe)
  }

  // ---------- Teileliste ----------

  /** Ergebnis: ob der Text jetzt in der Vorschau steht. */
  const lies = async (text: string, zuordnung?: Anfragespalte[], mitKopf?: boolean): Promise<boolean> => {
    if (!text.trim()) return false
    try {
      const tabelle = await liesTabelle(text, zuordnung, mitKopf)
      if (tabelle.zeilen.length === 0) { setMeldung({ tone: 'warning', title: 'Keine Zeilen erkannt.', text: 'Der Text enthält keine Teileliste.' }); return false }
      setVorschau({ text, tabelle, zeilen: vorschauzeilen(tabelle.zeilen, tabelle.quellzeilen) })
      setMeldung(null)
      if (!zuordnung) requestAnimationFrame(() => document.getElementById('card-an-vorschau')?.scrollIntoView?.({ block: 'nearest' }))
      return true
    } catch (e) {
      gescheitert('Liste nicht gelesen.', e)
      return false
    }
  }
  /** Wer während des Lesens weitertippt, behält seinen Text. */
  const liesGetipptes = async () => { const text = getippt; if (await lies(text)) setGetippt((jetzt) => (jetzt === text ? '' : jetzt)) }
  const setZeilen = useCallback((f: (alt: Vorschauzeile[]) => Vorschauzeile[]) => setVorschau((v) => {
    if (!v) return v
    const zeilen = f(v.zeilen)
    return zeilen.length === 0 ? null : { ...v, zeilen }
  }), [])
  /** Mit ihrer Zeile gehen auch ihre Dateien. */
  const raeumeVerwaiste = useEffectEvent(() => {
    const weg = lauf.dateien.filter((d) => d.stand === 'fertig' && !vorschau?.zeilen.some((z) => z.dateien?.includes(d.id))).map((d) => d.id)
    if (weg.length > 0 && !laeuft) lauf.entferne(weg)
  })
  useEffect(() => { raeumeVerwaiste() }, [vorschau])
  /** Datei aus der Vorschau nehmen, ganz oder zur Zuordnung von Hand. */
  const dateiWeg = (id: string, was: 'weglassen' | 'zuordnen') => {
    const datei = lauf.dateien.find((d) => d.id === id)?.datei
    const bleiben = lauf.dateien.filter((d) => d.id !== id)
    setZeilen((alle) => alle.flatMap((z) => {
      if (!z.dateien?.includes(id)) return [z]
      const rest = z.dateien.filter((x) => x !== id)
      // Eine Zeile, die nur aus dieser Datei bestand, geht mit; eine aus der Liste bleibt.
      if (rest.length === 0) return z.eigene?.length ? [{ key: z.key, quelle: z.quelle, werte: z.werte }] : []
      return [belege({ ...z, dateien: rest }, bleiben, mappe?.positionen ?? [])]
    }))
    lauf.entferne([id])
    if (was === 'zuordnen' && datei) setDateien((alt) => [...alt, { datei, ziel: '', erkannt: false }])
  }
  const verwerfe = () => {
    setVorschau(null)
    lauf.entferne(lauf.dateien.map((d) => d.id))
  }
  /** Zeilen aus Einzelerfassung oder Dateinamen zu einer schon offenen Vorschau dazulegen. */
  const ergaenze = (neu: Positionszeile[]) => setVorschau((v) => ({ text: v?.text ?? '', tabelle: v?.tabelle ?? null, zeilen: [...(v?.zeilen ?? []), ...vorschauzeilen(neu)] }))
  const nimmEinzeln = () => {
    setOhneZeichnung(!einzeln.zeichnungsnummer.trim())
    if (!einzeln.zeichnungsnummer.trim()) { document.getElementById('an-einzeln-zeichnungsnummer')?.focus(); return }
    ergaenze([einzeln])
    setEinzeln(LEERE_ZEILE)
    document.getElementById('an-einzeln-zeichnungsnummer')?.focus()
  }

  const onEinfuegen = useEffectEvent((e: ClipboardEvent) => {
    if (!bearbeitbar || e.defaultPrevented || document.querySelector('dialog[open]')) return
    const ziel = e.target
    const text = e.clipboardData?.getData('text/plain') ?? ''
    // In einem Feld bleibt Einfügen, was es ist; nur mehrere Zeilen oder Spalten sind eine Liste.
    if (!text.trim() || (ziel instanceof HTMLElement && ziel.matches('input, textarea') && ziel.id !== 'an-liste' && !/[\t\n]/.test(text.trim()))) return
    e.preventDefault()
    void lies(text)
  })
  useEffect(() => {
    const einfuegen = (e: ClipboardEvent) => onEinfuegen(e)
    window.addEventListener('paste', einfuegen)
    return () => window.removeEventListener('paste', einfuegen)
  }, [])

  // ---------- Dateien ----------

  const ziele = (liste: readonly File[], positionen: readonly Position[]): Dateiziel[] => liste.map((datei) => {
    const p = positionZuDatei(datei.name, positionen)
    return { datei, ziel: p?.id ?? (/\.(eml|msg)$/i.test(datei.name) ? 'anfrage' : ''), erkannt: p !== null }
  })
  const nimmDateien = (liste: File[]) => {
    const tabelle = liste.find((d) => istTabellendatei(d.name))
    if (tabelle) void tabelle.arrayBuffer().then((b) => lies(dekodiere(b)))
    const rest = liste.filter((d) => !istTabellendatei(d.name))
    const abgelehnt = rest.map((d) => vorpruefung(d, dokumentstamm)).filter((t) => t !== null)
    if (abgelehnt.length) setMeldung({ tone: 'warning', title: 'Nicht angenommen.', text: abgelehnt.join(' ') })
    const angenommen = rest.filter((d) => vorpruefung(d, dokumentstamm) === null)
    // Zeichnungen und Modelle gehen durch das Auslesen; Mails und alles Übrige ordnet der Mensch zu.
    const zeichnungen = angenommen.filter((d) => istZeichnungsdatei(d.name) && !lauf.dateien.some(({ datei: a }) => a.name === d.name && a.size === d.size && a.lastModified === d.lastModified))
    if (zeichnungen.length) {
      setMeldung((alt) => (abgelehnt.length ? alt : null))
      gelesenFuer.current = kundenschluessel
      lauf.nimm(zeichnungen, kundenschluessel || null)
      requestAnimationFrame(() => document.getElementById('card-an-vorschau')?.scrollIntoView?.({ block: 'nearest' }))
    }
    const gut = angenommen.filter((d) => !istZeichnungsdatei(d.name))
    if (gut.length) setDateien((alt) => [...alt.filter((a) => !gut.some((g) => g.name.toLowerCase() === a.datei.name.toLowerCase())), ...ziele(gut, mappe?.positionen ?? [])])
  }
  /** Nach dem Übernehmen gibt es zu „Neue Position“ das Ziel. */
  const verteilt = (liste: readonly Dateiziel[], a: Anfragemappe): Dateiziel[] => liste.map((d) => (d.ziel === 'neu' || !d.ziel ? (ziele([d.datei], a.positionen)[0] ?? d) : d))
  const legeAb = async (mappe: Anfragemappe | null, dateien: readonly Dateiziel[], still = false) => {
    const neue = dateien.filter((d) => d.ziel === 'neu')
    const fertige = dateien.filter((d) => d.ziel !== 'neu' && d.ziel)
    if (fertige.length > 0 && mappe) {
      const summe: Ablagebilanz = leereBilanz()
      for (const ziel of new Set(fertige.map((d) => d.ziel))) {
        const p = mappe.positionen.find((x) => x.id === ziel)
        const teile = fertige.filter((d) => d.ziel === ziel).map((d) => d.datei)
        const b = await legeAlle(p ? indexbezug(p.artikel, p.index) : anfragebezug(mappe.nummer), teile, { stamm: dokumentstamm, onFortschritt: (_, name) => setDateilauf(`${name} wird abgelegt …`) })
        summe.angelegt.push(...b.angelegt)
        summe.versionen.push(...b.versionen)
        summe.vorhanden.push(...b.vorhanden)
        summe.fehler.push(...b.fehler)
      }
      setDateilauf(null)
      if (!still || summe.fehler.length > 0) setMeldung(bilanzText(summe))
      setDokumentzaehler((n) => n + 1)
      // Was nicht ging, bleibt zum zweiten Versuch stehen.
      setDateien((alt) => alt.filter((d) => !fertige.some((f) => f.datei === d.datei) || summe.fehler.some((f) => f.startsWith(d.datei.name))))
    }
    if (neue.length > 0) {
      ergaenze(neue.map((d) => zeileAusDatei(d.datei.name)))
      setMeldung({ tone: 'information', title: 'Zeilen aus den Dateinamen vorgeschlagen.', text: 'Nummer und Index prüfen, Bezeichnung ergänzen und übernehmen; danach sind die Dateien der neuen Position zugeordnet.' })
    }
  }

  // ---------- Positionen ----------

  const fuehreAus = async (aktion: () => Promise<Anfragemappe>, titel?: string) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      zeige(await aktion(), false)
      setMeldung(titel ? { tone: 'positive', title: titel, text: '' } : null)
      setGewaehlt(new Set())
    } catch (e) {
      gescheitert('Nicht ausgeführt.', e)
    } finally {
      setLaeuft(false)
    }
  }
  const oeffnePosition = (p: Position) => (kalkulieren && offen ? onOpen({ page: 'anfrage-position', nummer: mappe?.nummer ?? 0, position: p.position }) : setDialog({ art: 'Angaben', position: p }))
  const befehl = (b: Positionsbefehl, p: Position) => {
    if (!mappe) return
    switch (b) {
      case 'Kalkulieren': oeffnePosition(p); return
      case 'Angaben': case 'Rueckfrage': case 'Antwort': case 'Index': case 'NichtMachbar': setDialog({ art: b, position: p }); return
      case 'Nachkalkulieren': setDialog({ art: 'Nachkalkulation', positionen: [p] }); return
      case 'NachkalkulationZurueck':
        void bestaetige({ titel: `Nachkalkulation zu Position ${p.position} zurücknehmen?`, text: `Die kalkulierten Angaben gelten wieder. Verworfen wird: ${aenderungstext(p.nachkalkulation?.aenderungen ?? [])}.`, aktion: 'Zurücknehmen', ton: 'normal' })
          .then((ja) => { if (ja) void fuehreAus(() => nimmNachkalkulationZurueck(mappe.id, [p]), `Nachkalkulation zu Position ${p.position} zurückgenommen.`) })
        return
      case 'KalkulationVerwenden':
        if (p.bekannt) void fuehreAus(() => positionsaktion(mappe.id, b, [p], { kalkulation: p.bekannt?.nummer }), `Position ${p.position} verwendet Kalkulation ${p.bekannt.nummer}.`)
        return
      case 'NeueVersion':
        if (p.bekannt) void neueVersion(p.bekannt.id, 0, `Anfrage ${mappe.nummer}, Index ${p.index}`, { index: p.index, heute: true, anfrageposition: p.id }).then(() => onOpen({ page: 'anfrage-position', nummer: mappe.nummer, position: p.position }), (e: unknown) => gescheitert('Keine neue Version angelegt.', e))
        return
      case 'Entfernen':
        void bestaetige({ titel: `Position ${p.position} entfernen?`, text: `${p.zeichnungsnummer} ${p.bezeichnung}. Der Vorartikel ${p.artikel} bleibt.`, aktion: 'Entfernen' }).then((ja) => { if (ja) void fuehreAus(() => positionsaktion(mappe.id, b, [p]), `Position ${p.position} entfernt.`) })
        return
      default: void fuehreAus(() => positionsaktion(mappe.id, b, [p]))
    }
  }
  const naechste = mappe && kalkulieren && offen ? naechsteOffene(mappe.positionen, ich) : null
  const schliesse = async (status: 'Angeboten' | 'Offen') => {
    if (!mappe) return
    const f = mappe.fortschritt
    const fehlend = f.gesamt - f.freigegeben - f.nichtMachbar
    const geschaetzt = mappe.positionen.filter((p) => p.status === 'Freigegeben' && zeitenText(p.zeiten) !== null).length
    if (status === 'Angeboten' && !(await bestaetige({
      titel: `Anfrage ${mappe.nummer} als angeboten abschließen?`, aktion: 'Angeboten', ton: 'normal',
      text: `${f.freigegeben} von ${f.gesamt} Positionen sind freigegeben.${fehlend > 0 ? ` ${fehlend} ${fehlend === 1 ? 'ist' : 'sind'} noch offen und ${fehlend === 1 ? 'wird' : 'werden'} nicht mehr gemeldet.` : ''}${geschaetzt > 0 ? ` ${geschaetzt === 1 ? 'Ein freigegebener Preis beruht' : `${geschaetzt} freigegebene Preise beruhen`} auf geschätzten Zeiten.` : ''} An den Kunden sendet das System nichts.`,
    }))) return
    void fuehreAus(() => schliesseAb(mappe, status), status === 'Offen' ? 'Anfrage wieder geöffnet.' : 'Anfrage als angeboten abgeschlossen.')
  }
  const loesche = async () => {
    if (!mappe || !(await bestaetige({ titel: `Anfrage ${mappe.nummer} löschen?`, text: 'Sie hat keine Positionen. Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteAnfrage(mappe)
      freigeben()
      meldeNachWechsel(`Anfrage ${mappe.nummer} gelöscht.`, mappe.kunde)
      onOpen({ page: 'anfragen' })
    } catch (e) {
      gescheitert('Nicht gelöscht.', e)
    }
  }

  const mappenId = mappe?.id
  const protokollnamen = useMemo(() => anfrageprotokoll(vorgaben), [vorgaben])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getAnfrageAenderungen(mappenId ?? '', signal), [mappenId])
  const positionen = mappe?.positionen ?? []
  /** Strg+B: Feld „Zuweisen an“; ohne Auswahl zuerst die Position, in deren Zeile der Fokus steht, sonst zu den Kästchen. */
  const weiseZu = () => {
    const zeile = document.activeElement?.closest<HTMLElement>('tr[data-position]')?.dataset.position
    const hier = positionen.find((p) => String(p.position) === zeile)
    if (gewaehlt.size === 0 && !hier) { document.querySelector<HTMLElement>('.tw-an-positionen tbody input[type="checkbox"]')?.focus(); return }
    if (gewaehlt.size > 0) { document.getElementById('an-zuweisen')?.focus(); return }
    if (hier) setGewaehlt(new Set([hier.id]))
    // Das Feld steht erst mit der Auswahl da.
    requestAnimationFrame(() => document.getElementById('an-zuweisen')?.focus())
  }

  const meine = positionen.filter((p) => p.bearbeiterId !== null && p.bearbeiterId === ich)
  const ohne = positionen.filter((p) => p.bearbeiterId === null && p.status !== 'NichtMachbar' && p.status !== 'Freigegeben')
  const sichtbar = filter.meine ? meine : filter.ohne ? ohne : positionen
  const auswahl = positionen.filter((p) => gewaehlt.has(p.id))
  // ---------- Tasten ----------

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (document.querySelector('dialog[open]')) return
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      if (mappe) void sichern(false)
      else if (bearbeitbar) lege()
    } else if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && vorschau) {
      e.preventDefault()
      if (mappe) document.getElementById('an-uebernehmen')?.click()
      else lege()
    } else if (e.key === 'F8' && naechste) {
      e.preventDefault()
      oeffnePosition(naechste)
    } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'b' && bearbeitbar && positionen.length > 0) {
      e.preventDefault()
      weiseZu()
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'anfragen', ...(nurAnzeigen ? { nurAnzeigen } : {}) })
    } else if (e.key === 'Insert' && bearbeitbar && !e.ctrlKey && !e.shiftKey) {
      e.preventDefault()
      document.getElementById('an-einzeln-zeichnungsnummer')?.focus()
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const legeAngebot = async (anfragenummer: number) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      const ziel = await legeAngebotAn(anfragenummer)
      if (ziel) onOpen(ziel)
    } catch (e) { setMeldung({ tone: 'negative', title: 'Angebot nicht angelegt.', text: fehlertext(e) }) } finally { setLaeuft(false) }
  }
  const f = mappe?.fortschritt
  const frist = mappe && offen ? fristText(mappe.angebotsfrist) : null
  const annahmestamm = dokumentstamm ? { ...dokumentstamm, endungen: [...dokumentstamm.endungen, '.csv', '.tsv'] } : null
  const feldEinzeln = (feld: keyof typeof LEERE_ZEILE, label: string, max: number, mono = false) => (
    <div className="tw-field">
      <label className="tw-label" htmlFor={`an-einzeln-${feld}`}>{label}</label>
      <div className="tw-control"><input id={`an-einzeln-${feld}`} className={`tw-input${mono ? ' tw-mono' : ''}`} maxLength={max} autoComplete="off" value={einzeln[feld]} {...(feld === 'zeichnungsnummer' && ohneZeichnung ? { 'aria-invalid': true, 'aria-describedby': 'an-einzeln-fehlt' } : {})}
        onChange={(e) => { setEinzeln((alt) => ({ ...alt, [feld]: e.target.value })); if (feld === 'zeichnungsnummer') setOhneZeichnung(false) }} /></div>
    </div>
  )

  return (
    <div className="tw-objpage">
      <header className="tw-objhead tw-objhead-fest">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{mappe ? `Anfrage ${mappe.nummer} · ${mappe.kunde}` : nummer === null ? 'Anfrage anlegen' : `Anfrage ${nummer}`}</h1>
            {mappe ? <StatusBadge tone={ANFRAGETON[mappe.status]}>{ANFRAGESTATUS[mappe.status]}</StatusBadge> : null}
            {geaendert && bearbeitbar ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
          </div>
          {mappe ? (
            <p className="tw-objhead-sub">
              {[mappe.kundenreferenz ? `Kundenreferenz ${mappe.kundenreferenz}` : null, `Eingang ${formatDate(mappe.eingang)}`].filter(Boolean).join(' · ')}
              {frist ? <> · <span className={frist.dringend ? 'tw-an-warnung' : undefined}>{`Angebot bis ${frist.text}`}</span></> : null}
              {mappe.vertrieb ? ` · Vertrieb: ${mappe.vertrieb}` : ''}{mappe.kalkulator ? ` · Kalkulation: ${mappe.kalkulator}` : ''}
            </p>
          ) : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {naechste ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => oeffnePosition(naechste)}>Kalkulieren ab nächster offener <span className="tw-btn-key" aria-hidden="true">F8</span></button> : null}
            {bearbeitbar && !mappe ? <button type="button" id="an-uebernehmen" className="tw-btn tw-btn-emphasized" disabled={laeuft || (mitListe && !vorschauBereit)} onClick={lege}>Anfrage anlegen <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {bearbeitbar && mappe ? <button type="button" className={`tw-btn${naechste || !geaendert ? '' : ' tw-btn-emphasized'}`} disabled={laeuft || !geaendert} onClick={() => void sichern(false)}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {angebot ? <a className="tw-btn" href={hrefFor({ page: 'angebot', nummer: angebot.nummer, version: angebot.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Angebot {angebot.nummer}</a>
              : mappe && !nurAnzeigen && darf('angebot.angebot.anlegen') && positionen.some((p) => p.status === 'Freigegeben') ? <button type="button" className={`tw-btn${naechste ? '' : ' tw-btn-emphasized'}`} disabled={laeuft} onClick={() => void legeAngebot(mappe.nummer)}>Angebot anlegen</button> : null}
            {mappe && positionen.length > 0 ? <a className="tw-btn" href={hrefFor({ page: 'anfrage-staffel', nummer: mappe.nummer })}>Staffelübersicht</a> : null}
            {mappe && pflegen && mappe.status === 'Offen' ? (
              <Menueknopf text="Abschließen" disabled={laeuft} onWahl={(w) => { if (w === 'Angeboten') void schliesse('Angeboten'); else setDialog({ art: w as 'Verloren' | 'Abgelehnt' }) }}
                eintraege={[{ wert: 'Angeboten', text: 'Angeboten' }, { wert: 'Verloren', text: 'Verloren …' }, { wert: 'Abgelehnt', text: 'Von uns abgelehnt …' }]} />
            ) : null}
            {mappe && pflegen && mappe.status === 'Angeboten' ? <button type="button" className="tw-btn" onClick={() => setDialog({ art: 'Verloren' })}>Verloren …</button> : null}
            {mappe && pflegen && mappe.status !== 'Offen' ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void schliesse('Offen')}>Wieder öffnen</button> : null}
            {mappe && bearbeitbar && positionen.length === 0 ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void loesche()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'anfragen', ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {f && mappe ? (
          <div className="tw-objhead-figures">
            <Figure label="Positionen" value={formatNumber(f.gesamt, 0)} />
            <Figure label="Kalkuliert" value={`${f.fertig} / ${f.gesamt}`} />
            <Figure label="Offene Rückfragen" value={formatNumber(f.rueckfragen, 0)} />
            <Figure label="Wert bei Hauptmenge" value={f.fertig > 0 ? formatNumber(mappe.wertHauptmenge) : '–'} unit={f.fertig > 0 ? '€' : undefined} emphasized />
          </div>
        ) : null}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setDialog(null); lade() }}>Neu laden</button> : undefined}>
              {meldung.text}
              {meldung.liste?.length ? <ul className="tw-an-hinweise">{meldung.liste.slice(0, 8).map((h) => <li key={h}>{h}</li>)}{meldung.liste.length > 8 ? <li>{`und ${meldung.liste.length - 8} weitere`}</li> : null}</ul> : null}
            </MessageStrip>
          </div>
        ) : null}
      </header>

      <div className={bearbeitbar ? `tw-objbody tw-an-body${lauf.dateien.length > 0 ? ' tw-an-breit' : ''}` : 'tw-objbody tw-objbody-full'}>
        <div className="tw-col-main">
          {mappe?.kundenhinweis ? <MessageStrip tone="warning" title="Kunde prüfen.">{mappe.kundenhinweis}</MessageStrip> : null}
          {mappe && !offen ? (
            <MessageStrip tone="information" title={`${ANFRAGESTATUS[mappe.status]}${mappe.abgeschlossenAm ? ` am ${formatTag(mappe.abgeschlossenAm)}` : ''}.`}>
              {[mappe.abschlussgrund ? vorgaben?.abschlussgruende.find((g) => g.kennung === mappe.abschlussgrund)?.text ?? mappe.abschlussgrund : null, mappe.abschlusstext].filter(Boolean).join(': ') || 'Positionen, Kalkulationen und Vorartikel bleiben, wie sie sind.'}
            </MessageStrip>
          ) : null}
          {(vorschau || lauf.dateien.length > 0) && bearbeitbar ? (
            <Listenvorschau tabelle={vorschau?.tabelle ?? null} zeilen={vorschau?.zeilen ?? KEINE_ZEILEN} setZeilen={setZeilen} anfrage={mappe?.id ?? null} kunde={form.kunde.trim()} partner={form.partner ?? null} verfahren={verfahren} sichert={laeuft}
              zeichnungen={lauf.dateien} onDatei={dateiWeg} onZuordnung={(felder, mitKopf) => void lies(vorschau?.text ?? '', felder, mitKopf)} onUebernehmen={mappe ? () => void sichern(true) : undefined} onBereit={setVorschauBereit} onVerwerfen={verwerfe} />
          ) : null}
          {dateien.length > 0 && bearbeitbar ? <Dateizuordnung dateien={dateien} positionen={positionen} laeuft={dateilauf} vorAnlegen={mappe === null} setDateien={setDateien} onAblegen={() => void legeAb(mappe, dateien)} onVerwerfen={() => setDateien([])} /> : null}
          <Kopfkarte form={form} aendern={aendere} onKunde={holeKundenvorgaben} fehler={fehler} personen={personen} preiseinheiten={vorgaben?.preiseinheiten ?? [1, 10, 100, 1000]} schemata={schemata} kundeFest={positionen.length > 0} nurLesen={!bearbeitbar} hinweis={herkunft} zugeklappt={positionen.length > 0} anfrage={mappe?.id ?? null} />
          {mappe ? (
            <Card title="Positionen" id="card-an-positionen" actions={(
              <span className="tw-an-kopfzeile">
                <Fortschrittsbalken fortschritt={mappe.fortschritt} />
                <span className="tw-caption">{fortschrittText(mappe.fortschritt)}</span>
                <label className="tw-check"><input type="checkbox" checked={filter.meine} onChange={(e) => setFilter({ meine: e.target.checked, ohne: false })} />{`nur meine (${meine.length})`}</label>
                <label className="tw-check"><input type="checkbox" checked={filter.ohne} onChange={(e) => setFilter({ meine: false, ohne: e.target.checked })} />{`ohne Bearbeiter (${ohne.length})`}</label>
              </span>
            )}>
              {auswahl.length > 0 && (bearbeitbar || (kalkulieren && offen)) ? (
                <div className="tw-an-auswahl tw-form-row" role="group" aria-label="Ausgewählte Positionen">
                  <span>{auswahl.length === 1 ? '1 Position gewählt' : `${auswahl.length} Positionen gewählt`}</span>
                  {kalkulieren ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void fuehreAus(() => positionsaktion(mappe.id, 'Uebernehmen', auswahl), `${auswahl.length === 1 ? 'Position' : `${auswahl.length} Positionen`} übernommen.`)}>Nehme ich</button> : null}
                  {bearbeitbar ? (
                    <div className="tw-control tw-control-select">
                      <Auswahlliste id="an-zuweisen" wirktSofort aria-label="Bearbeiter zuweisen" filter value="" placeholder="Zuweisen an … Strg+B" eintraege={[...personen.filter((p) => p.kalkulation).map((p) => ({ wert: p.id, text: p.name })), { wert: 'niemand', text: 'Niemand (Zuweisung aufheben)' }]}
                        onChange={(e) => { if (e.target.value) void fuehreAus(() => positionsaktion(mappe.id, 'Zuweisen', auswahl, { person: e.target.value === 'niemand' ? null : e.target.value })) }} />
                    </div>
                  ) : null}
                  {kalkulieren ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog({ art: 'Sammel', positionen: auswahl })}>Mengen, Schema, Preisstand ändern …</button> : null}
                </div>
              ) : null}
              {sichtbar.length > 0 ? (
                <Positionstabelle anfrage={mappe.nummer} positionen={sichtbar} verfahren={verfahrenstexte} ich={ich} kalkulieren={kalkulieren} pflegen={pflegen} gesperrt={!offen || (!pflegen && !kalkulieren)} gewaehlt={gewaehlt} onWahl={setGewaehlt}
                  onOeffne={oeffnePosition} onBefehl={befehl} />
              ) : <p className="tw-muted">{positionen.length === 0 ? 'Noch keine Positionen. Die Teileliste des Kunden mit Strg+V einfügen.' : filter.meine ? 'Keine Position ist Ihnen zugewiesen.' : 'Jede offene Position hat einen Bearbeiter.'}</p>}
            </Card>
          ) : null}
          {mappe && mitDokumenten && !bearbeitbar ? <Dokumentekarte objekt={anfragebezug(mappe.nummer)} titel="Unterlagen der Anfrage" nurLesen /> : null}
          {mappe ? <Aenderungen laden={ladeAenderungen} stand={JSON.stringify([mappe.id, mappe.version, positionen.map((p) => [p.id, p.version])])} namen={protokollnamen} /> : null}
        </div>
        {bearbeitbar ? (
          <div className="tw-col-side">
            <Card title="Sammelerfassung" id="card-an-sammel" actions={<span className="tw-caption">Strg+V</span>}>
              <div className="tw-form">
                <div className="tw-field">
                  <label className="tw-label" htmlFor="an-liste">Zeilen eintippen oder aus Tabelle oder CSV einfügen</label>
                  <div className="tw-control tw-an-liste">
                    <textarea id="an-liste" className="tw-input tw-mono" rows={3} value={getippt} placeholder={'Z-2041-07; A; Lagerbuchse; C45; 100'} aria-describedby="an-liste-msg" onChange={(e) => setGetippt(e.target.value)}
                      onKeyDown={(e) => { if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && getippt.trim()) { e.preventDefault(); e.stopPropagation(); void liesGetipptes() } }}
                      onPaste={(e: ReactClipboardEvent) => { const text = e.clipboardData.getData('text/plain'); if (text.trim()) { e.preventDefault(); void lies(text) } }} />
                  </div>
                  <p id="an-liste-msg" className="tw-msg">Je Zeile ein Teil: Zeichnung; Index; Bezeichnung; Werkstoff; Menge. Eingefügtes geht gleich in die Vorschau, angelegt wird erst danach.</p>
                  <button type="button" className="tw-btn" disabled={!getippt.trim()} onClick={() => void liesGetipptes()}>Zeilen zur Vorschau <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button>
                </div>
                <div className="tw-an-einzeln" role="group" aria-label="Einzelne Position" onKeyDown={(e) => { if (e.key === 'Enter' && !e.ctrlKey && e.target instanceof HTMLInputElement) { e.preventDefault(); nimmEinzeln() } }}>
                  {feldEinzeln('zeichnungsnummer', 'Zeichnung (Einfg)', 60, true)}
                  {feldEinzeln('index', 'Index', 20, true)}
                  {feldEinzeln('bezeichnung', 'Bezeichnung', 200)}
                  {feldEinzeln('werkstoff', 'Werkstoff', 200)}
                  <button type="button" className="tw-btn" onClick={nimmEinzeln}>Zur Vorschau <span className="tw-btn-key" aria-hidden="true">Enter</span></button>
                  {ohneZeichnung ? <p id="an-einzeln-fehlt" className="tw-msg tw-msg-error" role="alert">Die Zeichnungsnummer fehlt; ohne sie kommt die Zeile nicht in die Vorschau.</p> : null}
                  <p className="tw-msg">Zuschnitte ohne Zeichnung gehören ins Angebot: <a className="tw-link" href={hrefFor({ page: 'angebot-anlegen' })}>VA21</a></p>
                </div>
                {ablegen ? <Dateiannahme id="an-dateien" stamm={annahmestamm} laeuft={dateilauf} onDateien={nimmDateien} ueberall hinweis="Zeichnungen, STEP, Mails oder CSV auf die Seite ziehen; Zeichnungen werden ausgelesen" /> : null}
              </div>
            </Card>
            {mappe && mitDokumenten ? <Dokumentekarte key={dokumentzaehler} objekt={anfragebezug(mappe.nummer)} titel="Unterlagen der Anfrage" nurLesen /> : null}
          </div>
        ) : null}
      </div>

      {dialog?.art === 'Sammel' && mappe ? (
        <Sammeldialog mappe={mappe} positionen={dialog.positionen} schemata={schemata} onAbbruch={() => setDialog(null)}
          onFertig={(a, anzahl) => { zeige(a, false); setDialog(null); setGewaehlt(new Set()); setMeldung({ tone: 'positive', title: `${anzahl === 1 ? 'Eine Position' : `${anzahl} Positionen`} geändert.`, text: '' }) }} />
      ) : null}
      {dialog?.art === 'Angaben' && mappe ? (
        <Positionsdialog mappe={mappe} position={dialog.position} schemata={schemata} preiseinheiten={vorgaben?.preiseinheiten ?? [1, 10, 100, 1000]} nurLesen={!bearbeitbar} onFertig={(a) => { zeige(a, false); frageNach(mappe, a) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {dialog?.art === 'Nachkalkulation' && mappe ? (
        <Nachkalkulationsdialog mappe={mappe} positionen={dialog.positionen} personen={personen} onAbbruch={() => setDialog(null)}
          onFertig={(a) => { zeige(a, false); setDialog(null); setMeldung({ tone: 'positive', title: 'Nachkalkulation angefragt.', text: 'Der Kalkulator hat eine Aufgabe; ist die neue Fassung frei, bekommen Sie eine.' }) }} />
      ) : null}
      {dialog?.art === 'Rueckfrage' && mappe ? (
        <Grunddialog titel={`Rückfrage zu Position ${dialog.position.position}`} text="Der Vertrieb bekommt sie als Aufgabe." aktion="Rückfrage stellen" feld="Frage" gruende={(vorgaben?.rueckfragegruende ?? []).filter((g) => g.kennung !== 'IndexOffen')}
          onSichern={(grund, text) => positionsaktion(mappe.id, 'Rueckfrage', [dialog.position], { grund, text })} onFertig={(a) => { zeige(a, false); setDialog(null) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {dialog?.art === 'Antwort' && mappe ? (
        <Textdialog titel={`Antwort zu Position ${dialog.position.position}`} text={dialog.position.rueckfrage?.text} aktion="Antworten" feld="Antwort" hinweis={istFremd(dialog.position, ich) ? `Geht an ${dialog.position.bearbeiter ?? 'die Kalkulation'}` : 'Geht an die Kalkulation'}
          onSichern={(text) => positionsaktion(mappe.id, 'Antwort', [dialog.position], { text })} onFertig={(a) => { zeige(a, false); setDialog(null) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {dialog?.art === 'Index' && mappe ? (
        <Textdialog titel={`Index zu Position ${dialog.position.position}`} text={`${dialog.position.zeichnungsnummer} ${dialog.position.bezeichnung}: Der Index ersetzt „offen“ am Artikel, in der Anfrage und in der Kalkulation.`} aktion="Index eintragen" feld="Index" hinweis="z. B. B oder 02" kurz
          onSichern={(index) => reicheIndexNach(mappe.id, dialog.position, index)} onFertig={(a) => { zeige(a, false); setDialog(null) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {dialog?.art === 'NichtMachbar' && mappe ? (
        <Grunddialog titel={`Position ${dialog.position.position} ist nicht machbar`} text="Sie erscheint in der Staffelübersicht mit diesem Grund; der Vorartikel bleibt." aktion="Nicht machbar" negativ gruende={vorgaben?.ablehnungsgruende ?? []}
          onSichern={(grund, text) => positionsaktion(mappe.id, 'NichtMachbar', [dialog.position], { grund, text })} onFertig={(a) => { zeige(a, false); setDialog(null) }} onAbbruch={() => setDialog(null)} />
      ) : null}
      {(dialog?.art === 'Verloren' || dialog?.art === 'Abgelehnt') && mappe ? (
        <Grunddialog titel={dialog.art === 'Verloren' ? `Anfrage ${mappe.nummer} verloren` : `Anfrage ${mappe.nummer} ablehnen`} text="Kalkulationen und Vorartikel bleiben; kommt eine Zeichnung wieder, wird sie erkannt." aktion={dialog.art === 'Verloren' ? 'Verloren' : 'Ablehnen'} negativ gruende={vorgaben?.abschlussgruende ?? []}
          onSichern={(grund, text) => schliesseAb(mappe, dialog.art as 'Verloren' | 'Abgelehnt', grund, text || null)} onFertig={(a) => { zeige(a, false); setDialog(null); setMeldung({ tone: 'positive', title: `Anfrage ${a.nummer} abgeschlossen.`, text: '' }) }} onAbbruch={() => setDialog(null)} />
      ) : null}
    </div>
  )
}
