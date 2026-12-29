using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Pdf;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Persistenz;

internal sealed class Etikettdruck(UmgebungOptionen umgebung, IMandantKontext mandant, IMandantVerzeichnis mandanten) : IEtikettdruck
{
    public async Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Pruefetikett> etiketten, CancellationToken ct = default) =>
        Erzeugen(etiketten, Demobeleg.Gilt(umgebung, await mandanten.FindeAsync(mandant.Nummer, ct)));

    public async Task<Kartendatei> FachetikettenAsync(IReadOnlyList<Fachetikett> etiketten, CancellationToken ct = default) =>
        Erzeugen(etiketten, Demobeleg.Gilt(umgebung, await mandanten.FindeAsync(mandant.Nummer, ct)));

    internal static Kartendatei Erzeugen(IReadOnlyList<Pruefetikett> etiketten, bool demo) => Schreiben(etiketten, k => k.Nummer, k => Etikettaufbau.Anordnen(k, demo), demo);

    internal static Kartendatei Erzeugen(IReadOnlyList<Fachetikett> etiketten, bool demo) => Schreiben(etiketten, k => k.Nummer, k => Etikettaufbau.Anordnen(k, demo), demo);

    private static Kartendatei Schreiben<T>(IReadOnlyList<T> etiketten, Func<T, string> nummer, Func<T, IReadOnlyList<Element>> anordnen, bool demo)
    {
        ArgumentNullException.ThrowIfNull(etiketten);
        ArgumentOutOfRangeException.ThrowIfZero(etiketten.Count, nameof(etiketten));
        // Alte Nummern dürfen Zeichen tragen, die in keinen Dateinamen gehören.
        var name = etiketten.Count == 1 ? $"Etikett {string.Concat(nummer(etiketten[0]).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' ? c : '-'))}" : $"Etiketten {etiketten.Count} Stück";
        return new(Belegschreiber.Schreiben([.. etiketten.Select(anordnen)], name, null, demo, blatt: Etikettaufbau.Format), $"{(demo ? Demobeleg.Wort + "_" : "")}{name.Replace(' ', '-').Replace("ü", "ue", StringComparison.Ordinal)}.pdf", demo);
    }
}
