using TwErp.Druck.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <param name="Text">Was fehlt, fertig zum Anzeigen.</param>
/// <param name="Sprungziel">Adresse in der Oberfläche (<c>#/…</c>), unter der es sich nachtragen lässt; null, wenn es keine gibt.</param>
internal sealed record Belegmangel(string Text, string? Sprungziel);

/// <summary>Was das Angebot vom Belegdienst übernimmt. Nur <see cref="Aus"/> liest ein <see cref="Druckergebnis"/>.</summary>
internal sealed record Belegausgabe(byte[]? Pdf, string? Pruefsumme, string Dateiname, bool Demobeleg, IReadOnlyList<Belegmangel> Fehlend)
{
    public static Belegausgabe Aus(Druckergebnis e) => new(e.Pdf, e.Pruefsumme, e.Dateiname ?? "", e.Demobeleg,
        [.. e.Fehler.Select(f => new Belegmangel(f, e.Fehlend.FirstOrDefault(x => f.Contains($"{x.Bezeichnung} ({x.Grundlage})", StringComparison.Ordinal))?.Sprungziel))]);
}
