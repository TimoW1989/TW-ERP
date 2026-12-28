import { istGeteilt, restmenge, restStelle, teileAuf, teileVon, type Auftragsposition, type Teilform } from '../../lib/auftrag'
import { formatDate } from '../../lib/datum'
import { feldwert } from '../../lib/format'

/** Mengen und Wunschtermine der Teillieferungen einer Position. Die letzte trägt immer den Rest, so geht die Summe auf. */
export function Teilfelder({ teile, menge, wunschtermin, einheit, name, falsch, onAendern }: {
  teile: Teilform[] | null
  /** Menge der ganzen Position, wie sie im Feld steht. */
  menge: string
  wunschtermin: string
  einheit: string
  name: string
  falsch?: boolean
  onAendern: (teile: Teilform[] | null) => void
}) {
  if (!teile || !istGeteilt(teile)) return <button type="button" className="tw-link" aria-label={`In Teillieferungen aufteilen, ${name}`} onClick={() => onAendern(teileAuf(teile, wunschtermin, teile?.[0]?.nummer ?? null))}>In Teillieferungen aufteilen</button>
  const rest = restStelle(teile)
  const bleibt = restmenge(menge, teile)
  const setze = (i: number, teil: Partial<Teilform>) => onAendern(teile.map((t, j) => (j === i ? { ...t, ...teil } : t)))
  return (
    <div className="tw-vo-teile" role="group" aria-label={`Teillieferungen, ${name}`}>
      {teile.map((t, i) => {
        const wer = `${i + 1}. Teillieferung, ${name}`
        return (
          <div key={t.nummer ?? `neu${i}`} className="tw-vo-teil">
            <span className="tw-label">{`${i + 1}.`}</span>
            {t.erledigt ? <span>{`${t.menge} ${einheit}, geliefert`}</span> : i === rest ? <span>{`Rest: ${Number.isNaN(bleibt) ? '–' : feldwert(bleibt) || '0'} ${einheit}`}</span>
              : <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Menge, ${wer}`} aria-invalid={falsch || undefined} value={t.menge} onChange={(e) => setze(i, { menge: e.target.value })} />}
            {t.erledigt ? null : <input type="date" className="tw-input-cell" aria-label={`Wunschtermin, ${wer}`} value={t.wunschtermin} onChange={(e) => setze(i, { wunschtermin: e.target.value })} />}
            {t.geliefert > 0 ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${wer} entfernen`} onClick={() => onAendern(teile.filter((x) => x !== t))}>×</button>}
          </div>
        )
      })}
      <button type="button" className="tw-link" onClick={() => onAendern(teileAuf(teile, '', null))}>Noch eine Teillieferung</button>
    </div>
  )
}

/** Was wann kommt und was davon schon geliefert ist; steht da, sobald es mehr als eine Lieferung gibt. */
export function Teilstand({ p }: { p: Auftragsposition }) {
  const teile = teileVon(p)
  if (teile.length < 2 && !teile.some((t) => t.geliefert > 0)) return null
  return (
    <ul className="tw-list-plain tw-vo-termine">
      {teile.map((t) => (
        <li key={t.nummer}>
          {teile.length > 1 ? `${feldwert(t.menge)}\u00A0${p.einheitText} ` : ''}
          {teile.length > 1 ? (t.bestaetigterTermin ? `am ${formatDate(t.bestaetigterTermin)}` : t.wunschtermin ? `gewünscht ${formatDate(t.wunschtermin)}` : 'ohne Termin') : ''}
          {t.erledigt ? <span className="tw-caption">{` ${feldwert(t.geliefert)}\u00A0${p.einheitText} geliefert, erledigt`}</span> : t.geliefert > 0 ? <span className="tw-caption">{` ${feldwert(t.geliefert)}\u00A0${p.einheitText} geliefert, ${feldwert(Math.max(0, t.menge - t.geliefert)) || '0'} offen`}</span> : null}
        </li>
      ))}
    </ul>
  )
}
