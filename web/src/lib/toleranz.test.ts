import { describe, expect, it } from 'vitest'
import { alsFelder, ausFeldern, liesToleranz, toleranzText } from './toleranz'

describe('Dickentoleranz', () => {
  it.each([
    ['0,3', '± 0,3'], ['± 0,3', '± 0,3'], ['+/-0,3', '± 0,3'], ['0,3 mm', '± 0,3'], ['-0/+4', '−0/+4'], ['0/+0,2', '−0/+0,2'], ['0 / +0,2 mm', '−0/+0,2'], ['+0,2/0', '−0/+0,2'], ['0/-0,2', '−0,2/+0'], ['-0,2/0', '−0,2/+0'], ['−0/+0,5', '−0/+0,5'], ['- 0,1 / + 0,3', '−0,1/+0,3'], ['+0,5/-0', '−0/+0,5'], ['+0/-0,4', '−0,4/+0'], ['-0,2/+0,2', '± 0,2'],
  ])('%s heißt %s', (text, erwartet) => {
    const t = liesToleranz(text)
    expect(t && toleranzText(t)).toBe(erwartet)
    // Was angezeigt wird, lässt sich wieder einlesen und übersteht den Weg über die Schnittstelle.
    expect(liesToleranz(erwartet)).toEqual(t)
    const f = alsFelder(t)
    expect(ausFeldern(f.dickentoleranzMm, f.dickentoleranzMinusMm)).toEqual(t)
  })
  it.each(['', '0', '-0/+0', '-0,3', '0.3', 'fein', '-0,1/-0,3', '0,1/0,3', '0/0', '0/0,2'])('„%s“ ist keine Toleranz', (text) => expect(liesToleranz(text)).toBeNull())
})
