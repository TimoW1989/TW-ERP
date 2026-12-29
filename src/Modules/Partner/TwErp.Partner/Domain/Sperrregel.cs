using TwErp.Partner.Contracts;

namespace TwErp.Partner.Domain;

/// <summary>Sperrgründe zur Auswahl; der Text daneben ist frei.</summary>
internal enum Sperrgrundart
{
    Zahlungsverzug,
    Kreditgrenze,
    Reklamation,
    Qualitaet,
    GeschaeftBeendet,
    Doppelt,
    Sonstiges,
}

/// <summary>Wirkung der Sperren auf Belege und welche Sperre zu welcher Rolle gehört.</summary>
internal static class Sperrregel
{
    public const int TextMaxLaenge = 200;

    public static string Text(Sperrart s) => s switch
    {
        Sperrart.Stammsatzsperre => "Stammsatz gesperrt",
        _ => s.ToString(),
    };

    public static string Text(Sperrgrundart g) => g switch
    {
        Sperrgrundart.Reklamation => "Offene Reklamation",
        Sperrgrundart.Qualitaet => "Qualität",
        Sperrgrundart.GeschaeftBeendet => "Geschäft beendet",
        Sperrgrundart.Doppelt => "Doppelt angelegt",
        _ => g.ToString(),
    };

    /// <summary>Rollen, bei denen die Sperre etwas bewirkt.</summary>
    public static bool Passt(Sperrart sperre, IReadOnlyCollection<Partnerrolle> rollen) => sperre switch
    {
        Sperrart.Auftragssperre or Sperrart.Liefersperre => rollen.Contains(Partnerrolle.Kunde),
        Sperrart.Bestellsperre => rollen.Any(r => r != Partnerrolle.Kunde),
        _ => true,
    };

    /// <summary>Gilt die Sperre an diesem Tag? <paramref name="bis"/> ist der letzte Tag.</summary>
    public static bool Wirksam(DateOnly? bis, bool aufgehoben, DateOnly tag) => !aufgehoben && (bis is null || bis >= tag);

    /// <summary>Darf der Beleg entstehen? Stammsatz gesperrt heißt: nichts Neues, Wareneingang offener Bestellungen bleibt möglich.</summary>
    public static Vorhabenbefund Pruefe(Vorhaben vorhaben, IReadOnlyCollection<Sperrart> sperren)
    {
        ArgumentNullException.ThrowIfNull(sperren);
        if (sperren.Contains(Sperrart.Stammsatzsperre) && vorhaben != Vorhaben.Wareneingang)
        {
            return new(vorhaben, Zulaessigkeit.Gesperrt, "Der Stammsatz ist gesperrt; neue Belege sind nicht möglich.");
        }
        return vorhaben switch
        {
            Vorhaben.Angebot when sperren.Contains(Sperrart.Auftragssperre) =>
                new(vorhaben, Zulaessigkeit.Warnung, "Auftragssperre: Ein Angebot ist möglich, ein Auftrag nicht."),
            Vorhaben.Auftrag when sperren.Contains(Sperrart.Auftragssperre) =>
                new(vorhaben, Zulaessigkeit.Gesperrt, "Auftragssperre: Aufträge lassen sich weder anlegen noch freigeben. Aufheben kann sie im Kundenstamm, wer Sperren setzen darf."),
            Vorhaben.Auftrag when sperren.Contains(Sperrart.Liefersperre) =>
                new(vorhaben, Zulaessigkeit.Warnung, "Liefersperre: Der Auftrag ist möglich, geliefert wird erst nach dem Aufheben."),
            Vorhaben.Lieferschein when sperren.Contains(Sperrart.Liefersperre) =>
                new(vorhaben, Zulaessigkeit.Gesperrt, "Liefersperre: Lieferscheine sind gesperrt, die Fertigung läuft weiter."),
            Vorhaben.Bestellung when sperren.Contains(Sperrart.Bestellsperre) =>
                new(vorhaben, Zulaessigkeit.Gesperrt, "Bestellsperre: keine neue Bestellung; offene Bestellungen bleiben."),
            _ => new(vorhaben, Zulaessigkeit.Frei, null),
        };
    }

    /// <summary>Vorhaben, die für die Rollen des Partners eine Rolle spielen.</summary>
    public static IEnumerable<Vorhaben> Betroffen(IReadOnlyCollection<Partnerrolle> rollen)
    {
        if (rollen.Contains(Partnerrolle.Kunde))
        {
            yield return Vorhaben.Angebot;
            yield return Vorhaben.Auftrag;
            yield return Vorhaben.Lieferschein;
        }
        if (rollen.Any(r => r != Partnerrolle.Kunde))
        {
            yield return Vorhaben.Bestellung;
            yield return Vorhaben.Wareneingang;
        }
    }
}
