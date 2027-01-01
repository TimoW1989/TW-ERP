using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TwErp.Kernel.Kalender;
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
        for (var versuch = 0; versuch < 5; versuch++)
        {
            // Bereich und Zähler in einer Anweisung: gleichzeitige Züge und eine gleichzeitige Pflege in SNRO warten auf die Zeile.
            var wert = await SkalarAsync(
                $"UPDATE {Tabelle} SET letzter_wert = {NaechsterWert}, geaendert_am = now() WHERE {Zeile} AND (coalesce(bis, @bis) IS NULL OR {NaechsterWert} <= coalesce(bis, @bis)) RETURNING letzter_wert",
                definition, m, jahr, null, ct);
            if (wert is long laufnummer)
            {
                return new VergebeneNummer(laufnummer, Nummernformat.Formatieren(definition.Format, Jahreszahl(jahr), laufnummer));
            }
            if (await ZeileAsync(definition, m, jahr, ct) is not { } zeile)
            {
                await AnlegenAsync(definition, jahr, m, ct);
            }
            else if ((zeile.Bis ?? definition.Bis) is { } bis && Nummernbereiche.Naechste(zeile.LetzterWert, zeile.Von ?? definition.Von, bis) is null)
            {
                throw Erschoepft(definition, jahr, bis);
            }
            // Sonst hat ein gleichzeitiger erster Zug die Zeile gerade angelegt oder SNRO den Bereich erweitert: noch einmal.
        }
        throw new InvalidOperationException($"Nummernkreis {kreis}: Zeile ließ sich nicht anlegen.");
    }

    public async Task<string> VorschauAsync(string kreis, CancellationToken ct = default)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        var zeile = await ZeileAsync(definition, m, jahr, ct);
        var bis = zeile?.Bis ?? definition.Bis;
        var naechste = Nummernbereiche.Naechste(zeile?.LetzterWert ?? await StartwertAsync(definition, jahr, ct), zeile?.Von ?? definition.Von, bis)
            ?? throw Erschoepft(definition, jahr, bis!.Value);
        return Nummernformat.Formatieren(definition.Format, Jahreszahl(jahr), naechste);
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
                $"UPDATE {Tabelle} SET letzter_wert = CASE WHEN @n >= coalesce(von, @von, 1) AND @n <= coalesce(bis, @bis, @n) THEN GREATEST(letzter_wert, @n) ELSE letzter_wert END, geaendert_am = now() WHERE {Zeile} RETURNING letzter_wert",
                definition, m, jahr, laufnummer, ct);
            if (wert is long)
            {
                return;
            }
            await AnlegenAsync(definition, jahr, m, ct);
        }
    }

    public async Task<Nummernkreisstand> StandAsync(string kreis, CancellationToken ct = default)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        var zeile = await ZeileAsync(definition, m, jahr, ct);
        return Nummernbereiche.Stand(definition, jahr == 0 ? null : jahr, zeile?.Von, zeile?.Bis,
            zeile?.LetzterWert ?? await StartwertAsync(definition, jahr, ct), zeile?.WarnschwelleProzent ?? Nummernbereiche.WarnschwelleVorgabe, zeile?.Version ?? 0);
    }

    /// <summary>
    /// Zeile zum Pflegen des Bereichs, für den Rest der Transaktion gesperrt (Züge warten); legt sie bei Bedarf an.
    /// </summary>
    internal async Task<(NummernkreisDefinition Definition, NummernkreisEintrag Zeile, int? Jahr)> SperrenAsync(string kreis, CancellationToken ct)
    {
        var (definition, jahr, m) = Vorbereiten(kreis);
        await AnlegenAsync(definition, jahr, m, ct);
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT * FROM " + Tabelle + " WHERE mandant_nummer = {0} AND kreis = {1} AND jahr = {2} FOR UPDATE";
        var zeile = await kern.Nummernkreise.FromSqlRaw(sql, m, kreis, jahr).SingleAsync(ct);
        return (definition, zeile, jahr == 0 ? null : jahr);
    }

    private const string Zeile = "mandant_nummer = @m AND kreis = @k AND jahr = @j";

    /// <summary>Wie <see cref="Nummernbereiche.Naechste"/>: nie unter Von.</summary>
    private const string NaechsterWert = "GREATEST(letzter_wert, coalesce(von, @von, 1) - 1) + 1";

    private NummernkreisErschoepftException Erschoepft(NummernkreisDefinition definition, int jahr, long letzte) =>
        new(definition.Kennung, definition.Bezeichnung, Nummernformat.Formatieren(definition.Format, Jahreszahl(jahr), letzte));

    private string Tabelle => $"\"{kern.Schema}\".nummernkreis";

    private int Jahreszahl(int jahr) => jahr == 0 ? Betriebsuhr.Heute(_zeit).Year : jahr;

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
        return (definition, Nummernformat.JeJahr(definition.Format) ? Betriebsuhr.Heute(_zeit).Year : 0, m);
    }

    private Task<NummernkreisEintrag?> ZeileAsync(NummernkreisDefinition definition, string m, int jahr, CancellationToken ct) =>
        kern.Nummernkreise.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(n => n.MandantNummer == m && n.Kreis == definition.Kennung && n.Jahr == jahr, ct);

    /// <summary>Neue Zeile mit dem Startwert; ein neues Jahr übernimmt Bereich und Warnschwelle des letzten.</summary>
    private async Task AnlegenAsync(NummernkreisDefinition definition, int jahr, string m, CancellationToken ct)
    {
        var start = await StartwertAsync(definition, jahr, ct);
        await SkalarAsync(
            $"INSERT INTO {Tabelle} (mandant_nummer, kreis, jahr, letzter_wert, von, bis, warnschwelle_prozent, version, geaendert_am) "
            + "SELECT @m, @k, @j, @n, v.von, CASE WHEN v.bis >= @n THEN v.bis END, coalesce(v.warnschwelle_prozent, 90), 0, now() "
            + $"FROM (SELECT 1) eins LEFT JOIN LATERAL (SELECT von, bis, warnschwelle_prozent FROM {Tabelle} WHERE mandant_nummer = @m AND kreis = @k AND jahr < @j ORDER BY jahr DESC LIMIT 1) v ON true "
            + "ON CONFLICT (mandant_nummer, kreis, jahr) DO NOTHING",
            definition, m, jahr, start, ct);
    }

    /// <summary>Letzter Wert vor dem ersten Zug: höchste vorhandene Nummer des Moduls, mindestens Von − 1.</summary>
    private async Task<long> StartwertAsync(NummernkreisDefinition definition, int jahr, CancellationToken ct)
    {
        var hoechste = (definition.Von ?? 1) - 1;
        foreach (var bestand in bestaende.Where(b => b.Kreise.Contains(definition.Kennung, StringComparer.Ordinal)))
        {
            hoechste = Math.Max(hoechste, await bestand.HoechsteLaufnummerAsync(definition.Kennung, jahr == 0 ? null : jahr, ct));
        }
        return hoechste;
    }

    private async Task<object?> SkalarAsync(string sql, NummernkreisDefinition definition, string m, int jahr, long? n, CancellationToken ct)
    {
        var verbindung = kern.Database.GetDbConnection();
        await kern.Database.OpenConnectionAsync(ct);
        try
        {
            await using var befehl = verbindung.CreateCommand();
            befehl.Transaction = kern.Database.CurrentTransaction?.GetDbTransaction();
            befehl.CommandText = sql;
            Parameter(befehl, "m", m);
            Parameter(befehl, "k", definition.Kennung);
            Parameter(befehl, "j", jahr);
            Zahl(befehl, "n", n);
            Zahl(befehl, "von", definition.Von);
            Zahl(befehl, "bis", definition.Bis);
            var ergebnis = await befehl.ExecuteScalarAsync(ct);
            return ergebnis is DBNull ? null : ergebnis;
        }
        finally
        {
            await kern.Database.CloseConnectionAsync();
        }
    }

    /// <summary>bigint-Parameter, auch leer mit festem Typ (sonst kennt PostgreSQL den Typ von NULL nicht).</summary>
    private static void Zahl(DbCommand befehl, string name, long? wert)
    {
        var p = befehl.CreateParameter();
        p.ParameterName = name;
        p.DbType = System.Data.DbType.Int64;
        p.Value = wert ?? (object)DBNull.Value;
        befehl.Parameters.Add(p);
    }

    private static void Parameter(DbCommand befehl, string name, object wert)
    {
        var p = befehl.CreateParameter();
        p.ParameterName = name;
        p.Value = wert;
        befehl.Parameters.Add(p);
    }
}
