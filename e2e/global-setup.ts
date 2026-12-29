import fs from 'node:fs'
import path from 'node:path'
import { request, type FullConfig } from '@playwright/test'
import { authDatei, ROLLEN, type Rollenname } from './anmeldung-zustand'
import { leserVorbereiten } from './zeichnungsdateien'

/** Je Rolle einmal per API anmelden und das Sitzungscookie speichern; im Gast-Modus (ohne Datenbank) leere Zustände. */
export default async function globalSetup(config: FullConfig) {
  const baseURL = config.projects[0]?.use.baseURL
  const api = await request.newContext({ baseURL, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  try {
    const system = (await (await api.get('/api/system')).json()) as { anmeldung: string }
    for (const rolle of Object.keys(ROLLEN) as Rollenname[]) {
      const datei = authDatei(rolle)
      fs.mkdirSync(path.dirname(datei), { recursive: true })
      if (system.anmeldung !== 'normal') {
        fs.writeFileSync(datei, JSON.stringify({ cookies: [], origins: [] }))
        continue
      }
      const ctx = await request.newContext({ baseURL, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
      const res = await ctx.post('/api/system/anmeldung', { data: ROLLEN[rolle] })
      if (!res.ok()) throw new Error(`Anmeldung ${ROLLEN[rolle].anmeldename}: ${res.status()} ${await res.text()} – Demodaten zurücksetzen (DemoBeimStart)?`)
      await ctx.storageState({ path: datei })
      // Der erste Aufruf nach dem Start übersetzt den Code und baut die Datenmodelle aller Module auf; auf einem langsamen Rechner dauert er
      // rund 10 s, danach 2–4 s. Er läuft deshalb hier mit eigener Frist und nicht im ersten Test, dessen Grenze (10 s) sonst zufällig reißt.
      if (rolle === 'admin') {
        const reset = await ctx.post('/api/system/demo/zuruecksetzen', { timeout: 60_000 })
        if (!reset.ok()) throw new Error(`Demodaten zurücksetzen: ${reset.status()} ${await reset.text()}`)
        await leserVorbereiten(ctx)
      }
      await ctx.dispose()
    }
  } finally {
    await api.dispose()
  }
}
