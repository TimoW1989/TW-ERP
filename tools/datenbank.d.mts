export function pruefePraefix(praefix: string | undefined): string
export function pruefeArbeitskopie(ordner?: string, env?: Record<string, string | undefined>): void
export function verbindung(): string
export function pgOrdner(da?: (datei: string) => boolean): string
export function sql(text: string): string
export function aufraeumen(praefix: string): string
