import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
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
import { Einfuegebilanz, type Einfuegung } from '../components/anfrage/Einfuegebilanz'
import { Grunddialog, Positionsdialog, Textdialog, Zeichnungsdialog } from '../components/anfrage/Positionsdialoge'
import { Nachkalkulationsdialog } from '../components/anfrage/Nachkalkulationsdialog'
import { Sammeldialog } from '../components/anfrage/Sammeldialog'
import { eindeutigVorhanden, umgestellt } from '../components/anfrage/TeilEntwurf'
import { Rueckfragendialog } from '../components/Rueckfragenkarte'
import type { Positionsbefehl } from '../components/anfrage/TeilGesichert'
import { teilfeld, Teiletabelle, zurLeerenZeile } from '../components/anfrage/Teiletabelle'
import { Zeilendialog } from '../components/anfrage/Zeilendialog'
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
  zeigeEntfernen,
  positionZuDatei,
  reicheIndexNach, reicheZeichnungNach,
  schliesseAb,
  uebernimmZeilen,
  updateAnfrage,
  updatePosition,
  zeileAusDatei,
  standText,
  zeitenText,
  type Anfragemappe,
  type Anfragespalte,
  type Anfragevorgaben,
  type Kopfformular,
  type Position,
  type Positionszeile,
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
import { positionsfragen, RUECKFRAGE_SEHEN, useFragezeichen } from '../lib/objektfragen'
import { formatNumber } from '../lib/format'
import { neueVersion } from '../lib/kalkulationsteil'
import { getArtikelvorlagen, getWerkstoffe } from '../lib/material'
import { aendereZeilen, ersterFehler, geaenderteTeile, gefuellt, istLeer, kopfmengen, lueckentext, merkeTeil, mischeKopf, mitLeerer, positionsangaben, teilfehler, teilzeilen, type Teilaenderungen, type Teilfeld, type Teilzeile } from '../lib/teile'
import { useTeilpruefung } from '../lib/teilpruefung'
import { INDEX_OFFEN, istOhneZeichnung } from '../lib/vorartikel'
import { istMail, istNachricht, kopfAusText, liesText, teileAusText, type Kopflagen, type Textantwort } from '../lib/anfragetext'
import { useNachrichtenlauf, type Nachricht } from '../lib/nachrichtenlauf'
import { sucheKundenteile } from '../lib/auswahlsuche'
import { useZeichnungslauf } from '../lib/zeichnungslauf'
import { belege, istStep, istZeichnungsdatei, reiheEin, zeileZuDatei } from '../lib/zeichnungen'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { useStabil } from '../lib/stabil'
import { fokussiere } from '../lib/tabellentasten'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; liste?: string[]; neuLaden?: boolean }
type Dialogart = { art: 'Zeile'; key: number } | { art: 'Angaben' | 'Rueckfrage' | 'Fragen' | 'Antwort' | 'Index' | 'Zeichnung' | 'NichtMachbar'; position: Position } | { art: 'Verloren' | 'Abgelehnt' } | { art: 'Sammel' | 'Nachkalkulation'; positionen: Position[] }

const ZEILENFELDER = ['zeichnungsnummer', 'index', 'bezeichnung', 'werkstoff', 'gewicht', 'oberflaeche'] as const
const DATEISTAND = { wartet: 'wartet', laedt: 'wird übertragen …', liest: 'wird gelesen …', fertig: '', fehler: '' } as const
const KOPFTEXT: Partial<Record<keyof Kopfformular, string>> = {
  ansprechpartner: 'Ansprechpartner', kundenreferenz: 'Kundenreferenz', eingang: 'Eingang', angebotsfrist: 'Angebot bis', wunschtermin: 'Wunschtermin', vertriebId: 'Vertrieb', kalkulatorId: 'Kalkulation', bemerkung: 'Bemerkung', staffel: 'Mengen für alle Teile', hauptmenge: 'Preis in der Liste bei',
  preiseinheit: 'Preiseinheit', schema: 'Kalkulationsschema', kunde: 'Kunde',
}
/** Aus einer Zeichnung ohne Index und bei widersprüchlichen Angaben wird nur mit einer Entscheidung „Index offen“. */
const indexOffen = (z: Teilzeile): boolean => (z.dateien?.length ?? 0) > 0 || (z.lage?.index?.angebote.length ?? 0) > 0
const KEINE_POSITIONEN: Position[] = []
let naechsteEinfuegung = 1

/**
 * Anfrage anlegen (KA21), bearbeiten (KA22) und anzeigen (KA23): Kopf mit Vorgaben und eine Tabelle der Teile. Getipptes, Eingefügtes (Strg+V, CSV) und aus
 * Dateien Gelesenes steht dort als „nicht gesichert“; Strg+S (auch Strg+Enter) sichert Kopf und Teile zusammen, erst dann entstehen Artikel. Einfg springt in
 * die leere Zeile, F8 öffnet die nächste offene Position, Strg+B weist die gewählten Positionen zu, F3 führt zur Liste.
 */
export function AnfragePage({ nummer, nurAnzeigen = false, onOpen }: { nummer: number | null; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const ich = useIch()?.benutzer.id
  const pflegen = darf('kalkulation.anfrage.aendern') && !nurAnzeigen
  const kalkulieren = darf('kalkulation.kalkulation.aendern') && darf('kalkulation.kalkulation.anlegen') && !nurAnzeigen
  const ablegen = darf('dms.dokument.ablegen') && pflegen
  const mitDokumenten = darf('dms.dokument.sehen')
  const { form, stand: kopfstand, setForm, laden, vorbelegen, gesichert, geaendert } = useFormular<Kopfformular>(leererKopf)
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
  /** Noch nicht gesicherte Teile, am Ende immer eine leere Zeile. */
  const [zeilen, setZeilen] = useState<readonly Teilzeile[]>(() => mitLeerer([]))
  /** Einfügevorgänge dieser Sitzung; der letzte lässt sich zurücknehmen und anders lesen. */
  const [einfuegungen, setEinfuegungen] = useState<readonly Einfuegung[]>([])
  /** Geänderte Zellen gesicherter Positionen und was der Server daran abgelehnt hat. */
  const [aenderungen, setAenderungen] = useState<Teilaenderungen>({})
  const [zellfehler, setZellfehler] = useState<Readonly<Record<string, Partial<Record<Teilfeld, string>>>>>({})
  /** Zeilen, in denen Fehlendes angemahnt ist; beim Tippen bleibt die Zeile ruhig. */
  const [gemahnt, setGemahnt] = useState<ReadonlySet<number>>(new Set())
  const [gesendet, setGesendet] = useState<ReadonlySet<number> | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<{ wert: string; text: string; zellen: string[] }[]>([])
  const [dateien, setDateien] = useState<Dateiziel[]>([])
  /** Mails und Anschreiben. */
  const nachrichten = useNachrichtenlauf()
  /** Gelesene Datei zu ihrer Zeile, oder eine neue Zeile aus ihr. Neu gelesene (Kunde inzwischen bekannt) frischen ihre Zeile auf. */
  const lauf = useZeichnungslauf((d, alle) => {
    const positionen = mappe?.positionen ?? []
    // Ein Anschreiben wird als Anfrage gelesen; danach ist es Unterlage.
    if (d.ergebnis?.anschreiben && !zeilen.some((z) => z.dateien?.includes(d.id))) { nachrichten.nimm([d.datei]); return false }
    // Ein Brief hat kein Schriftfeld: Er wird Unterlage der Anfrage, keine Zeile, die das Sichern aufhält. Nennt sein Name ein Teil der Liste, gehört er dorthin.
    if (d.ergebnis?.stand === 'OhneAngaben' && !istStep(d.datei.name) && !zeilen.some((z) => z.dateien?.includes(d.id)) && !zeileZuDatei(d, zeilen, alle) && !positionZuDatei(d.datei.name, positionen)) {
      setDateien((alt) => [...alt, { datei: d.datei, ziel: 'anfrage', erkannt: false, keineZeichnung: true }])
      return false
    }
    setZeilen((stand) => aendereZeilen(stand, (volle) => {
    const hier = volle.find((z) => z.dateien?.includes(d.id)) ?? zeileZuDatei(d, volle, alle)
    const mit = (z: Teilzeile): Teilzeile => belege({
      ...z, dateien: [...new Set([...(z.dateien ?? []), d.id])],
      // Was aus der Liste des Kunden kommt, gilt; die Zeichnung füllt nur die Lücken und zeigt Abweichungen.
      eigene: z.dateien || z.text ? z.eigene ?? [] : ZEILENFELDER.filter((f) => z.werte[f]?.trim()),
    }, alle, positionen)
    const [neu] = hier ? [] : teilzeilen([{}]).map(mit)
    return neu ? reiheEin(volle, neu, alle) : volle.map((z) => (z === hier ? mit(z) : z))
    }))
  })
  const gelesenFuer = useRef('')
  const [dateilauf, setDateilauf] = useState<string | null>(null)
  const [dokumentzaehler, setDokumentzaehler] = useState(0)
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [filter, setFilter] = useState<{ meine: boolean; ohne: boolean }>({ meine: false, ohne: false })
  const [dialog, setDialog] = useState<Dialogart | null>(null)
  const fragen = darf(RUECKFRAGE_SEHEN)
  const [fragenstand, setFragenstand] = useState(0)
  const fragezeichen = useFragezeichen(positionsfragen(0, 0), mappe?.positionen.map((p) => `${mappe.nummer}/${p.position}`), fragenstand)
  const [laeuft, setLaeuft] = useState(false)
  /** Eingefügter Text ist unterwegs. */
  const [liest, setLiest] = useState(false)
  const [herkunft, setHerkunft] = useState<string | null>(null)
  /** Was Mail, Anschreiben oder eingefügter Text zu den Kopffeldern sagen. */
  const [kopflagen, setKopflagen] = useState<Kopflagen>({})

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
  const volle = useMemo(() => gefuellt(zeilen), [zeilen])
  const positionen = mappe?.positionen ?? KEINE_POSITIONEN
  const ersteNr = (positionen.at(-1)?.position ?? 0) + 1
  const pruefung = useTeilpruefung({ anfrage: mappe?.id ?? null, kunde: form.kunde.trim(), partner: form.partner ?? null, zeilen, ersteNr })
  const geaenderte = geaenderteTeile(aenderungen, positionen)
  const teileOffen = volle.length > 0 || geaenderte.length > 0 || lauf.dateien.length > 0 || nachrichten.offen.length > 0
  /** Anschreiben und Mails ohne weitere Frage: Sie gehen mit dem Sichern zur Anfrage. */
  const unterlagen = dateien.filter((d) => d.ziel === 'anfrage')
  const ungesichert = geaendert || teileOffen || dateien.length > 0
  const freigeben = useUngesichert(ungesichert && bearbeitbar, nummer)
  const sucheZeichnung = useCallback((text: string, signal: AbortSignal) => sucheKundenteile(form.kunde.trim(), form.partner ?? null, text, signal), [form.kunde, form.partner])

  /** `gesendet`: Antwort auf das Sichern dieser Eingaben; was seitdem getippt wurde, bleibt. */
  const zeige = useCallback((a: Anfragemappe, kopf: boolean, gesendet?: Kopfformular) => {
    setMappe(a)
    setGewaehlt((alt) => new Set([...alt].filter((id) => a.positionen.some((p) => p.id === id))))
    if (!kopf) return
    if (gesendet) gesichert(gesendet, kopfAus(a))
    else laden(kopfAus(a))
    setKopfVersion(a.version)
    setFehler({})
  }, [laden, gesichert])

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
    if (artikelSehen && pflegen) getWerkstoffe('', ctrl.signal).then((l) => setWerkstoffe(l.filter((w) => !w.gesperrt).map((w) => ({ wert: w.bezeichnung, text: w.bezeichnung, zellen: [w.bezeichnung, w.kurzname ?? '–', w.nummer] }))), () => undefined)
    if (ablegen) getDokumentstamm(ctrl.signal).then(setDokumentstamm, () => undefined)
    return () => ctrl.abort()
    // Nur beim Öffnen: Ein Wechsel der Adresse nach dem Anlegen lädt die Auswahllisten nicht neu.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [artikelSehen, pflegen, ablegen, ich, vorbelegen])
  const verfahrenstexte = useMemo(() => new Map(verfahren.map((v) => [v.wert, v.text])), [verfahren])

  const aendere = useCallback((teil: Partial<Kopfformular>) => {
    setForm((f) => ({ ...f, ...teil }))
    const namen = Object.keys(teil).map((k) => (k === 'staffel' ? 'staffelmengen' : k === 'schema' ? 'kalkulationsschema' : k))
    setFehler((alt) => (namen.some((n) => alt[n]) ? Object.fromEntries(Object.entries(alt).filter(([k]) => !namen.includes(k))) : alt))
  }, [setForm])

  /** So merkt sich das Auslesen den Kunden: Nummer, sonst Name. */
  const kundenschluessel = form.partner ?? form.kunde.trim()
  /** Kunde steht: Mengen seiner letzten Anfrage vorbelegen, solange noch keine eingetragen sind; schon gelesene Zeichnungen mit seinen gelernten Lagen ansehen. */
  const holeKundenvorgaben = (f: Pick<Kopfformular, 'kunde' | 'partner' | 'staffel' | 'hauptmenge'> = form) => {
    const kunde = f.kunde.trim()
    const schluessel = f.partner ?? kunde
    if (schluessel && schluessel !== gelesenFuer.current) {
      gelesenFuer.current = schluessel
      for (const d of lauf.dateien) if (d.stand === 'fertig') void lauf.liesNeu(d, schluessel)
    }
    if (nummer !== null || !kunde || f.staffel.trim() || f.hauptmenge.trim()) return
    getAnfragevorgaben(kunde).then((v) => {
      if (v.aus === null) return
      setForm((f) => (f.kunde.trim() !== kunde || f.staffel.trim() || f.hauptmenge.trim() ? f : { ...f, staffel: v.vorgabe.staffelmengen.join(' '), hauptmenge: String(v.vorgabe.hauptmenge), preiseinheit: f.preiseinheit === leererKopf().preiseinheit ? v.vorgabe.preiseinheit : f.preiseinheit }))
      setHerkunft(`Mengen wie in Anfrage ${v.aus}`)
    }, () => undefined)
  }

  /**
   * Gelesenes aus einer Nachricht: leere Kopffelder füllen, Teile in die Tabelle, Übriges als Hinweis. Antwortet mit dem Schlüssel des Kunden, der danach gilt:
   * Die Anhänge derselben Mail werden gleich mit seinen gelernten Lagen gelesen.
   */
  const uebernimmText = (a: Textantwort, aus: string): string => {
    const { teil, lagen } = kopfAusText(a, form, nummer === null && form.eingang === kopfstand.eingang ? ['eingang'] : [])
    if (positionen.length > 0) { delete teil.kunde; delete teil.partner; delete lagen.kunde }
    const neu = { ...form, ...teil }
    if (Object.keys(teil).length > 0) aendere(teil)
    setKopflagen((alt) => ({ ...alt, ...lagen }))
    if (a.positionen.length > 0) setZeilen((stand) => aendereZeilen(stand, (v) => teileAusText(v, a.positionen, lauf.dateien, positionen)))
    if (teil.kunde) holeKundenvorgaben(neu)
    const ausgelassen = a.anhaenge.filter((x) => x.eingebettet).length
    const hinweise = [...a.hinweise, ...a.anhaenge.flatMap((x) => (x.hindernis && !x.eingebettet ? [`${x.dateiname}: ${x.hindernis}`] : [])), ...(ausgelassen > 0 ? [`${ausgelassen === 1 ? 'Ein Bild' : `${ausgelassen} Bilder`} im Text der Mail nicht übernommen (Logo, Signatur).`] : [])]
    if (a.stand === 'Gelesen') {
      const teile = a.positionen.length === 0 ? 'Keine Teile im Text.' : a.positionen.length === 1 ? 'Ein Teil im Text.' : `${a.positionen.length} Teile im Text.`
      setMeldung({ tone: hinweise.length > 0 ? 'warning' : 'information', title: `Gelesen: ${aus}.`, text: `${teile} Bitte ansehen; gesichert wird erst mit Strg+S.`, liste: hinweise })
    }
    return neu.partner ?? neu.kunde.trim()
  }
  /** Mit dem Stand, der beim Eintreffen der Antwort gilt: Was inzwischen getippt wurde, bleibt. */
  const uebernimmJetzt = useRef(uebernimmText)
  useEffect(() => { uebernimmJetzt.current = uebernimmText })
  /** Eingefügte Nachricht; steht darin nichts oder ist das Lesen ausgeschaltet, bleibt der Weg als Liste. */
  const liesNachricht = async (text: string) => {
    setLiest(true)
    try {
      const a = await liesText(text)
      if (a.stand === 'Gelesen') uebernimmJetzt.current(a, 'Eingefügter Text')
      else if (/[\t;]/.test(text)) await lies(text)
      else setMeldung({ tone: 'warning', title: 'Nichts übernommen.', text: a.meldung ?? 'In dem Text stehen keine Angaben zu einer Anfrage.' })
    } catch (e) {
      gescheitert('Text nicht gelesen.', e)
    } finally {
      setLiest(false)
    }
  }

  // ---------- Sichern ----------

  const gescheitert = (titel: string, e: unknown) => {
    const konflikt = e instanceof ApiError && e.status === 409
    if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
    setMeldung({ tone: 'negative', title: titel, text: fehlertext(e), neuLaden: konflikt && nummer !== null })
  }
  const melde = (r: Uebernahme, neu: boolean, geaenderteAnzahl = 0) => {
    const teile = [
      geaenderteAnzahl > 0 ? `${geaenderteAnzahl === 1 ? 'Eine Position' : `${geaenderteAnzahl} Positionen`} geändert.` : null,
      r.angelegt === 1 ? 'Eine Position angelegt.' : r.angelegt > 0 ? `${r.angelegt} Positionen angelegt.` : null,
      r.nachgereicht > 0 ? `${r.nachgereicht === 1 ? 'Ein Index' : `${r.nachgereicht} Indizes`} nachgereicht.` : null,
      r.uebersprungen > 0 ? `${r.uebersprungen} übersprungen, sie ${r.uebersprungen === 1 ? 'stand' : 'standen'} schon da.` : null,
      r.abgelegt > 0 ? `${r.abgelegt === 1 ? 'Eine Datei hängt' : `${r.abgelegt} Dateien hängen`} am Artikel.` : null,
    ].filter(Boolean).join(' ')
    setMeldung({ tone: r.nichtAbgelegt.length > 0 ? 'warning' : r.hinweise.length > 0 ? 'information' : 'positive', title: neu ? `Anfrage ${r.anfrage.nummer} angelegt.` : 'Anfrage gesichert.', text: teile, liste: [...r.nichtAbgelegt.map((d) => d.text), ...r.hinweise.map((h) => `Pos. ${h.position}: ${h.text}`)] })
  }

  /** Hat das Sichern kalkulierte Positionen betroffen, fragt die Seite einmal nach; reine Texte lösen nichts aus. */
  const frageNach = (vorher: Anfragemappe, neu: Anfragemappe) => {
    const betroffen = neuNachzukalkulieren(vorher, neu)
    setDialog(betroffen.length > 0 ? { art: 'Nachkalkulation', positionen: betroffen } : null)
  }

  const lesend = lauf.dateien.filter((d) => d.stand !== 'fertig' && d.stand !== 'fehler').length + nachrichten.offen.length
  /** Nichts gesichert: Meldung und Fokus auf das Feld, an dem es liegt. */
  const haltAn = (text: string, feld: () => HTMLElement | null) => {
    setMeldung({ tone: 'warning', title: 'Noch nicht gesichert.', text })
    requestAnimationFrame(() => fokussiere(feld()))
  }
  /** Was am Sichern hindert, bevor etwas gesendet wird; true = es kann losgehen. Eine halbe Zeile hält alles an: ganz oder gar nicht. */
  const vollstaendig = async (): Promise<boolean> => {
    const lokal = geaenderte.map((p) => [p, teilfehler(p, aenderungen[p.id] ?? {})] as const).filter(([, f]) => Object.keys(f).length > 0)
    setZellfehler(Object.fromEntries(lokal.map(([p, f]) => [p.id, f])))
    if (lokal[0]) {
      const [p, f] = lokal[0]
      haltAn(`Position ${p.position}: ${Object.values(f).join(' ')}`, () => document.getElementById(`an-p${p.id}-${Object.keys(f)[0] ?? ''}`))
      return false
    }
    if (lesend > 0) { haltAn(`${lesend === 1 ? 'Eine Datei wird' : `${lesend} Dateien werden`} noch gelesen.`, () => null); return false }
    if (liest) { haltAn('Der eingefügte Text wird noch gelesen.', () => null); return false }
    if (volle.length === 0) return true
    const p = pruefung.aktuell ?? await pruefung.pruefeJetzt(volle)
    const i = volle.findIndex((z, n) => p.zeilen[n]?.befund === 'Fehler' || (indexOffen(z) && !z.werte.index?.trim()))
    const zeile = volle[i]
    if (!zeile) return true
    const nr = ersteNr + zeilen.indexOf(zeile)
    // Aus einer Zeichnung ohne Index wird nur mit einer Entscheidung „Index offen“, nie nebenbei.
    const luecke = ersterFehler(p.zeilen[i]) ?? { feld: 'index' as const, text: zeile.lage?.index?.angebote.some((a) => a.wert !== INDEX_OFFEN)
      ? 'Der Index ist nicht eindeutig. Mit F4 einen der gelesenen Werte übernehmen oder eintragen.'
      : 'Auf der Zeichnung steht kein Index. Eintragen oder mit F4 „offen“ bestätigen; dann entsteht eine Rückfrage.' }
    setGemahnt(new Set(volle.map((z) => z.key)))
    haltAn(lueckentext(nr, luecke.text, !zeile.werte[luecke.feld]?.trim()), () => teilfeld(zeile.key, luecke.feld) ?? teilfeld(zeile.key, 'zeichnungsnummer'))
    return false
  }
  /** Geänderte Zellen einzeln sichern, jede mit ihrer Zeilenversion; was gesichert ist, gilt nicht mehr als geändert. */
  const sichereZellen = async (start: Anfragemappe): Promise<Anfragemappe> => {
    let stand = start
    for (const { id, position } of geaenderte) {
      const [p, a] = [stand.positionen.find((x) => x.id === id), aenderungen[id]]
      if (!p || !a) continue
      try {
        const { index, ...rest } = a
        if (Object.keys(rest).length > 0 || (index && !p.indexOffen)) stand = await updatePosition(stand.id, p, positionsangaben(p, a))
        const danach = stand.positionen.find((x) => x.id === id)
        if (index?.neu.trim() && danach?.indexOffen) stand = await reicheIndexNach(stand.id, danach, index.neu.trim())
      } catch (e) {
        if (e instanceof ApiError && Object.keys(e.fields).length > 0) {
          const { staffelmengen, eigen, ...felder } = e.fields
          const mengen = staffelmengen ?? eigen ?? Object.entries(e.fields).find(([k]) => /mengen|menge$/i.test(k))?.[1]
          setZellfehler({ [id]: { ...felder, ...(mengen ? { menge: mengen } : {}) } })
        }
        zeige(stand, false)
        throw e instanceof ApiError ? new ApiError(e.status, `Position ${position}: ${fehlertext(e)}`, e.fields) : e
      }
      zeige(stand, false)
      setAenderungen(({ [id]: _, ...uebrige }) => uebrige)
    }
    return stand
  }

  /** Alles auf einmal: Kopf, geänderte Zellen, neue Teile. Eine neue Anfrage entsteht mit ihren Positionen oder gar nicht. */
  const sichern = async () => {
    if (laeuft || !bearbeitbar) return
    if (mappe && !geaendert && !teileOffen && unterlagen.length === 0) return
    const { kopf, fehler: offeneFelder } = kopfEingabe(form)
    if (!kopf) {
      mitFehlerfokus(() => setFehler(offeneFelder))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(offeneFelder).join(' ') })
      return
    }
    const gehen = volle
    const werte: Positionszeile[] = gehen.map((z) => z.werte)
    const mitgegeben: Zeilendatei[] = gehen.flatMap((z, i) => (z.dateien ?? []).map((id) => ({ eingang: id, zeile: i, dateiname: lauf.dateien.find((d) => d.id === id)?.datei.name ?? '' })))
    /** Nur was mitging: Eine Zeile oder Zeichnung, die währenddessen dazukam, bleibt stehen. */
    const leere = () => {
      setZeilen((alle) => mitLeerer(alle.filter((z) => !gehen.some((x) => x.key === z.key))))
      setEinfuegungen([])
      setGemahnt(new Set())
    }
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
    setGesendet(new Set(gehen.map((z) => z.key)))
    const inTabelle = document.activeElement?.closest('.tw-an-teile') != null
    try {
      if (!(await vollstaendig())) return
      if (!mappe) {
        const r = await createAnfrage(kopf, werte, mitgegeben)
        zeige(r.anfrage, true, form)
        leere()
        const rest = raeume(r)
        melde(r, true)
        // Kopf und Positionen sind gesichert; was noch zuzuordnen ist, bleibt auf derselben Seite stehen.
        freigeben()
        onOpen({ page: 'anfrage', nummer: r.anfrage.nummer }, true)
        if (inTabelle) requestAnimationFrame(() => { zurLeerenZeile() })
        // Anschreiben und Mails waren schon zugeordnet; ihnen fehlte nur die Anfrage.
        const allgemein = rest.filter((d) => d.ziel === 'anfrage')
        if (allgemein.length > 0) await legeAb(r.anfrage, allgemein, true)
        return
      }
      let stand = mappe
      if (geaendert) {
        stand = await updateAnfrage({ id: mappe.id, version: kopfVersion }, kopf)
        zeige(stand, true, form)
      }
      stand = await sichereZellen(stand)
      if (gehen.length > 0) {
        const r = await uebernimmZeilen(mappe.id, werte, mitgegeben)
        stand = r.anfrage
        zeige(stand, false)
        leere()
        raeume(r)
        setDokumentzaehler((n) => n + 1)
        melde(r, false, geaenderte.length)
      } else setMeldung({ tone: 'positive', title: 'Anfrage gesichert.', text: geaenderte.length > 0 ? `${geaenderte.length === 1 ? 'Eine Position' : `${geaenderte.length} Positionen`} geändert.` : '' })
      setZellfehler({})
      if (unterlagen.length > 0) await legeAb(stand, unterlagen, true)
      frageNach(mappe, stand)
      if (inTabelle && gehen.length > 0) requestAnimationFrame(() => { zurLeerenZeile() })
    } catch (e) {
      gescheitert('Nicht gesichert.', e)
    } finally {
      setLaeuft(false)
      setGesendet(null)
    }
  }

  // ---------- Teile ----------

  const aendereTeil = useCallback((p: Position, feld: Teilfeld, wert: string) => {
    setAenderungen((alle) => merkeTeil(alle, p, feld, wert))
    setZellfehler((alle) => (alle[p.id]?.[feld] ? { ...alle, [p.id]: { ...alle[p.id], [feld]: undefined } } : alle))
  }, [])
  /** Hat jemand an den eingefügten Zeilen schon gearbeitet? Dann fragt nach, was sie ersetzt oder entfernt. */
  const bearbeitet = (e: Einfuegung) => zeilen.some((z) => z.schub === e.id && (z.dateien?.length || !e.tabelle.zeilen.includes(z.werte)))
  /** Text aus der Zwischenablage oder einer Datei als Zeilen anhängen; `statt`: denselben Vorgang mit anderer Spaltenzuordnung noch einmal lesen. */
  const lies = async (text: string, statt?: { einfuegung: Einfuegung; felder: Anfragespalte[]; mitKopf: boolean }) => {
    if (!text.trim()) return
    if (statt && bearbeitet(statt.einfuegung) && !(await bestaetige({ titel: 'Zeilen neu lesen?', text: 'Änderungen an den eingefügten Zeilen gehen dabei verloren.', aktion: 'Neu lesen' }))) return
    try {
      const tabelle = await liesTabelle(text, statt?.felder, statt?.mitKopf)
      if (tabelle.zeilen.length === 0) { setMeldung({ tone: 'warning', title: 'Keine Zeilen erkannt.', text: 'Der Text enthält keine Teileliste.' }); return }
      const id = naechsteEinfuegung++
      const neu = teilzeilen(tabelle.zeilen, id)
      const vorher = statt?.einfuegung.id
      setZeilen((alle) => aendereZeilen(alle, (v) => {
        const i = v.findIndex((z) => z.schub === vorher)
        return vorher === undefined || i < 0 ? [...v, ...neu] : [...v.slice(0, i), ...neu, ...v.slice(i).filter((z) => z.schub !== vorher)]
      }))
      setEinfuegungen((alle) => [...alle.filter((e) => e.id !== vorher), { id, text, tabelle }])
      setMeldung(null)
      if (!statt) requestAnimationFrame(() => document.getElementById('card-an-teile')?.scrollIntoView?.({ block: 'nearest' }))
    } catch (e) {
      gescheitert('Liste nicht gelesen.', e)
    }
  }
  /** Alles nicht Gesicherte in der Tabelle; der Kopf bleibt. */
  const verwerfe = async () => {
    const was = [volle.length > 0 ? `${volle.length} ${volle.length === 1 ? 'neue Zeile' : 'neue Zeilen'}` : null, geaenderte.length > 0 ? `Änderungen an ${geaenderte.length === 1 ? 'einer Position' : `${geaenderte.length} Positionen`}` : null].filter(Boolean).join(' und ')
    if (was && !(await bestaetige({ titel: 'Nicht Gesichertes verwerfen?', text: `${was}. Was gesichert ist, bleibt.`, aktion: 'Verwerfen' }))) return
    setZeilen(mitLeerer([]))
    setEinfuegungen([])
    setAenderungen({})
    setZellfehler({})
    setGemahnt(new Set())
    lauf.entferne(lauf.dateien.map((d) => d.id))
    nachrichten.entferne(nachrichten.offen.map((n) => n.id))
    zurLeerenZeile()
  }
  const nimmZurueck = async (e: Einfuegung) => {
    if (bearbeitet(e) && !(await bestaetige({ titel: 'Einfügen zurücknehmen?', text: 'Die eingefügten Zeilen wurden schon bearbeitet; die Änderungen gehen verloren.', aktion: 'Zurücknehmen' }))) return
    setZeilen((alle) => aendereZeilen(alle, (v) => v.filter((z) => z.schub !== e.id)))
    setEinfuegungen((alle) => alle.filter((x) => x.id !== e.id))
    zurLeerenZeile()
  }
  /** Nach einem Konflikt: der neue Stand, die eigenen Eingaben bleiben. Was jemand anders zugleich geändert hat, nennt die Meldung. */
  const ladeNeu = async () => {
    if (nummer === null) return
    try {
      const a = await getAnfrage(nummer)
      const misch = mischeKopf(form, kopfstand, kopfAus(a))
      const entfernt = Object.entries(aenderungen).filter(([id]) => !a.positionen.some((p) => p.id === id))
      zeige(a, true)
      setForm(misch.form)
      setAenderungen(Object.fromEntries(Object.entries(aenderungen).filter(([id]) => a.positionen.some((p) => p.id === id))))
      const text = [
        misch.ueberholt.length > 0 ? `Auch von anderen geändert: ${misch.ueberholt.map((k) => KOPFTEXT[k] ?? k).join(', ')}. Ihre Eingabe steht noch da; Sichern überschreibt die andere.` : null,
        ...entfernt.map(([id, z]) => `Position ${positionen.find((p) => p.id === id)?.position ?? ''} wurde entfernt. Nicht gesichert: ${Object.values(z).map((w) => w.neu).filter(Boolean).join(', ')}.`),
      ].filter(Boolean).join(' ')
      if (text) setMeldung({ tone: 'warning', title: 'Neu geladen.', text })
    } catch (e) { setMeldung({ tone: 'negative', title: 'Anfrage nicht geladen.', text: fehlertext(e) }) }
  }
  /** Mit ihrer Zeile gehen auch ihre Dateien. */
  const raeumeVerwaiste = useEffectEvent(() => {
    const weg = lauf.dateien.filter((d) => d.stand === 'fertig' && !zeilen.some((z) => z.dateien?.includes(d.id))).map((d) => d.id)
    if (weg.length > 0 && !laeuft) lauf.entferne(weg)
  })
  useEffect(() => { raeumeVerwaiste() }, [zeilen])
  /** Datei aus ihrer Zeile nehmen, ganz oder zur Zuordnung von Hand. */
  const dateiWeg = useStabil((id: string, was: 'weglassen' | 'zuordnen') => {
    const datei = lauf.dateien.find((d) => d.id === id)?.datei
    const bleiben = lauf.dateien.filter((d) => d.id !== id)
    setZeilen((alle) => aendereZeilen(alle, (v) => v.flatMap((z) => {
      if (!z.dateien?.includes(id)) return [z]
      const rest = z.dateien.filter((x) => x !== id)
      // Eine Zeile, die nur aus dieser Datei bestand, geht mit; eine aus der Liste bleibt.
      if (rest.length === 0 && z.text) return [belege({ ...z, dateien: undefined }, bleiben, mappe?.positionen ?? [])]
      if (rest.length === 0) return z.eigene?.length ? [{ key: z.key, schub: z.schub, werte: z.werte }] : []
      return [belege({ ...z, dateien: rest }, bleiben, mappe?.positionen ?? [])]
    })))
    lauf.entferne([id])
    if (was === 'zuordnen' && datei) setDateien((alt) => [...alt, { datei, ziel: '', erkannt: false }])
  })
  const ergaenze = (neu: Positionszeile[]) => setZeilen((alle) => aendereZeilen(alle, (v) => [...v, ...teilzeilen(neu)]))
  const alleVerwenden = () => setZeilen((alle) => alle.map((z) => { const a = eindeutigVorhanden(pruefung.je.get(z.key)); return a ? umgestellt(z, a) : z }))

  const onEinfuegen = useEffectEvent((e: ClipboardEvent) => {
    if (!bearbeitbar || e.defaultPrevented || document.querySelector('dialog[open]')) return
    const ziel = e.target
    const text = e.clipboardData?.getData('text/plain') ?? ''
    // In einem Feld bleibt Einfügen, was es ist; nur mehrere Zeilen oder Spalten sind eine Liste.
    if (!text.trim() || (ziel instanceof HTMLElement && ziel.matches('input, textarea') && !/[\t\n]/.test(text.trim()))) return
    e.preventDefault()
    void (istNachricht(text) ? liesNachricht(text) : lies(text))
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
  const nimmDateien = (liste: File[], { kunde = kundenschluessel, ausMail = false }: { kunde?: string; ausMail?: boolean } = {}) => {
    const tabelle = liste.find((d) => istTabellendatei(d.name))
    if (tabelle) void tabelle.arrayBuffer().then((b) => lies(dekodiere(b)))
    const rest = liste.filter((d) => !istTabellendatei(d.name))
    const abgelehnt = rest.map((d) => vorpruefung(d, dokumentstamm)).filter((t) => t !== null)
    if (abgelehnt.length) setMeldung({ tone: 'warning', title: 'Nicht angenommen.', text: abgelehnt.join(' ') })
    const angenommen = rest.filter((d) => vorpruefung(d, dokumentstamm) === null)
    // Zeichnungen und Modelle gehen durch das Auslesen; Mails und alles Übrige ordnet der Mensch zu.
    const zeichnungen = angenommen.filter((d) => istZeichnungsdatei(d.name) && !lauf.dateien.some(({ datei: a }) => a.name === d.name && a.size === d.size && a.lastModified === d.lastModified))
    if (zeichnungen.length) {
      // Die Meldung zur Mail bleibt stehen, während ihre Anhänge gelesen werden.
      if (!ausMail) setMeldung((alt) => (abgelehnt.length ? alt : null))
      gelesenFuer.current = kunde
      lauf.nimm(zeichnungen, kunde || null)
      requestAnimationFrame(() => document.getElementById('card-an-teile')?.scrollIntoView?.({ block: 'nearest' }))
    }
    const mails = ausMail ? [] : angenommen.filter((d) => istMail(d.name))
    if (mails.length) { setMeldung((alt) => (abgelehnt.length ? alt : null)); nachrichten.nimm(mails) }
    const gut = angenommen.filter((d) => !istZeichnungsdatei(d.name) && !mails.includes(d))
    if (gut.length) setDateien((alt) => [...alt.filter((a) => !gut.some((g) => g.name.toLowerCase() === a.datei.name.toLowerCase())), ...ziele(gut, mappe?.positionen ?? [])])
  }
  const nimmNachricht = (n: Nachricht) => {
    const gelesen = n.antwort?.stand === 'Gelesen'
    // Die Nachricht selbst bleibt als Unterlage, auch wenn nichts darin zu lesen war.
    setDateien((alt) => [...alt.filter((a) => a.datei.name.toLowerCase() !== n.datei.name.toLowerCase()), { datei: n.datei, ziel: 'anfrage', erkannt: false, keineZeichnung: !gelesen && !istMail(n.datei.name) }])
    const kunde = n.antwort ? uebernimmText(n.antwort, istMail(n.datei.name) ? 'Mail' : n.datei.name) : undefined
    // Mails und Tabellen im Anhang: Eine angehängte Mail wird nicht weiter geöffnet, sie ist meist die Vorgeschichte.
    if (n.anhaenge.length > 0) nimmDateien(n.anhaenge, { kunde, ausMail: true })
    if (!gelesen && n.meldung && n.antwort?.stand !== 'NichtVerfuegbar') setMeldung({ tone: n.antwort?.stand === 'OhneAngaben' ? 'information' : 'warning', title: `${n.datei.name}:`, text: `${n.meldung} Die Datei wird mit dem Sichern als Unterlage abgelegt.` })
  }
  useEffect(() => { nachrichten.beiGelesen(nimmNachricht) })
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
      setMeldung({ tone: 'information', title: 'Zeilen aus den Dateinamen vorgeschlagen.', text: 'Nummer und Index prüfen, Bezeichnung ergänzen und sichern; danach sind die Dateien der neuen Position zugeordnet.' })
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
  const befehl = async (b: Positionsbefehl, p: Position) => {
    if (!mappe) return
    // Der Dialog zeigt den gesicherten Stand und schreibt ihn zurück; eine offene Zelle ginge dabei unter.
    if (aenderungen[p.id] && b !== 'Kalkulieren') { haltAn(`Position ${p.position} hat geänderte Zellen. Erst mit Strg+S sichern.`, () => document.getElementById(`an-p${p.id}-${Object.keys(aenderungen[p.id] ?? {})[0] ?? ''}`)); return }
    switch (b) {
      case 'Kalkulieren': oeffnePosition(p); return
      case 'Angaben': case 'Rueckfrage': case 'Fragen': case 'Antwort': case 'Index': case 'Zeichnung': case 'NichtMachbar': setDialog({ art: b, position: p }); return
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
        void entferne(p)
        return
      default: void fuehreAus(() => positionsaktion(mappe.id, b, [p]))
    }
  }
  const entferne = async (p: Position) => {
    if (!mappe) return
    // Ohne Auskunft bleibt die Frage möglich: Was am Stamm geschieht, prüft der Server beim Entfernen selbst.
    const folge = await zeigeEntfernen(mappe.id, [p]).then((l) => l[0]?.text, () => undefined) ?? 'Der Vorartikel wird mit entfernt, wenn nichts daran hängt.'
    if (await bestaetige({ titel: `Position ${p.position} entfernen?`, text: `${istOhneZeichnung(p.index) ? p.bezeichnung : `${p.zeichnungsnummer} ${p.bezeichnung}`}. ${folge}`, aktion: 'Entfernen' })) {
      await fuehreAus(() => positionsaktion(mappe.id, 'Entfernen', [p]), `Position ${p.position} entfernt.`)
      setDokumentzaehler((n) => n + 1)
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
  /** Strg+B: Feld „Zuweisen an“; ohne Auswahl zuerst die Position, in deren Zeile der Fokus steht, sonst zu den Kästchen. */
  const weiseZu = () => {
    const zeile = document.activeElement?.closest<HTMLElement>('tr[data-position]')?.dataset.position
    const hier = positionen.find((p) => String(p.position) === zeile)
    if (gewaehlt.size === 0 && !hier) { document.querySelector<HTMLElement>('.tw-an-teile tbody input[type="checkbox"]')?.focus(); return }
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
      void sichern()
    } else if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && bearbeitbar && volle.length > 0) {
      e.preventDefault()
      void sichern()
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
      zurLeerenZeile()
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
  const { je, aktuell } = pruefung
  const letzte = einfuegungen.at(-1)
  const schubzeilen = letzte ? volle.filter((z) => z.schub === letzte.id) : []
  const vorhandene = aktuell ? volle.filter((z) => eindeutigVorhanden(je.get(z.key)) !== null).length : 0
  /** Aus einer Zeichnung ohne Index wird nur mit einer Entscheidung „Index offen“, nie nebenbei. */
  const indexluecken = lesend > 0 ? [] : volle.filter((z) => indexOffen(z) && !z.werte.index?.trim())
  const uneindeutig = indexluecken.filter((z) => z.lage?.index?.angebote.some((a) => a.wert !== INDEX_OFFEN)).length
  const ohneIndex = indexluecken.length - uneindeutig
  const unterwegs = lauf.dateien.filter((d) => d.stand !== 'fertig')
  const standtext = aktuell ? standText(aktuell.zeilen, volle) : volle.length > 0 ? 'Wird geprüft …' : null
  const dialogzeile = dialog?.art === 'Zeile' ? zeilen.find((z) => z.key === dialog.key) : undefined
  const offenerFilter = filter.meine || filter.ohne
  const weitere = useStabil((key: number) => setDialog({ art: 'Zeile', key }))
  const [stabilBefehl, stabilOeffne] = [useStabil((b: Positionsbefehl, p: Position) => { void befehl(b, p) }), useStabil(oeffnePosition)]

  return (
    <div className="tw-objpage">
      <header className="tw-objhead tw-objhead-fest">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{mappe ? `Anfrage ${mappe.nummer} · ${mappe.kunde}` : nummer === null ? 'Anfrage anlegen' : `Anfrage ${nummer}`}</h1>
            {mappe ? <StatusBadge tone={ANFRAGETON[mappe.status]}>{ANFRAGESTATUS[mappe.status]}</StatusBadge> : null}
            {(geaendert || teileOffen) && bearbeitbar ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
          </div>
          {mappe ? (
            <p className="tw-objhead-sub">
              {[mappe.kundenreferenz ? `Kundenreferenz ${mappe.kundenreferenz}` : null, `Eingang ${formatDate(mappe.eingang)}`].filter(Boolean).join(' · ')}
              {frist ? <> · <span className={frist.dringend ? 'tw-an-warnung' : undefined}>{`Angebot bis ${frist.text}`}</span></> : null}
              {mappe.vertrieb ? ` · Vertrieb: ${mappe.vertrieb}` : ''}{mappe.kalkulator ? ` · Kalkulation: ${mappe.kalkulator}` : ''}
            </p>
          ) : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {naechste ? <button type="button" className={`tw-btn${ungesichert ? '' : ' tw-btn-emphasized'}`} onClick={() => oeffnePosition(naechste)}>Kalkulieren ab nächster offener <span className="tw-btn-key" aria-hidden="true">F8</span></button> : null}
            {bearbeitbar ? <button type="button" id="an-sichern" className={`tw-btn${naechste && !ungesichert ? '' : ' tw-btn-emphasized'}`} disabled={laeuft || (mappe !== null && !geaendert && !teileOffen && unterlagen.length === 0)} onClick={() => void sichern()}>Anfrage sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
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
            <Figure label="Wert laut Liste" value={f.fertig > 0 ? formatNumber(mappe.wertHauptmenge) : '–'} unit={f.fertig > 0 ? '€' : undefined} emphasized />
          </div>
        ) : null}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setDialog(null); setZellfehler({}); void ladeNeu() }}>Neu laden</button> : undefined}>
              {meldung.text}
              {meldung.liste?.length ? <ul className="tw-an-hinweise">{meldung.liste.slice(0, 8).map((h) => <li key={h}>{h}</li>)}{meldung.liste.length > 8 ? <li>{`und ${meldung.liste.length - 8} weitere`}</li> : null}</ul> : null}
            </MessageStrip>
          </div>
        ) : null}
      </header>

      <div className="tw-objbody tw-objbody-full">
        <div className="tw-col-main">
          {mappe?.kundenhinweis ? <MessageStrip tone="warning" title="Kunde prüfen.">{mappe.kundenhinweis}</MessageStrip> : null}
          {mappe && !offen ? (
            <MessageStrip tone="information" title={`${ANFRAGESTATUS[mappe.status]}${mappe.abgeschlossenAm ? ` am ${formatTag(mappe.abgeschlossenAm)}` : ''}.`}>
              {[mappe.abschlussgrund ? vorgaben?.abschlussgruende.find((g) => g.kennung === mappe.abschlussgrund)?.text ?? mappe.abschlussgrund : null, mappe.abschlusstext].filter(Boolean).join(': ') || 'Positionen, Kalkulationen und Vorartikel bleiben, wie sie sind.'}
            </MessageStrip>
          ) : null}
          {bearbeitbar && ablegen ? <Dateiannahme id="an-dateien" className={teileOffen || positionen.length > 0 ? 'tw-an-ablage tw-an-ablage-klein' : 'tw-an-ablage'} stamm={annahmestamm} laeuft={dateilauf} onDateien={nimmDateien} ueberall hinweis="Mail, PDF, STEP oder Tabelle hier hineinziehen oder einfügen (Strg+V)" /> : null}
          {dateien.length > 0 && bearbeitbar ? <Dateizuordnung dateien={dateien} positionen={positionen} laeuft={dateilauf} vorAnlegen={mappe === null} setDateien={setDateien} onAblegen={() => void legeAb(mappe, dateien)} onVerwerfen={() => setDateien([])} /> : null}
          <Kopfkarte form={form} aendern={aendere} onKunde={() => holeKundenvorgaben()} fehler={fehler} lagen={kopflagen} mitAnsprechpartner={darf('partner.ansprechpartner.sehen')} personen={personen} preiseinheiten={vorgaben?.preiseinheiten ?? [1, 10, 100, 1000]} schemata={schemata} kundeFest={positionen.length > 0} nurLesen={!bearbeitbar} hinweis={herkunft} zugeklappt={positionen.length > 0} anfrage={mappe?.id ?? null} />
          <Card title="Teile" id="card-an-teile" actions={mappe && positionen.length > 0 ? (
            <span className="tw-an-kopfzeile">
              <Fortschrittsbalken fortschritt={mappe.fortschritt} />
              <span className="tw-caption">{fortschrittText(mappe.fortschritt)}</span>
              <label className="tw-check"><input type="checkbox" checked={filter.meine} onChange={(e) => setFilter({ meine: e.target.checked, ohne: false })} />{`nur meine (${meine.length})`}</label>
              <label className="tw-check"><input type="checkbox" checked={filter.ohne} onChange={(e) => setFilter({ meine: false, ohne: e.target.checked })} />{`ohne Bearbeiter (${ohne.length})`}</label>
            </span>
          ) : undefined}>
            {mappe && auswahl.length > 0 && (bearbeitbar || (kalkulieren && offen)) ? (
              <div className="tw-an-auswahl tw-form-row" role="group" aria-label="Ausgewählte Positionen">
                <span>{auswahl.length === 1 ? '1 Position gewählt' : `${auswahl.length} Positionen gewählt`}</span>
                {kalkulieren ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void fuehreAus(() => positionsaktion(mappe.id, 'Uebernehmen', auswahl), `${auswahl.length === 1 ? 'Position' : `${auswahl.length} Positionen`} übernommen.`)}>Nehme ich</button> : null}
                {bearbeitbar ? (
                  <div className="tw-control tw-control-select">
                    <Auswahlliste id="an-zuweisen" wirktSofort aria-label="Bearbeiter zuweisen" filter value="" placeholder="Zuweisen an … Strg+B" eintraege={[...personen.filter((p) => p.kalkulation).map((p) => ({ wert: p.id, text: p.name })), { wert: 'niemand', text: 'Niemand (Zuweisung aufheben)' }]}
                      onChange={(e) => { const wert = e.target.value; if (wert) void fuehreAus(() => positionsaktion(mappe.id, 'Zuweisen', auswahl, { person: wert === 'niemand' ? null : wert })) }} />
                  </div>
                ) : null}
                {kalkulieren ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog({ art: 'Sammel', positionen: auswahl })}>Mengen, Schema, Preisstand ändern …</button> : null}
              </div>
            ) : null}
            {bearbeitbar && (letzte || unterwegs.length > 0 || nachrichten.offen.length > 0 || vorhandene > 0 || indexluecken.length > 0 || pruefung.fehler) ? (
              <div className="tw-an-hinweisblock">
                {pruefung.fehler ? <MessageStrip tone="negative" title="Nicht geprüft.">{pruefung.fehler}</MessageStrip> : null}
                {letzte && schubzeilen.length > 0 ? (
                  <Einfuegebilanz einfuegung={letzte} zeilen={schubzeilen.length} pruefung={schubzeilen.map((z) => (aktuell ? je.get(z.key) : undefined))} laeuft={laeuft} onZuordnung={(felder, mitKopf) => void lies(letzte.text, { einfuegung: letzte, felder, mitKopf })}
                    onFehlerhafte={() => setZeilen((alle) => aendereZeilen(alle, (v) => v.filter((z) => z.schub !== letzte.id || je.get(z.key)?.befund !== 'Fehler')))} onZurueck={() => void nimmZurueck(letzte)} />
                ) : null}
                {uneindeutig > 0 ? <MessageStrip tone="warning" title={uneindeutig === 1 ? 'Bei einem Teil ist der Index nicht eindeutig.' : `Bei ${uneindeutig} Teilen ist der Index nicht eindeutig.`}>Mit F4 einen der gelesenen Werte übernehmen oder den Index eintragen.</MessageStrip> : null}
                {ohneIndex > 0 ? <MessageStrip tone="warning" title={ohneIndex === 1 ? 'Ein Teil hat keinen Index.' : `${ohneIndex} Teile haben keinen Index.`}>Index eintragen oder mit F4 „offen“ bestätigen; dann entsteht eine Rückfrage an den Kunden.</MessageStrip> : null}
                {vorhandene > 0 ? (
                  <MessageStrip tone="warning" title={vorhandene === 1 ? 'Ein Teil gibt es vermutlich schon.' : `${vorhandene} Teile gibt es vermutlich schon.`}
                    actions={<button type="button" className="tw-btn" onClick={() => { alleVerwenden(); document.getElementById('an-sichern')?.focus() }}>{vorhandene === 1 ? 'Vorhandenen Artikel verwenden' : `Alle ${vorhandene} vorhandenen verwenden`}</button>}>
                    Nur die Zeichnungsnummer ist anders geschrieben. Ohne Umstellung entsteht je Zeile ein neuer Artikel.
                  </MessageStrip>
                ) : null}
                {unterwegs.length + nachrichten.offen.length > 0 ? (
                  <ul className="tw-an-dateien" aria-label="Dateien in Arbeit">
                    {nachrichten.offen.map((n) => (
                      <li key={n.id}>
                        <span className="tw-an-dateiname">{n.datei.name}</span>
                        <span className="tw-muted">{DATEISTAND.liest}</span>
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${n.datei.name} weglassen`} onClick={() => nachrichten.entferne([n.id])}>×</button>
                      </li>
                    ))}
                    {unterwegs.map((d) => (
                      <li key={d.id}>
                        <span className="tw-an-dateiname">{d.datei.name}</span>
                        <span className={d.stand === 'fehler' ? 'tw-an-ablehnung' : 'tw-muted'}>{d.stand === 'fehler' ? d.meldung : DATEISTAND[d.stand]}</span>
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${d.datei.name} weglassen`} onClick={() => dateiWeg(d.id, 'weglassen')}>×</button>
                      </li>
                    ))}
                  </ul>
                ) : null}
              </div>
            ) : null}
            {liest && !teileOffen ? <p className="tw-an-leertext tw-muted" role="status">Der Text wird gelesen …</p> : null}
            {bearbeitbar && positionen.length === 0 && !teileOffen && !liest ? <p className="tw-an-leertext tw-muted">Noch kein Teil. Unterlagen oben hineinziehen oder hier die erste Zeile eintippen: Zeichnung, Index, Bezeichnung, Werkstoff, Mengen. Zuschnitte ohne Zeichnung gehören ins Angebot: <a className="tw-link" href={hrefFor({ page: 'angebot-anlegen' })}>VA21</a></p> : null}
            {sichtbar.length > 0 || bearbeitbar ? (
              <Teiletabelle anfrage={mappe?.nummer ?? 0} positionen={sichtbar} verfahrenstexte={verfahrenstexte} ich={ich} kalkulieren={kalkulieren} pflegen={pflegen} gesperrt={!offen || (!pflegen && !kalkulieren)} gewaehlt={gewaehlt} onWahl={setGewaehlt}
                onOeffne={stabilOeffne} onBefehl={stabilBefehl} fragen={fragen} zeichen={fragezeichen} aenderungen={aenderungen} onAendere={aendereTeil} teilfehler={zellfehler} bearbeitbar={bearbeitbar} zeilen={zeilen} setZeilen={setZeilen} ersteNr={ersteNr} pruefung={je} gemahnt={gemahnt} gesendet={gesendet}
                verfahren={verfahren} werkstoffe={werkstoffe} sucheZeichnung={sucheZeichnung} kopfmengen={kopfmengen(form)} zeichnungen={lauf.dateien} onDatei={dateiWeg} onWeitere={weitere} />
            ) : null}
            {mappe && sichtbar.length === 0 && (offenerFilter || !bearbeitbar) ? <p className="tw-an-leertext tw-muted">{filter.meine ? 'Keine Position ist Ihnen zugewiesen.' : filter.ohne ? 'Jede offene Position hat einen Bearbeiter.' : 'Keine Positionen.'}</p> : null}
            {bearbeitbar && teileOffen ? (
              <div className="tw-an-fusszeile">
                <p role="status">
                  <StatusBadge tone="warning">nicht gesichert</StatusBadge>{' '}
                  {[lesend > 0 ? `${lauf.dateien.length + nachrichten.offen.length - lesend} von ${lauf.dateien.length + nachrichten.offen.length} Dateien gelesen …` : liest ? 'Der Text wird gelesen …' : null, standtext, geaenderte.length > 0 ? `${geaenderte.length === 1 ? '1 Position' : `${geaenderte.length} Positionen`} geändert.` : null].filter(Boolean).join(' ')}{' '}
                  <span className="tw-muted">{volle.length > 0 ? 'Gesichert wird mit Strg+S. Bis dahin ist nichts angelegt, auch kein Artikel.' : 'Gesichert wird mit Strg+S.'}</span>
                </p>
                <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void verwerfe()}>Verwerfen</button>
              </div>
            ) : null}
          </Card>
          {mappe && mitDokumenten && bearbeitbar ? <Dokumentekarte key={dokumentzaehler} objekt={anfragebezug(mappe.nummer)} titel="Unterlagen der Anfrage" nurLesen /> : null}
          {mappe && mitDokumenten && !bearbeitbar ? <Dokumentekarte objekt={anfragebezug(mappe.nummer)} titel="Unterlagen der Anfrage" nurLesen /> : null}
          {mappe ? <Aenderungen laden={ladeAenderungen} stand={JSON.stringify([mappe.id, mappe.version, positionen.map((p) => [p.id, p.version])])} namen={protokollnamen} /> : null}
        </div>
      </div>

      {dialogzeile && !istLeer(dialogzeile) ? (
        <Zeilendialog nr={ersteNr + zeilen.indexOf(dialogzeile)} werte={dialogzeile.werte} pruefung={je.get(dialogzeile.key)} verfahren={verfahren} onAbbruch={() => setDialog(null)}
          onUebernehmen={(neu) => {
            setZeilen((alle) => alle.map((z) => (z.key !== dialogzeile.key ? z : { ...z, werte: { ...z.werte, ...neu }, ...(z.dateien || z.text ? { eigene: [...new Set([...(z.eigene ?? []), ...(Object.keys(neu) as (keyof Positionszeile)[]).filter((f) => neu[f] !== dialogzeile.werte[f])])] } : {}) })))
            setDialog(null)
          }} />
      ) : null}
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
      {dialog?.art === 'Fragen' && mappe ? (
        <Rueckfragendialog objekt={positionsfragen(mappe.nummer, dialog.position.position)} titel={`Rückfragen zu Position ${dialog.position.position}`} onSchliessen={() => { setDialog(null); setFragenstand((n) => n + 1) }} />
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
      {dialog?.art === 'Zeichnung' && mappe ? (
        <Zeichnungsdialog position={dialog.position} onSichern={(nummer, index) => reicheZeichnungNach(mappe.id, dialog.position, nummer, index)} onFertig={(a) => { zeige(a, false); setDialog(null) }} onAbbruch={() => setDialog(null)} />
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
