import { describe, expect, it } from 'vitest'
import protokollfelder from '../../../tests/protokollfelder.json'
import { feldname, hatText, namenZu, protokollwert, protokollzeilen } from './protokoll'

// Die Liste nennt jedes Feld, das der Server protokolliert (Architekturtest Liste_der_Protokollfelder_ist_aktuell).

/** Name aus dem Programm statt Klartext: Umlaut ausgeschrieben, zwei Wörter zusammen, „Id“ oder die Einheit am Ende. */
const roh = (text: string) => /(?:^|[^aeqäAEQ])ue(?!ll)|ae|oe|[Uu]e[bc]|[a-zäöüß][A-ZÄÖÜ]|\bIds?\b| (?:Mm|Am|Von|Min|Kg|Tage|Stunden)$/.test(text.replace(/IdNr|GmbH|zuerst/gi, ''))

describe('Änderungsprotokoll: Klartext für jedes Feld in jedem Modul', () => {
  it.each(Object.entries(protokollfelder))('%s', (objektart, felder) => {
    const namen = namenZu(objektart)
    const ohne: string[] = []
    for (const [feld, werte] of Object.entries(felder)) {
      const text = feldname(feld, namen)
      if (protokollzeilen({ feld, alt: 'x', neu: 'y' }, namen).length === 0) continue
      if (roh(text) || (!hatText(feld, namen) && /[a-zäöü0-9][A-ZÄÖÜ]/.test(feld.slice(feld.lastIndexOf('.') + 1)))) ohne.push(`${feld} → ${text}`)
      for (const w of werte) {
        const wert = protokollwert({ feld, alt: null, neu: w }, 'neu', namen)
        if (roh(wert)) ohne.push(`${feld} = ${w} → ${wert}`)
      }
    }
    expect(ohne).toEqual([])
  })
})
