using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;

namespace TwErp.Material.Contracts;

/// <summary>Charge mit allem, was vor dem Einsatz zu prüfen ist. Mengen sind Entstehung minus Folgechargen, kein Lagerbestand.</summary>
/// <param name="Form">Halbzeugform des Artikels (StangeRund, Platte, Teil …).</param>
/// <param name="LaengeMm">Eigenes Maß der Charge (Zuschnitt, Reststück); null = Maß des Artikels.</param>
/// <param name="GesperrteVorfahren">Chargen, aus denen sie besteht und die gesperrt sind: Der Bestandteil ist derselbe, die Sperre gilt mit.</param>
/// <param name="Vorfahren">Alle Chargen, aus denen sie besteht (für „aus diesem Auftrag entstanden“).</param>
/// <param name="VonHandVerwendetKg">In Folgechargen, die kein Modul führt (MSC1); was ein Modul selbst führt, zählt es selbst.</param>
/// <param name="HatFolgechargen">Aus ihr ist schon etwas entstanden.</param>
/// <param name="Fuehrung">Beleg, der sie führt (z. B. „Fertigungsauftrag 4000123“); null = von Hand angelegt.</param>
public sealed record Chargenlage(ChargeInfo Charge, string Bezeichnung, string? Werkstoff, string Form, decimal? LaengeMm, decimal? BreiteMm, decimal? DickeMm, string? LieferantenCharge,
    string? Sperrgrund, IReadOnlyList<string> GesperrteVorfahren, IReadOnlyList<string> Vorfahren, IReadOnlyList<ZeugnisInfo> Zeugnisse, decimal VonHandVerwendetKg, bool HatFolgechargen, string? Fuehrung)
{
    /// <summary>Welche Maße ein Rest braucht: eine Angabe aus <see cref="Restmass"/>, nach der Halbzeugform.</summary>
    public static string Restart(string form) => form switch
    {
        "Platte" or "Blech" => Restmass.Platte,
        "StangeRund" or "StangeSechskant" or "StangeVierkant" or "Flach" or "Rohr" or "RohrRechteck" or "Profil" => Restmass.Stange,
        _ => Restmass.Menge,
    };
}

/// <summary>Vollständiger Stand der Chargen eines Belegs. Was hier fehlt und der Beleg früher führte, verschwindet; das Los bleibt immer.</summary>
/// <param name="Fuehrung">Beleg in Klartext, zugleich Herkunftsbeleg, z. B. „Fertigungsauftrag 4000123“.</param>
/// <param name="Los">null = kein Fertigungslos (Teil ohne Chargenpflicht).</param>
public sealed record Losvorgabe(string Fuehrung, Fertigungslos? Los, IReadOnlyList<Reststueck> Reste);

/// <param name="MasseKg">Nur, wenn der Artikel kein Gewicht kennt; sonst rechnet Material.</param>
public sealed record Fertigungslos(string Nummer, string Artikel, string? Index, decimal Menge, string Einheit, decimal? MasseKg, IReadOnlyList<Loseinsatz> Einsatz);

/// <summary>Eingesetzte Charge. <paramref name="Grund"/> nur, wenn mehr eingesetzt ist, als von ihr da war.</summary>
public sealed record Loseinsatz(string Charge, decimal MasseKg, string? Grund);

/// <summary>Zurückgelegtes Stück einer Charge, geprüft mit <see cref="IChargen.RestPruefenAsync"/>.</summary>
public sealed record Reststueck(string Nummer, string Charge, decimal Menge, string Einheit, decimal? LaengeMm, decimal? BreiteMm, decimal? DickeMm);

/// <summary>Reststück nach der Prüfung. <paramref name="Fehler"/>: laenge, breite, dicke, menge oder charge → Meldung.</summary>
/// <param name="Text">Abmessung in Klartext, z. B. „1200 × 800 × 19,6 mm“.</param>
public sealed record Restbefund(IReadOnlyDictionary<string, string> Fehler, decimal Menge, string Einheit, decimal MasseKg, string Text);

/// <summary>Welche Maße ein Rest braucht.</summary>
public static class Restmass
{
    /// <summary>Länge, Breite und Dicke.</summary>
    public const string Platte = "platte";

    /// <summary>Nur die Länge.</summary>
    public const string Stange = "stange";

    /// <summary>Menge in der Einheit der Charge (Granulat, Pulver, Teile).</summary>
    public const string Menge = "menge";
}

/// <summary>
/// Chargen, die ein anderes Modul führt: Fertigungslos und Reststücke eines Fertigungsauftrags. In MSC2 lassen sie sich sperren und mit Texten ergänzen; Menge, Maße und Eltern ändert nur der führende Beleg.
/// </summary>
public interface IChargen
{
    /// <summary>Nächste freie Chargennummer. Sie ist verbraucht, auch wenn daraus keine Charge wird.</summary>
    Task<string> NummerAsync(CancellationToken ct = default);

    /// <summary>Lage einer Charge; Groß- und Kleinschreibung zählt nicht. null = unbekannt.</summary>
    Task<Chargenlage?> LageAsync(string nummer, CancellationToken ct = default);

    Task<Restbefund> RestPruefenAsync(string charge, decimal? menge, decimal? laenge, decimal? breite, decimal? dicke, CancellationToken ct = default);

    /// <summary>
    /// Bringt Los, Bezüge und Reststücke auf den Stand des Belegs. Wiederholbar: Derselbe Stand ändert nichts. Liefert Hindernisse in Klartext, leer = alles übernommen. Die Regeneratanteile der Folgechargen rechnen mit.
    /// </summary>
    Task<IReadOnlyList<string>> AbgleichenAsync(Losvorgabe vorgabe, CancellationToken ct = default);
}

public enum Chargensperrbefund
{
    Gesperrt,
    Freigegeben,

    /// <summary>Genau so war es schon; nichts geändert.</summary>
    Unveraendert,

    /// <summary>Jemand anderes hat sie gesperrt; diese Sperre bleibt, wie sie ist.</summary>
    Fremd,
    NichtGefunden,
}

/// <summary>Sperren und Freigeben für andere Module, z. B. nach einem Befund. Jeder Befehl ist wiederholbar. Aufträge mit der Charge halten von selbst an.</summary>
public interface IChargensperre
{
    /// <param name="ausloeser">Objekt, wegen dem sie gesperrt ist; nur mit ihm löst <see cref="FreigebenAsync"/> die Sperre wieder.</param>
    Task<Chargensperrbefund> SperrenAsync(string nummer, Objektbezug ausloeser, string grund, CancellationToken ct = default);

    /// <summary>Löst die Sperre dieses Auslösers; eine von Hand (MSC2) bleibt.</summary>
    Task<Chargensperrbefund> FreigebenAsync(string nummer, Objektbezug ausloeser, CancellationToken ct = default);
}

/// <summary>Erweiterungspunkt „Wo ist die Charge eingesetzt?“: Material fragt vor dem Löschen und bevor sich Menge, Maße oder Artikel ändern, und kennt die Belege nicht.</summary>
[Erweiterungspunkt]
public interface IChargenverwendung
{
    /// <summary>Belege in Klartext, auch abgeschlossene, z. B. „Fertigungsauftrag 4000123“; leer = keine.</summary>
    Task<IReadOnlyList<string>> BelegeAsync(string charge, CancellationToken ct = default);
}
