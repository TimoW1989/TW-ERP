import { useEffect, useState } from 'react'
import { hrefFor, parseHash, type Route } from './router'

/** Aktuelle Route aus location.hash; navigate() setzt den Hash. */
export function useRoute(): [Route, (r: Route) => void] {
  const [route, setRoute] = useState<Route>(() => parseHash(window.location.hash))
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
