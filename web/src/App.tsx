import { useEffect, useState, type KeyboardEvent } from 'react'
import { setTheme as setUi5Theme } from '@ui5/webcomponents-base/dist/config/Theme.js'
import { ShellBar, ToggleButton } from '@ui5/webcomponents-react'
import { getSystem, type SystemInfo } from './lib/api'
import { routeForTcode, type Route } from './lib/router'
import { saveTheme, UI5_THEMES, type Theme } from './lib/theme'
import { useRoute } from './lib/useRoute'
import { ArbeitsplaetzePage } from './pages/ArbeitsplaetzePage'
import { ArbeitsplatzEinstiegPage } from './pages/ArbeitsplatzEinstiegPage'
import { ArbeitsplatzPage } from './pages/ArbeitsplatzPage'
import { BetriebskalenderPage } from './pages/BetriebskalenderPage'
import { KalkulationenPage } from './pages/KalkulationenPage'
import { KapazitaetsuebersichtPage } from './pages/KapazitaetsuebersichtPage'
import { KalkulationPage } from './pages/KalkulationPage'
import { SchnittwertePage } from './pages/SchnittwertePage'
import { SchichtmodellePage } from './pages/SchichtmodellePage'
import { LaunchpadPage } from './pages/LaunchpadPage'

export function App({ initialTheme }: { initialTheme: Theme }) {
  const [route, navigate] = useRoute()
  const [theme, setTheme] = useState<Theme>(initialTheme)
  const [system, setSystem] = useState<SystemInfo | null>(null)
  const [systemError, setSystemError] = useState<string | null>(null)
  const [tcode, setTcode] = useState('')
  const [tcodeError, setTcodeError] = useState<string | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    getSystem(ctrl.signal).then(setSystem, (e: unknown) => {
      if (!ctrl.signal.aborted) setSystemError(e instanceof Error ? e.message : String(e))
    })
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    void setUi5Theme(UI5_THEMES[theme])
    saveTheme(window.localStorage, theme)
  }, [theme])

  const onTcodeKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return
    const r = routeForTcode(tcode)
    if (!r) {
      setTcodeError(`Transaktion ${tcode.trim() || '(leer)'} gibt es nicht.`)
      return
    }
    setTcodeError(null)
    setTcode('')
    navigate(r)
  }

  const mandant = system ? `Mandant ${system.mandant.nummer} · ${system.mandant.name}` : undefined

  return (
    <div className="tw-app">
      <ShellBar
        className="tw-shellbar"
        primaryTitle="TW-ERP"
        secondaryTitle={mandant}
        accessibilityAttributes={{ logo: { name: ['TW-ERP', mandant].filter(Boolean).join(' ') } }}
        onLogoClick={() => navigate({ page: 'launchpad' })}
        content={[
          system?.mandant.istDemo ? (
            <span key="demo" className="tw-shell-demo" data-hide-order="2" title="Demo-Mandant: Daten sind Beispiele">
              DEMO
            </span>
          ) : null,
          <span key="tcode" className="tw-shell-tcode-wrap" data-hide-order="1">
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
          </span>,
          <ToggleButton
            key="theme"
            className="tw-theme-toggle"
            data-hide-order="3"
            pressed={theme === 'dark'}
            design="Transparent"
            onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
          >
            Dunkel
          </ToggleButton>,
        ]}
      />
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
      <main className="tw-main">
        {seite(route, navigate, system)}
      </main>
    </div>
  )
}

function seite(route: Route, navigate: (r: Route) => void, system: SystemInfo | null) {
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
    case 'kapazitaet': return <KapazitaetsuebersichtPage onOpen={navigate} />
    case 'launchpad': return <LaunchpadPage system={system} onOpen={navigate} />
  }
}
