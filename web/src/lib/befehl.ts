// Was Enter mit der Eingabe im Kopffeld tut, solange kein Vorschlag gewählt ist: Hilfe, Liste mit Suchwort, Kürzel, sonst Nummernsuche.
// Die App führt es aus, das Feld sagt es vorher; beides aus derselben Antwort.
import { listensuche } from './nummern'
import { routeForTcode, type Route } from './router'

export type Befehl =
  | { art: 'hilfe' }
  | { art: 'liste'; route: Route; href: string }
  | { art: 'seite'; route: Route }
  | { art: 'nummer'; nummer: string }

export function befehl(eingabe: string): Befehl {
  const text = eingabe.trim()
  if (text === '?' || text.toLowerCase() === 'hilfe') return { art: 'hilfe' }
  const liste = listensuche(text)
  if (liste) return { art: 'liste', ...liste }
  const route = routeForTcode(text)
  return route ? { art: 'seite', route } : { art: 'nummer', nummer: text }
}

/** „Enter …“ für die Fußzeile der Vorschläge und Vorleser. */
export function enterText(eingabe: string): string {
  const b = befehl(eingabe)
  const text = eingabe.trim()
  // Das Kürzel steht groß da, wie überall; eine Nummer dahinter bleibt, wie sie getippt ist.
  const [, code = '', rest = ''] = /^(?:\/n\s*)?(\S*)\s*(.*)$/i.exec(text) ?? []
  switch (b.art) {
    case 'hilfe': return 'öffnet die Hilfe'
    case 'liste': return `sucht „${rest}“ in ${code.toUpperCase()}`
    case 'seite': return b.route.page === 'launchpad' ? 'öffnet die Startseite' : b.route.page === 'abmelden' ? 'meldet ab' : `öffnet ${[code.toUpperCase(), rest].filter(Boolean).join(' ')}`
    case 'nummer': return `sucht „${text}“ als Nummer`
  }
}
