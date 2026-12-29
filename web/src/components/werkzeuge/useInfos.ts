import { useEffect, useRef, useState } from 'react'

/** Angaben zu eingetragenen Nummern, jede wird einmal geholt; Unbekanntes fehlt einfach. `hole` muss stabil sein (Modulebene). */
export function useInfos<T>(nummern: readonly string[], muster: RegExp, hole: (nummer: string) => Promise<T>): ReadonlyMap<string, T> {
  const [infos, setInfos] = useState<ReadonlyMap<string, T>>(new Map())
  const gefragt = useRef(new Set<string>())
  const offen = [...new Set(nummern.filter((n) => muster.test(n)))].sort().join(' ')
  useEffect(() => {
    const neu = offen.split(' ').filter((n) => n && !gefragt.current.has(n))
    const merker = gefragt.current
    for (const n of neu) {
      merker.add(n)
      hole(n).then((x) => setInfos((alt) => new Map(alt).set(n, x)), () => { merker.delete(n) })
    }
  }, [offen, muster, hole])
  return infos
}
