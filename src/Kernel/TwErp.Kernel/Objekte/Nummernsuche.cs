using System.Globalization;
using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Objekte;

/// <summary>Beleg oder Stammsatz zu einer Nummer.</summary>
/// <param name="Art">Für die Auswahl bei mehreren Treffern, z. B. „Angebot“.</param>
/// <param name="Bezeichnung">Nummer und Klartext, z. B. „50000005 Halteplatte AlMgSi1“.</param>
/// <param name="Transaktion">Öffnet das Objekt für diesen Benutzer, z. B. <c>MM03 50000005</c>.</param>
public sealed record Nummerntreffer(string Art, string Bezeichnung, string Transaktion);

/// <summary>
/// Meldet die Nummern eines Moduls beim Befehlsfeld an. Gesucht wird die ganze Nummer, kein Teil davon. Was der angemeldete Benutzer
/// nicht sehen darf, fehlt im Ergebnis; nach außen ist das nicht von „gibt es nicht“ zu unterscheiden.
/// </summary>
[Erweiterungspunkt]
public interface INummernsuche
{
    /// <param name="nummer">Ohne Leerraum am Rand, höchstens <see cref="Belegnummer.MaxLaenge"/> Zeichen.</param>
    Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default);
}

/// <summary>Schreibweise „Nummer/Version“, z. B. <c>2000003/2</c>.</summary>
public static class Belegnummer
{
    public const int MaxLaenge = 60;

    /// <summary>Zerlegt die Eingabe; ohne gültige Version am Ende ist alles die Nummer.</summary>
    public static (string Nummer, int? Version) Teile(string eingabe)
    {
        ArgumentNullException.ThrowIfNull(eingabe);
        var strich = eingabe.LastIndexOf('/');
        return strich > 0 && int.TryParse(eingabe.AsSpan(strich + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0
            ? (eingabe[..strich], version)
            : (eingabe, null);
    }

    /// <summary>Ganze Zahl größer 0 für Module mit Zahlen als Nummer, sonst null.</summary>
    public static int? AlsZahl(string nummer) => int.TryParse(nummer, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
}
