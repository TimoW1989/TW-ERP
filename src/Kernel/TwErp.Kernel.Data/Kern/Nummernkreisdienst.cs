using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Kern;

/// <summary>
/// <see cref="INummernkreise"/> über <c>kern.nummernkreis</c>: jeder Zug ist eine einzelne <c>UPDATE … RETURNING</c>-Anweisung
/// (Zeilensperre bis zum Ende der Anweisung), damit gleichzeitige Benutzer nie dieselbe Nummer bekommen. Fehlt die Zeile,
/// wird sie mit dem Bestand des Moduls (<see cref="INummernkreisBestand"/>) angelegt (<c>ON CONFLICT DO NOTHING</c>).
/// </summary>
internal sealed class Nummernkreisdienst(
    KernDbContext kern,
    IMandantKontext mandant,
    ModuleCatalog katalog,
    IEnumerable<INummernkreisBestand> bestaende,
    TimeProvider? zeit = null) : INummernkreise
{
    private readonly TimeProvider _zeit = zeit ?? TimeProvider.System;

    public async Task<VergebeneNummer> NaechsteAsync(string kreis, CancellationToken ct = default)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        for (var versuch = 0; versuch < 3; versuch++)
        {
            var wert = await SkalarAsync(
                $"UPDATE {Tabelle} SET letzter_wert = letzter_wert + 1, geaendert_am = now() WHERE mandant_nummer = @m AND kreis = @k AND jahr = @j RETURNING letzter_wert",
                m, kreis, jahr, null, ct);
            if (wert is long laufnummer)
            {
                return new VergebeneNummer(laufnummer, Nummernformat.Formatieren(definition.Format, Jahreszahl(jahr), laufnummer));
            }
            await AnlegenAsync(kreis, jahr, m, ct);
        }
        throw new InvalidOperationException($"Nummernkreis {kreis}: Zeile ließ sich nicht anlegen.");
    }

    public async Task<string> VorschauAsync(string kreis, CancellationToken ct = default)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        var letzter = await SkalarAsync($"SELECT letzter_wert FROM {Tabelle} WHERE mandant_nummer = @m AND kreis = @k AND jahr = @j", m, kreis, jahr, null, ct) as long?
            ?? await BestandAsync(kreis, jahr, ct);
        return Nummernformat.Formatieren(definition.Format, Jahreszahl(jahr), letzter + 1);
    }

    public async Task NachziehenAsync(string kreis, string nummer, CancellationToken ct = default)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        if (Nummernformat.Laufnummer(definition.Format, Jahreszahl(jahr), nummer) is not { } laufnummer)
        {
            return;
        }
        for (var versuch = 0; versuch < 3; versuch++)
        {
            var wert = await SkalarAsync(
                $"UPDATE {Tabelle} SET letzter_wert = GREATEST(letzter_wert, @n), geaendert_am = now() WHERE mandant_nummer = @m AND kreis = @k AND jahr = @j RETURNING letzter_wert",
                m, kreis, jahr, laufnummer, ct);
            if (wert is long)
            {
                return;
            }
            await AnlegenAsync(kreis, jahr, m, ct);
        }
    }

    private string Tabelle => $"\"{kern.Schema}\".nummernkreis";

    private int Jahreszahl(int jahr) => jahr == 0 ? _zeit.GetLocalNow().Year : jahr;

    private (NummernkreisDefinition Definition, int Jahr, string Mandant) Vorbereiten(string kreis)
    {
        if (!katalog.Nummernkreise.TryGetValue(kreis, out var definition))
        {
            throw new InvalidOperationException($"Nummernkreis '{kreis}' ist in keinem Manifest angemeldet.");
        }
        var m = mandant.Nummer;
        if (!MandantKontext.IstGueltig(m))
        {
            throw new InvalidOperationException($"Nummernkreis {kreis}: kein Mandant im Kontext (Sitzung oder Systemkontext).");
        }
        return (definition, Nummernformat.JeJahr(definition.Format) ? _zeit.GetLocalNow().Year : 0, m);
    }

    private async Task AnlegenAsync(string kreis, int jahr, string m, CancellationToken ct)
    {
        var start = await BestandAsync(kreis, jahr, ct);
        await SkalarAsync(
            $"INSERT INTO {Tabelle} (mandant_nummer, kreis, jahr, letzter_wert, geaendert_am) VALUES (@m, @k, @j, @n, now()) ON CONFLICT (mandant_nummer, kreis, jahr) DO NOTHING",
            m, kreis, jahr, start, ct);
    }

    private async Task<long> BestandAsync(string kreis, int jahr, CancellationToken ct)
    {
        long hoechste = 0;
        foreach (var bestand in bestaende.Where(b => b.Kreise.Contains(kreis, StringComparer.Ordinal)))
        {
            hoechste = Math.Max(hoechste, await bestand.HoechsteLaufnummerAsync(kreis, jahr == 0 ? null : jahr, ct));
        }
        return hoechste;
    }

    private async Task<object?> SkalarAsync(string sql, string m, string kreis, int jahr, long? n, CancellationToken ct)
    {
        var verbindung = kern.Database.GetDbConnection();
        await kern.Database.OpenConnectionAsync(ct);
        try
        {
            await using var befehl = verbindung.CreateCommand();
            befehl.CommandText = sql;
            Parameter(befehl, "m", m);
            Parameter(befehl, "k", kreis);
            Parameter(befehl, "j", jahr);
            if (n is { } wert)
            {
                Parameter(befehl, "n", wert);
            }
            var ergebnis = await befehl.ExecuteScalarAsync(ct);
            return ergebnis is DBNull ? null : ergebnis;
        }
        finally
        {
            await kern.Database.CloseConnectionAsync();
        }
    }

    private static void Parameter(DbCommand befehl, string name, object wert)
    {
        var p = befehl.CreateParameter();
        p.ParameterName = name;
        p.Value = wert;
        befehl.Parameters.Add(p);
    }
}
