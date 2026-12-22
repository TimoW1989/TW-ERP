import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { setTheme as setUi5Theme } from '@ui5/webcomponents-base/dist/config/Theme.js'
import { ShellBar, ToggleButton } from '@ui5/webcomponents-react'
import { ApiError, beiAbmeldung, getIch, getSystem, type Ich, type SystemInfo } from './lib/api'
import { umgebungsanzeige } from './lib/umgebung'
import { abmelden, beiSitzungsaenderung, darf, mandantWechseln, sitzungGeaendert } from './lib/benutzer'
import { BerechtigungenProvider } from './lib/berechtigungen'
import { berechtigungFuer, routeForTcode, tcodeFuer, type Route } from './lib/router'
import { saveTheme, UI5_THEMES, type Theme } from './lib/theme'
import { verwirfUngesichertes } from './lib/ungesichert'
import { useRoute } from './lib/useRoute'
import { VerlassenDialog } from './components/VerlassenDialog'
import { ArbeitsplaetzePage } from './pages/ArbeitsplaetzePage'
import { ArbeitsplatzEinstiegPage } from './pages/ArbeitsplatzEinstiegPage'
import { ArbeitsplatzPage } from './pages/ArbeitsplatzPage'
import { BetriebskalenderPage } from './pages/BetriebskalenderPage'
import { KalkulationenPage } from './pages/KalkulationenPage'
import { KapazitaetsuebersichtPage } from './pages/KapazitaetsuebersichtPage'
import { KalkulationPage } from './pages/KalkulationPage'
import { SchnittwertePage } from './pages/SchnittwertePage'
import { SchemataPage } from './pages/SchemataPage'
import { SchemaPage } from './pages/SchemaPage'
import { SchichtmodellePage } from './pages/SchichtmodellePage'
import { LaunchpadPage } from './pages/LaunchpadPage'
import { AnmeldungPage } from './pages/AnmeldungPage'
import { BenutzerlistePage, BenutzerPage } from './pages/BenutzerPage'
import { KeineBerechtigungPage } from './pages/KeineBerechtigungPage'
import { MandantenPage } from './pages/MandantenPage'
import { EinheitenPage } from './pages/EinheitenPage'
import { WerkstoffePage } from './pages/WerkstoffePage'
import { WerkstoffPage } from './pages/WerkstoffPage'
import { ChargenlistePage } from './pages/ChargenlistePage'
import { ChargePage } from './pages/ChargePage'
import { VerwendungsnachweisPage } from './pages/VerwendungsnachweisPage'
import { BetriebsmittellistePage } from './pages/BetriebsmittellistePage'
import { BetriebsmittelPage } from './pages/BetriebsmittelPage'
import { EnergiepreisePage } from './pages/EnergiepreisePage'
import { ArtikellistePage } from './pages/ArtikellistePage'
import { ArtikelPage } from './pages/ArtikelPage'
import { PasswortPage } from './pages/PasswortPage'
import { RollenlistePage, RollePage } from './pages/RollenPage'

/** laden → abgemeldet (Anmeldeseite) oder angemeldet; nach 401 „abgemeldet“, die Seite bleibt mit ihren Eingaben stehen. */
type Sitzung = { zustand: 'laden' } | { zustand: 'abgemeldet' } | { zustand: 'angemeldet'; ich: Ich }

export function App({ initialTheme }: { initialTheme: Theme }) {
  const [route, navigate, verlassenfrage, vorVerlassen] = useRoute()
  const [theme, setTheme] = useState<Theme>(initialTheme)
  const [system, setSystem] = useState<SystemInfo | null>(null)
  const [systemError, setSystemError] = useState<string | null>(null)
  const [sitzung, setSitzung] = useState<Sitzung>({ zustand: 'laden' })
  /** Zuletzt angemeldeter Benutzer: nach Ablauf bleibt die Seite (verdeckt) erhalten, bis er sich wieder anmeldet. */
  const [zuletzt, setZuletzt] = useState<Ich | null>(null)
  const [tcode, setTcode] = useState('')
  const [tcodeError, setTcodeError] = useState<string | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    const fehler = (e: unknown) => { if (!ctrl.signal.aborted) setSystemError(e instanceof Error ? e.message : String(e)) }
    getSystem(ctrl.signal).then(setSystem, fehler)
    getIch(ctrl.signal).then(
      (ich) => { setZuletzt(ich); setSitzung({ zustand: 'angemeldet', ich }) },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) setSitzung({ zustand: 'abgemeldet' })
        else fehler(e)
      })
    return () => ctrl.abort()
  }, [])

  useEffect(() => beiAbmeldung(() => setSitzung({ zustand: 'abgemeldet' })), [])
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
    setZuletzt(ich)
    setSitzung({ zustand: 'angemeldet', ich })
    sitzungGeaendert()
    // Anderer Benutzer oder Mandant: verdeckte Seite gehört nicht mehr dazu.
    if (anderer) {
      verwirfUngesichertes()
      window.location.reload()
    }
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
      setSystemError(e instanceof Error ? e.message : String(e))
    }
  }, [])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    void setUi5Theme(UI5_THEMES[theme])
    saveTheme(window.localStorage, theme)
  }, [theme])

  const ich = sitzung.zustand === 'angemeldet' ? sitzung.ich : null
  const onTcodeKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return
    const r = routeForTcode(tcode)
    if (!r) {
      setTcodeError(`Transaktion ${tcode.trim() || '(leer)'} gibt es nicht.`)
      return
    }
    const noetig = berechtigungFuer(r)
    if (noetig && ich && !darf(ich, noetig)) {
      setTcodeError(`Keine Berechtigung für ${tcodeFuer(r) ?? tcode.trim().toUpperCase()} (fehlt: ${noetig}).`)
      return
    }
    setTcodeError(null)
    setTcode('')
    if (r.page === 'abmelden') vorVerlassen(() => void abmelde())
    else navigate(r)
  }

  const mandant = ich ? `Mandant ${ich.mandant.nummer} · ${ich.mandant.name}` : undefined
  const umgebung = umgebungsanzeige(system)

  return (
    <div className="tw-app">
      <ShellBar
        className="tw-shellbar"
        primaryTitle="TW-ERP"
        secondaryTitle={mandant}
        accessibilityAttributes={{ logo: { name: ['TW-ERP', mandant].filter(Boolean).join(' ') } }}
        onLogoClick={() => navigate({ page: 'launchpad' })}
        content={[
          umgebung.chip ? (
            <span key="umgebung" className="tw-shell-umgebung" data-hide-order="4" title="Produktivumgebung">
              {umgebung.chip}
            </span>
          ) : null,
          umgebung.hinweis ? (
            <span key="umgebung-dev" role="note" className="tw-shell-umgebung-dev" data-umgebung="dev" data-hide-order="4" title="Entwicklungsumgebung: Prüfumgebung, keine echten Daten">
              {umgebung.hinweis}
            </span>
          ) : null,
          ich?.mandant.istDemo ? (
            <span key="demo" className="tw-shell-demo" data-hide-order="2" title="Demo-Mandant: Daten sind Beispiele">
              DEMO
            </span>
          ) : null,
          ich ? <span key="tcode" className="tw-shell-tcode-wrap" data-hide-order="1">
            <input
              className="tw-shell-input tw-shell-tcode"
              aria-label="Transaktionscode"
              placeholder="/n …"
              value={tcode}
              spellCheck={false}
              autoComplete="off"
              aria-invalid={tcodeError ? true : undefined}
              aria-describedby={tcodeError ? 'tcode-error' : undefined}
              onChange={(e) => setTcode(e.target.value)}
              onKeyDown={onTcodeKey}
            />
          </span> : null,
          <ToggleButton
            key="theme"
            className="tw-theme-toggle"
            data-hide-order="3"
            pressed={theme === 'dark'}
            design="Transparent"
            onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
          >
            Dunkle Darstellung
          </ToggleButton>,
        ]}
      />
      {/* Dev: Linie in der Warnfarbe unter der Kopfleiste, vor und nach der Anmeldung auf jeder Seite. */}
      {system?.umgebung === 'dev' ? <div className="tw-shell-linie" data-umgebung="dev" aria-hidden="true" /> : null}
      {/* Benutzermenü neben (nicht in) der ShellBar: UI5 blendet Inhalte ohne feste Breite sonst aus. */}
      {ich ? <Benutzermenue ich={ich} onPasswort={() => navigate({ page: 'passwort' })} onMandant={(n) => vorVerlassen(() => void wechsle(n))} onAbmelden={() => vorVerlassen(() => void abmelde())} /> : null}
      {tcodeError ? (
        <div id="tcode-error" role="alert" className="tw-strip tw-strip-negative tw-strip-shell">
          {tcodeError}
        </div>
      ) : null}
      {systemError ? (
        <div role="alert" className="tw-strip tw-strip-negative tw-strip-shell">
          {systemError}
        </div>
      ) : null}
      {sitzung.zustand === 'abgemeldet' ? (
        <main className="tw-main">
          {zuletzt ? <div role="status" className="tw-strip tw-strip-negative tw-strip-shell">Sitzung beendet. Bitte erneut anmelden; Ihre Eingaben bleiben erhalten.</div> : null}
          <AnmeldungPage system={system} onAngemeldet={angemeldet} />
        </main>
      ) : null}
      {verlassenfrage ? <VerlassenDialog frage={verlassenfrage} /> : null}
      {/* Nach Ablauf der Sitzung bleibt die Seite verdeckt stehen, damit ungesicherte Eingaben nicht verloren gehen. */}
      {zuletzt ? (
        <BerechtigungenProvider ich={ich ?? zuletzt}>
          <main className="tw-main" hidden={sitzung.zustand !== 'angemeldet'}>
            {zuletzt.benutzer.passwortWechselNoetig || ich?.benutzer.passwortWechselNoetig
              ? <PasswortPage ich={ich ?? zuletzt} onGeaendert={angemeldet} />
              : seite(route, navigate, system, ich ?? zuletzt, angemeldet)}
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

function seite(route: Route, navigate: (r: Route) => void, system: SystemInfo | null, ich: Ich, angemeldet: (ich: Ich) => void) {
  // Direktaufruf ohne Recht (Lesezeichen, Link): Seite mit fehlendem Schlüssel statt leerer Seite und 403-Meldungen.
  const noetig = berechtigungFuer(route)
  if (noetig && !darf(ich, noetig)) return <KeineBerechtigungPage tcode={tcodeFuer(route)} schluessel={noetig} />
  switch (route.page) {
    // Anlegen (KA01) und Bearbeiten (KA02) sind dieselbe Seite: nach dem Anlegen wechselt nur die Adresse.
    case 'kalkulation': return <KalkulationPage key="kalkulation" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'kalkulation-bearbeiten': return <KalkulationPage key="kalkulation" nummer={route.nummer} onOpen={navigate} />
    case 'kalkulationen': return <KalkulationenPage onOpen={navigate} />
    case 'arbeitsplaetze': return <ArbeitsplaetzePage onOpen={navigate} />
    // Anlegen und Ändern sind dieselbe Seite: nach dem Anlegen wechselt nur die Adresse, Meldung und Formular bleiben.
    case 'arbeitsplatz': return <ArbeitsplatzPage key="arbeitsplatz" nummer={route.nummer} onOpen={navigate} />
    case 'arbeitsplatz-anlegen': return <ArbeitsplatzPage key="arbeitsplatz" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'arbeitsplatz-einstieg': return <ArbeitsplatzEinstiegPage onOpen={navigate} />
    case 'betriebskalender': return <BetriebskalenderPage onOpen={navigate} />
    case 'schichtmodelle': return <SchichtmodellePage onOpen={navigate} />
    case 'schnittwerte': return <SchnittwertePage />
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
    case 'einheiten': return <EinheitenPage onOpen={navigate} />
    case 'werkstoffe': return <WerkstoffePage onOpen={navigate} />
    case 'werkstoff': return <WerkstoffPage key="werkstoff" nummer={route.nummer} onOpen={navigate} />
    case 'werkstoff-anlegen': return <WerkstoffPage key="werkstoff" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'artikelliste': return <ArtikellistePage onOpen={navigate} />
    case 'artikel': return <ArtikelPage key={route.nurAnzeigen ? 'artikel-anzeigen' : 'artikel'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'artikel-anlegen': return <ArtikelPage key="artikel" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'chargen': return <ChargenlistePage key={route.nurAnzeigen ? 'msc3' : 'msc2'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'charge': return <ChargePage key={route.nurAnzeigen ? 'charge-anzeigen' : 'charge'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'charge-anlegen': return <ChargePage key="charge" nummer={null} eltern={route.eltern} onOpen={navigate} />
    case 'betriebsmittelliste': return <BetriebsmittellistePage key={route.nurAnzeigen ? 'cf03' : 'cf02'} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'betriebsmittel': return <BetriebsmittelPage key={route.nurAnzeigen ? 'bm-anzeigen' : 'bm'} nummer={route.nummer} nurAnzeigen={route.nurAnzeigen} onOpen={navigate} />
    case 'betriebsmittel-anlegen': return <BetriebsmittelPage key="bm" nummer={null} vorlage={route.vorlage} onOpen={navigate} />
    case 'energiepreise': return <EnergiepreisePage />
    case 'verwendung': return <VerwendungsnachweisPage nummer={route.nummer} onOpen={navigate} />
    case 'abmelden':
    case 'launchpad': return <LaunchpadPage version={system?.version ?? null} ich={ich} onOpen={navigate} />
  }
}
