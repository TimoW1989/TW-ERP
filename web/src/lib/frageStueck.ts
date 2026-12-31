import { parseNumber } from './format'
import { frageText, type Textfrage } from './rueckfrage'

/** Stückzahl von 0 bis `hoechstens` erfragen; null = abgebrochen. */
export const frageStueck = async (frage: Omit<Textfrage, 'zahl' | 'pruefe' | 'maxLength'>, hoechstens: number): Promise<number | null> => {
  const text = await frageText({ ...frage, zahl: true, maxLength: 9, pruefe: (t) => { const n = parseNumber(t); return Number.isInteger(n) && n >= 0 && n <= hoechstens ? null : `Bitte eine ganze Zahl von 0 bis ${hoechstens}.` } })
  return text === null ? null : parseNumber(text)
}
