using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Listen;

namespace TwErp.Kernel.Tests;

/// <summary>Vertrag der Listen: Grenzen der Anfrage und Seiten ohne Lücken und Doppelte, auch bei gleichen Sortierwerten.</summary>
public class ListenTests
{
    private sealed record Zeile(Guid Id, int Wert, string? Text);

    private static readonly Listensortierung<Zeile> Sortierung = new Listensortierung<Zeile>("wert", z => z.Id)
        .Mit("wert", z => z.Wert)
        .Mit("text", z => z.Text, z => z.Text == null);

    /// <summary>Wenige verschiedene Werte: fast jede Seitengrenze fällt zwischen gleiche.</summary>
    private static List<Zeile> Bestand(int[] werte) =>
        [.. werte.Select((w, i) => new Zeile(new Guid(i, 0, 0, [0, 0, 0, 0, 0, 0, 0, (byte)(w & 1)]), Math.Abs(w % 3), w % 4 == 0 ? null : $"T{Math.Abs(w % 2)}"))];

    /// <summary>Die Datenbank liefert gleiche Werte in beliebiger Reihenfolge; hier bei jeder Seite anders gemischt.</summary>
    private static List<Zeile> Seite(List<Zeile> bestand, Listenanfrage a, int saat) =>
        [.. Sortierung.Anwenden(bestand.OrderBy(z => HashCode.Combine(z.Id, saat)).AsQueryable(), a.Sortierung).Skip(a.Uebersprungen).Take(a.Zeilen)];

    [Property]
    public Property Seiten_haengen_lueckenlos_und_ohne_Doppelte_aneinander(int[] werte, PositiveInt groesse, bool absteigend, bool nachText)
    {
        var bestand = Bestand(werte);
        var feld = (absteigend ? "-" : "") + (nachText ? "text" : "wert");
        var n = Math.Min(groesse.Get, Listenanfrage.Hoechstgroesse);
        var seiten = Enumerable.Range(1, (bestand.Count / n) + 1).SelectMany(s => Seite(bestand, new Listenanfrage(s, n, Sortierung: feld), s)).ToList();
        var ganz = Seite(bestand, new Listenanfrage(1, Listenanfrage.Hoechstgroesse, Sortierung: feld), 99);
        return (seiten.Count == bestand.Count && seiten.Select(z => z.Id).Distinct().Count() == bestand.Count).ToProperty()
            .And(bestand.Count > Listenanfrage.Hoechstgroesse || seiten.SequenceEqual(ganz));
    }

    [Property]
    public bool Sortiert_nach_dem_Feld_und_Zeilen_ohne_Wert_stehen_immer_am_Ende(int[] werte, bool absteigend)
    {
        var zeilen = Seite(Bestand(werte), new Listenanfrage(1, Listenanfrage.Hoechstgroesse, Sortierung: absteigend ? "-text" : "text"), 1);
        var texte = zeilen.Select(z => z.Text).ToList();
        var mit = texte.TakeWhile(t => t is not null).ToList();
        var geordnet = absteigend ? mit.OrderDescending(StringComparer.Ordinal) : mit.Order(StringComparer.Ordinal);
        return texte.Skip(mit.Count).All(t => t is null) && mit.SequenceEqual(geordnet);
    }

    [Property]
    public bool Absteigend_ist_die_umgekehrte_Reihenfolge(int[] werte)
    {
        var bestand = Bestand(werte);
        var auf = Sortierung.Anwenden(bestand.AsQueryable(), "wert").ToList();
        auf.Reverse();
        return auf.SequenceEqual(Sortierung.Anwenden(bestand.AsQueryable(), "-wert"));
    }

    [Fact]
    public void Gleichstand_ordnet_vor_der_Id()
    {
        // Id aufsteigend 0, 1, 2; Texte absteigend: Der Gleichstand gewinnt, auch absteigend sortiert.
        List<Zeile> bestand = [new(new Guid(0, 0, 0, new byte[8]), 7, "c"), new(new Guid(1, 0, 0, new byte[8]), 7, "b"), new(new Guid(2, 0, 0, new byte[8]), 7, "a")];
        var sortierung = new Listensortierung<Zeile>("wert", z => z.Id).Mit("wert", z => z.Wert, gleichstand: q => q.ThenBy(z => z.Text));
        Assert.All(new[] { "wert", "-wert", null }, s => Assert.Equal(["a", "b", "c"], sortierung.Anwenden(bestand.AsQueryable(), s).Select(z => z.Text)));
    }

    [Fact]
    public void Ohne_Angabe_gilt_die_Vorgabe_oder_die_eigene_Reihenfolge_mit_Nachrang()
    {
        var bestand = Bestand([5, 4, 3, 2, 1, 0]);
        Assert.Equal(Sortierung.Anwenden(bestand.AsQueryable(), "wert"), Sortierung.Anwenden(bestand.AsQueryable(), null));
        var eigene = Sortierung.Anwenden(bestand.AsQueryable(), "", q => q.OrderBy(_ => 1)).Select(z => z.Id).ToList();
        Assert.Equal(bestand.Select(z => z.Id).Order(), eigene);
    }

    [Theory]
    [InlineData(null, null, null, "")]
    [InlineData(1, 1, "wert", "")]
    [InlineData(1_000_000, 200, "-text", "")]
    [InlineData(0, 201, "id", "groesse,seite,sortierung")]
    [InlineData(1_000_001, 0, "--wert", "groesse,seite,sortierung")]
    [InlineData(-1, 100, "WERT", "seite,sortierung")]
    public void Grenzen_der_Anfrage(int? seite, int? groesse, string? sortierung, string fehler) =>
        Assert.Equal(fehler, string.Join(',', new Listenanfrage(seite, groesse, null, sortierung).Fehler(Sortierung.Felder).Keys.Order(StringComparer.Ordinal)));

    [Fact]
    public void Suche_und_Nummern_sind_begrenzt_und_bereinigt()
    {
        Assert.Empty(new Listenanfrage(Suche: new string('x', 200), Nummern: new string[200]).Fehler([]));
        Assert.Equal(["suche", "nummern"], new Listenanfrage(Suche: new string('x', 201), Nummern: new string[201]).Fehler([]).Keys);
        Assert.Equal(["suche", "nummern"], new Listenanfrage(Suche: "a\0b", Nummern: ["1", "\0", null!]).Fehler([]).Keys);
        Assert.Equal(["1", "2"], new Listenanfrage(Nummern: [" 1", "", "2 ", "1", null!]).NurNummern);
        Assert.Equal((100, 1, 0), (new Listenanfrage().Zeilen, new Listenanfrage().Seitennummer, new Listenanfrage().Uebersprungen));
        Assert.Equal(199_999_800, new Listenanfrage(1_000_000, 200).Uebersprungen);
    }
}
