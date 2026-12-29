import type { Funktion } from '../../lib/funktionen'
import { hrefFor } from '../../lib/router'
import { IconPlus } from '../Symbole'

/** „+“ an Kachel und Zeile: gleich anlegen, ohne den Umweg über die Liste. */
export function Anlegen({ funktion: { anlegen } }: { funktion: Funktion }) {
  return anlegen ? <a className="tw-neu" href={hrefFor(anlegen.route)} title={`${anlegen.titel} (${anlegen.tcode})`} aria-label={`${anlegen.titel}, ${anlegen.tcode}`}><IconPlus /></a> : null
}
