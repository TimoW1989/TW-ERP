using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Pdf;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Persistenz;

internal sealed class Aufkleberdruck(UmgebungOptionen umgebung, IMandantKontext mandant, IMandantVerzeichnis mandanten) : IAufkleberdruck
{
    public async Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Materialaufkleber> aufkleber, CancellationToken ct = default) => Erzeugen(aufkleber, await DemoAsync(ct));

    public async Task<Kartendatei> SperrkarteAsync(Sperrkarte karte, CancellationToken ct = default) => Erzeugen(karte, await DemoAsync(ct));

    internal static Kartendatei Erzeugen(IReadOnlyList<Materialaufkleber> aufkleber, bool demo)
    {
        ArgumentNullException.ThrowIfNull(aufkleber);
        ArgumentOutOfRangeException.ThrowIfZero(aufkleber.Count, nameof(aufkleber));
        var name = aufkleber.Count == 1 ? $"Aufkleber {aufkleber[0].Nummer}" : $"Aufkleber {aufkleber.Count} Stück";
        return new(Belegschreiber.Schreiben([.. aufkleber.Select(a => Aufkleberaufbau.Anordnen(a, demo))], name, null, demo, blatt: Aufkleberaufbau.Format), Datei(name, demo), demo);
    }

    internal static Kartendatei Erzeugen(Sperrkarte karte, bool demo)
    {
        ArgumentNullException.ThrowIfNull(karte);
        var name = $"Sperrkarte {karte.Was}";
        return new(Belegschreiber.Schreiben([Aufkleberaufbau.Anordnen(karte, demo)], name, null, demo, blatt: Kartenaufbau.Format), Datei(name, demo), demo);
    }

    /// <summary>Chargennummern dürfen Zeichen tragen, die in keinen Dateinamen gehören.</summary>
    private static string Datei(string name, bool demo) =>
        $"{(demo ? Demobeleg.Wort + "_" : "")}{string.Concat(name.Replace("ü", "ue", StringComparison.Ordinal).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' ? c : '-'))}.pdf";

    private async Task<bool> DemoAsync(CancellationToken ct) => Demobeleg.Gilt(umgebung, await mandanten.FindeAsync(mandant.Nummer, ct));
}
