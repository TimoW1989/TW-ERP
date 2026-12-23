/** Einordnung eines Materials: gespeicherter Schlüsselwert und was Menschen lesen. Auf dem Server: TwErp.Kernel/Suche/Fachbegriffe.cs. */
export const EINORDNUNG: Readonly<Record<string, string>> = { Neuware: 'Neuware', Rezyklat: 'Regenerat', Mahlgut: 'Mahlgut' }

export const einordnungText = (wert: string) => EINORDNUNG[wert] ?? wert
