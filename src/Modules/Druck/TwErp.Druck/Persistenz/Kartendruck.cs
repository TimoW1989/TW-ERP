using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Pdf;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Persistenz;

internal sealed class Kartendruck(UmgebungOptionen umgebung, IMandantKontext mandant, IMandantVerzeichnis mandanten) : IKartendruck
{
    public async Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Materialkarte> karten, CancellationToken ct = default) =>
        Erzeugen(karten, Demobeleg.Gilt(umgebung, await mandanten.FindeAsync(mandant.Nummer, ct)));

    internal static Kartendatei Erzeugen(IReadOnlyList<Materialkarte> karten, bool demo)
    {
        ArgumentNullException.ThrowIfNull(karten);
        ArgumentOutOfRangeException.ThrowIfZero(karten.Count, nameof(karten));
        var nummern = karten.Select(k => k.Nummer).Distinct(StringComparer.Ordinal).ToList();
        var name = nummern.Count == 1 ? $"Karte {nummern[0]}" : $"Karten {nummern[0]} bis {nummern[^1]}";
        return new(Belegschreiber.Schreiben([.. karten.Select(k => Kartenaufbau.Anordnen(k, demo))], name, null, demo, blatt: Kartenaufbau.Format), $"{(demo ? Demobeleg.Wort + "_" : "")}{name.Replace(' ', '-')}.pdf", demo);
    }
}
