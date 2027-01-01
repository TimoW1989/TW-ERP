import { Fragment, lazy, Suspense, useCallback, useEffect, useEffectEvent, useRef, useState, type KeyboardEvent } from 'react'
import { setTheme as setUi5Theme } from '@ui5/webcomponents-base/dist/config/Theme.js'
import { ShellBar } from '@ui5/webcomponents-react'
import { ApiError, beiAbmeldung, beiVerweigerung, getIch, getSystem, type Ich, type SystemInfo, fehlertext } from './lib/api'
import { umgebungsanzeige } from './lib/umgebung'
import { abmelden, beiSitzungsaenderung, darf, mandantWechseln, sitzungGeaendert } from './lib/benutzer'
import { BerechtigungenProvider } from './lib/berechtigungen'
import { befehl } from './lib/befehl'
import { useStartfokus } from './lib/fokus'
import { erlaubteFunktionen, vorschlaege } from './lib/funktionen'
import { nichtGefunden, pflegewege, suchwege, sucheNummer, type Nummerntreffer } from './lib/nummern'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, tcodeFuer, type Route } from './lib/router'
import { verwirfRueckfrage } from './lib/rueckfrage'
import { schliesseSeitenmeldung, seiteGewechselt, useSeitenmeldung } from './lib/seitenmeldung'
import { gehoertAnderem, merkeTabstand } from './lib/tabstand'
import { saveTheme, UI5_THEMES, type Theme } from './lib/theme'
import { hatUngesichertes, verwirfUngesichertes } from './lib/ungesichert'
import { useRoute } from './lib/useRoute'
import { merke } from './lib/zuletzt'
import { Aufgabenzaehler } from './components/Aufgabenzaehler'
import { Befehlsfeld } from './components/Befehlsfeld'
import { Belegwahl } from './components/Belegwahl'
import { MessageStrip } from './components/MessageStrip'
import { Pfadanzeige } from './components/Pfadanzeige'
import { RueckfrageDialog } from './components/RueckfrageDialog'
import { IconHaus, IconHilfe, IconMond, IconSonne } from './components/Symbole'
import { Updatehinweis } from './components/Updatehinweis'
import { VerlassenDialog } from './components/VerlassenDialog'
import { AnfragenPage } from './pages/AnfragenPage'
import { AnfragePage } from './pages/AnfragePage'
import { AnfragepositionPage } from './pages/AnfragepositionPage'
import { ArbeitsplaetzePage } from './pages/ArbeitsplaetzePage'
import { ArbeitsplatzEinstiegPage } from './pages/ArbeitsplatzEinstiegPage'
import { ArbeitsplatzPage } from './pages/ArbeitsplatzPage'
import { AufgabenPage } from './pages/AufgabenPage'
import { AutomatikenPage } from './pages/AutomatikenPage'
import { BetriebskalenderPage } from './pages/BetriebskalenderPage'
import { KalkulationenPage } from './pages/KalkulationenPage'
import { KapazitaetsuebersichtPage } from './pages/KapazitaetsuebersichtPage'
import { KalkulationPage } from './pages/KalkulationPage'
import { MessprotokollPage } from './pages/MessprotokollPage'
import { SchnittwertePage } from './pages/SchnittwertePage'
import { AngebotAnlegenPage } from './pages/AngebotAnlegenPage'
import { AngebotePage } from './pages/AngebotePage'
import { AngebotPage } from './pages/AngebotPage'
import { AngebotseinstellungPage } from './pages/AngebotseinstellungPage'
import { AuftraegePage } from './pages/AuftraegePage'
import { TerminePage } from './pages/TerminePage'
import { AuftragAnlegenPage } from './pages/AuftragAnlegenPage'
import { AuftragPage } from './pages/AuftragPage'
import { AusgabePage } from './pages/AusgabePage'
import { AuftragseinstellungPage } from './pages/AuftragseinstellungPage'
import { FertigungsauftraegePage } from './pages/FertigungsauftraegePage'
import { FertigungsauftragAnlegenPage } from './pages/FertigungsauftragAnlegenPage'
import { FertigungsauftragPage } from './pages/FertigungsauftragPage'
import { FertigungseinstellungPage } from './pages/FertigungseinstellungPage'
import { KalibrierungPage } from './pages/KalibrierungPage'
import { KomplettwerkzeugelistePage } from './pages/KomplettwerkzeugelistePage'
import { KomplettwerkzeugPage } from './pages/KomplettwerkzeugPage'
import { MagazinPage } from './pages/MagazinPage'
import { RuestenPage } from './pages/RuestenPage'
import { WerkzeugbestandPage } from './pages/WerkzeugbestandPage'
import { WerkzeugbestellungPage } from './pages/WerkzeugbestellungPage'
import { WerkzeugeEinlesenPage } from './pages/WerkzeugeEinlesenPage'
import { WerkzeugeinstellungPage } from './pages/WerkzeugeinstellungPage'
import { WerkzeugkomponentePage } from './pages/WerkzeugkomponentePage'
import { WerkzeuglistenPage } from './pages/WerkzeuglistenPage'
import { WerkzeuglistePage } from './pages/WerkzeuglistePage'
import { PruefmittelausgabePage } from './pages/PruefmittelausgabePage'
import { PruefmitteleinstellungPage } from './pages/PruefmitteleinstellungPage'
import { PruefmittellistePage } from './pages/PruefmittellistePage'
import { PruefmittelPage } from './pages/PruefmittelPage'
import { PruefmittelkostenPage, SendungenPage } from './pages/SendungenPage'
import { SendungPage } from './pages/SendungPage'
import { BefundPage } from './pages/BefundPage'
import { QualitaetAnlegenPage } from './pages/QualitaetAnlegenPage'
import { QualitaetseinstellungPage } from './pages/QualitaetseinstellungPage'
import { QualitaetslistePage } from './pages/QualitaetslistePage'
import { ReklamationPage } from './pages/ReklamationPage'
import { RueckmeldenPage } from './pages/RueckmeldenPage'
import { NachfassenPage } from './pages/NachfassenPage'
import { PreisauskunftPage } from './pages/PreisauskunftPage'
import { PreisregelnPage } from './pages/PreisregelnPage'
import { PreiseAendernPage } from './pages/PreiseAendernPage'
import { PreislisteDruckPage } from './pages/PreislisteDruckPage'
import { PreislisteEinlesenPage } from './pages/PreislisteEinlesenPage'
import { VereinbarungenPage } from './pages/VereinbarungenPage'
import { VereinbarungPage } from './pages/VereinbarungPage'
import { VerschnittPage } from './pages/VerschnittPage'
import { ZuschnittvorgabenPage } from './pages/ZuschnittvorgabenPage'
import { PreislistePage } from './pages/PreislistePage'
import { PreislistenPage } from './pages/PreislistenPage'
import { MaterialpreisePage } from './pages/MaterialpreisePage'
import { RichtpreisePage } from './pages/RichtpreisePage'
import { FremdleistungenPage } from './pages/FremdleistungenPage'
import { ArbeitsgangfolgenPage } from './pages/ArbeitsgangfolgenPage'
import { SchemataPage } from './pages/SchemataPage'
import { SchemaPage } from './pages/SchemaPage'
import { SchichtmodellePage } from './pages/SchichtmodellePage'
import { LaunchpadPage } from './pages/LaunchpadPage'
import { AnmeldungPage } from './pages/AnmeldungPage'
import { BenutzerlistePage, BenutzerPage } from './pages/BenutzerPage'
import { KeineBerechtigungPage } from './pages/KeineBerechtigungPage'
import { UnbekannteSeitePage } from './pages/UnbekannteSeitePage'
import { MandantenPage } from './pages/MandantenPage'
import { ModulePage } from './pages/ModulePage'
import { DublettenPage } from './pages/DublettenPage'
import { EinheitenPage } from './pages/EinheitenPage'
import { WerkstoffePage } from './pages/WerkstoffePage'
import { WerkstoffPage } from './pages/WerkstoffPage'
import { ChargenlistePage } from './pages/ChargenlistePage'
import { ChargePage } from './pages/ChargePage'
import { StaffeluebersichtPage } from './pages/StaffeluebersichtPage'
import { UpdatePage } from './pages/UpdatePage'
import { VerwendungsnachweisPage } from './pages/VerwendungsnachweisPage'
import { BetriebsmittellistePage } from './pages/BetriebsmittellistePage'
import { BetriebsmittelPage } from './pages/BetriebsmittelPage'
import { EnergiepreisePage } from './pages/EnergiepreisePage'
import { PresszeitenPage } from './pages/PresszeitenPage'
import { ArtikellistePage } from './pages/ArtikellistePage'
import { ArtikelAnlegenPage } from './pages/ArtikelAnlegenPage'
import { ArtikelPage } from './pages/ArtikelPage'
import { NummernkreisePage } from './pages/NummernkreisePage'
import { VorartikelPage } from './pages/VorartikelPage'
import { BedingungenPage } from './pages/BedingungenPage'
import { BelegangabenPage } from './pages/BelegangabenPage'
import { BelegvorlagenPage } from './pages/BelegvorlagenPage'
import { FirmendatenPage } from './pages/FirmendatenPage'
import { PartnerAnlegenPage } from './pages/PartnerAnlegenPage'
import { PartnerEinlesenPage } from './pages/PartnerEinlesenPage'
import { PartnerlistePage } from './pages/PartnerlistePage'
import { PartnerPage } from './pages/PartnerPage'
import { KundenZuordnenPage } from './pages/KundenZuordnenPage'
import { PasswortPage } from './pages/PasswortPage'
import { RollenlistePage, RollePage } from './pages/RollenPage'

/** Hilfetexte lädt erst der erste Aufruf; die Startseite wartet nicht auf sie. */
const HilfeDialog = lazy(() => import('./components/HilfeDialog'))

/** laden → abgemeldet (Anmeldeseite) oder angemeldet; nach 401 „abgemeldet“, die Seite bleibt mit ihren Eingaben stehen. */
type Sitzung = { zustand: 'laden' } | { zustand: 'abgemeldet' } | { zustand: 'angemeldet'; ich: Ich }

/** Die offene Seite gehört jemand anderem (lib/tabstand): auf der Startseite neu beginnen, bevor irgendetwas von ihr erscheint. */
function vonVorn(ich: Ich): boolean {
  if (!gehoertAnderem(window.sessionStorage, ich, parseHash(window.location.hash))) return false
  window.history.replaceState(window.history.state, '', `${window.location.pathname}#/`)
  window.location.reload()
  return true
}

/** Dieselben Rechte? Die Reihenfolge sagt nichts. */
const rechtestand = (ich: Ich) => JSON.stringify([ich.benutzer.systemverwalter, [...ich.berechtigungen].sort()])

export function App({ initialTheme }: { initialTheme: Theme }) {
  const [route, navigate, verlassenfrage, vorVerlassen, folge] = useRoute()
  const [theme, setTheme] = useState<Theme>(initialTheme)
  const [system, setSystem] = useState<SystemInfo | null>(null)
  const [systemError, setSystemError] = useState<string | null>(null)
  const [sitzung, setSitzung] = useState<Sitzung>({ zustand: 'laden' })
  /** Zuletzt angemeldeter Benutzer: nach Ablauf bleibt die Seite (verdeckt) erhalten, bis er sich wieder anmeldet. */
  const [zuletzt, setZuletzt] = useState<Ich | null>(null)
  const [tcode, setTcode] = useState('')
  const [tcodeError, setTcodeError] = useState<string | null>(null)
  /** Was im Kopffeld stand und nichts war; null, solange nichts zu suchen ist. */
  const [ohneTreffer, setOhneTreffer] = useState<string | null>(null)
  const [belegwahl, setBelegwahl] = useState<{ nummer: string; treffer: Nummerntreffer[] } | null>(null)
  const nummernsuche = useRef<AbortController | null>(null)
  const [hilfe, setHilfe] = useState(false)
  const seitenmeldung = useSeitenmeldung()

  useEffect(() => {
    const ctrl = new AbortController()
    const fehler = (e: unknown) => { if (!ctrl.signal.aborted) setSystemError(fehlertext(e)) }
    getSystem(ctrl.signal).then(setSystem, fehler)
    getIch(ctrl.signal).then(
      (ich) => { if (!vonVorn(ich)) { setZuletzt(ich); setSitzung({ zustand: 'angemeldet', ich }) } },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) setSitzung({ zustand: 'abgemeldet' })
        else fehler(e)
      })
    return () => ctrl.abort()
  }, [])

  useEffect(() => beiAbmeldung(() => setSitzung({ zustand: 'abgemeldet' })), [])
  // Recht im Betrieb entzogen: Seiten, Zahlen und Vorschläge folgen, ohne dass jemand neu lädt. Ungesicherte Eingaben gehen vor.
  useEffect(() => {
    let fragt = false
    return beiVerweigerung(() => {
      if (fragt || hatUngesichertes()) return
      fragt = true
      getIch().then((neu) => {
        const gilt = (alt: Ich | null) => alt !== null && !hatUngesichertes() && alt.benutzer.id === neu.benutzer.id && alt.mandant.nummer === neu.mandant.nummer && rechtestand(alt) !== rechtestand(neu)
        setSitzung((s) => (s.zustand === 'angemeldet' && gilt(s.ich) ? { zustand: 'angemeldet', ich: neu } : s))
        setZuletzt((z) => (gilt(z) ? neu : z))
      }, () => undefined).finally(() => { fragt = false })
    })
  }, [])
  // Seitentitel und Favicon je Umgebung: Dev-Tabs sind im Browser sofort erkennbar.
  useEffect(() => {
    const anzeige = umgebungsanzeige(system)
    document.title = anzeige.titel
    if (!anzeige.favicon) return
    let icon = document.querySelector<HTMLLinkElement>('link[rel="icon"]')
    if (!icon) {
      icon = document.createElement('link')
      icon.rel = 'icon'
      document.head.appendChild(icon)
    }
    icon.href = anzeige.favicon
  }, [system])
  useEffect(() => beiSitzungsaenderung(() => window.location.reload()), [])

  const angemeldet = useCallback((ich: Ich) => {
    const anderer = zuletzt && (zuletzt.benutzer.id !== ich.benutzer.id || zuletzt.mandant.nummer !== ich.mandant.nummer)
    sitzungGeaendert()
    // Anderer Benutzer oder Mandant: Die verdeckte Seite gehört nicht mehr dazu und erscheint auch nicht für einen Augenblick.
    if (anderer) {
      verwirfUngesichertes()
      window.location.reload()
      return
    }
    if (vonVorn(ich)) return
    setZuletzt(ich)
    setSitzung({ zustand: 'angemeldet', ich })
  }, [zuletzt])

  const abmelde = useCallback(async () => {
    try { await abmelden() } catch { /* schon abgemeldet */ }
    sitzungGeaendert()
    window.location.reload()
  }, [])

  const wechsle = useCallback(async (nummer: string) => {
    try {
      await mandantWechseln(nummer)
      sitzungGeaendert()
      window.location.reload()
    } catch (e) {
      setSystemError(fehlertext(e))
    }
  }, [])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    void setUi5Theme(UI5_THEMES[theme])
    saveTheme(window.localStorage, theme)
  }, [theme])

  const ich = sitzung.zustand === 'angemeldet' ? sitzung.ich : null
  const adresse = hrefFor(route)
  // Update: das erste Feld gehört zu den Einstellungen am Rand, nicht zur Aufgabe der Seite.
  useStartfokus(`${adresse} ${folge}`, ich !== null && route.page !== 'launchpad' && route.page !== 'update')
  const vorigeAdresse = useRef(adresse)
  useEffect(() => {
    if (vorigeAdresse.current === adresse) return
    vorigeAdresse.current = adresse
    verwirfRueckfrage()
    seiteGewechselt()
    // Die Meldung galt dem Aufruf von der vorigen Seite aus.
    setTcodeError(null)
  }, [adresse])
  useEffect(() => {
    if (!ich) return
    merke(window.localStorage, ich, route)
    merkeTabstand(window.sessionStorage, ich, route)
  }, [ich, route])
  /** Öffnet das Ziel aus dem Befehlsfeld oder der Hilfe; ohne Recht steht der Grund unter dem Kopf. */
  const oeffne = (r: Route, eingabe: string) => {
    const noetig = berechtigungFuer(r)
    if (noetig && ich && !darf(ich, noetig)) {
      setTcodeError(`Keine Berechtigung für ${tcodeFuer(r) ?? eingabe.toUpperCase()}. Der Administrator Ihres Mandanten kann eine passende Rolle zuordnen.`)
      return
    }
    setTcodeError(null)
    setTcode('')
    // Fokus freigeben: die neue Seite setzt ihren Startfokus (Suchfeld bzw. erstes Feld).
    if (document.activeElement instanceof HTMLElement) document.activeElement.blur()
    if (r.page === 'abmelden') vorVerlassen(() => void abmelde())
    else navigate(r)
  }
  /** Kein Transaktionscode: Die Module suchen die Nummer. Wer weitertippt oder die Seite wechselt, bekommt die alte Antwort nicht mehr. */
  const oeffneNummer = async (eingabe: string) => {
    const ctrl = new AbortController()
    nummernsuche.current = ctrl
    try {
      const treffer = eingabe && ich?.art !== 'gast' ? await sucheNummer(eingabe, ctrl.signal) : []
      if (ctrl.signal.aborted) return
      // Ein Wort wie „Halteplatte“ meint selten genau einen Beleg; eine Nummer schon.
      const ziel = treffer.length === 1 && treffer[0] && /\d/.test(eingabe) ? routeForTcode(treffer[0].transaktion) : null
      if (ziel) oeffne(ziel, eingabe)
      else if (treffer.length > 0) { setTcodeError(null); setBelegwahl({ nummer: eingabe, treffer }) }
      else { setTcodeError(nichtGefunden(eingabe)); setOhneTreffer(eingabe) }
    } catch (e) {
      if (!ctrl.signal.aborted) setTcodeError(fehlertext(e))
    }
  }
  const onTcodeEnter = (e: KeyboardEvent<HTMLInputElement>) => {
    // Sonst landet dasselbe Enter im Startfeld der neuen Seite und schickt deren Formular leer ab.
    e.preventDefault()
    nummernsuche.current?.abort()
    setOhneTreffer(null)
    const eingabe = tcode.trim()
    const b = befehl(eingabe)
    if (b.art === 'hilfe') {
      setTcodeError(null)
      setTcode('')
      setHilfe(true)
      return
    }
    if (b.art === 'liste') {
      const noetig = berechtigungFuer(b.route)
      if (noetig && ich && !darf(ich, noetig)) { oeffne(b.route, eingabe); return }
      setTcodeError(null)
      setTcode('')
      e.currentTarget.blur()
      window.location.hash = b.href
      return
    }
    if (b.art === 'seite') oeffne(b.route, eingabe)
    else void oeffneNummer(b.nummer)
  }
  useEffect(() => () => nummernsuche.current?.abort(), [adresse])

  // Vor allen anderen Tasten: F1 öffnet nie die Hilfe des Browsers, auch nicht aus einem offenen Dialog heraus.
  const onF1 = useEffectEvent((e: globalThis.KeyboardEvent) => {
    if (e.key !== 'F1') return
    e.preventDefault()
    if (ich && !e.repeat) setHilfe(true)
  })
  useEffect(() => {
    const taste = (e: globalThis.KeyboardEvent) => onF1(e)
    window.addEventListener('keydown', taste, true)
    return () => window.removeEventListener('keydown', taste, true)
  }, [])

  const mandant = ich ? `Mandant ${ich.mandant.nummer} · ${ich.mandant.name}` : undefined
  const umgebung = umgebungsanzeige(system)

  return (
    <div className="tw-app">
      <div className="tw-shellzeile">
        {/* „TW-ERP“ ist ein eigener Link im startButton-Platz: UI5 meldet onLogoClick nur mit Bild im Logo-Platz, ohne Logo tat der Klick nichts. */}
        <ShellBar
          className="tw-shellbar"
          startButton={ich ? (
            <a className="tw-shell-btn" href="#/" title="Zur Startseite (auch /n im Transaktionscode)" aria-label="TW-ERP, Startseite" aria-current={route.page === 'launchpad' ? 'page' : undefined}>
              <IconHaus /><span className="tw-shell-marke">TW-ERP</span>
            </a>
          ) : <span className="tw-shell-marke">TW-ERP</span>}
          content={[
            mandant ? <span key="mandant" className="tw-shell-mandant" data-hide-order="0">{mandant}</span> : null,
            umgebung.chip ? (
              <span key="umgebung" className="tw-shell-umgebung" data-hide-order="4" title="Produktivumgebung">
                {umgebung.chip}
              </span>
            ) : null,
            umgebung.hinweis ? (
              <span key="umgebung-dev" role="note" className="tw-shell-umgebung-dev" data-umgebung="dev" data-hide-order="3" title="Entwicklungsumgebung: Prüfumgebung, keine echten Daten">
                {umgebung.hinweis}
              </span>
            ) : null,
            ich?.mandant.istDemo ? (
              <span key="demo" className="tw-shell-demo" data-hide-order="2" title="Demo-Mandant: Daten sind Beispiele">
                DEMO
              </span>
            ) : null,
            ich ? <span key="tcode" className="tw-shell-tcode-wrap" data-hide-order="1">
              <Befehlsfeld ich={ich} wert={tcode} fehler={tcodeError ? 'tcode-error' : undefined}
                onWert={(neu) => { nummernsuche.current?.abort(); setTcode(neu) }} onEnter={onTcodeEnter}
                onOpen={(r) => { nummernsuche.current?.abort(); setOhneTreffer(null); oeffne(r, '') }} />
            </span> : null,
          ]}
        />
        <div className="tw-shell-rechts">
          {ich ? <Aufgabenzaehler ich={ich} seite={adresse} /> : null}
          {ich ? <button type="button" className="tw-shell-btn" aria-label="Hilfe zu dieser Seite" aria-haspopup="dialog" aria-keyshortcuts="F1" title="Hilfe zu dieser Seite (F1)" onClick={() => setHilfe(true)}><IconHilfe /></button> : null}
          <button type="button" className="tw-shell-btn" aria-label="Dunkle Darstellung" aria-pressed={theme === 'dark'}
            title={theme === 'dark' ? 'Helle Darstellung einschalten' : 'Dunkle Darstellung einschalten'}
            onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}>
            {theme === 'dark' ? <IconSonne /> : <IconMond />}
          </button>
          {ich ? <Benutzermenue ich={ich} onPasswort={() => navigate({ page: 'passwort' })} onMandant={(n) => vorVerlassen(() => void wechsle(n))} onAbmelden={() => vorVerlassen(() => void abmelde())} /> : null}
        </div>
      </div>
      {/* Dev: Linie in der Warnfarbe unter der Kopfleiste, vor und nach der Anmeldung auf jeder Seite. */}
      {system?.umgebung === 'dev' ? <div className="tw-shell-linie" data-umgebung="dev" aria-hidden="true" /> : null}
      {tcodeError ? (
        <div id="tcode-error" role="alert" className="tw-strip tw-strip-negative tw-strip-shell">
          {tcodeError}
          {ich && ohneTreffer !== null ? (
            <>
              {pflegewege(ohneTreffer, (recht) => darf(ich, recht)).map((w, i) => <span key={w.text}>{i === 0 ? ' Pflegen: ' : ', '}<a className="tw-link" href={w.href} onClick={() => { setTcodeError(null); setTcode('') }}>{w.text}</a></span>)}
              {pflegewege(ohneTreffer, (recht) => darf(ich, recht)).length === 0 ? vorschlaege(ohneTreffer, erlaubteFunktionen(ich)).slice(0, 3).map((v, i) => <span key={v.tcode}>{i === 0 ? ' Funktionen: ' : ', '}<a className="tw-link" href={hrefFor(v.route)} onClick={() => { setTcodeError(null); setTcode('') }}>{`${v.titel} (${v.tcode})`}</a></span>) : null}
              {suchwege(ohneTreffer, (recht) => darf(ich, recht)).map((w, i) => <span key={w.text}>{i === 0 ? ' Suchen in: ' : ', '}<a className="tw-link" href={w.href} onClick={() => { setTcodeError(null); setTcode('') }}>{w.text}</a></span>)}
              {' '}<button type="button" className="tw-link" onClick={() => setHilfe(true)}>Hilfe (F1)</button>
            </>
          ) : null}
        </div>
      ) : null}
      {systemError ? (
        <div role="alert" className="tw-strip tw-strip-negative tw-strip-shell">
          {systemError}
        </div>
      ) : null}
      {ich && system ? <Updatehinweis ich={ich} version={system.version} aufUpdateseite={route.page === 'update'} /> : null}
      {sitzung.zustand === 'abgemeldet' ? (
        <main className="tw-main">
          {zuletzt ? <div role="status" className="tw-strip tw-strip-negative tw-strip-shell">Sitzung beendet. Bitte erneut anmelden; Ihre Eingaben bleiben erhalten.</div> : null}
          <AnmeldungPage system={system} onAngemeldet={angemeldet} />
        </main>
      ) : null}
      {verlassenfrage ? <VerlassenDialog frage={verlassenfrage} /> : null}
      <RueckfrageDialog />
      {ich && belegwahl ? (
        <Belegwahl {...belegwahl} wege={suchwege(belegwahl.nummer, (recht) => ich !== null && darf(ich, recht))} onAbbruch={() => setBelegwahl(null)} onWahl={(t) => {
          setBelegwahl(null)
          const ziel = routeForTcode(t.transaktion)
          if (ziel) oeffne(ziel, belegwahl.nummer)
        }} />
      ) : null}
      {ich && hilfe ? <Suspense fallback={null}><HilfeDialog ich={ich} route={route} onSchliessen={() => setHilfe(false)} onOpen={(r) => { setHilfe(false); oeffne(r, '') }} /></Suspense> : null}
      {/* Nach Ablauf der Sitzung bleibt die Seite verdeckt stehen, damit ungesicherte Eingaben nicht verloren gehen. */}
      {zuletzt ? (
        <BerechtigungenProvider ich={ich ?? zuletzt}>
          <main className="tw-main" hidden={sitzung.zustand !== 'angemeldet'}>
            {zuletzt.benutzer.passwortWechselNoetig || ich?.benutzer.passwortWechselNoetig
              ? <PasswortPage ich={ich ?? zuletzt} onGeaendert={angemeldet} />
              : (
                <>
                  <Pfadanzeige route={route} />
                  {seitenmeldung ? <div className="tw-seitenmeldung"><MessageStrip tone="positive" title={seitenmeldung.titel} onClose={schliesseSeitenmeldung}>{seitenmeldung.text}</MessageStrip></div> : null}
                  <div className="tw-seite"><Fragment key={folge}>{seite(route, navigate, system, ich ?? zuletzt, angemeldet)}</Fragment></div>
                </>
              )}
          </main>
        </BerechtigungenProvider>
      ) : null}
    </div>
  )
}

function Benutzermenue({ ich, onPasswort, onMandant, onAbmelden }: { ich: Ich; onPasswort: () => void; onMandant: (nummer: string) => void; onAbmelden: () => void }) {
  const ref = useRef<HTMLDetailsElement>(null)
  const schliesse = (aktion: () => void) => () => { if (ref.current) ref.current.open = false; aktion() }
  return (
    <details ref={ref} className="tw-shell-user" onKeyDown={(e) => { if (e.key === 'Escape' && ref.current) ref.current.open = false }}>
      <summary aria-label={`Benutzer ${ich.benutzer.name}`}>{ich.benutzer.name}</summary>
      <div className="tw-shell-user-menu">
        <div className="tw-shell-user-info">
          <span>{ich.benutzer.name} <span className="tw-mono tw-caption">{ich.benutzer.anmeldename}</span></span>
          <span className="tw-caption">Mandant {ich.mandant.nummer} · {ich.mandant.name}</span>
        </div>
        {ich.art !== 'gast' ? <button type="button" onClick={schliesse(onPasswort)}>Passwort ändern</button> : null}
        {ich.mandanten.filter((m) => m.nummer !== ich.mandant.nummer).map((m) => (
          <button key={m.nummer} type="button" onClick={schliesse(() => onMandant(m.nummer))}>Mandant wechseln: {m.nummer} · {m.name}</button>
        ))}
        {ich.art !== 'gast' ? <button type="button" onClick={schliesse(onAbmelden)}>Abmelden</button> : null}
      </div>
    </details>
  )
}

function seite(route: Route, navigate: (r: Route, angelegt?: boolean) => void, system: SystemInfo | null, ich: Ich, angemeldet: (ich: Ich) => void) {
  // Direktaufruf ohne Recht (Lesezeichen, Link): Seite mit fehlendem Schlüssel statt leerer Seite und 403-Meldungen.
  const noetig = berechtigungFuer(route)
  if (noetig && !darf(ich, noetig)) return <KeineBerechtigungPage tcode={tcodeFuer(route)} schluessel={noetig} />
  switch (route.page) {
    // Anlegen (KA01) und Bearbeiten (KA02) sind dieselbe Seite: nach dem Anlegen wechselt nur die Adresse.
    case 'kalkulation': return <KalkulationPage key="kalkulation" absender={ich.mandant.name} nummer={null} vorlage={route.vorlage} artikel={route.artikel} onOpen={navigate} />
    case 'kalkulation-bearbeiten': return <KalkulationPage key="kalkulation" absender={ich.mandant.name} nummer={route.nummer} version={route.version} onOpen={navigate} />
    case 'kalkulationen': return <KalkulationenPage onOpen={navigate} />
    case 'anfragen': return <AnfragenPage key={route.nurAnzeigen ? 'ka23' : 'ka22'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    // Anlegen und Bearbeiten sind dieselbe Seite; nach dem Anlegen wechselt nur die Adresse.
    case 'anfrage': return <AnfragePage key={route.nurAnzeigen ? 'anfrage-anzeigen' : 'anfrage'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'anfrage-anlegen': return <AnfragePage key="anfrage" nummer={null} onOpen={navigate} />
    case 'anfrage-position': return <AnfragepositionPage key={`${route.nummer}-${route.position}`} absender={ich.mandant.name} nummer={route.nummer} position={route.position} onOpen={navigate} />
    case 'anfrage-staffel': return <StaffeluebersichtPage key={route.nummer} nummer={route.nummer} onOpen={navigate} />
    case 'arbeitsplaetze': return <ArbeitsplaetzePage onOpen={navigate} />
    // Anlegen und Ändern sind dieselbe Seite: nach dem Anlegen wechselt nur die Adresse, Meldung und Formular bleiben.
    case 'arbeitsplatz': return <ArbeitsplatzPage key="arbeitsplatz" nummer={route.nummer} onOpen={navigate} />
    case 'arbeitsplatz-anlegen': return <ArbeitsplatzPage key="arbeitsplatz" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'arbeitsplatz-einstieg': return <ArbeitsplatzEinstiegPage onOpen={navigate} />
    case 'betriebskalender': return <BetriebskalenderPage onOpen={navigate} />
    case 'schichtmodelle': return <SchichtmodellePage onOpen={navigate} />
    case 'schnittwerte': return <SchnittwertePage />
    case 'richtpreise': return <RichtpreisePage />
    case 'materialpreise': return <MaterialpreisePage />
    case 'fremdleistungen': return <FremdleistungenPage />
    case 'arbeitsgangfolgen': return <ArbeitsgangfolgenPage />
    case 'schemata': return <SchemataPage key={route.nurAnzeigen ? 'ks03' : 'ks02'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    // Eigener Key je Schema und für KS01: nach dem Anlegen lädt die Seite den neuen Entwurf frisch.
    case 'schema': return <SchemaPage key={`ks-${route.id}-${route.nurAnzeigen ? 'a' : 'b'}`} id={route.id} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'schema-anlegen': return <SchemaPage key={`ks-neu-${route.vorlage ?? ''}`} id={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'kapazitaet': return <KapazitaetsuebersichtPage onOpen={navigate} />
    case 'benutzer': return <BenutzerlistePage onOpen={navigate} />
    case 'benutzer-detail': return <BenutzerPage key={route.id} id={route.id} onOpen={navigate} />
    case 'rollen': return <RollenlistePage onOpen={navigate} />
    case 'rolle': return <RollePage key={`${route.id}-${route.vorlage ?? ''}`} id={route.id} vorlage={route.vorlage} onOpen={navigate} />
    case 'passwort': return <PasswortPage ich={ich} onGeaendert={angemeldet} />
    case 'mandanten': return <MandantenPage ich={ich} onGeaendert={angemeldet} />
    case 'module': return <ModulePage version={system?.version ?? null} ich={ich} />
    case 'update': return <UpdatePage />
    case 'einheiten': return <EinheitenPage onOpen={navigate} />
    case 'werkstoffe': return <WerkstoffePage onOpen={navigate} />
    case 'werkstoff': return <WerkstoffPage key="werkstoff" nummer={route.nummer} onOpen={navigate} />
    case 'werkstoff-anlegen': return <WerkstoffPage key="werkstoff" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'artikelliste': return <ArtikellistePage onOpen={navigate} />
    case 'artikel': return <ArtikelPage key={route.nurAnzeigen ? 'artikel-anzeigen' : 'artikel'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    // MM01 und die Freigabe aus MM05 sind dieselbe Führung.
    case 'artikel-anlegen':
    case 'vorartikel-freigeben': return <ArtikelAnlegenPage key={route.page} route={route} onOpen={navigate} />
    case 'vorartikel': return <VorartikelPage onOpen={navigate} />
    case 'dubletten': return <DublettenPage />
    case 'belegangaben': return <BelegangabenPage />
    case 'zuschnittvorgaben': return <ZuschnittvorgabenPage />
    case 'verschnittplan': return <VerschnittPage absender={ich.mandant.name} onOpen={navigate} />
    case 'aufgaben': return <AufgabenPage onOpen={navigate} />
    case 'automatiken': return <AutomatikenPage />
    case 'nummernkreise': return <NummernkreisePage />
    case 'chargen': return <ChargenlistePage key={`${route.nurAnzeigen ? 'msc3' : 'msc2'}-${route.artikel ?? ''}`} nurAnzeigen={route.nurAnzeigen} artikel={route.artikel} onOpen={navigate} />
    case 'charge': return <ChargePage key={route.nurAnzeigen ? 'charge-anzeigen' : 'charge'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'charge-anlegen': return <ChargePage key="charge" nummer={null} eltern={route.eltern} onOpen={navigate} />
    case 'betriebsmittelliste': return <BetriebsmittellistePage key={route.nurAnzeigen ? 'cf03' : 'cf02'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'betriebsmittel': return <BetriebsmittelPage key={route.nurAnzeigen ? 'bm-anzeigen' : 'bm'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'betriebsmittel-anlegen': return <BetriebsmittelPage key="bm" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'energiepreise': return <EnergiepreisePage />
    case 'presszeiten': return <PresszeitenPage />
    case 'verwendung': return <VerwendungsnachweisPage nummer={route.nummer} onOpen={navigate} />
    case 'preislisten': return <PreislistenPage key={route.nurAnzeigen ? 'vk13' : 'vk12'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'preisliste': return <PreislistePage key={`${route.nummer}/${route.version ?? ''}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} version={route.version} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'preisliste-anlegen': return <PreislistePage key="neu" onOpen={navigate} />
    case 'preisliste-einlesen': return <PreislisteEinlesenPage key={route.nummer ?? 'neu'} nummer={route.nummer} onOpen={navigate} />
    case 'preisliste-druck': return <PreislisteDruckPage nummer={route.nummer} version={route.version} absender={ich.mandant.name} onOpen={navigate} />
    case 'preise-aendern': return <PreiseAendernPage />
    case 'vereinbarungen': return <VereinbarungenPage onOpen={navigate} />
    case 'vereinbarung': return <VereinbarungPage key={route.nummer} nummer={route.nummer} onOpen={navigate} />
    case 'preisauskunft': return <PreisauskunftPage absender={ich.mandant.name} onOpen={navigate} />
    case 'preisregeln': return <PreisregelnPage onOpen={navigate} />
    case 'angebote': return <AngebotePage key={route.nurAnzeigen ? 'va23' : 'va22'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'angebot': return <AngebotPage key={`${route.nummer}/${route.version ?? ''}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} version={route.version} nurAnzeigen={route.nurAnzeigen} absender={ich.mandant.name} onOpen={navigate} />
    case 'angebote-nachfassen': return <NachfassenPage onOpen={navigate} />
    case 'angebote-einstellen': return <AngebotseinstellungPage onOpen={navigate} />
    case 'angebot-anlegen': return <AngebotAnlegenPage onOpen={navigate} />
    case 'auftraege': return <AuftraegePage key={`${route.rahmen ? 'va4' : 'va0'}${route.nurAnzeigen ? '3' : ''}`} nurAnzeigen={route.nurAnzeigen} rahmen={route.rahmen} onOpen={navigate} />
    case 'termine': return <TerminePage onOpen={navigate} />
    case 'auftrag': return <AuftragPage key={`${route.nummer}-${route.nurAnzeigen ? 'a' : route.liefern ? 'l' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} liefern={route.liefern} onOpen={navigate} />
    case 'auftrag-anlegen': return route.partner || route.vorlage || route.abruf ? <AuftragPage key={`neu-${route.partner ?? ''}-${route.vorlage ?? ''}-${route.abruf ?? ''}-${route.position ?? ''}-${route.rahmen ? 'rahmen' : ''}`} partner={route.partner} vorlage={route.vorlage} abruf={route.abruf} abrufposition={route.position} rahmen={route.rahmen} onOpen={navigate} /> : <AuftragAnlegenPage key={route.rahmen ? 'va41' : 'va01'} rahmen={route.rahmen} onOpen={navigate} />
    case 'auftraege-einstellen': return <AuftragseinstellungPage onOpen={navigate} />
    case 'pruefmittelliste': return <PruefmittellistePage key={route.nurAnzeigen ? 'pm03' : 'pm05'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'pruefmittel': return <PruefmittelPage key={`pm-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'pruefmittel-anlegen': return <PruefmittelPage key={`pm-neu-${route.vorlage ?? ''}`} nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'messprotokoll': return <MessprotokollPage key={`pm11-${route.nummer ?? ''}`} nummer={route.nummer} onOpen={navigate} />
    case 'kalibrierung': return <KalibrierungPage key={route.nummer ?? ''} nummer={route.nummer} onOpen={navigate} />
    case 'pruefmittelausgabe': return <PruefmittelausgabePage onOpen={navigate} />
    case 'sendungen': return <SendungenPage onOpen={navigate} />
    case 'sendung': return <SendungPage key={`ps-${route.nummer}`} nummer={route.nummer} onOpen={navigate} />
    case 'pruefmittelkosten': return <PruefmittelkostenPage onOpen={navigate} />
    case 'pruefmittel-einstellen': return <PruefmitteleinstellungPage />
    case 'qualitaetsliste': return <QualitaetslistePage key={`${route.bereich ?? 'befunde'}-${route.nurAnzeigen ? 'a' : 'b'}`} bereich={route.bereich} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'befund': return <BefundPage key={`qb-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'reklamation': return <ReklamationPage key={`qr-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'befund-anlegen': return <QualitaetAnlegenPage key={`qm01-${route.auftrag ?? ''}`} auftrag={route.auftrag} onOpen={navigate} />
    case 'qualitaet-einstellen': return <QualitaetseinstellungPage />
    case 'werkzeugbestand': return <WerkzeugbestandPage key={route.nurAnzeigen ? 'wz03' : 'wz05'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'werkzeugkomponente': return <WerkzeugkomponentePage key={`wz-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'werkzeugkomponente-anlegen': return <WerkzeugkomponentePage key={`wz-neu-${route.vorlage ?? ''}`} nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'werkzeugkomponenten-einlesen': return <WerkzeugeEinlesenPage onOpen={navigate} />
    case 'komplettwerkzeuge': return <KomplettwerkzeugelistePage key={route.nurAnzeigen ? 'wz13' : 'wz12'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'komplettwerkzeug': return <KomplettwerkzeugPage key={`kw-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'komplettwerkzeug-anlegen': return <KomplettwerkzeugPage key={`kw-neu-${route.vorlage ?? ''}`} nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'werkzeuglisten': return <WerkzeuglistenPage key={route.nurAnzeigen ? 'wz23' : 'wz22'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'werkzeugliste': return <WerkzeuglistePage key={`wl-${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} version={route.version} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'werkzeugliste-anlegen': return <WerkzeuglistePage key="wl-neu" nummer={null} onOpen={navigate} />
    case 'ruesten': return <RuestenPage key={`wz25-${route.code ?? ''}`} code={route.code} onOpen={navigate} />
    case 'werkzeugmagazin': return <MagazinPage key={`wz27-${route.arbeitsplatz ?? ''}`} arbeitsplatz={route.arbeitsplatz} onOpen={navigate} />
    case 'werkzeugausgabe': return <AusgabePage key={`wz31-${route.code ?? ''}`} code={route.code} />
    case 'werkzeuge-bestellen': return <WerkzeugbestellungPage onOpen={navigate} />
    case 'werkzeuge-einstellen': return <WerkzeugeinstellungPage />
    case 'fertigungsauftraege': return <FertigungsauftraegePage key={route.nurAnzeigen ? 'co03' : 'co05'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'fertigungsauftrag': return <FertigungsauftragPage key={`${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'fertigungsauftrag-anlegen': return <FertigungsauftragAnlegenPage onOpen={navigate} />
    case 'rueckmelden': return <RueckmeldenPage code={route.code} />
    case 'fertigung-einstellen': return <FertigungseinstellungPage />
    case 'partnerliste': return <PartnerlistePage key={route.nurAnzeigen ? 'bp03' : 'bp02'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'partner': return <PartnerPage key={`${route.nummer}-${route.nurAnzeigen ? 'a' : 'b'}`} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'partner-anlegen': return <PartnerAnlegenPage onOpen={navigate} />
    case 'partner-einlesen': return <PartnerEinlesenPage />
    case 'kunden-zuordnen': return <KundenZuordnenPage />
    case 'bedingungen': return <BedingungenPage />
    case 'belegvorlagen': return <BelegvorlagenPage />
    case 'firmendaten': return <FirmendatenPage />
    case 'unbekannt': return <UnbekannteSeitePage adresse={route.adresse} />
    case 'abmelden':
    case 'launchpad': return <LaunchpadPage ich={ich} />
  }
}
