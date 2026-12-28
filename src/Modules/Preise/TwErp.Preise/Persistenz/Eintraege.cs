using System.Globalization;
using System.Text.Json;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Gemeinsame Felder: Id und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>
/// Tabelle <c>preise.preisliste</c>: eine Zeile je Version einer Liste. Freigegebene Versionen ändern sich nicht mehr, außer dass sie zurückgezogen werden.
/// </summary>
[Protokolliert("Preisliste", Schluessel = nameof(Kennung))]
internal sealed class PreislisteEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public int Versionsnummer { get; set; }

    /// <summary>Fachlicher Schlüssel „500001/2“.</summary>
    public string Kennung => string.Create(CultureInfo.InvariantCulture, $"{Nummer}/{Versionsnummer}");

    public string Bezeichnung { get; set; } = "";

    [NichtProtokolliert]
    public Preisart Preisart { get; set; }

    /// <summary>Partnernummer; null = Standardliste. Nach dem Anlegen fest.</summary>
    [AuchBeimAnlegen]
    public string? Kunde { get; set; }

    /// <summary>Kurzname beim Anlegen, für Liste und Suche.</summary>
    [NichtProtokolliert]
    public string? Kundenname { get; set; }

    public string Waehrung { get; set; } = "";

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    public Listenstatus Status { get; set; }

    public string? Bemerkung { get; set; }

    public Guid? ErstelltVonId { get; set; }

    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public Guid? GeaendertVonId { get; set; }

    [NichtProtokolliert]
    public string GeaendertVon { get; set; } = "";

    [NichtProtokolliert]
    public string? FreigegebenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigegebenAm { get; set; }

    public string? Rueckzugsgrund { get; set; }

    /// <summary>Sammeländerung, aus der die Version entstand; null = von Hand oder aus einer Datei.</summary>
    [NichtProtokolliert]
    public Guid? LaufId { get; set; }

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<PreiszeileEintrag> Zeilen { get; } = [];

    /// <summary>Kopf ohne Zeilen; die Auskunft lädt nur die passenden.</summary>
    public Preisblatt ZuDomain(IEnumerable<PreiszeileEintrag> zeilen) => new(Nummer, Versionsnummer, Kunde, Waehrung, GueltigAb, GueltigBis, [.. zeilen.OrderBy(z => z.Nr).Select(z => z.ZuDomain())]);
}

/// <summary>Tabelle <c>preise.preiszeile</c>: Preis zu einem Artikel oder einer Preisgruppe.</summary>
[ProtokollTeil("Zeile", Bezeichner = nameof(Kurztext))]
internal sealed class PreiszeileEintrag
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Guid Id { get; set; }

    public Guid ListeId { get; set; }

    /// <summary>Position in der Liste, ab 1. In freigegebenen Versionen fest, deshalb in der Herkunft nennbar.</summary>
    [NichtProtokolliert]
    public int Nr { get; set; }

    public string? Artikel { get; set; }

    public string? ArtikelIndex { get; set; }

    public string? Werkstoff { get; set; }

    public string? Sorte { get; set; }

    public string? Form { get; set; }

    public string? Farbe { get; set; }

    public string? Oberflaeche { get; set; }

    public decimal? DickeVon { get; set; }

    public decimal? DickeBis { get; set; }

    public string Basis { get; set; } = "";

    public decimal Preismenge { get; set; } = 1m;

    /// <summary>jsonb: Liste von <see cref="Staffelstufe"/>, aufsteigend.</summary>
    [Feldberechtigung(PreiseRechte.ListeSehen)]
    public string Staffel { get; set; } = "[]";

    /// <summary>Mindestbetrag je Position in der Währung der Liste.</summary>
    [Feldberechtigung(PreiseRechte.ListeSehen)]
    public decimal? Mindestpreis { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Erkennbar im Protokoll, auch wenn sich die Position verschiebt.</summary>
    public string Kurztext => Artikel is not null
        ? string.Join(' ', new[] { Artikel, ArtikelIndex }.Where(t => t is not null))
        : string.Join(' ', new[] { Werkstoff, Sorte, Form, Farbe, Oberflaeche, Dickentext }.Where(t => t is not null));

    private string? Dickentext => (DickeVon, DickeBis) switch
    {
        (null, null) => null,
        ({ } von, null) => $"ab {Preistext.Zahl(von)} mm",
        (null, { } bis) => $"bis {Preistext.Zahl(bis)} mm",
        ({ } von, { } bis) when von == bis => $"{Preistext.Zahl(von)} mm",
        ({ } von, { } bis) => $"{Preistext.Zahl(von)}–{Preistext.Zahl(bis)} mm",
    };

    public IReadOnlyList<Staffelstufe> Stufen => JsonSerializer.Deserialize<List<Staffelstufe>>(Staffel, Json) ?? [];

    public Blattzeile ZuDomain() => new(Nr, Artikel, ArtikelIndex,
        Werkstoff is null ? null : new Preisgruppe(Werkstoff, Sorte, Form ?? "", Farbe, Oberflaeche, DickeVon, DickeBis), Basis, Preismenge, Stufen, Mindestpreis);

    /// <summary>Übernimmt eine geprüfte Zeile.</summary>
    public void Uebernehmen(Blattzeile z, string? bemerkung)
    {
        Nr = z.Nr;
        (Artikel, ArtikelIndex) = (z.Artikel, z.Index);
        (Werkstoff, Sorte, Form, Farbe, Oberflaeche) = (z.Gruppe?.Werkstoff, z.Gruppe?.Sorte, z.Gruppe?.Form, z.Gruppe?.Farbe, z.Gruppe?.Oberflaeche);
        (DickeVon, DickeBis) = (z.Gruppe?.DickeVon, z.Gruppe?.DickeBis);
        (Basis, Preismenge, Mindestpreis, Bemerkung) = (z.Basis, z.Preismenge, z.Mindestpreis, bemerkung);
        Staffel = JsonSerializer.Serialize(z.Staffel, Json);
    }
}

/// <summary>Tabelle <c>preise.regel</c>: Zuschlag des Mandanten, je Kunde und Preisgruppe abweichend. Ab Werk leer.</summary>
[Protokolliert("Zuschlagsregel")]
internal sealed class RegelEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public Zuschlagsart Art { get; set; }

    [AuchBeimAnlegen]
    public Zuschlagsbezug Bezug { get; set; }

    [AuchBeimAnlegen, Feldberechtigung(PreiseRechte.ListeSehen)]
    public decimal Wert { get; set; }

    /// <summary>Partnernummer; null = alle Kunden.</summary>
    [AuchBeimAnlegen]
    public string? Kunde { get; set; }

    [NichtProtokolliert]
    public string? Kundenname { get; set; }

    [AuchBeimAnlegen]
    public string? Werkstoff { get; set; }

    [AuchBeimAnlegen]
    public string? Sorte { get; set; }

    [AuchBeimAnlegen]
    public string? Form { get; set; }

    [AuchBeimAnlegen]
    public string? Farbe { get; set; }

    [AuchBeimAnlegen]
    public string? Oberflaeche { get; set; }

    [AuchBeimAnlegen]
    public decimal? DickeVon { get; set; }

    [AuchBeimAnlegen]
    public decimal? DickeBis { get; set; }

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    [AuchBeimAnlegen]
    public bool ImBeleg { get; set; } = true;

    public string? Belegtext { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary><see cref="Zuschlagsregeln.Schluessel"/>, je Mandant eindeutig.</summary>
    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Zuschlagsregel ZuDomain() => new(Art, Bezug, Wert, Kunde, Werkstoff is null ? null : new(Werkstoff, Sorte, Form, Farbe, Oberflaeche, DickeVon, DickeBis), GueltigAb, GueltigBis, ImBeleg, Belegtext);

    /// <summary>Übernimmt eine geprüfte Regel.</summary>
    public void Uebernehmen(Zuschlagsregel r, string? kundenname, string? bemerkung)
    {
        (Art, Bezug, Wert, Kunde, Kundenname) = (r.Art, r.Bezug, r.Wert, r.Kunde, kundenname);
        (Werkstoff, Sorte, Form, Farbe, Oberflaeche) = (r.Bereich?.Werkstoff, r.Bereich?.Sorte, r.Bereich?.Form, r.Bereich?.Farbe, r.Bereich?.Oberflaeche);
        (DickeVon, DickeBis) = (r.Bereich?.DickeVon, r.Bereich?.DickeBis);
        (GueltigAb, GueltigBis, ImBeleg, Belegtext, Bemerkung) = (r.GueltigAb, r.GueltigBis, r.ImBeleg, r.Belegtext, bemerkung);
        Schluessel = Zuschlagsregeln.Schluessel(r);
    }
}

/// <summary>Tabelle <c>preise.einstellung</c>: höchstens ein Satz je Mandant; ohne ihn gilt ab Werk der leere.</summary>
[Protokolliert("Preiseinstellung", Schluessel = nameof(MandantNummer))]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public Ablaufverhalten AbgelaufenesKundenblatt { get; set; }

    /// <summary>Freigeben darf nur, wer die Version weder angelegt noch zuletzt geändert hat.</summary>
    [AuchBeimAnlegen]
    public bool FreigabeDurchAndere { get; set; }

    /// <summary>Vorbelegte Einheit neuer Zeilen nach Preisgruppe.</summary>
    [AuchBeimAnlegen]
    public string Basisvorgabe { get; set; } = "KG";

    /// <summary>Rundung des Preises je Einheit; der Positionswert steht immer auf Cent.</summary>
    [AuchBeimAnlegen]
    public Rundungsstufe Rundung { get; set; } = Rundungsstufe.Cent;

    /// <summary>Was ein Beleg unter dem Mindestauftragswert tut; den Betrag führt der Kundenstamm.</summary>
    [AuchBeimAnlegen]
    public Mindermengenart Mindermenge { get; set; }

    /// <summary>In €, nur bei <see cref="Mindermengenart.Pauschale"/>.</summary>
    [AuchBeimAnlegen]
    public decimal? Mindermengenpauschale { get; set; }

    /// <summary>So viele Tage vor dem Ende eines Preisblatts entsteht die Aufgabe.</summary>
    [AuchBeimAnlegen]
    public int VorwarnzeitTage { get; set; } = Preisblattfrist.VorwarnzeitAbWerk;

    /// <summary>So weit darf ein vereinbarter Preis oder ein selbst freigegebenes Blatt unter dem Standardpreis liegen; darüber entscheidet eine zweite Person.</summary>
    [AuchBeimAnlegen]
    public decimal FreigabeProzent { get; set; } = Preisfreigabe.ProzentAbWerk;

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
