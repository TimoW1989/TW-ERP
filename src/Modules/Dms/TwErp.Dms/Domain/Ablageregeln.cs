using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain;

/// <summary>Ein nicht entferntes Dokument am Objekt, wie die Regeln es sehen.</summary>
/// <param name="Stand">Zählt jede Änderung am Dokument (Version, Art, Entfernen).</param>
/// <param name="Sha256">Prüfsumme der neuesten Version.</param>
internal sealed record Bestand(Guid Id, string Dateiname, Dokumentart Art, int Stand, int Versionen, string Sha256);

/// <summary>Objekt aus Sicht des Benutzers: Rechte am Objekt und im Modul Dokumente zusammen.</summary>
internal sealed record Objektrechte(string Bezeichnung, bool Ablegen, bool Entfernen, string? Festgeschrieben, bool FestesAendern);

/// <summary>Was mit der Datei geschieht. <paramref name="Dokument"/>: betroffenes Dokument bei neuer Version oder schon vorhandener Datei.</summary>
internal sealed record Entscheidung(Ablagebefund Befund, Guid? Dokument = null, Dokumentart Art = default, string? Feld = null, string? Meldung = null);

/// <summary>Regeln für Ablegen, Ändern und Entfernen; ohne Datenbank.</summary>
internal static class Ablageregeln
{
    public const int GrundMaxLaenge = 200;

    /// <summary>Versionen je Dokument; wer mehr braucht, hat ein anderes Problem als fehlenden Platz.</summary>
    public const int MaxVersionen = 200;

    /// <summary>Beschreibt das Teil: an einem freigegebenen Index nicht mehr still austauschbar (Leitplanken F2, F3).</summary>
    public static bool BeschreibtTeil(Dokumentart art) => art is Dokumentart.Zeichnung or Dokumentart.Step;

    /// <summary>Ausgegebener Beleg: unveränderlich, für jeden und in jedem Zustand des Objekts.</summary>
    public static bool IstBeleg(Dokumentart art) => art is Dokumentart.Angebot or Dokumentart.Auftragsbestaetigung or Dokumentart.Reklamationsbericht;

    /// <summary>Arten, die ein Benutzer vergeben darf.</summary>
    public static IReadOnlyList<Dokumentart> Waehlbar { get; } = [.. Enum.GetValues<Dokumentart>().Where(a => !IstBeleg(a))];

    /// <param name="sha256">null vor dem Empfang: Die Festschreibung bleibt dann offen, denn genau dieselbe Datei ist immer zulässig.</param>
    public static Entscheidung Entscheide(Ablageauftrag auftrag, string dateiname, string? sha256, Objektrechte objekt, IReadOnlyList<Bestand> bestand, int maxJeObjekt)
    {
        if (!objekt.Ablegen)
        {
            return new(Ablagebefund.KeinRecht, Meldung: $"{objekt.Bezeichnung}: Dokumente ablegen dürfen Sie hier nicht.");
        }
        if (GrundFehler(auftrag.Grund, pflicht: false) is { } zuLang)
        {
            return new(Ablagebefund.Ungueltig, Feld: "grund", Meldung: zuLang);
        }

        var beleg = auftrag.Art is { } gewuenscht && IstBeleg(gewuenscht);
        if (beleg && !dateiname.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new(Ablagebefund.Ungueltig, Feld: "datei", Meldung: "Ein Beleg wird als PDF abgelegt.");
        }

        Bestand? ziel;
        if (auftrag.Dokument is { } id)
        {
            ziel = bestand.FirstOrDefault(b => b.Id == id);
            if (ziel is null)
            {
                return new(Ablagebefund.NichtGefunden, Meldung: "Das Dokument gibt es nicht mehr. Bitte neu laden.");
            }
            if (ziel.Sha256 == sha256)
            {
                return new(Ablagebefund.Vorhanden, ziel.Id, ziel.Art);
            }
            if (auftrag.Stand is { } stand && stand != ziel.Stand)
            {
                return new(Ablagebefund.Konflikt, Meldung: $"{ziel.Dateiname} wurde inzwischen von jemand anderem geändert. Neu laden und noch einmal ablegen.");
            }
            if (bestand.FirstOrDefault(b => b.Id != id && GleicherName(b, dateiname)) is { } anderes)
            {
                return new(Ablagebefund.Konflikt, Meldung: $"{anderes.Dateiname} liegt hier schon als eigenes Dokument.");
            }
        }
        else
        {
            // Dieselbe Datei als gewöhnliches Dokument ersetzt den Beleg nicht: sie wäre änderbar.
            if (sha256 is not null && bestand.FirstOrDefault(b => b.Sha256 == sha256 && (!beleg || IstBeleg(b.Art))) is { } gleiche)
            {
                return new(Ablagebefund.Vorhanden, gleiche.Id, gleiche.Art);
            }
            ziel = bestand.FirstOrDefault(b => GleicherName(b, dateiname));
        }

        // Vor dem Empfang offen lassen: Genau dieselbe Datei ist „schon vorhanden“, ein wiederholtes Ablegen schadet also nicht.
        if (sha256 is not null && ziel is not null && (beleg || IstBeleg(ziel.Art)))
        {
            return IstBeleg(ziel.Art) ? Unveraenderlich(ziel) : new(Ablagebefund.Konflikt, Meldung: $"{ziel.Dateiname} liegt hier schon als gewöhnliches Dokument. Bitte zuerst entfernen.");
        }

        var art = ziel?.Art ?? auftrag.Art ?? Dateiname.Artvorschlag(dateiname);
        if (ziel is null && !beleg && bestand.Count >= maxJeObjekt)
        {
            return new(Ablagebefund.Ungueltig, Feld: "datei", Meldung: $"{objekt.Bezeichnung} hat schon {bestand.Count} Dokumente; mehr als {maxJeObjekt} sind nicht vorgesehen.");
        }
        if (ziel is { Versionen: >= MaxVersionen })
        {
            return new(Ablagebefund.Ungueltig, Feld: "datei", Meldung: $"{ziel.Dateiname} hat schon {MaxVersionen} Versionen.");
        }
        // Die erste Zeichnung darf nachgereicht werden, auch wenn der Index schon freigegeben ist; ersetzen oder daneben legen nicht still.
        if (sha256 is not null && BeschreibtTeil(art) && (ziel is not null || bestand.Any(b => b.Art == art)) && Festschreibung(objekt, auftrag.Grund, art) is { } fest)
        {
            return fest;
        }
        return ziel is null ? new(Ablagebefund.Angelegt, null, art) : new(Ablagebefund.NeueVersion, ziel.Id, art);
    }

    /// <summary>Art berichtigen; null = zulässig.</summary>
    public static Entscheidung? PruefeArt(Bestand dokument, Dokumentart neu, string? grund, Objektrechte objekt, IReadOnlyList<Bestand> bestand)
    {
        if (!objekt.Ablegen)
        {
            return new(Ablagebefund.KeinRecht, Meldung: $"{objekt.Bezeichnung}: Dokumente ändern dürfen Sie hier nicht.");
        }
        if (GrundFehler(grund, pflicht: false) is { } zuLang)
        {
            return new(Ablagebefund.Ungueltig, Feld: "grund", Meldung: zuLang);
        }
        if (IstBeleg(dokument.Art))
        {
            return Unveraenderlich(dokument);
        }
        if (IstBeleg(neu))
        {
            return new(Ablagebefund.Ungueltig, Feld: "art", Meldung: $"Die Dokumentart {Text(neu)} vergibt nur das System.");
        }
        // Sonst ließe sich die Zeichnung erst umwidmen und dann ohne Spur ersetzen.
        return BeschreibtTeil(dokument.Art) || (BeschreibtTeil(neu) && bestand.Any(b => b.Id != dokument.Id && b.Art == neu))
            ? Festschreibung(objekt, grund, BeschreibtTeil(dokument.Art) ? dokument.Art : neu)
            : null;
    }

    /// <summary>Entfernen (Kennzeichen, der Inhalt bleibt); null = zulässig.</summary>
    public static Entscheidung? PruefeEntfernen(Bestand dokument, string? grund, Objektrechte objekt)
    {
        if (!objekt.Entfernen)
        {
            return new(Ablagebefund.KeinRecht, Meldung: $"{objekt.Bezeichnung}: Dokumente entfernen dürfen Sie hier nicht.");
        }
        if (IstBeleg(dokument.Art))
        {
            return Unveraenderlich(dokument);
        }
        if (GrundFehler(grund, pflicht: true) is { } fehler)
        {
            return new(Ablagebefund.Ungueltig, Feld: "grund", Meldung: fehler);
        }
        return BeschreibtTeil(dokument.Art) ? Festschreibung(objekt, grund, dokument.Art) : null;
    }

    public static string Text(Dokumentart art) => art switch
    {
        Dokumentart.Step => "STEP-Datei",
        Dokumentart.EMail => "E-Mail",
        Dokumentart.Auftragsbestaetigung => "Auftragsbestätigung",
        Dokumentart.Reklamationsbericht => "8D-Bericht",
        _ => art.ToString(),
    };

    private static Entscheidung Unveraenderlich(Bestand beleg) =>
        new(Ablagebefund.KeinRecht, Meldung: $"{beleg.Dateiname} ist ein ausgegebener Beleg und bleibt unverändert.");

    private static Entscheidung? Festschreibung(Objektrechte objekt, string? grund, Dokumentart art)
    {
        if (objekt.Festgeschrieben is not { } fest)
        {
            return null;
        }
        if (!objekt.FestesAendern)
        {
            return new(Ablagebefund.KeinRecht, Meldung: $"{fest}: Die {Text(art)} ist festgeschrieben. Für einen neuen Stand einen neuen Index anlegen; berichtigen darf, wer Indizes freigibt.");
        }
        return string.IsNullOrWhiteSpace(grund)
            ? new(Ablagebefund.Ungueltig, Feld: "grund", Meldung: $"{fest}: Die {Text(art)} ändern geht nur mit Begründung.")
            : null;
    }

    private static string? GrundFehler(string? grund, bool pflicht) =>
        grund?.Trim().Length > GrundMaxLaenge ? $"Der Grund darf höchstens {GrundMaxLaenge} Zeichen haben."
        : pflicht && string.IsNullOrWhiteSpace(grund) ? "Der Grund fehlt." : null;

    private static bool GleicherName(Bestand b, string dateiname) => Dateiname.Schluessel(b.Dateiname) == Dateiname.Schluessel(dateiname);
}
