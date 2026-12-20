// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { Figure } from './Figure'

afterEach(cleanup)

describe('Figure', () => {
  it('zeigt Beschriftung, Wert und Einheit wie der ObjectHeader', () => {
    render(<Figure label="Verkaufspreis je Stück" value="25,03" unit="€" emphasized />)
    const group = screen.getByRole('group', { name: 'Verkaufspreis je Stück' })
    expect(group.className).toBe('tw-figure tw-figure-emph')
    expect(group.querySelector('.tw-figure-label')?.textContent).toBe('Verkaufspreis je Stück')
    expect(group.querySelector('.tw-figure-unit')?.textContent).toBe('€')
    expect(group.querySelector('.tw-figure-value')?.textContent).toBe('25,03\u00A0€')
  })
  it('ohne Einheit nur der Wert, ohne Hervorhebung', () => {
    render(<Figure label="Losgröße" value="–" />)
    const group = screen.getByRole('group', { name: 'Losgröße' })
    expect(group.className).toBe('tw-figure')
    expect(group.querySelector('.tw-figure-unit')).toBeNull()
    expect(group.querySelector('.tw-figure-value')?.textContent).toBe('–')
  })
})
