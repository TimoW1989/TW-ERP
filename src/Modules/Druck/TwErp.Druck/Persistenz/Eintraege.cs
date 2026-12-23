using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Data;

namespace TwErp.Druck.Persistenz;

/// <summary>Tabelle <c>druck.firma</c>: höchstens ein Satz je Mandant. Felder leer = nicht gepflegt, nie geraten.</summary>
[Protokolliert("Firmendaten", Schluessel = nameof(Protokollschluessel))]
internal sealed class FirmaEintrag : IMandantEigen, IVersioniert
{
    public const string Schluesselwort = "Firma";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Protokollschluessel { get; } = Schluesselwort;

    [AuchBeimAnlegen]
    public string? Firma { get; set; }

    [AuchBeimAnlegen]
    public Rechtsform Rechtsform { get; set; }

    public string? Strasse { get; set; }

    public string? Plz { get; set; }

    public string? Ort { get; set; }

    public string? Sitz { get; set; }

    public string? Telefon { get; set; }

    public string? EMail { get; set; }

    public string? Internet { get; set; }

    public string? Registergericht { get; set; }

    public string? Registernummer { get; set; }

    public string? Aufsichtsrat { get; set; }

    public string? KomplFirma { get; set; }

    public string? KomplSitz { get; set; }

    public string? KomplRegistergericht { get; set; }

    public string? KomplRegisternummer { get; set; }

    public string? KomplAufsichtsrat { get; set; }

    [AuchBeimAnlegen]
    public string? UstIdNr { get; set; }

    [AuchBeimAnlegen]
    public string? Steuernummer { get; set; }

    [AuchBeimAnlegen]
    public string? WirtschaftsIdNr { get; set; }

    public string? Agb { get; set; }

    public string? AgbEn { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public List<VertretungEintrag> Vertretung { get; } = [];

    public Firmendaten Daten() => new()
    {
        Firma = Firma,
        Rechtsform = Rechtsform,
        Strasse = Strasse,
        Plz = Plz,
        Ort = Ort,
        Sitz = Sitz,
        Telefon = Telefon,
        EMail = EMail,
        Internet = Internet,
        Registergericht = Registergericht,
        Registernummer = Registernummer,
        Aufsichtsrat = Aufsichtsrat,
        Komplementaerin = new(KomplFirma, KomplSitz, KomplRegistergericht, KomplRegisternummer, KomplAufsichtsrat),
        Vertretung = [.. Vertretung.OrderBy(v => v.Position).Select(v => new Vertreter(v.Vorname, v.Nachname, v.Funktion, v.Komplementaerin))],
        UstIdNr = UstIdNr,
        Steuernummer = Steuernummer,
        WirtschaftsIdNr = WirtschaftsIdNr,
        Agb = Agb,
        AgbEn = AgbEn,
    };

    /// <summary>Übernimmt geprüfte Angaben; Zeilen der Vertretung bleiben an ihrer Stelle, damit das Protokoll alt und neu nebeneinander zeigt.</summary>
    public void Setzen(Firmendaten f)
    {
        (Firma, Rechtsform, Strasse, Plz, Ort, Sitz) = (f.Firma, f.Rechtsform, f.Strasse, f.Plz, f.Ort, f.Sitz);
        (Telefon, EMail, Internet) = (f.Telefon, f.EMail, f.Internet);
        (Registergericht, Registernummer, Aufsichtsrat) = (f.Registergericht, f.Registernummer, f.Aufsichtsrat);
        (KomplFirma, KomplSitz, KomplRegistergericht, KomplRegisternummer, KomplAufsichtsrat) = f.Komplementaerin;
        (UstIdNr, Steuernummer, WirtschaftsIdNr, Agb, AgbEn) = (f.UstIdNr, f.Steuernummer, f.WirtschaftsIdNr, f.Agb, f.AgbEn);
        Vertretung.Sort((a, b) => a.Position.CompareTo(b.Position));
        if (Vertretung.Count > f.Vertretung.Count)
        {
            Vertretung.RemoveRange(f.Vertretung.Count, Vertretung.Count - f.Vertretung.Count);
        }
        for (var i = 0; i < f.Vertretung.Count; i++)
        {
            if (i == Vertretung.Count)
            {
                Vertretung.Add(new() { Position = i + 1 });
            }
            var (z, v) = (Vertretung[i], f.Vertretung[i]);
            (z.Position, z.Vorname, z.Nachname, z.Funktion, z.Komplementaerin) = (i + 1, v.Vorname, v.Nachname, v.Funktion, v.Komplementaerin);
        }
    }
}

/// <summary>Tabelle <c>druck.vertretung</c>: gesetzliche Vertretung der Firma oder ihrer Komplementärin.</summary>
[ProtokollTeil("Vertretung", Bezeichner = nameof(Position))]
internal sealed class VertretungEintrag
{
    public Guid Id { get; set; }

    public Guid FirmaId { get; set; }

    public int Position { get; set; }

    public string Vorname { get; set; } = "";

    public string Nachname { get; set; } = "";

    public Funktion Funktion { get; set; }

    public bool Komplementaerin { get; set; }
}

/// <summary>Tabelle <c>druck.bankverbindung</c>; genau eine je Mandant ist der Standard, sobald es eine gibt.</summary>
[Protokolliert("Bankverbindung")]
internal sealed class BankEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Ohne Leerzeichen.</summary>
    [AuchBeimAnlegen]
    public string Iban { get; set; } = "";

    [AuchBeimAnlegen]
    public string? Bic { get; set; }

    [AuchBeimAnlegen]
    public string Bank { get; set; } = "";

    /// <summary>Leer: die Firma selbst.</summary>
    [AuchBeimAnlegen]
    public string? Inhaber { get; set; }

    [AuchBeimAnlegen]
    public string Waehrung { get; set; } = "EUR";

    public bool Standard { get; set; }

    /// <summary>Steht auch dann im Seitenfuß, wenn für den Beleg eine andere gewählt ist.</summary>
    public bool ImmerNennen { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    /// <summary>Belegarten, für die sie vorbelegt ist; mit Komma getrennt.</summary>
    public string? Belegarten { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Bank Daten() => new(Iban, Bic, Bank, Inhaber, Waehrung, Standard, ImmerNennen, GueltigAb, GueltigBis, [.. (Belegarten ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<Belegart>)]);
}

/// <summary>Tabelle <c>druck.briefkopf</c>: freie Texte neben den Firmendaten, höchstens ein Satz je Mandant. Leer = nicht gepflegt, nie geraten.</summary>
[Protokolliert("Briefkopf", Schluessel = nameof(Protokollschluessel))]
internal sealed class BriefkopfEintrag : IMandantEigen, IVersioniert
{
    public const string Schluesselwort = "Belege";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Protokollschluessel { get; } = Schluesselwort;

    /// <summary>Leer: Firma und Anschrift aus den Firmendaten.</summary>
    public string? Absenderzeile { get; set; }

    public string? Kopfzeilen { get; set; }

    /// <summary>Freier Zusatz unter den Angaben aus den Feldern.</summary>
    public string? Zusatz { get; set; }

    /// <summary>Für englische Belege; leer gilt der deutsche.</summary>
    public string? ZusatzEn { get; set; }

    /// <summary>Der Zusatz enthält noch den freien Seitenfuß aus der Zeit vor den Feldern (Migration); die Pflege weist darauf hin, bis jemand ihn geprüft hat.</summary>
    public bool ZusatzPruefen { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Vorlage Vorlage() => new(Absenderzeile, Kopfzeilen, Zusatz, ZusatzEn);
}

/// <summary>Tabelle <c>druck.logo</c>: höchstens eines je Mandant, nur in der geprüften Fassung (<see cref="Logoleser"/>).</summary>
[Protokolliert("Logo", Schluessel = nameof(Protokollschluessel))]
internal sealed class LogoEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Protokollschluessel { get; } = BriefkopfEintrag.Schluesselwort;

    /// <summary>Name der hochgeladenen Datei, nur zum Wiedererkennen.</summary>
    [AuchBeimAnlegen]
    public string Dateiname { get; set; } = "";

    [NichtProtokolliert]
    public byte[] Inhalt { get; set; } = [];

    /// <summary>Sonst JPEG.</summary>
    public bool Png { get; set; }

    public int Breite { get; set; }

    public int Hoehe { get; set; }

    [AuchBeimAnlegen]
    public string Pruefsumme { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Logo Logo() => new(Inhalt, Png, Breite, Hoehe);
}

/// <summary>Tabelle <c>druck.textbaustein</c>.</summary>
[Protokolliert("Textbaustein", Schluessel = nameof(Protokollschluessel))]
internal sealed class TextbausteinEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Eindeutig je Sprache; dieselbe Kennung in beiden Sprachen gehört zusammen.</summary>
    public string Kennung { get; set; } = "";

    public Belegart Belegart { get; set; }

    public Textplatz Platz { get; set; }

    public Belegsprache Sprache { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string Text { get; set; } = "";

    /// <summary>Partnernummer; gesetzt = nur für diesen Kunden.</summary>
    public string? Partner { get; set; }

    /// <summary>Höchstens eine je Belegart, Platz, Sprache und Partner; Positionstexte haben keine.</summary>
    public bool Vorgabe { get; set; }

    public string Protokollschluessel => $"{Kennung}/{Sprache}";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
