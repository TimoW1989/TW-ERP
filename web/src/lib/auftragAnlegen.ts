// „Auftrag anlegen“ aus einem angenommenen Angebot (VA22, VA01): ein Klick. Gibt es den Auftrag schon, geht es dorthin.
import { ApiError } from './api'
import { createAusAngebot, getAngebotsstandort } from './auftrag'
import type { Route } from './router'
import { frageText } from './rueckfrage'
import { meldeNachWechsel } from './seitenmeldung'

/** Legt an und gibt die Zielseite zurück; null, wenn der Benutzer bei doppelter Bestellnummer abbricht. Fehler des Servers gehen an den Aufrufer. */
export async function legeAuftragAn(angebot: string, bestellung?: number, rahmen = false): Promise<Route | null> {
  const lege = async (grund: string | null): Promise<Route> => {
    const a = await createAusAngebot(angebot, grund, bestellung, rahmen)
    meldeNachWechsel(`${rahmen ? 'Rahmen' : 'Auftrag'} ${a.nummer} angelegt.`, `Aus Angebot ${angebot}, mit Bestellung, Mengen und Preisen.`)
    return { page: 'auftrag', nummer: a.nummer, ...(rahmen ? { rahmen } : {}) }
  }
  try {
    return await lege(null)
  } catch (e) {
    if (!(e instanceof ApiError)) throw e
    if (e.fields.doppelgrund) {
      const grund = await frageText({ titel: 'Bestellnummer schon verwendet', text: e.fields.doppelgrund, aktion: 'Trotzdem anlegen', ton: 'normal', feld: 'Grund', maxLength: 200 })
      return grund === null ? null : lege(grund)
    }
    const standort = e.status === 409 ? await getAngebotsstandort(angebot).catch(() => null) : null
    const vorhanden = bestellung === undefined ? standort?.auftrag : standort?.bestellungen?.find((b) => b.nummer === bestellung)?.auftrag
    if (!vorhanden) throw e
    meldeNachWechsel(`Auftrag ${vorhanden} gibt es schon.`, `Er ist aus Angebot ${angebot} angelegt.`)
    return { page: 'auftrag', nummer: vorhanden }
  }
}
