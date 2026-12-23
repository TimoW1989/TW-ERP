using System.Globalization;
using TwErp.Druck.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <param name="Text">Was fehlt, fertig zum Anzeigen.</param>
/// <param name="Sprungziel">Adresse in der Oberfläche (<c>#/…</c>), unter der es sich nachtragen lässt; null, wenn es keine gibt.</param>
internal sealed record Belegmangel(string Text, string? Sprungziel);

/// <summary>
/// Was das Angebot vom Belegdienst übernimmt. Nur <see cref="Aus"/> liest ein <see cref="Druckergebnis"/>. Der Belegdienst dieses Standes nennt weder
/// Dateiname noch Demobeleg noch Sprungziele; liefert er sie, ändert sich allein diese Methode (docs/welle6-angebot.md, „Zusammenführen mit firmendaten“).
/// </summary>
internal sealed record Belegausgabe(byte[]? Pdf, string? Pruefsumme, string Dateiname, bool Demobeleg, IReadOnlyList<Belegmangel> Fehlend)
{
    public static Belegausgabe Aus(Druckergebnis e, Beleg b) => new(e.Pdf, e.Pruefsumme, Ersatzname(b), Demobeleg: false, [.. e.Fehler.Select(f => new Belegmangel(f, null))]);

    /// <summary>Je Version ein eigener Name: So bleibt jede als eigenes Dokument stehen.</summary>
    private static string Ersatzname(Beleg b) => string.Create(CultureInfo.InvariantCulture, $"{b.Art}_{b.Nummer}{(b.Version > 1 ? $"_V{b.Version}" : "")}{(b.Zustand == Belegzustand.Endgueltig ? "" : $"_{b.Zustand}")}.pdf");
}
