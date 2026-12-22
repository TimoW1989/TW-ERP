// Entwicklungsstart des Hosts mit Port und Schemapräfix dieser Arbeitskopie, wie die E2E-Tests ihn starten:
//   npm run host        (TW_E2E_PORT, TW_E2E_SCHEMA; ohne Angabe 5080 und kein Präfix)
import { spawn } from 'node:child_process'
import { BASE_URL, webServer } from '../playwright.shared.ts'

console.log(`TW-ERP auf ${BASE_URL}${process.env.TW_E2E_SCHEMA ? `, Schemas ${process.env.TW_E2E_SCHEMA}*` : ''}`)
const [befehl, ...rest] = webServer.command.split(' ')
spawn(befehl, rest, { stdio: 'inherit', env: { ...process.env, ...webServer.env } }).on('close', (code) => { process.exitCode = code ?? 1 })
