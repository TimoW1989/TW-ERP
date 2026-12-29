// Gespeicherte Anmeldungen der E2E- und Visual-Tests: je Rolle ein Demobenutzer im Mandanten 900.
// global-setup.ts meldet jeden einmal je Lauf an; ohne Datenbank (Gast-Modus in Development) bleiben die Dateien leer.
import path from 'node:path'

export const ROLLEN = {
  system: { anmeldename: 'demo.system', passwort: 'Demo-System-900!' },
  admin: { anmeldename: 'demo.admin', passwort: 'Demo-Admin-900!' },
  kalkulator: { anmeldename: 'demo.kalkulator', passwort: 'Demo-Kalkulator-900!' },
  av: { anmeldename: 'demo.av', passwort: 'Demo-AV-900-Plan!' },
  vertrieb: { anmeldename: 'demo.vertrieb', passwort: 'Demo-Vertrieb-900!' },
  werker: { anmeldename: 'demo.werker', passwort: 'Demo-Werker-900!' },
  lesen: { anmeldename: 'demo.lesen', passwort: 'Demo-Lesen-900-ok!' },
} as const
export type Rollenname = keyof typeof ROLLEN

/** Je Port eigene Dateien: Zwei Läufe nebeneinander (tools/bilder.mjs) haben verschiedene Hosts und Sitzungen. */
export const authDatei = (rolle: Rollenname) => path.join('test-results', `.auth${process.env.TW_E2E_PORT ? `-${process.env.TW_E2E_PORT}` : ''}`, `${rolle}.json`)
