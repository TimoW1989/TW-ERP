using TwErp.Kernel.Data;

namespace TwErp.Material.Persistenz;

/// <summary>Gemeinsame Felder der Stammdaten: Mandant und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>Tabelle <c>material.werkstoff</c>.</summary>
[Protokolliert("Werkstoff", Schluessel = nameof(Nummer))]
internal sealed class WerkstoffEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Fachlicher Schlüssel je Mandant (1.0038, PE1000), nach dem Anlegen fest.</summary>
    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string? Kurzname { get; set; }

    /// <summary><see cref="Domain.Werkstoffart"/> als Text.</summary>
    public string Art { get; set; } = "";

    public decimal DichteGcm3 { get; set; }

    /// <summary>Kennung der Schnittwerttabelle (P1 … KT).</summary>
    public string? Zerspanungsgruppe { get; set; }

    public string? Norm { get; set; }

    public string? Werkstoffnummer { get; set; }

    /// <summary>Für neue Artikel nicht wählbar.</summary>
    public bool Gesperrt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>material.artikel</c>: Träger von Einheit, Werkstoff, Form und Rezyklat-Merkmal.</summary>
[Protokolliert("Artikel", Schluessel = nameof(Nummer))]
internal sealed class ArtikelEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Fachlicher Schlüssel je Mandant, nach dem Anlegen fest.</summary>
    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    /// <summary><see cref="Domain.Artikelart"/> als Text.</summary>
    public string Art { get; set; } = "";

    public Guid? WerkstoffId { get; set; }

    /// <summary><see cref="Domain.Halbzeugform"/> als Text.</summary>
    public string Form { get; set; } = "";

    public decimal? Mass1 { get; set; }

    public decimal? Mass2 { get; set; }

    public decimal? Mass3 { get; set; }

    public decimal? Laenge { get; set; }

    public decimal? Breite { get; set; }

    /// <summary>Übersteuert die Werkstoffdichte (Rezeptur mit Additiv, Mahlgut).</summary>
    public decimal? DichteGcm3 { get; set; }

    public string? Farbe { get; set; }

    /// <summary>Kennzeichnung (REIN, RC Schwarz, RC Bunt).</summary>
    public string? Sorte { get; set; }

    /// <summary>Zeichnungsnummer (Kunde oder eigen); Dateien je Index hängt später das DMS an (Artikel + Nummer + Index).</summary>
    public string? Zeichnungsnummer { get; set; }

    /// <summary>Aktueller Index: genau einer der freigegebenen <see cref="Indizes"/>, Vorschlag für neue Vorgänge.</summary>
    public string? Zeichnungsindex { get; set; }

    /// <summary>Zeichnungsteil: Zeichnungsnummer und ein aktueller (freigegebener) Index sind Pflicht.</summary>
    public bool Zeichnungsteil { get; set; }

    /// <summary><see cref="Domain.Rezyklatart"/> als Text.</summary>
    public string Rezyklat { get; set; } = "";

    public bool Chargenpflichtig { get; set; }

    public string Basiseinheit { get; set; } = "";

    public string Lagereinheit { get; set; } = "";

    public string? Einkaufseinheit { get; set; }

    public string? Verkaufseinheit { get; set; }

    public bool Gesperrt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<ArtikelEinheitEintrag> Einheiten { get; } = [];

    public ICollection<ArtikelIndexEintrag> Indizes { get; } = [];
}

/// <summary>Tabelle <c>material.artikel_index</c>: Stand einer Zeichnung; mehrere freigegeben, genau einer aktuell.</summary>
[ProtokollTeil("Index", Bezeichner = nameof(Index))]
internal sealed class ArtikelIndexEintrag : Domain.IIndexzeile
{
    public Guid Id { get; set; }

    public Guid ArtikelId { get; set; }

    public string Index { get; set; } = "";

    public Domain.Indexstatus Status { get; set; }

    /// <summary>Nicht gespeichert: gleich <see cref="ArtikelEintrag.Zeichnungsindex"/> (siehe <c>ArtikelindexEndpunkte.Markieren</c>).</summary>
    public bool Aktuell { get; set; }

    public DateOnly? GueltigAb { get; set; }

    public string Aenderungsgrund { get; set; } = "";

    public string? Aenderungsnotiz { get; set; }

    public string? Sperrgrund { get; set; }

    public DateTimeOffset? FreigegebenAm { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }
}

/// <summary>Tabelle <c>material.artikel_einheit</c>: Brücke <c>Zaehler Einheit = Nenner Basiseinheit</c>.</summary>
[ProtokollTeil("Umrechnung", Bezeichner = nameof(Einheit))]
internal sealed class ArtikelEinheitEintrag
{
    /// <summary>Vergibt EF beim Hinzufügen (nicht selbst setzen: sonst gilt eine neue Zeile am geladenen Artikel als geändert).</summary>
    public Guid Id { get; set; }

    public Guid ArtikelId { get; set; }

    public string Einheit { get; set; } = "";

    public decimal Zaehler { get; set; }

    public decimal Nenner { get; set; }

    /// <summary><see cref="Domain.Einheitherkunft"/> als Text: Berechnet (beim Sichern neu) oder Manuell.</summary>
    public string Herkunft { get; set; } = "";
}
