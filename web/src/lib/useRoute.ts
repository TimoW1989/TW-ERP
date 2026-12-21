import { useEffect, useState } from 'react'
import { hrefFor, parseHash, startRoute, type Route } from './router'

/** Startroute; ?t=KA03 wird zu #/kalkulationen umgeschrieben (Zurück-Taste und Lesezeichen bleiben sauber). */
function anfang(): Route {
  const { route, umschreiben } = startRoute(window.location.search, window.location.hash)
  if (umschreiben) window.history.replaceState(null, '', `${window.location.pathname}${hrefFor(route)}`)
  return route
}

/** Aktuelle Route aus location.hash; navigate() setzt den Hash. */
export function useRoute(): [Route, (r: Route) => void] {
  const [route, setRoute] = useState<Route>(anfang)
  useEffect(() => {
    const onHash = () => setRoute(parseHash(window.location.hash))
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [])
  const navigate = (r: Route) => {
    const href = hrefFor(r)
    if (window.location.hash !== href) window.location.hash = href
    setRoute(r)
  }
  return [route, navigate]
}
