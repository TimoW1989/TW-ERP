using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Staffelstufe: Ab dieser Menge gilt der Preis für die ganze Menge.</summary>
/// <param name="AbMenge">Einschließlich, in der Basiseinheit der Zeile; die erste Stufe beginnt bei 0.</param>
/// <param name="Preis">Je Preismenge der Zeile.</param>
public sealed record Staffelstufe(decimal AbMenge, decimal Preis);

/// <summary>Schlüssel einer Zeile für Halbzeuge ohne eigene Artikelzeile.</summary>
/// <param name="Sorte">Teil des Schlüssels: eine Zeile ohne Sorte gilt nur für Artikel ohne Sorte.</param>
/// <param name="Farbe">null = jede Farbe.</param>
/// <param name="Oberflaeche">null = jede Oberfläche.</param>
/// <param name="DickeVon">Einschließlich; null = nach unten offen.</param>
/// <param name="DickeBis">Einschließlich; null = nach oben offen.</param>
public sealed record Preisgruppe(string Werkstoff, string? Sorte, string Form, string? Farbe, string? Oberflaeche, decimal? DickeVon, decimal? DickeBis);

/// <summary>Zeile einer Preisliste: entweder <paramref name="Artikel"/> oder <paramref name="Gruppe"/>.</summary>
/// <param name="Index">Nur mit Artikel; null = jeder Index.</param>
/// <param name="Basis">Einheit des Preises: KG, M2, M oder STK.</param>
/// <param name="Mindestpreis">Mindestbetrag je Position in der Währung der Liste; null = keiner.</param>
public sealed record Blattzeile(int Nr, string? Artikel, string? Index, Preisgruppe? Gruppe, string Basis, decimal Preismenge, IReadOnlyList<Staffelstufe> Staffel, decimal? Mindestpreis = null);

/// <summary>Freigegebene Version einer Preisliste.</summary>
/// <param name="Kunde">Partnernummer; null = Standardliste.</param>
public sealed record Preisblatt(string Nummer, int Version, string? Kunde, string Waehrung, DateOnly GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Blattzeile> Zeilen)
{
    /// <summary>Vereinbarung statt Liste: genau ein Artikel mit genau einem Index, die erste Stufe darf über 0 beginnen. Nennt den Beleg, z. B. „Angebot 2000001/2“; null bei Listen.</summary>
    public string? AusBeleg { get; init; }

    /// <summary>Vereinbarung, die noch niemand freigegeben hat: Sie gilt nicht, die Preisfindung nennt sie nur.</summary>
    public bool Wartet { get; init; }

    public bool IstVereinbarung => AusBeleg is not null;

    /// <summary>„Kundenblatt 500001/1“, „Preisliste 500000/3“ oder „Vereinbarung V-000001 aus Angebot 2000001/2“.</summary>
    public string Name => IstVereinbarung ? $"Vereinbarung {Nummer} aus {AusBeleg}" : $"{(Kunde is null ? "Preisliste" : "Kundenblatt")} {Nummer}/{Version}";
}

/// <summary>Was die Preisfindung über den Artikel wissen muss.</summary>
/// <param name="DickeMm">Dicke des Halbzeugs vor dem Hobeln; null bei Formen ohne Dicke.</param>
/// <param name="Umrechnung">Basiseinheit und Brücken; das Gewicht eines gehobelten Zuschnitts ist darin das vor dem Hobeln.</param>
/// <param name="NachMass">Zuschnitt nach Maß aus dieser Platte. Preise je Stück oder Meter gelten für die ganze Platte und deshalb nicht für ihn. Ohne Plattenartikel ist <paramref name="Nummer"/> leer.</param>
public sealed record Preisartikel(string Nummer, string? Index, string? Werkstoff, string? Sorte, string Form, string? Farbe, string? Oberflaeche, decimal? DickeMm, Artikelumrechnung Umrechnung,
    bool NachMass = false)
{
    /// <summary>Zeichnungsindizes, die noch niemand freigegeben hat.</summary>
    public IReadOnlyList<string> InArbeit { get; init; } = [];

    public Belegmaterial? Material => Werkstoff is null ? null : new(Werkstoff, Sorte, Form, Farbe, Oberflaeche, DickeMm);
}

/// <summary>Was gilt, wenn das Preisblatt des Kunden abgelaufen ist (Einstellung je Mandant).</summary>
public enum Ablaufverhalten
{
    /// <summary>Standardpreis mit Warnung.</summary>
    Standardpreis,

    /// <summary>Das alte Blatt gilt mit Warnung weiter.</summary>
    Weitergelten,

    /// <summary>Kein Preis, bis jemand entscheidet.</summary>
    KeinPreis,
}
