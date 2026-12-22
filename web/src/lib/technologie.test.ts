import { describe, expect, it } from 'vitest'
import type { Technologie } from './api'
import { mitHaupttechnologie, mitWeiterer, technologieText } from './technologie'

const katalog: Technologie[] = [{ kennung: 'drehen', bezeichnung: 'Drehen' }, { kennung: 'fraesen', bezeichnung: 'Fräsen' }, { kennung: 'bohren', bezeichnung: 'Bohren' }, { kennung: 'sonstige', bezeichnung: 'Sonstige' }]

describe('Technologien am Arbeitsplatz', () => {
  it('zeigt Bezeichnungen, unbekannte Kennungen als solche und nichts, wenn sie fehlen', () => {
    expect(technologieText(['fraesen', 'x'], katalog)).toBe('Fräsen, x')
    expect(technologieText([], katalog)).toBe('')
  })
  it('stellt die Haupttechnologie nach vorn und behält die weiteren', () => {
    expect(mitHaupttechnologie(['drehen', 'fraesen'], 'bohren')).toEqual(['bohren', 'fraesen'])
    expect(mitHaupttechnologie(['drehen', 'fraesen'], 'fraesen')).toEqual(['fraesen'])
    expect(mitHaupttechnologie(['drehen', 'fraesen'], '')).toEqual([])
    expect(mitHaupttechnologie(['drehen', 'fraesen'], 'sonstige')).toEqual(['sonstige'])
  })
  it('wählt weitere in Katalogreihenfolge an und ab', () => {
    expect(mitWeiterer(['fraesen', 'bohren'], 'drehen', true, katalog)).toEqual(['fraesen', 'drehen', 'bohren'])
    expect(mitWeiterer(['fraesen', 'drehen', 'bohren'], 'drehen', false, katalog)).toEqual(['fraesen', 'bohren'])
    expect(mitWeiterer([], 'drehen', true, katalog)).toEqual([])
  })
})
