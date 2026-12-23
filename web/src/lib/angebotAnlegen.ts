// „Angebot anlegen“ aus Anfrage (KA22) und Liste (VA21): ein Klick, keine Eingabe. Gibt es schon ein laufendes Angebot, fragt die Seite nach.
import { createAngebot, getAngebote, type AngebotZeile } from './angebot'
import type { Route } from './router'
import { bestaetige } from './rueckfrage'
import { meldeNachWechsel } from './seitenmeldung'

/** Laufendes Angebot zur Anfrage (neuestes zuerst) oder null. */
export const laufendesAngebot = async (anfrage: number, signal?: AbortSignal): Promise<AngebotZeile | null> =>
  (await getAngebote({ anfrage, groesse: 50 }, signal)).zeilen.find((a) => a.status !== 'Abgeloest' && a.status !== 'Verworfen') ?? null

/** Legt an und gibt die Zielseite zurück; null, wenn der Benutzer kein zweites Angebot will. Fehler des Servers gehen an den Aufrufer. */
export async function legeAngebotAn(anfrage: number): Promise<Route | null> {
  const da = await laufendesAngebot(anfrage)
  if (da && !(await bestaetige({ titel: `Zweites Angebot zu Anfrage ${anfrage}?`, text: `Angebot ${da.nummer}/${da.versionsnummer} läuft schon. Für geänderte Preise oder Mengen dort eine neue Version anlegen.`, aktion: 'Trotzdem anlegen', ton: 'normal' }))) return null
  const a = await createAngebot(anfrage, da !== null)
  meldeNachWechsel(`Angebot ${a.nummer} angelegt.`, 'Aus den freigegebenen Kalkulationen; prüfen und ausgeben.')
  return { page: 'angebot', nummer: a.nummer, version: a.versionsnummer }
}
