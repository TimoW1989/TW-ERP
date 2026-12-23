using TwErp.Kernel.Suche;
namespace TwErp.Material.Domain;

/// <summary>
/// Sorte eines Werkstoffs (Konzept Artikelanlage 3.3): Name, Einordnung und übliche Farben. Das Kennzeichen hier geht vor; für
/// Sorten, die nicht im Stamm stehen, entscheidet der Name (<see cref="Sortenregeln.IstRein"/>).
/// </summary>
public sealed record Sortenwerte(Guid? Id, string? Bezeichnung, bool Neuware, IReadOnlyList<string> Farben, bool Gesperrt = false);

/// <summary>Ein Artikel, der die Sorte (als Text) trägt.</summary>
public sealed record Sortenverwendung(string Artikel, string Sorte, Rezyklatart Rezyklat);

/// <summary>Regeln des Sortenstamms und der Einordnung am Artikel.</summary>
public static class Sortenregeln
{
    public const int FarbenHoechstens = 30;

    /// <summary>Trennzeichen der Farben in der Datenbank und in der Eingabe.</summary>
    public const char Farbtrenner = ';';

    /// <summary>Vergleichsform: „schwarz bunt“ = „Schwarz-Bunt“.</summary>
    public static string Schluessel(string? sorte) =>
        new([.. (sorte ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToLowerInvariant)]);

    public static bool Gleich(string? a, string? b) => Schluessel(a) is { Length: > 0 } x && x == Schluessel(b);

    /// <summary>
    /// Regel für den Namen: REIN als eigenes Wort ist Neuware („PE REIN natur“, nicht „Reinweiß“), alles andere Rezyklat. Dieselbe
    /// Regel im Browser (<c>istRein</c> in <c>lib/material.ts</c>) und in der Migration <c>Sortenstamm</c>; alle drei prüft
    /// <c>tests/sortenfaelle.json</c>.
    /// </summary>
    public static bool IstRein(string? sorte) =>
        sorte is not null && sorte.Split([' ', '-', '/', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries).Any(t => string.Equals(t, "REIN", StringComparison.OrdinalIgnoreCase));

    /// <summary>Ist die Sorte Neuware? Das Kennzeichen im Stamm gilt; null = sie steht nicht im Stamm, dann gilt der Name.</summary>
    public static bool IstNeuware(string? sorte, bool? gekennzeichnet) => gekennzeichnet ?? IstRein(sorte);

    /// <summary>Farben ohne leere und doppelte, in der Reihenfolge der Eingabe.</summary>
    public static IReadOnlyList<string> Farben(IEnumerable<string?>? farben) =>
        [.. (farben ?? []).SelectMany(f => (f ?? "").Split(Farbtrenner)).Select(f => f.Trim()).Where(f => f.Length > 0).DistinctBy(Schluessel)];

    /// <summary>
    /// Feldfehler (<c>sorten[i].feld</c>, <c>sorten</c>) eines neuen Stands gegen den bisherigen und die Artikel des Werkstoffs:
    /// verwendete Sorten lassen sich weder löschen noch umbenennen, und die Einordnung darf keinem Artikel widersprechen, der sie
    /// trägt. So ändert die Pflege des Stamms nie nachträglich, was ein Artikel ist.
    /// </summary>
    public static Dictionary<string, string> Pruefe(IReadOnlyList<Sortenwerte> neu, IReadOnlyList<Sortenwerte> bisher, IReadOnlyList<Sortenverwendung> artikel)
    {
        ArgumentNullException.ThrowIfNull(neu);
        ArgumentNullException.ThrowIfNull(bisher);
        ArgumentNullException.ThrowIfNull(artikel);
        var fehler = new Dictionary<string, string>();
        var gesehen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < neu.Count; i++)
        {
            var s = neu[i];
            var name = $"sorten[{i}].bezeichnung";
            Werkstoffregeln.Text(fehler, name, "Der Name der Sorte", s.Bezeichnung, Artikelregeln.TextMaxLaenge, pflicht: true);
            var schluessel = Schluessel(s.Bezeichnung);
            if (!fehler.ContainsKey(name) && schluessel.Length == 0)
            {
                fehler[name] = "Der Name der Sorte braucht mindestens einen Buchstaben oder eine Ziffer.";
            }
            else if (!fehler.ContainsKey(name) && !gesehen.Add(schluessel))
            {
                fehler[name] = $"Die Sorte {s.Bezeichnung!.Trim()} steht doppelt.";
            }
            if (s.Farben.Count > FarbenHoechstens || s.Farben.Any(f => f.Length > Artikelregeln.TextMaxLaenge))
            {
                fehler[$"sorten[{i}].farben"] = $"Höchstens {FarbenHoechstens} Farben mit je {Artikelregeln.TextMaxLaenge} Zeichen.";
            }
            var alt = bisher.FirstOrDefault(b => b.Id is not null && b.Id == s.Id);
            if (alt is not null && !Gleich(alt.Bezeichnung, s.Bezeichnung) && Verwendet(artikel, alt.Bezeichnung) is { } nutzer)
            {
                fehler.TryAdd(name, $"Artikel {nutzer.Artikel} trägt die Sorte {alt.Bezeichnung}; der Name ist fest. Eine neue Sorte anlegen.");
            }
            if (alt is null || alt.Neuware != s.Neuware)
            {
                var widerspruch = artikel.FirstOrDefault(a => Gleich(a.Sorte, s.Bezeichnung) && s.Neuware != (a.Rezyklat == Rezyklatart.Neuware));
                if (widerspruch is not null)
                {
                    fehler[$"sorten[{i}].neuware"] = $"Artikel {widerspruch.Artikel} trägt diese Sorte als {Fachbegriffe.Anzeige(widerspruch.Rezyklat.ToString())}; für die andere Einordnung eine eigene Sorte anlegen.";
                }
            }
        }
        foreach (var weg in bisher.Where(b => neu.All(n => n.Id != b.Id)))
        {
            if (Verwendet(artikel, weg.Bezeichnung) is { } nutzer)
            {
                fehler["sorten"] = $"Artikel {nutzer.Artikel} trägt die Sorte {weg.Bezeichnung}; sperren statt löschen.";
            }
        }
        return fehler;
    }

    private static Sortenverwendung? Verwendet(IReadOnlyList<Sortenverwendung> artikel, string? sorte) => artikel.FirstOrDefault(a => Gleich(a.Sorte, sorte));

    /// <summary>
    /// Rezyklat-Kennzeichen, wenn keines angegeben ist: Vorlage Mahlgut ⇒ Mahlgut; Kunststoffsorte, die keine Neuware ist
    /// (<see cref="IstNeuware"/>) ⇒ Rezyklat; sonst Neuware. <paramref name="sorteNeuware"/> null = die Sorte steht nicht im Stamm.
    /// </summary>
    public static Rezyklatart Vorschlag(Artikelvorlage? vorlage, bool kunststoff, string? sorte, bool? sorteNeuware) =>
        vorlage?.Kennung == Artikelvorlagen.Mahlgut ? Rezyklatart.Mahlgut
        : vorlage is not null && kunststoff && !string.IsNullOrWhiteSpace(sorte) && !IstNeuware(sorte, sorteNeuware) ? Rezyklatart.Rezyklat
        : Rezyklatart.Neuware;

    /// <summary>Widerspruch zwischen Sorte und Kennzeichen eines Kunststoffartikels als Feld und Meldung; null = passt.</summary>
    public static (string Feld, string Meldung)? Widerspruch(Artikelvorlage? vorlage, string sorte, bool? sorteNeuware, Rezyklatart rezyklat)
    {
        var neuware = IstNeuware(sorte, sorteNeuware);
        if (neuware && vorlage?.Kennung == Artikelvorlagen.Mahlgut)
        {
            return ("sorte", $"Mahlgut ist nie Neuware; statt {sorte} eine Regenerat-Sorte wählen.");
        }
        if (neuware && rezyklat != Rezyklatart.Neuware)
        {
            return ("rezyklat", $"Sorte {sorte} ist Neuware: Kennzeichen Neuware wählen oder eine andere Sorte.");
        }
        if (!neuware && rezyklat == Rezyklatart.Neuware)
        {
            return ("rezyklat", sorteNeuware is null
                ? $"Die Sorte {sorte} steht nicht im Sortenstamm des Werkstoffs und zählt als Regenerat. Ist sie Neuware, dort (MW02) so kennzeichnen."
                : $"Sorte {sorte} ist Regenerat: Kennzeichen Regenerat wählen oder eine als Neuware gekennzeichnete Sorte.");
        }
        return null;
    }
}
