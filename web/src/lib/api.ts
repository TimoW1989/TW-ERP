// API-Client für den .NET-Host. Fehler kommen als ProblemDetails (RFC 9457); detail wird zur Meldung.

export interface Modul { id: string; name: string; version: string; dependsOn: string[] }
export interface SystemInfo {
  produkt: string
  version: string
  mandant: { nummer: string; name: string; istDemo: boolean }
  module: Modul[]
}
export type SchemaArt = 'Position' | 'Zwischensumme' | 'Ergebnis'
export interface SchemaZeile {
  zeile: string
  bezeichnung: string
  betrag: number
  art: SchemaArt
  basis?: number | null
  satzProzent?: number | null
  rechenweg?: string | null
}
export interface Arbeitsgang {
  nummer: string
  bezeichnung: string
  zeitJeStueckMin: number
  kostenJeStueck: number
  kostenJeStueckExakt: number
}
export interface Kalkulation {
  bezeichnung: string
  losgroesse: number
  schema: SchemaZeile[]
  arbeitsgaenge: Arbeitsgang[]
  materialkosten: number
  fertigungskosten: number
  herstellkosten: number
  selbstkosten: number
  verkaufspreisJeStueck: number
  verkaufspreisJeLos: number
}
export interface Staffelpreis { losgroesse: number; herstellkosten: number; verkaufspreisJeStueck: number; verkaufspreisJeLos: number }

export class ApiError extends Error {
  readonly status: number
  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  let res: Response
  try {
    res = await fetch(url, { headers: { Accept: 'application/json' }, signal })
  } catch (e) {
    if (e instanceof DOMException && e.name === 'AbortError') throw e
    throw new ApiError(0, 'Server nicht erreichbar. Verbindung prüfen.')
  }
  if (!res.ok) {
    let message = `Anfrage fehlgeschlagen (Status ${res.status}).`
    try {
      const problem = (await res.json()) as { detail?: unknown; title?: unknown }
      if (typeof problem.detail === 'string' && problem.detail) message = problem.detail
      else if (typeof problem.title === 'string' && problem.title) message = problem.title
    } catch {
      // kein JSON – Standardmeldung bleibt
    }
    throw new ApiError(res.status, message)
  }
  return (await res.json()) as T
}

export const getSystem = (signal?: AbortSignal) => getJson<SystemInfo>('/api/system', signal)

export const getKalkulation = (losgroesse: number, signal?: AbortSignal) =>
  getJson<Kalkulation>(`/api/kalkulation/beispiel?losgroesse=${encodeURIComponent(String(losgroesse))}`, signal)

export const getStaffel = (signal?: AbortSignal) => getJson<Staffelpreis[]>('/api/kalkulation/beispiel/staffel', signal)
