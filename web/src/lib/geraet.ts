// Was an einem Gerät eingestellt ist und nicht am Benutzer hängt: Der Rechner an der Maschine bleibt an der Maschine.
const lies = (schluessel: string) => { try { return localStorage.getItem(schluessel) ?? '' } catch { return '' } }
const merke = (schluessel: string, wert: string) => { try { localStorage.setItem(schluessel, wert) } catch { /* Speicher gesperrt: Die Wahl gilt bis zum Schließen. */ } }

const PLATZ = 'tw-erp.rueckmelden.arbeitsplatz'
/** Arbeitsplatz dieses Geräts, gemeinsam für Rückmelden (CO11), Rüsten (WZ25) und Magazin (WZ27). */
export const lesePlatz = (): string => lies(PLATZ)
export const merkePlatz = (nummer: string): void => merke(PLATZ, nummer)

const ABLAGE = 'tw-erp.werkzeuge.ablage'
/** Lagerort, auf den hier fertige Werkzeuge gelegt werden, meist der Werkzeugwagen. */
export const leseAblage = (): string => lies(ABLAGE)
export const merkeAblage = (id: string): void => merke(ABLAGE, id)
