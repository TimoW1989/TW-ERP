// Reihenfolge wichtig: UI5-Assets (Themen, Übersetzungen) vor allen Komponenten laden.
import '@ui5/webcomponents-react/dist/Assets.js'
import { setDefaultFontLoading } from '@ui5/webcomponents-base/dist/config/Fonts.js'
import { setLanguage } from '@ui5/webcomponents-base/dist/config/Language.js'
import { setTheme } from '@ui5/webcomponents-base/dist/config/Theme.js'
import '@fontsource/ibm-plex-sans/latin-400.css'
import '@fontsource/ibm-plex-sans/latin-500.css'
import '@fontsource/ibm-plex-sans/latin-600.css'
import '@fontsource/ibm-plex-sans/latin-700.css'
import '@fontsource/ibm-plex-mono/latin-400.css'
import '@fontsource/ibm-plex-mono/latin-500.css'
import './styles/tokens.css'
import './styles/ui5-theme.css'
import './styles/app.css'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { ThemeProvider } from '@ui5/webcomponents-react'
import { App } from './App'
import { loadTheme, UI5_THEMES } from './lib/theme'
import { verfolgeVerlauf } from './lib/useRoute'
import { gruppiereZahlenfelder } from './lib/zahlenfeld'

// Vor dem ersten await: Adresswechsel, während Texte und Thema laden, gehören schon zum Verlauf.
verfolgeVerlauf()
gruppiereZahlenfelder()

// Offline auf dem Einzelplatz: keine UI5-Schrift aus dem Netz, IBM Plex kommt aus @fontsource.
setDefaultFontLoading(false)
// Sprache und Thema vor dem ersten Rendern fertig laden: sonst greifen UI5-Komponenten auf noch fehlende Texte zu.
const theme = loadTheme(window.localStorage)
document.documentElement.dataset.theme = theme
await Promise.all([setLanguage('de'), setTheme(UI5_THEMES[theme])])

const root = document.getElementById('root')
if (!root) throw new Error('#root fehlt')
createRoot(root).render(
  <StrictMode>
    <ThemeProvider>
      <App initialTheme={theme} />
    </ThemeProvider>
  </StrictMode>,
)
