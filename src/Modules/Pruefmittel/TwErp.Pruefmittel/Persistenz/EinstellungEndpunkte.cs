using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <param name="Version">0, solange der Typ dem Katalog ab Werk entspricht oder neu ist.</param>
/// <param name="Plan">Vorgabe für das Messprotokoll; null = unverändert.</param>
internal sealed record Typeingabe(int Version, string? Bezeichnung, string? Messgroesse, Pruefmittelklasse? Klasse, Kalibrierweg? Weg, int? IntervallMonate, string? Einheit, decimal? MessbereichVon, decimal? MessbereichBis, decimal? Aufloesung, decimal? FehlergrenzeFest,
    decimal? FehlergrenzeJeLaenge, string? VorEinsatz, string? Richtlinie, bool Gesperrt, Kalibrierplan? Plan = null);

internal sealed record Typzeile(string Schluessel, int Version, bool AbWerk, string Bezeichnung, string Messgroesse, Pruefmittelklasse Klasse, Kalibrierweg Weg, int? IntervallMonate, string? Einheit, decimal? MessbereichVon, decimal? MessbereichBis, decimal? Aufloesung,
    decimal? FehlergrenzeFest, decimal? FehlergrenzeJeLaenge, string? VorEinsatz, string? Richtlinie, bool Gesperrt, Kalibrierplan Plan);

internal sealed record Einstellungseingabe(int Version, int? VorlaufTage, int? UebersteuernTage);

internal sealed record Einstellungsausgabe(int Version, int VorlaufTage, int UebersteuernTage, int UebersteuernMax, IReadOnlyList<string> Einheiten);

/// <summary>Typen und Fristen; die Seite dazu ist OPM1.</summary>
internal static partial class EinstellungEndpunkte
{
    private const string Was = "Einstellung";
    private const string Typ = "Typ";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", Lesen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(PruefmittelBerechtigungen.EinstellungAendern);
        api.MapGet("/typen", Typen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        api.MapPut("/typen/{schluessel}", TypPflegen).Berechtigung(PruefmittelBerechtigungen.EinstellungAendern);
    }

    private static async Task<IResult> Lesen(PruefmittelDbContext db, CancellationToken ct)
    {
        var e = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        return Results.Ok(new Einstellungsausgabe(e.Version, e.VorlaufTage, e.UebersteuernTage, Pruefmittelregeln.UebersteuernMaxTage, Pruefmittelregeln.Einheiten));
    }

    private static async Task<IResult> Aendern(Einstellungseingabe e, PruefmittelDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.VorlaufTage is not (>= 0 and <= Pruefmittelregeln.VorlaufMax))
        {
            fehler["vorlaufTage"] = $"Von 0 bis {Pruefmittelregeln.VorlaufMax} Tagen.";
        }
        if (e.UebersteuernTage is not (>= 0 and <= Pruefmittelregeln.UebersteuernMaxTage))
        {
            fehler["uebersteuernTage"] = $"Von 0 (nie) bis {Pruefmittelregeln.UebersteuernMaxTage} Tagen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (satz is null)
        {
            db.Einstellungen.Add(satz = new() { Id = Guid.CreateVersion7(), Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        (satz.VorlaufTage, satz.UebersteuernTage) = (e.VorlaufTage!.Value, e.UebersteuernTage!.Value);
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? await Lesen(db, ct);
    }

    private static async Task<IResult> Typen(PruefmittelDbContext db, CancellationToken ct)
    {
        var eigene = await db.Typen.AsNoTracking().Include(t => t.Messpunkte).ToListAsync(ct);
        var version = eigene.ToDictionary(t => t.Schluessel, t => t.Version, StringComparer.Ordinal);
        return Results.Ok(Typkatalog.Mit(eigene.Select(t => t.Typ)).Select(t => new Typzeile(t.Schluessel, version.GetValueOrDefault(t.Schluessel), Typkatalog.AbWerk.Any(w => w.Schluessel == t.Schluessel), t.Bezeichnung, t.Messgroesse, t.Klasse, t.Weg, t.IntervallMonate,
            t.Einheit, t.Von, t.Bis, t.Aufloesung, t.Fehlergrenze?.Fest, t.Fehlergrenze is { JeLaenge: > 0m } g ? g.JeLaenge : null, t.VorEinsatz, t.Richtlinie, t.Gesperrt, t.Plan ?? Kalibrierplan.Leer)));
    }

    /// <summary>Legt einen Typ an oder ändert ihn. Vorhandene Prüfmittel behalten ihre Werte: Der Typ ist nur die Vorlage.</summary>
    private static async Task<IResult> TypPflegen(string schluessel, Typeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var da = await db.Typen.Include(t => t.Messpunkte).FirstOrDefaultAsync(t => t.Schluessel == schluessel, ct);
        if ((da?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Typ, da?.Version);
        }
        var fehler = Stammpruefung.Pruefen(e, await dienst.TypenAsync(ct));
        if (!Schluesselmuster().IsMatch(schluessel))
        {
            fehler["schluessel"] = "Großbuchstaben, Ziffern und Unterstrich, höchstens 40 Zeichen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Typ, fehler);
        }
        if (da is null)
        {
            db.Typen.Add(da = new() { Id = Guid.CreateVersion7(), Schluessel = schluessel, Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, da, e.Version);
        }
        var hilfsmittel = e.Klasse == Pruefmittelklasse.Hilfsmittel;
        (da.Bezeichnung, da.Messgroesse, da.Klasse) = (e.Bezeichnung!.Trim(), e.Messgroesse!.Trim(), e.Klasse!.Value);
        (da.Weg, da.IntervallMonate) = hilfsmittel ? (Kalibrierweg.Keiner, null) : (e.Weg!.Value, e.IntervallMonate);
        (da.Einheit, da.MessbereichVon, da.MessbereichBis, da.Aufloesung) = (Pruefmittelregeln.Leer(e.Einheit), e.MessbereichVon, e.MessbereichBis, e.Aufloesung);
        (da.FehlergrenzeFest, da.FehlergrenzeJeLaenge) = (e.FehlergrenzeFest, e.FehlergrenzeJeLaenge == 0m ? null : e.FehlergrenzeJeLaenge);
        (da.VorEinsatz, da.Richtlinie, da.Gesperrt) = (Pruefmittelregeln.Leer(e.VorEinsatz), Pruefmittelregeln.Leer(e.Richtlinie), e.Gesperrt);
        if (e.Plan is { } plan)
        {
            (da.Plan, da.MitPlan) = (hilfsmittel ? Kalibrierplan.Leer : Stammpruefung.Bereinigt(plan), true);
        }
        return await Antworten.SichernOderKonfliktAsync(db, Typ, ct) ?? await Typen(db, ct);
    }

    [GeneratedRegex("^[A-Z0-9_]{1,40}$")]
    private static partial Regex Schluesselmuster();
}
