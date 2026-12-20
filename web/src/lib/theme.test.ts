import { describe, expect, it, vi } from 'vitest'
import { loadTheme, saveTheme, THEME_KEY, UI5_THEMES } from './theme'

describe('Thema', () => {
  it('liest dark, sonst light', () => {
    expect(loadTheme({ getItem: () => 'dark' })).toBe('dark')
    expect(loadTheme({ getItem: () => 'light' })).toBe('light')
    expect(loadTheme({ getItem: () => null })).toBe('light')
    expect(loadTheme({ getItem: () => 'blau' })).toBe('light')
    expect(loadTheme(undefined)).toBe('light')
  })
  it('gesperrter Speicher fällt auf light zurück', () => {
    expect(loadTheme({ getItem: () => { throw new Error('gesperrt') } })).toBe('light')
    expect(() => saveTheme({ setItem: () => { throw new Error('gesperrt') } }, 'dark')).not.toThrow()
  })
  it('speichert unter festem Schlüssel', () => {
    const setItem = vi.fn()
    saveTheme({ setItem }, 'dark')
    expect(setItem).toHaveBeenCalledWith(THEME_KEY, 'dark')
    expect(THEME_KEY).toBe('tw-erp.theme')
  })
  it('UI5-Themen', () => {
    expect(UI5_THEMES).toEqual({ light: 'sap_horizon', dark: 'sap_horizon_dark' })
  })
})
