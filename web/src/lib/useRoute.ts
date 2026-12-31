import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { hrefFor, istAnlegen, naechsteSeite, parseHash, startRoute, type Route, type Seitenstand } from './router'
import { hatUngesichertes, verwirfUngesichertes } from './ungesichert'

/** Startroute; ?t=KA03 wird zu #/kalkulationen umgeschrieben (Zurück-Taste und Lesezeichen bleiben sauber). */
function anfang(): Route {
  const { route, umschreiben } = startRoute(window.location.search, window.location.hash)
  if (umschreiben) window.history.replaceState(window.history.state, '', `${window.location.pathname}${hrefFor(route)}`)
  return route
}

/** Rückfrage vor dem Verlassen einer Seite mit ungesicherten Änderungen; null = keine offen. */
export interface Verlassenfrage { verlassen: () => void; bleiben: () => void }

/** Laufende Nummer des Verlaufseintrags (history.state): daran erkennt hashchange „Zurück“ und „Vorwärts“. */
const eintragsnummer = (): number | null => {
  const s = window.history.state as { tw?: unknown } | null
  return typeof s?.tw === 'number' ? s.tw : null
}
const nummeriere = (n: number) => window.history.replaceState({ tw: n }, '')

/**
 * Stand im Verlauf, ab dem Laden des Skripts verfolgt und nicht erst, wenn React steht: Texte und Thema laden vorher nach, und ein
 * Wechsel der Adresse in dieser Lücke (Link, Lesezeichen) ließ den Eintrag davor ohne Nummer. „Zurück“ dorthin sah dann wie ein neuer
 * Link aus und sprang noch einen Eintrag weiter zurück – aus der Anwendung hinaus, ohne Rückfrage.
 */
const verlauf = { position: 0, verfolgt: false }

/** Neuer Eintrag (Link, Adresszeile) bekommt die nächste Nummer, bekannter setzt die Position. */
function merke() {
  const nummer = eintragsnummer()
  verlauf.position = nummer ?? verlauf.position + 1
  if (nummer === null) nummeriere(verlauf.position)
}

/**
 * Beim Start (main.tsx) vor allem anderen: aktuellen Eintrag übernehmen; bis useRoute steht, zählt dieser Hörer weiter. Ist der Eintrag beim zweiten Aufruf
 * (useRoute) ohne Nummer, hat die Adresse gerade gewechselt und ihr hashchange steht noch aus: Er ist neu und bekommt nicht die Nummer des vorigen.
 */
export function verfolgeVerlauf(): void {
  const nummer = eintragsnummer()
  if (nummer !== null) verlauf.position = nummer
  else nummeriere(verlauf.verfolgt ? ++verlauf.position : verlauf.position)
  verlauf.verfolgt = true
  window.addEventListener('hashchange', merke)
}

/**
 * Aktuelle Route aus location.hash; navigate() setzt den Hash. Vor jedem Seitenwechsel mit ungesicherten Änderungen
 * (lib/ungesichert) steht die Rückfrage, auch bei Links und Zurück/Vorwärts im Browser; der dritte Wert zeigt sie an.
 * `vorVerlassen(aktion)` stellt dieselbe Frage vor anderen Aktionen (Abmelden, Mandant wechseln).
 * Der letzte Wert zählt die Seitenaufrufe (naechsteSeite): App baut die Seite mit jedem neu auf. `navigate(r, true)` ruft nur die Seite, die den
 * Satz eben angelegt hat; sie bleibt stehen.
 */
export function useRoute(): [Route, (r: Route, angelegt?: boolean) => void, Verlassenfrage | null, (aktion: () => void) => void, number] {
  const [{ route, folge }, setSeite] = useState<Seitenstand>(() => ({ route: anfang(), folge: 0 }))
  /** Adresse der gezeigten Seite: Das hashchange zu navigate kommt nach und ist kein weiterer Aufruf. */
  const gezeigt = useRef<string | null>(null)
  /** Gewünschte Aktion; geprüft erst nach dem Rendern, wenn die Seite ihren Stand (z. B. „gerade gesichert“) gemeldet hat. */
  const [wunsch, setWunsch] = useState<{ aktion: () => void } | null>(null)
  const [frage, setFrage] = useState<{ aktion: () => void } | null>(null)
  /** Eigenes Zurückspringen nach einem abgefangenen Wechsel: das nächste hashchange gehört dazu. */
  const uebergehen = useRef(false)

  const vorVerlassen = useCallback((aktion: () => void) => setWunsch({ aktion }), [])

  useEffect(() => {
    if (!wunsch) return
    // eslint-disable-next-line react-hooks/set-state-in-effect -- die Prüfung braucht den Stand nach dem Rendern der Seite
    setWunsch(null)
    if (hatUngesichertes()) setFrage(wunsch)
    else wunsch.aktion()
  }, [wunsch])

  useLayoutEffect(() => {
    // Ab hier entscheidet der eigene Hörer, ob ein Wechsel gilt; bis dahin hat verfolgeVerlauf gezählt.
    verfolgeVerlauf()
    window.removeEventListener('hashchange', merke)

    const onHash = () => {
      if (uebergehen.current) {
        uebergehen.current = false
        return
      }
      // Nachlauf zu navigate: Die Seite steht schon da. Was auf ihr noch offen ist (Dateien nach dem Anlegen), wird nicht verlassen.
      if (window.location.hash === gezeigt.current) { merke(); return }
      const nummer = eintragsnummer()
      const schritt = nummer === null ? 1 : nummer - verlauf.position
      if (hatUngesichertes() && schritt !== 0) {
        // Adresse zurückstellen und fragen; „Verlassen“ wiederholt den Schritt (Link neu setzen, sonst im Verlauf gehen).
        const ziel = window.location.hash
        uebergehen.current = true
        window.history.go(-schritt)
        setFrage({ aktion: () => { if (nummer === null) window.location.hash = ziel; else window.history.go(schritt) } })
        return
      }
      merke()
      const adresse = window.location.hash
      gezeigt.current = adresse
      setSeite((alt) => naechsteSeite(alt, parseHash(adresse)))
    }
    // Tab schließen, neu laden, fremde Adresse: Rückfrage des Browsers (Text legt der Browser fest).
    const onUnload = (e: BeforeUnloadEvent) => { if (hatUngesichertes()) e.preventDefault() }
    window.addEventListener('hashchange', onHash)
    window.addEventListener('beforeunload', onUnload)
    return () => {
      window.removeEventListener('hashchange', onHash)
      window.removeEventListener('beforeunload', onUnload)
    }
  }, [])

  const navigate = useCallback((r: Route, angelegt = false) => {
    const href = hrefFor(r)
    const zeige = () => setSeite((alt) => naechsteSeite(alt, r, angelegt))
    if (window.location.hash !== href) vorVerlassen(() => { window.location.hash = href; gezeigt.current = window.location.hash; zeige() })
    // Anlegen noch einmal aufgerufen: leer von vorn, nach der Rückfrage zu ungesicherten Eingaben.
    else if (istAnlegen(r)) vorVerlassen(zeige)
    else zeige()
  }, [vorVerlassen])

  const verlassenfrage: Verlassenfrage | null = frage && {
    verlassen: () => { setFrage(null); verwirfUngesichertes(); frage.aktion() },
    bleiben: () => setFrage(null),
  }
  return [route, navigate, verlassenfrage, vorVerlassen, folge]
}
