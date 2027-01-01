using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
internal interface IVersioniert
{
    int Version { get; set; }
}

/// <summary>
/// Tabelle <c>auftrag.auftrag</c>. Der Auftrag lebt fort; Folgebelege verweisen auf Nummer und Position. Anschriften, Bedingungen, Texte und Preise sind ein Abbild und folgen dem Stamm nicht.
/// </summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class AuftragEintrag : IMandantEigen, IVersioniert
{
    /// <summary>Objektart im Änderungsprotokoll und bei den Dokumenten.</summary>
    public const string Objektart = "Auftrag";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public Auftragsart Art { get; set; }

    /// <summary>Nur beim Abruf: Rahmenauftrag und seine Position.</summary>
    public string? Rahmen { get; set; }

    public int? Rahmenposition { get; set; }

    /// <summary>Nummer, die der Kunde diesem Abruf gibt; die Bestellnummer ist bei allen Abrufen dieselbe.</summary>
    [AuchBeimAnlegen]
    public string? Abrufnummer { get; set; }

    /// <summary>Warum der Abruf gilt, obwohl er über den Rest geht, außerhalb der Laufzeit liegt oder kleiner als die Mindestabrufmenge ist.</summary>
    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Abrufgrund { get; set; }

    /// <summary>Der Rahmen sieht den Mindermengenzuschlag je Abruf ausdrücklich vor; am Abruf ein Abbild davon.</summary>
    public bool MindermengeJeAbruf { get; set; }

    /// <summary>Folgt aus den Positionen (<see cref="Statusregel"/>).</summary>
    public Auftragsstatus Status { get; set; }

    [AuchBeimAnlegen]
    public string Partner { get; set; } = "";

    public string Kunde { get; set; } = "";

    /// <summary>Angenommenes Angebot, aus dem der Auftrag entstanden ist.</summary>
    [AuchBeimAnlegen]
    public string? Angebot { get; set; }

    [AuchBeimAnlegen]
    public int? Angebotsversion { get; set; }

    [NichtProtokolliert]
    public Guid? AngebotId { get; set; }

    /// <summary>Welche Bestellung zum Angebot; bestellt der Kunde den Rest später, ist es die zweite und ein eigener Auftrag.</summary>
    [NichtProtokolliert]
    public int Angebotsbestellung { get; set; } = 1;

    public Bestellart Bestellart { get; set; }

    [AuchBeimAnlegen]
    public string? Bestellnummer { get; set; }

    /// <summary>Normalisierte Bestellnummer für die Prüfung auf Doppel.</summary>
    [NichtProtokolliert]
    public string? Bestellschluessel { get; set; }

    /// <summary>Warum es die Bestellnummer noch einmal gibt (Nachbestellung, Abruf, Korrektur).</summary>
    [AuchBeimAnlegen]
    public string? Doppelgrund { get; set; }

    public DateOnly Bestelldatum { get; set; }

    /// <summary>Tag, an dem die Bestellung bei uns war: Stichtag für Preise und Zuschläge.</summary>
    [AuchBeimAnlegen]
    public DateOnly Eingang { get; set; }

    /// <summary>Warum ein Eingang vor dem Erfassungstag stimmt, durch den ein abgelaufenes Angebot wieder gilt.</summary>
    [AuchBeimAnlegen]
    public string? Eingangsgrund { get; set; }

    /// <summary>Stichtag der Zuschläge: beim Auftrag aus einem Angebot dessen Datum, wie es der Kunde angenommen hat, sonst der Eingang.</summary>
    [NichtProtokolliert]
    public DateOnly Zuschlagstag { get; set; }

    /// <summary>Wer bestellt hat; Pflicht bei einer Bestellung am Telefon.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Besteller { get; set; }

    /// <summary>Bestellung, die schon am Angebot liegt; nur der Verweis (F2). Am Auftrag abgelegte stehen im Modul Dokumente.</summary>
    [NichtProtokolliert]
    public Guid? Bestelldokument { get; set; }

    [NichtProtokolliert]
    public int? Bestelldokumentversion { get; set; }

    [NichtProtokolliert]
    public Guid? BetreuerId { get; set; }

    public string? Betreuer { get; set; }

    [NichtProtokolliert]
    public string? BetreuerTelefon { get; set; }

    [NichtProtokolliert]
    public string? BetreuerEMail { get; set; }

    public string Sprache { get; set; } = "de";

    public bool Englisch => Sprache != "de";

    public string Waehrung { get; set; } = "EUR";

    /// <summary>Empfänger der Auftragsbestätigung und der Rechnung, eine Angabe je Zeile.</summary>
    public string Rechnungsanschrift { get; set; } = "";

    /// <summary>null = wie die Rechnungsanschrift.</summary>
    public string? Lieferanschrift { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Ansprechpartner { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? AnsprechpartnerEMail { get; set; }

    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Zahlungsbedingung { get; set; }

    /// <summary>Aus Angebot oder Kundenstamm; eine andere braucht eine Freigabe.</summary>
    [NichtProtokolliert]
    public string? Zahlungsvorgabe { get; set; }

    public string? Lieferbedingung { get; set; }

    /// <summary>Aus Angebot oder Kundenstamm; eine andere braucht eine Freigabe.</summary>
    [NichtProtokolliert]
    public string? Lieferungsvorgabe { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Steuerfall { get; set; }

    [OhneWert]
    public string? Kopftext { get; set; }

    /// <summary>Von Hand geändert; sonst folgt der Text dem Textbaustein, solange es keine Auftragsbestätigung gibt.</summary>
    [NichtProtokolliert]
    public bool KopftextEigen { get; set; }

    [OhneWert]
    public string? Fusstext { get; set; }

    [NichtProtokolliert]
    public bool FusstextEigen { get; set; }

    /// <summary>Nur beim Rahmen.</summary>
    public DateOnly? LaufzeitVon { get; set; }

    public DateOnly? LaufzeitBis { get; set; }

    public bool Halt { get; set; }

    public string? Haltgrund { get; set; }

    [NichtProtokolliert]
    public decimal? Steuersatz { get; set; }

    /// <summary>Summe der Positionen ohne Zuschläge; null, solange ein Preis fehlt.</summary>
    [NichtProtokolliert]
    public decimal? Warenwert { get; set; }

    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public decimal? Netto { get; set; }

    [NichtProtokolliert]
    public decimal? Steuer { get; set; }

    [NichtProtokolliert]
    public decimal? Endbetrag { get; set; }

    /// <summary>Liste von <see cref="Auftragszuschlag"/>; null = keine.</summary>
    [NichtProtokolliert]
    public string? Zuschlaege { get; set; }

    /// <summary>Entfernte Einmalkosten des Angebots (Liste von <see cref="Entfalleneskosten"/>); null = keine.</summary>
    [NichtProtokolliert]
    public string? Entfallen { get; set; }

    /// <summary>Überschreitet die Grenzen (<see cref="Freigaberegel"/>).</summary>
    [NichtProtokolliert]
    public bool Freigabepflichtig { get; set; }

    /// <summary>Anmeldenamen aller, die einen Preis oder die Zahlungsbedingung von Hand geändert haben; keiner von ihnen gibt frei.</summary>
    [NichtProtokolliert]
    public string[] Preisbearbeiter { get; set; } = [];

    public string? FreigabeVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigabeAm { get; set; }

    /// <summary>Prüfsumme der freigegebenen Preise.</summary>
    [NichtProtokolliert]
    public string? Freigabestand { get; set; }

    /// <summary>Freigabe zurückgegeben: Der Vertrieb ist wieder dran. Hinfällig, sobald sich ein Preis ändert oder er den Auftrag erneut vorlegt.</summary>
    public string? RueckgabeVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? RueckgabeAm { get; set; }

    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Rueckgabegrund { get; set; }

    /// <summary>Prüfsumme der Preise, die zurückkamen.</summary>
    [NichtProtokolliert]
    public string? Rueckgabestand { get; set; }

    /// <summary>Wer die Bestellung mit dem Auftrag verglichen und „entspricht“ bestätigt hat.</summary>
    public string? AbgleichVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AbgleichAm { get; set; }

    /// <summary>Prüfsumme dessen, was verglichen wurde.</summary>
    [NichtProtokolliert]
    public string? Abgleichstand { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    /// <summary>Eigene Suchspalte, weil den Besteller nicht jeder sehen darf.</summary>
    [NichtProtokolliert]
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string Bestellersuche { get; private set; } = "";

    /// <summary>Eigene Suchspalte für Rahmen- und Abrufnummer; so bleibt <see cref="Suche"/> unverändert.</summary>
    [NichtProtokolliert]
    public string Abrufsuche { get; private set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<PositionEintrag> Positionen { get; init; } = [];

    /// <summary>Alle Einteilungen; sie hängen für das Änderungsprotokoll am Kopf und nennen ihre Position.</summary>
    public ICollection<EinteilungEintrag> Einteilungen { get; init; } = [];

    public ICollection<BestaetigungEintrag> Bestaetigungen { get; init; } = [];

    public ICollection<TerminhistorieEintrag> Terminhistorie { get; init; } = [];

    public ICollection<AbweichungEintrag> Abweichungen { get; init; } = [];

    public ICollection<KlaerungspunktEintrag> Klaerungspunkte { get; init; } = [];

    public ICollection<AenderungsantragEintrag> Antraege { get; init; } = [];

    public ICollection<LiefermeldungEintrag> Lieferungen { get; init; } = [];

    public ICollection<PruefzeileEintrag> Pruefzeilen { get; init; } = [];

    /// <summary>Der offene Änderungsantrag; höchstens einer.</summary>
    public AenderungsantragEintrag? Antrag => Antraege.FirstOrDefault(x => x.Status == AenderungsantragEintrag.Offen);

    /// <summary>Bestätigt und noch nicht abgeschlossen oder storniert: Hier führt der Weg über den Änderungsantrag.</summary>
    public bool Aenderbar => Status is Auftragsstatus.Bestaetigt or Auftragsstatus.Teilgeliefert;

    public KlaerungspunktEintrag? Klaerung(PositionEintrag p, Klaerungsart art) => Klaerungspunkte.FirstOrDefault(k => k.PositionId == p.Id && k.Art == art);

    /// <summary>Freigabegrenzen des Mandanten; nicht gespeichert, <see cref="Auftragsdienst.LadeAsync"/> setzt sie.</summary>
    public Freigabegrenzen Grenzen { get; set; } = Freigabegrenzen.AbWerk;

    /// <summary>Beim Abruf die eine Ware aus dem Rahmen.</summary>
    public PositionEintrag? Ware() => Geordnet.FirstOrDefault(p => Auftragsregeln.Liefert(p.Art));

    /// <summary>Was nur ein Rahmen vereinbart. Beim Auftrag leer, damit frühere Prüfsummen gültig bleiben.</summary>
    private IEnumerable<object?> Rahmenwerte() => Art == Auftragsart.Rahmen ? [LaufzeitVon, LaufzeitBis, MindermengeJeAbruf, .. Geordnet.Select(p => (object?)p.Mindestabruf)] : [];

    public IEnumerable<PositionEintrag> Geordnet => Positionen.OrderBy(p => p.Nummer);

    public IReadOnlyList<EinteilungEintrag> Zu(PositionEintrag p) => [.. Einteilungen.Where(e => e.PositionId == p.Id).OrderBy(e => e.Nummer)];

    public IReadOnlyList<Auftragszuschlag> Zuschlagsliste => Auftragsjson.Lies<List<Auftragszuschlag>>(Zuschlaege) ?? [];

    public IReadOnlyList<Preisfall> Preisfaelle => [.. Geordnet.Where(p => p is { Preis: not null, Wert: not null, Art: not Auftragspositionsart.Text, Status: not Positionsstatus.Storniert }).Select(Preisfall)];

    private Preisfall Preisfall(PositionEintrag p)
    {
        var stand = Preisstand.Aus(p.Preisstand);
        if (stand?.Ueberzug is { } u)
        {
            return new(p.Nummer, p.Preis!.Value, p.Preiseinheit, Kernel.Mengen.Geldrundung.Positionswert(p.Preis.Value, u.Menge, p.Preiseinheit), u.Gefunden)
            {
                Menge = u.Menge,
                VorNachlass = u.VorNachlass,
                Eigene = u.Vereinbarung is { } w && MeineVereinbarung(w) ? new(w.Nummer, w.Standard) : null,
                UeberRahmen = true,
            };
        }
        return new(p.Nummer, p.Preis!.Value, p.Preiseinheit, p.Wert!.Value, stand?.FundGenau ?? p.Fundpreis)
        {
            Menge = p.Menge,
            VorNachlass = stand?.VorNachlass,
            Eigene = stand?.Vereinbarung is { } v && MeineVereinbarung(v) ? new(v.Nummer, v.Standard) : null,
        };
    }

    /// <summary>Wer den Auftrag erfasst oder seine Preise bearbeitet hat, hat die Vereinbarung selbst angelegt, und sie ließ sich mit keinem Standardpreis vergleichen. Steht sie mit dem Preis des angenommenen Angebots da und gibt es keinen Standardpreis (Teil nach Zeichnung), ist sie nicht frei erfunden.</summary>
    private bool MeineVereinbarung(Vereinbarungsstand v) => !v.Geprueft && !(v is { AusAngebot: true, Standard: null }) && Preisbearbeiter.Concat(Antragsbearbeiter).Append(ErstelltVon).Contains(v.Von, StringComparer.OrdinalIgnoreCase);

    /// <summary>Wer den Änderungsantrag bearbeitet hat, der auf diese Kopie angewendet ist; nicht gespeichert.</summary>
    public IReadOnlyList<string> Antragsbearbeiter { get; set; } = [];

    /// <summary>Angebotene Einmalkosten, die der Kunde nicht mehr zahlt: vor der Bestätigung gelöscht oder danach storniert, während ihr Teil bestellt bleibt.</summary>
    public IReadOnlyList<Entfalleneskosten> Entfalleneliste => [.. Auftragsjson.Lies<List<Entfalleneskosten>>(Entfallen) ?? [], .. Geordnet
        .Where(p => p is { Art: Auftragspositionsart.Einmalkosten, Status: Positionsstatus.Storniert, Angebotsposition: not null, Fundpreis: not null }
            && Positionen.Any(t => t.Status != Positionsstatus.Storniert && t.Art is not (Auftragspositionsart.Text or Auftragspositionsart.Einmalkosten) && (p.BezugId is null || t.Id == p.BezugId)))
        .Select(p => new Entfalleneskosten(p.Nummer, p.Bezeichnung, Kernel.Mengen.Geldrundung.Positionswert(p.Fundpreis!.Value, p.Menge, p.Preiseinheit)))];

    /// <summary>Was die Freigaberegel vom Auftrag wissen muss.</summary>
    public Freigabefall Freigabefall => new(Preisfaelle, Zahlungsbedingung != Zahlungsvorgabe, Lieferbedingung != Lieferungsvorgabe, Entfalleneliste);

    public IReadOnlyList<string> Freigabegruende => Freigaberegel.Gruende(Freigabefall, Grenzen, Waehrung);

    /// <summary>Prüfsumme dessen, was jemand freigibt, vor der Bestätigung wie bei einer Änderung: alles, was im Beleg das Teil, seinen Preis oder die Bedingungen bestimmt.</summary>
    public string Freigabepruefsumme => Freigaberegel.Stand([Partner, Waehrung, Eingang, Zahlungsbedingung, Lieferbedingung, Lieferanschrift, KopftextEigen ? Kopftext : null, FusstextEigen ? Fusstext : null, Entfallen,
        .. Geordnet.SelectMany(p => new object?[] { p.Nummer, p.Art, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.KundenSachnummer, p.Bezeichnung, p.BezeichnungEn, p.Text, p.Werkstoff, p.Oberflaeche, p.GewichtKg, Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt),
            p.Beistellung, p.Zeugnis, p.EigentumKunde, p.Menge, p.Einheit, p.Fundpreis, p.Preis, p.Preiseinheit, p.Wert, p.Status == Positionsstatus.Storniert }), .. Rahmenwerte()]);

    /// <summary>Freigabe erteilt und seither nichts am Preis geändert.</summary>
    public bool Freigegeben => FreigabeVon is not null && Freigabestand == Freigabepruefsumme;

    /// <summary>Die Freigabe kam mit einem Grund zurück, und seither ist nichts am Preis geändert.</summary>
    public bool Zurueckgegeben => RueckgabeVon is not null && Rueckgabestand == Freigabepruefsumme;

    /// <summary>Eine zweite Person ist dran.</summary>
    public bool WartetAufFreigabe => Freigabepflichtig && !Zurueckgegeben && !PreisFehlt;

    /// <summary>Was noch keinen Preis hat, kann niemand freigeben; dann ist erst der Vertrieb dran.</summary>
    public bool PreisFehlt => Positionen.Any(p => p is { Preis: null, Art: not Auftragspositionsart.Text });

    /// <summary>Was die zweite Person braucht, ohne Zahl und ohne Position: Auch die Arbeitsvorbereitung liest es.</summary>
    public string Freigabeanlass
    {
        get
        {
            var preise = Freigaberegel.Gruende(new(Preisfaelle, Entfallen: Entfalleneliste), Grenzen, Waehrung).Count > 0;
            var bedingungen = Zahlungsbedingung != Zahlungsvorgabe || Lieferbedingung != Lieferungsvorgabe;
            return preise && bedingungen ? "Preise überschreiten die Grenzen, und die Bedingungen weichen vom Vereinbarten ab"
                : bedingungen ? "Die Bedingungen weichen vom Vereinbarten ab" : "Die Preise überschreiten die Grenzen";
        }
    }

    /// <summary>Alles, was sich mit der Bestellung vergleichen lässt: Ware, Menge, Preis, Wunschtermin, Bedingungen und Anschriften.</summary>
    public string Abgleichpruefsumme => Abgleichregel.Stand([Zahlungsbedingung ?? "", Lieferbedingung ?? "", Rechnungsanschrift, Lieferanschrift ?? "", .. Geordnet.Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{p.Nummer}|{p.Artikel}|{p.ArtikelIndex}|{p.Bezeichnung}|{p.Menge:0.######}|{p.Einheit}|{p.Preis:0.00}|{p.Preiseinheit}|{p.Zuschnitt}|{(Zu(p) is [var t, ..] ? t.Wunschtermin : null):yyyy-MM-dd}{Teile(p)}")), .. Rahmenwerte().Select(w => Convert.ToString(w, System.Globalization.CultureInfo.InvariantCulture) ?? "")]);

    /// <summary>Nur bei mehreren Teillieferungen; sonst bliebe kein früherer Abgleich gültig.</summary>
    private string Teile(PositionEintrag p) => Zu(p) is { Count: > 1 } l ? string.Concat(l.Select(t => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"|{t.Menge:0.######}@{t.Wunschtermin:yyyy-MM-dd}"))) : "";

    /// <summary>Jemand hat bestätigt, dass die Bestellung entspricht, und seither ist nichts anders.</summary>
    public bool Abgeglichen => AbgleichVon is not null && Abgleichstand == Abgleichpruefsumme;

    /// <summary>„Bestellung entspricht“, mit Namen und Zeit.</summary>
    public void Abgleichen(string von) => (AbgleichVon, AbgleichAm, Abgleichstand) = (von, DateTimeOffset.UtcNow, Abgleichpruefsumme);

    /// <summary>Summen, Freigabepflicht und Status aus den Positionen; immer nach einer Änderung.</summary>
    public void Summieren()
    {
        Rechnen();
        if (!Freigegeben)
        {
            (FreigabeVon, FreigabeAm, Freigabestand) = (null, null, null);
        }
        if (!Zurueckgegeben)
        {
            (RueckgabeVon, RueckgabeAm, Rueckgabegrund, Rueckgabestand) = (null, null, null, null);
        }
        if (Status == Auftragsstatus.Erfasst && !Abgeglichen)
        {
            (AbgleichVon, AbgleichAm, Abgleichstand) = (null, null, null);
        }
        Freigabepflichtig = Freigabegruende.Count > 0 && FreigabeVon is null;
        Status = Statusregel.Kopf([.. Positionen.Select(p => p.Status)]);
    }

    /// <summary>Nur die Beträge; Freigabe und Abgleich der ersten Bestätigung bleiben, wie sie waren.</summary>
    public void Rechnen()
    {
        var s = Auftragssumme.Berechne(Positionen.Where(p => p.Art != Auftragspositionsart.Text && p.Status != Positionsstatus.Storniert).Select(p => p.Wert), Zuschlagsliste.Sum(z => z.Betrag), Steuersatz);
        (Warenwert, Netto, Steuer, Endbetrag) = (s?.Warenwert, s?.Netto, s?.Steuer, s?.Endbetrag);
    }

    /// <summary>
    /// Status der bestätigten Positionen und des Kopfs aus den Lieferungen. Einmalkosten und Texte liefern nichts und folgen den übrigen: Ist alles geliefert oder storniert, halten sie den Auftrag nicht auf.
    /// </summary>
    public void Lieferstand()
    {
        // Aus einem Rahmen wird nicht geliefert; das tun seine Abrufe.
        foreach (var p in Positionen.Where(p => Art != Auftragsart.Rahmen && p.Status is Positionsstatus.Bestaetigt or Positionsstatus.Teilgeliefert or Positionsstatus.Geliefert && Auftragsregeln.Liefert(p.Art)))
        {
            p.Status = Lieferregel.Position([.. Zu(p).Select(t => (t.Geliefert, t.Erledigt))]);
        }
        var ware = Positionen.Where(p => Auftragsregeln.Liefert(p.Art)).ToList();
        var (fertig, storniert) = (ware.Count > 0 && ware.TrueForAll(p => p.Status is Positionsstatus.Geliefert or Positionsstatus.Berechnet or Positionsstatus.Storniert), Positionen.Where(p => p.Art != Auftragspositionsart.Text).All(p => p.Status == Positionsstatus.Storniert));
        foreach (var p in Positionen.Where(p => !Auftragsregeln.Liefert(p.Art) && p.Status is not (Positionsstatus.Offen or Positionsstatus.Berechnet or Positionsstatus.Storniert)))
        {
            p.Status = storniert ? Positionsstatus.Storniert : fertig ? Positionsstatus.Geliefert : Positionsstatus.Bestaetigt;
        }
        Status = Statusregel.Kopf([.. Positionen.Select(p => p.Status)]);
    }
}

/// <summary>Tabelle <c>auftrag.position</c>. Die Nummer ändert sich nie, denn Fertigung, Versand und Rechnung verweisen darauf (F13).</summary>
[ProtokollTeil("Position", Bezeichner = nameof(Nummer))]
internal sealed class PositionEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    public Auftragspositionsart Art { get; set; }

    public Positionsstatus Status { get; set; }

    /// <summary>Position im Angebot; Menge und Artikel stehen dann fest.</summary>
    [NichtProtokolliert]
    public int? Angebotsposition { get; set; }

    /// <summary>Beim Zuschnitt die Platte; null, wenn sie nicht im Stamm steht.</summary>
    public string? Artikel { get; set; }

    /// <summary>Warum der Artikel zugeordnet ist, obwohl er eine andere Zeichnung oder einen anderen Werkstoff nennt als das angebotene Teil.</summary>
    public string? Artikelgrund { get; set; }

    /// <summary>Bestellter Index, immer zusammen mit dem Artikel (F5).</summary>
    public string? ArtikelIndex { get; set; }

    public string? Zeichnungsnummer { get; set; }

    public string? KundenSachnummer { get; set; }

    /// <summary>Position in der Bestellung des Kunden.</summary>
    public string? Bestellposition { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string? BezeichnungEn { get; set; }

    public string? Text { get; set; }

    public decimal Menge { get; set; }

    public string Einheit { get; set; } = "STK";

    /// <summary>Nur beim Rahmen: kleinste Menge je Abruf; sie steht an der Stelle des Mindestauftragswerts.</summary>
    public decimal? Mindestabruf { get; set; }

    /// <summary>Je Preiseinheit auf Cent; null = noch keiner.</summary>
    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public decimal? Preis { get; set; }

    public int Preiseinheit { get; set; } = 1;

    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public decimal? Wert { get; set; }

    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public Auftragspreisquelle Preisquelle { get; set; }

    /// <summary>Gefundener Preis aus Angebot oder Preisliste; daran misst sich ein Preis von Hand.</summary>
    [NichtProtokolliert]
    public decimal? Fundpreis { get; set; }

    /// <summary>Warum der Preis von Hand ein anderer ist.</summary>
    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Preisgrund { get; set; }

    /// <summary>Herkunft als Stand von damals (<see cref="Persistenz.Preisstand"/>).</summary>
    [NichtProtokolliert]
    public string? Preisstand { get; set; }

    public int? Kalkulation { get; set; }

    public int? Kalkulationsversion { get; set; }

    /// <summary>Zuschnitt nach Maß oder Dickentoleranz einer Platte (<see cref="Zuschnittdaten"/>).</summary>
    [OhneWert]
    public string? Zuschnitt { get; set; }

    /// <summary>Text laut Angebot; geht dem Artikel vor.</summary>
    public string? Werkstoff { get; set; }

    public string? Oberflaeche { get; set; }

    /// <summary>Der Kunde verlangt Erstmuster, und Artikel mit Index ist hier noch nie bestätigt worden. Festgestellt beim Sichern.</summary>
    public bool Erstmuster { get; set; }

    public decimal? GewichtKg { get; set; }

    /// <summary>Arbeitstage.</summary>
    public int? LieferzeitAt { get; set; }

    public bool Beistellung { get; set; }

    /// <summary>Beigestelltes Material ist da; ab hier zählt die Lieferzeit.</summary>
    public DateOnly? Materialeingang { get; set; }

    /// <summary>Verlangtes Zeugnis im Klartext, z. B. „3.1“.</summary>
    public string? Zeugnis { get; set; }

    /// <summary>Einmalkosten: Position, für die sie anfallen.</summary>
    [NichtProtokolliert]
    public Guid? BezugId { get; set; }

    /// <summary>Einmalkosten: Das Bezahlte gehört dem Kunden.</summary>
    public bool? EigentumKunde { get; set; }

    /// <summary>Angaben zum Artikel, wie sie bestätigt wurden (<see cref="GespeicherteAngaben"/>); null bis zur Auftragsbestätigung.</summary>
    [NichtProtokolliert]
    public string? Angaben { get; set; }

    public bool Halt { get; set; }

    public string? Haltgrund { get; set; }

    public string? Stornogrund { get; set; }

    /// <summary>Preis der ersten Bestätigung mit seiner Preiseinheit. Er ändert sich nie; daran misst sich die Freigabe jeder späteren Preisänderung.</summary>
    [NichtProtokolliert]
    public decimal? Vereinbart { get; set; }

    [NichtProtokolliert]
    public int VereinbartJe { get; set; } = 1;

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public void Rechnen() => Wert = Preis is { } p ? Kernel.Mengen.Geldrundung.Positionswert(p, Menge, Preiseinheit) : null;
}

/// <summary>Tabelle <c>auftrag.einteilung</c>: Teillieferung mit Terminen und eigenem Stand, damit die Arbeitsvorbereitung zusagt, ohne den Vertrieb am Kopf zu stören. Im Regelfall genau eine je Position; die Summe ist deren Menge.</summary>
[ProtokollTeil("Termin", Bezeichner = nameof(Kurztext))]
internal sealed class EinteilungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public Guid PositionId { get; set; }

    [NichtProtokolliert]
    public int Positionsnummer { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; } = 1;

    public string Kurztext => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Positionsnummer}/{Nummer}");

    [NichtProtokolliert]
    public decimal Menge { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? Wunschtermin { get; set; }

    /// <summary>Zugesagter Versandtag ab Werk; steht in der Auftragsbestätigung.</summary>
    public DateOnly? BestaetigterTermin { get; set; }

    /// <summary>Frühere Zusage, die nicht mehr gilt, weil sich die Bestellung geändert hat; null, sobald neu zugesagt ist.</summary>
    public DateOnly? HinfaelligerTermin { get; set; }

    /// <summary>Hinweis der Arbeitsvorbereitung an den Vertrieb, z. B. warum es später wird; nur intern.</summary>
    public string? Hinweis { get; set; }

    /// <summary>Kommt später aus der Planung.</summary>
    public DateOnly? GeplanterTermin { get; set; }

    public string? ZugesagtVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? ZugesagtAm { get; set; }

    /// <summary>Lesemodelle aus Liefermeldung und Rechnung.</summary>
    public decimal Geliefert { get; set; }

    public decimal Berechnet { get; set; }

    [NichtProtokolliert]
    public bool Erledigt { get; set; }

    public int Version { get; set; } = 1;
}

public enum Terminart
{
    Wunsch,
    Bestaetigt,
    Geplant,
}

/// <summary>Tabelle <c>auftrag.terminhistorie</c>: jede Zusage und jede Änderung daran.</summary>
[ProtokollTeil("Terminzusage")]
internal sealed class TerminhistorieEintrag
{
    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public Guid EinteilungId { get; set; }

    public Terminart Art { get; set; }

    public DateOnly? Alt { get; set; }

    public DateOnly? Neu { get; set; }

    public string? Grund { get; set; }

    /// <summary>„Mensch“ oder die Kennung des Moduls, das den Termin meldet.</summary>
    public string Quelle { get; set; } = "Mensch";

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }
}

public enum Bestaetigungsart
{
    Bestaetigung,
    Aenderung,
    Storno,
}

/// <summary>Tabelle <c>auftrag.bestaetigung</c>: ausgegebene Auftragsbestätigung als eingefrorenes Abbild mit eigenem PDF.</summary>
[ProtokollTeil("Bestätigung", Bezeichner = nameof(Nummer))]
internal sealed class BestaetigungEintrag
{
    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    /// <summary>Version der Auftragsbestätigung, gedruckt „3000123/2“.</summary>
    [NichtProtokolliert]
    public int Nummer { get; set; }

    public Bestaetigungsart Art { get; set; }

    [NichtProtokolliert]
    public DateOnly Datum { get; set; }

    /// <summary>Der gedruckte Beleg (<c>Beleg</c> des Moduls Druck).</summary>
    [NichtProtokolliert]
    public string Abbild { get; set; } = "{}";

    /// <summary>Abweichungen von der Bestellung und Änderungen gegenüber der vorigen Version.</summary>
    [NichtProtokolliert]
    public string? Abweichungen { get; set; }

    [NichtProtokolliert]
    public string? Aenderungen { get; set; }

    [NichtProtokolliert]
    public Guid? Dokument { get; set; }

    [NichtProtokolliert]
    public int? Dokumentversion { get; set; }

    [AuchBeimAnlegen]
    public string? Pruefsumme { get; set; }

    [NichtProtokolliert]
    public bool Demobeleg { get; set; }

    [NichtProtokolliert]
    public string AusgegebenVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset AusgegebenAm { get; set; }

    [NichtProtokolliert]
    public string? FreigabeVon { get; set; }

    public Versandweg? Versandweg { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Versandempfaenger { get; set; }

    [NichtProtokolliert]
    public string? VersendetVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? VersendetAm { get; set; }
}

/// <summary>Tabelle <c>auftrag.abweichung</c>: laut Bestellung anders als bei uns, mit Entscheidung; höchstens eine Zeile je Position und Merkmal.</summary>
[ProtokollTeil("Abweichung", Bezeichner = nameof(Kurztext))]
internal sealed class AbweichungEintrag
{
    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    /// <summary>null = am Kopf.</summary>
    [NichtProtokolliert]
    public Guid? PositionId { get; set; }

    [NichtProtokolliert]
    public int? Positionsnummer { get; set; }

    [NichtProtokolliert]
    public Abweichungsmerkmal Merkmal { get; set; }

    public string Kurztext => Positionsnummer is { } nr ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{nr}/{Merkmal}") : Merkmal.ToString();

    /// <summary>Text der Bestellung; bei Preis und Menge steht der Wert in <see cref="LautZahl"/>.</summary>
    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? LautBestellung { get; set; }

    /// <summary>Unser Wert; ist die Bestellung übernommen, der davor.</summary>
    [NichtProtokolliert]
    public string? UnserWert { get; set; }

    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public decimal? LautZahl { get; set; }

    [NichtProtokolliert]
    public decimal? UnserZahl { get; set; }

    /// <summary>Nur beim Preis: Preiseinheit, zu der <see cref="LautZahl"/> gilt.</summary>
    [NichtProtokolliert]
    public int LautJe { get; set; } = 1;

    [NichtProtokolliert]
    public int UnserJe { get; set; } = 1;

    /// <summary>Wer keine Preise sieht, erfährt auch nicht, dass über einen gestritten wird.</summary>
    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public Abweichungsentscheidung Entscheidung { get; set; }

    /// <summary>Freiwillig; nur intern.</summary>
    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Grund { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }
}

/// <summary>Tabelle <c>auftrag.klaerungspunkt</c>: von einem Menschen bestätigte Punkte; berechnete werden nie gespeichert.</summary>
[ProtokollTeil("Klärung", Bezeichner = nameof(Kurztext))]
internal sealed class KlaerungspunktEintrag : IVersioniert
{
    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public Guid PositionId { get; set; }

    [NichtProtokolliert]
    public int Positionsnummer { get; set; }

    [NichtProtokolliert]
    public Klaerungsart Art { get; set; }

    public string Kurztext => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Positionsnummer}/{Art}");

    [AuchBeimAnlegen]
    public bool Erledigt { get; set; }

    /// <summary>Beistellung: erwarteter Eingang.</summary>
    [AuchBeimAnlegen]
    public DateOnly? Tag { get; set; }

    /// <summary>Beistellung: Menge in der Einheit der Position.</summary>
    [AuchBeimAnlegen]
    public decimal? Menge { get; set; }

    /// <summary>Fremdleistung: Arbeitstage zusätzlich zur Lieferzeit.</summary>
    [AuchBeimAnlegen]
    public int? Tage { get; set; }

    /// <summary>Vermerk oder die Frage der Arbeitsvorbereitung.</summary>
    [AuchBeimAnlegen]
    public string? Vermerk { get; set; }

    /// <summary>Antwort des Vertriebs auf eine Rückfrage.</summary>
    public string? Antwort { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }

    [NichtProtokolliert]
    public string? AntwortVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AntwortAm { get; set; }

    public int Version { get; set; } = 1;
}

// ---- Nach der Bestätigung (Konzept Auftrag, 8) ----

/// <summary>Tabelle <c>auftrag.aenderungsantrag</c>: neue Werte getrennt vom Auftrag, bis sie bestätigt sind. Bis dahin gilt der bisherige Stand.</summary>
[ProtokollTeil("Änderungsantrag", Bezeichner = nameof(Nummer))]
internal sealed class AenderungsantragEintrag : IVersioniert
{
    public const string Offen = "Offen";
    public const string Bestaetigt = "Bestaetigt";
    public const string Verworfen = "Verworfen";

    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    [AuchBeimAnlegen]
    public Aenderungsausloeser Ausloeser { get; set; }

    [AuchBeimAnlegen, Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Grund { get; set; }

    /// <summary><see cref="Antragswerte"/>; ins Protokoll kommen die Werte mit der Bestätigung.</summary>
    [NichtProtokolliert]
    public string Werte { get; set; } = "{}";

    /// <summary>Eine Position oder der ganze Auftrag wird storniert: Das bestätigt nur, wer stornieren darf.</summary>
    [AuchBeimAnlegen]
    public bool Storno { get; set; }

    /// <summary>Die Arbeitsvorbereitung muss sagen, was schon gefertigt oder beschafft ist.</summary>
    [NichtProtokolliert]
    public bool BrauchtStand { get; set; }

    /// <summary>Antwort der Arbeitsvorbereitung; nennt sie Kosten, dann nur als Vermerk.</summary>
    public string? Fertigungsstand { get; set; }

    [NichtProtokolliert]
    public string? StandVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? StandAm { get; set; }

    /// <summary>Prüfsumme der Ware, zu der die Arbeitsvorbereitung gefragt ist; ein geänderter Preis fragt sie nicht noch einmal.</summary>
    [NichtProtokolliert]
    public string Warenstand { get; set; } = "";

    [NichtProtokolliert]
    public bool Freigabepflichtig { get; set; }

    /// <summary>Anmeldenamen aller, die Werte des Antrags eingetragen haben; keiner von ihnen gibt ihn frei.</summary>
    [NichtProtokolliert]
    public string[] Bearbeiter { get; set; } = [];

    public string? FreigabeVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigabeAm { get; set; }

    [NichtProtokolliert]
    public string? Freigabestand { get; set; }

    public string Status { get; set; } = Offen;

    /// <summary>Warum der Antrag verworfen ist; freiwillig.</summary>
    [Feldberechtigung(AuftragBerechtigungen.PreisSehen)]
    public string? Verwerfgrund { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }

    [NichtProtokolliert]
    public string? ErledigtVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? ErledigtAm { get; set; }

    public int Version { get; set; } = 1;

    /// <summary>Bei wem der Antrag liegt; dieselbe Regel wie in der Liste (<see cref="Auftragsliste"/>).</summary>
    public Wartestelle WartetAuf => BrauchtStand && StandVon is null ? Wartestelle.Arbeitsvorbereitung : Storno || (Freigabepflichtig && FreigabeVon is null) ? Wartestelle.Freigabe : Wartestelle.Vertrieb;
}

/// <summary>Tabelle <c>auftrag.liefermeldung</c>. Eine zurückgenommene Meldung bleibt stehen und zählt nicht mehr.</summary>
[ProtokollTeil("Lieferung", Bezeichner = nameof(Kurztext))]
internal sealed class LiefermeldungEintrag
{
    public const string Hand = "Hand";

    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public Guid EinteilungId { get; set; }

    [NichtProtokolliert]
    public int Positionsnummer { get; set; }

    [NichtProtokolliert]
    public int Einteilungsnummer { get; set; }

    public string Kurztext => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Positionsnummer}/{Einteilungsnummer}");

    [AuchBeimAnlegen]
    public decimal Menge { get; set; }

    [AuchBeimAnlegen]
    public DateOnly Datum { get; set; }

    /// <summary>„Hand“ oder die Kennung des meldenden Moduls.</summary>
    [NichtProtokolliert]
    public string Quelle { get; set; } = Hand;

    /// <summary>Schlüssel des Lieferscheins; mit Quelle und Einteilung eindeutig, damit eine Meldung nur einmal zählt.</summary>
    [AuchBeimAnlegen]
    public string Beleg { get; set; } = "";

    /// <summary>Warum trotz der Kundenvorgabe „keine Teillieferung“ ein Teil hinausgeht.</summary>
    [AuchBeimAnlegen]
    public string? Vermerk { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? RuecknahmeAm { get; set; }

    [NichtProtokolliert]
    public string? RuecknahmeVon { get; set; }

    public string? Ruecknahmegrund { get; set; }
}

/// <summary>Warum eine offene, bestätigte Position noch einmal anzusehen ist.</summary>
public enum Pruefanlass
{
    /// <summary>Index oder Artikel ist nach der Bestätigung gesperrt worden.</summary>
    Artikelsperre,
    Kundensperre,
    Vorgabe,
}

public enum Pruefentscheidung
{
    /// <summary>Läuft weiter wie bestätigt.</summary>
    Weiter,
    Halt,
}

/// <summary>Tabelle <c>auftrag.pruefzeile</c>: eine offene Position, die eine Sperre oder geänderte Vorgabe trifft, mit der Entscheidung eines Menschen. Sperren am Artikel stehen erst mit der Entscheidung hier; davor rechnet die Liste sie aus.</summary>
[ProtokollTeil("Prüfung", Bezeichner = nameof(Kurztext))]
internal sealed class PruefzeileEintrag
{
    public Guid Id { get; set; }

    public Guid AuftragId { get; set; }

    [NichtProtokolliert]
    public Guid PositionId { get; set; }

    [NichtProtokolliert]
    public int Positionsnummer { get; set; }

    public string Kurztext => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Positionsnummer}/{Anlass}");

    [NichtProtokolliert]
    public Pruefanlass Anlass { get; set; }

    /// <summary>Kennung der Sperre, der Vorgabe oder des Index.</summary>
    [NichtProtokolliert]
    public string Merkmal { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Seit { get; set; }

    [AuchBeimAnlegen]
    public Pruefentscheidung? Entscheidung { get; set; }

    [AuchBeimAnlegen]
    public string? Vermerk { get; set; }

    [NichtProtokolliert]
    public string? Von { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? Am { get; set; }
}

/// <summary>Tabelle <c>auftrag.einstellung</c>: höchstens ein Satz je Mandant; ohne ihn gelten die Vorgaben ab Werk.</summary>
[Protokolliert("Auftragseinstellung", Schluessel = nameof(MandantNummer))]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Arbeitstage, wenn die Position keine eigene Lieferzeit hat; null = keine Vorgabe.</summary>
    [AuchBeimAnlegen]
    public int? LieferzeitZuschnitt { get; set; } = 5;

    [AuchBeimAnlegen]
    public int? LieferzeitArtikel { get; set; } = 5;

    [AuchBeimAnlegen]
    public int? LieferzeitFertigteil { get; set; }

    /// <summary>Der Vertrieb sagt den Termin innerhalb der Lieferzeit selbst zu.</summary>
    [AuchBeimAnlegen]
    public bool SelbstZuschnitt { get; set; } = true;

    [AuchBeimAnlegen]
    public bool SelbstArtikel { get; set; } = true;

    [AuchBeimAnlegen]
    public bool EndbetragAusweisen { get; set; }

    [AuchBeimAnlegen]
    public decimal Steuersatz { get; set; } = 19m;

    /// <summary>So weit darf der Vertrieb unter dem gefundenen Preis bleiben, in %.</summary>
    [AuchBeimAnlegen]
    public decimal FreigabeProzent { get; set; } = Freigabegrenzen.AbWerk.Prozent;

    /// <summary>Preis von Hand ohne Vergleich: bis zu diesem Positionswert in Euro ohne Freigabe.</summary>
    [AuchBeimAnlegen]
    public decimal FreigabeFreiEuro { get; set; } = Freigabegrenzen.AbWerk.FreiEuro;

    public Freigabegrenzen Grenzen => new(FreigabeProzent, FreigabeFreiEuro);

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public int? Lieferzeit(Auftragspositionsart art) => art switch
    {
        Auftragspositionsart.Zuschnitt => LieferzeitZuschnitt,
        Auftragspositionsart.Artikel => LieferzeitArtikel,
        Auftragspositionsart.Fertigteil => LieferzeitFertigteil,
        _ => null,
    };

    public bool Selbst(Auftragspositionsart art) => art switch
    {
        Auftragspositionsart.Zuschnitt => SelbstZuschnitt,
        Auftragspositionsart.Artikel => SelbstArtikel,
        _ => false,
    };
}
