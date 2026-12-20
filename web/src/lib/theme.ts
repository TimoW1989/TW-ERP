// Thema Hell/Dunkel: data-theme auf <html>, UI5-Thema, Wahl in localStorage.

export type Theme = 'light' | 'dark'
export const THEME_KEY = 'tw-erp.theme'
export const UI5_THEMES: Readonly<Record<Theme, string>> = { light: 'sap_horizon', dark: 'sap_horizon_dark' }

export function loadTheme(storage: Pick<Storage, 'getItem'> | undefined): Theme {
  try {
    return storage?.getItem(THEME_KEY) === 'dark' ? 'dark' : 'light'
  } catch {
    return 'light'
  }
}

export function saveTheme(storage: Pick<Storage, 'setItem'> | undefined, theme: Theme): void {
  try {
    storage?.setItem(THEME_KEY, theme)
  } catch {
    // Speicher gesperrt – Wahl gilt nur für diese Sitzung
  }
}
