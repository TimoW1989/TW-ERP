// @vitest-environment jsdom
import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { Elementskizze } from './Elementskizze'

afterEach(cleanup)

const FRAESEN = ['planfraesen', 'schulterfraesen', 'konturfraesen', 'tasche', 'kreistasche', 'nutfraesen', 'kantenfase']

describe('Prinzipskizze je Element', () => {
  it.each(FRAESEN)('%s: Werkstück und Abtrag, ohne Drehachse', (typ) => {
    const { container } = render(<Elementskizze typ={typ} aktiv={null} />)
    expect(container.querySelector('.tw-sk-part')).not.toBeNull()
    expect(container.querySelector('.tw-sk-cut')).not.toBeNull()
    expect(container.querySelector('.tw-sk-axis')).toBeNull()
    expect(container.querySelectorAll('.tw-sk-dim').length).toBeGreaterThan(0)
  })
  it('Drehelemente haben die Achse; das Maß mit Fokus ist hervorgehoben', () => {
    const { container } = render(<Elementskizze typ="laengsdrehen" aktiv="laenge" />)
    expect(container.querySelector('.tw-sk-axis')).not.toBeNull()
    expect(container.querySelector('.tw-sk-dim-active text')?.textContent).toBe('Länge')
  })
  it('Schwenken und Planzeit haben keine Skizze', () => {
    expect(render(<Elementskizze typ="anstellen" aktiv={null} />).container.innerHTML).toBe('')
  })
})
