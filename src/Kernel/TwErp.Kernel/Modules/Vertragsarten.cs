namespace TwErp.Kernel.Modules;

/// <summary>
/// Schicht eines Moduls (Zielmodell, Abschnitt „Schichten“). Referenziert werden nur Verträge tieferer Schichten;
/// nach oben spricht ein Modul nur über Ereignisse (oben abonniert unten) und Erweiterungspunkte (unten definiert,
/// oben implementiert).
/// </summary>
public enum Schicht
{
    Kern = 0,
    Plattform = 1,
    Stammdaten = 2,
    Vorgaben = 3,
    Abwicklung = 4,

    /// <summary>4T Technologie-Bausteine: dürfen 0–4 referenzieren, werden selbst von niemandem referenziert.</summary>
    Technologie = 5,

    /// <summary>5 Sichten: dürfen 0–4 referenzieren.</summary>
    Sichten = 6,
}

/// <summary>Abhängigkeitsregel R1/R6 des Zielmodells.</summary>
public static class Schichtregel
{
    /// <summary>
    /// Darf ein Modul der Schicht <paramref name="von"/> den Vertrag eines Moduls der Schicht <paramref name="nach"/>
    /// referenzieren? Innerhalb von Stammdaten und Abwicklung ja (gerichtet; Zyklen verbietet ein eigener Test),
    /// sonst nur nach unten; Technologie-Bausteine referenziert niemand.
    /// </summary>
    public static bool DarfReferenzieren(Schicht von, Schicht nach) => nach switch
    {
        Schicht.Technologie => false,
        _ when von == nach => von is Schicht.Stammdaten or Schicht.Abwicklung,
        _ when von == Schicht.Sichten => nach <= Schicht.Abwicklung,
        _ => nach < von,
    };
}

/// <summary>
/// Kennzeichnet eine Schnittstelle als Erweiterungspunkt (Vertragsart E): ein tieferes Modul (oder der Kern) definiert
/// sie, beliebig viele höhere Module implementieren sie. Der Definierende löst alle Implementierungen auf
/// (<c>GetServices</c>) und kommt ohne sie aus. Ohne dieses Attribut muss jede Vertragsschnittstelle im eigenen Modul
/// implementiert sein (Auskunft, Kommando).
/// </summary>
/// <param name="mehrfach">false: höchstens eine Implementierung je Installation (z. B. <c>IBetriebskalender</c>).</param>
[AttributeUsage(AttributeTargets.Interface, Inherited = false)]
public sealed class ErweiterungspunktAttribute(bool mehrfach = true) : Attribute
{
    public bool Mehrfach { get; } = mehrfach;
}

/// <summary>Transaktionscode einer Seite (Leitplanke B1), angemeldet im Manifest des Moduls der Seite.</summary>
/// <param name="Code">z. B. <c>KA01</c>; eindeutig über alle Module.</param>
/// <param name="Bezeichnung">Klartext, z. B. „Kalkulation anlegen“.</param>
/// <param name="Berechtigung">Schlüssel, den die Seite verlangt (null: jeder Angemeldete).</param>
public sealed record Transaktionscode(string Code, string Bezeichnung, string? Berechtigung);

/// <summary>Vorgangstyp, den ein Modul besitzt (Zielmodell „Vorgänge“); kommt mit dem Modul <c>vorgang</c>.</summary>
public sealed record Vorgangstyp(string Kennung, string Bezeichnung);
