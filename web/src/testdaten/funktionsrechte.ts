// Von Hand gepflegte Erwartung für Unit- und E2E-Tests, bewusst nicht aus lib/router oder lib/funktionen: Recht, mit dem eine Funktion auf der
// Startseite erscheint. '' = jeder Angemeldete, 'systemverwalter' = Kennzeichen am Benutzer.
export const FUNKTIONSRECHTE: Readonly<Record<string, string>> = {
  KA22: 'kalkulation.anfrage.sehen', KA03: 'kalkulation.kalkulation.sehen', KA31: 'kalkulation.verschnitt.rechnen', KA11: 'kalkulation.schnittwerte.sehen',
  KA12: 'kalkulation.fremdleistung.sehen', KA13: 'kalkulation.richtpreis.sehen', VK16: 'preise.einsatz.sehen', KA14: 'kalkulation.kalkulation.sehen', KS02: 'kalkulation.schema.sehen',
  VA22: 'angebot.angebot.sehen', VA25: 'angebot.angebot.sehen', OVA2: 'angebot.angebot.sehen', VA05: 'auftrag.auftrag.sehen', VA06: 'auftrag.auftrag.sehen', VA42: 'auftrag.auftrag.sehen', OVA1: 'auftrag.auftrag.sehen',
  VK33: 'preise.liste.sehen', VK12: 'preise.liste.sehen', VK19: 'preise.liste.sehen', OVK1: 'preise.liste.sehen', VK15: 'preise.liste.freigeben',
  CO05: 'fertigung.auftrag.sehen', CO11: 'fertigung.rueckmeldung.melden', CM01: 'ressourcen.arbeitsplatz.sehen', CR01: 'ressourcen.arbeitsplatz.sehen', SCAL: 'ressourcen.kalender.sehen',
  OP4A: 'ressourcen.stammdaten.sehen', OP4E: 'ressourcen.stammdaten.sehen', OP4P: 'ressourcen.arbeitsplatz.sehen', OCO1: 'fertigung.auftrag.sehen',
  QM05: 'qualitaet.befund.sehen', QM01: 'qualitaet.befund.melden', OQM1: 'qualitaet.befund.sehen',
  WZ05: 'werkzeuge.stamm.sehen', WZ12: 'werkzeuge.stamm.sehen', WZ22: 'werkzeuge.stamm.sehen', WZ25: 'werkzeuge.ruesten.buchen', WZ27: 'werkzeuge.stamm.sehen', WZ31: 'werkzeuge.ruesten.buchen', WZ51: 'werkzeuge.bestellung.vorschlagen', OWZ1: 'werkzeuge.stamm.sehen',
  PM05: 'pruefmittel.pruefmittel.sehen', PM11: 'pruefmittel.kalibrierung.erfassen', PM13: 'pruefmittel.pruefmittel.sehen', PM21: 'pruefmittel.ausgabe.buchen', PM31: 'pruefmittel.sendung.bearbeiten', OPM1: 'pruefmittel.pruefmittel.sehen', CF03: 'ressourcen.betriebsmittel.sehen',
  MM03: 'material.artikel.sehen', MM05: 'material.vorartikel.anlegen', MM07: 'material.dublette.pruefen', MSC3: 'material.charge.sehen', MB56: 'material.charge.sehen',
  MW02: 'material.werkstoff.sehen', CUNI: 'system.mengeneinheit.sehen', OMB1: 'material.artikel.sehen', OMB2: 'material.zuschnittvorgabe.aendern',
  BP03: 'partner.stamm.sehen', OBB8: 'partner.konditionen.sehen', BP08: 'partner.import.ausfuehren', BP09: 'partner.zuordnung.ausfuehren',
  SBWP: 'vorgang.aufgabe.sehen', SU01: 'system.benutzer.sehen', PFCG: 'system.rollen.sehen', SM36: 'system.automatik.sehen', SPAM: 'system.update.ausfuehren', SCC4: 'systemverwalter',
  SNRO: 'system.nummernkreis.sehen', OX02: 'druck.vorlage.aendern', OVT1: 'druck.vorlage.aendern', SM01: 'system.benutzer.sehen', SU3: '',
}

/** „+“: Recht zum Anlegen. */
export const ANLEGERECHTE: Readonly<Record<string, string>> = {
  KA21: 'kalkulation.anfrage.aendern', KA01: 'kalkulation.kalkulation.anlegen', KS01: 'kalkulation.schema.aendern', VA21: 'angebot.angebot.anlegen', VA01: 'auftrag.auftrag.anlegen', VA41: 'auftrag.auftrag.anlegen',
  VK11: 'preise.liste.aendern', CO01: 'fertigung.auftrag.anlegen', WZ01: 'werkzeuge.stamm.aendern', WZ11: 'werkzeuge.stamm.aendern', WZ21: 'werkzeuge.liste.aendern',
  PM01: 'pruefmittel.pruefmittel.anlegen', CF01: 'ressourcen.betriebsmittel.anlegen', MM01: 'material.artikel.anlegen', MSC1: 'material.charge.anlegen', MW01: 'material.werkstoff.anlegen',
  BP01: 'partner.stamm.anlegen',
}

/** Codes der Tabelle, die mit diesen Rechten erscheinen müssen, alphabetisch; „Update“ gehört dem Systemverwalter mit dem Recht. */
export const erwarteteCodes = (tabelle: Readonly<Record<string, string>>, rechte: readonly string[], systemverwalter: boolean): string[] =>
  Object.keys(tabelle).filter((c) => {
    const recht = tabelle[c] ?? ''
    if (recht === '') return true
    if (recht === 'systemverwalter') return systemverwalter
    return rechte.includes(recht) && (c !== 'SPAM' || systemverwalter)
  }).sort()
