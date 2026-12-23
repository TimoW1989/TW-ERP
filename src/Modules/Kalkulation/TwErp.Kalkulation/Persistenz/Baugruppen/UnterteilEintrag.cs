using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz.Baugruppen;

/// <summary>Unterteil einer Baugruppe (Tabelle <c>kalkulation.unterteil</c>), Felder wie <see cref="Unterteil"/>.</summary>
[ProtokollTeil("Unterteil", Bezeichner = nameof(Bezeichnung))]
internal sealed class UnterteilEintrag
{
    public long Id { get; set; }

    public Guid KalkulationId { get; set; }

    public int Position { get; set; }

    /// <summary>Kalkulationsnummer und Version des Teils (fachlicher Schlüssel, T5); ohne Fremdschlüssel, gelöscht wird ein verbautes Teil trotzdem nicht.</summary>
    public int Teilnummer { get; set; }

    public int Teilversion { get; set; }

    [NichtProtokolliert]
    public Guid? TeilId { get; set; }

    /// <summary>Status der Version bei der Übernahme.</summary>
    public Versionsstatus Teilstatus { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>Stück je Baugruppe.</summary>
    public int Menge { get; set; } = 1;

    [NichtProtokolliert]
    public DateTimeOffset UebernommenAm { get; set; }

    /// <summary>Kopie der Eingaben samt eigenen Unterteilen (jsonb).</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details), OhneWert]
    public string Auftrag { get; set; } = "{}";

    /// <summary>Schema des Teils (jsonb).</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details), OhneWert]
    public string Teilschema { get; set; } = "{}";

    public static UnterteilEintrag Aus(Unterteil u, int position) => new()
    {
        Position = position,
        Teilnummer = u.Nummer,
        Teilversion = u.Versionsnummer,
        TeilId = u.Kalkulation,
        Teilstatus = u.Status,
        Bezeichnung = u.Auftrag!.Bezeichnung,
        Menge = u.Menge,
        UebernommenAm = u.UebernommenAm ?? DateTimeOffset.UnixEpoch,
        Auftrag = JsonSerializer.Serialize(u.Auftrag, DetailJson.Optionen),
        Teilschema = JsonSerializer.Serialize(u.Teilschema, DetailJson.Optionen),
    };

    public Unterteil ZuDomain() => new(Teilnummer, Teilversion, Menge, Teilstatus, UebernommenAm,
        JsonSerializer.Deserialize<Kalkulationsauftrag>(Auftrag, DetailJson.Optionen), JsonSerializer.Deserialize<Kalkulationsschema>(Teilschema, DetailJson.Optionen), TeilId);
}

internal static class Kalkulationsabfrage
{
    /// <summary>Alles, was <see cref="KalkulationEintrag.ZuAuftrag"/> braucht.</summary>
    public static IQueryable<KalkulationEintrag> MitZeilen(this IQueryable<KalkulationEintrag> abfrage) =>
        abfrage.Include(k => k.Arbeitsgaenge).Include(k => k.Einmalkosten).Include(k => k.Materialpositionen).Include(k => k.Unterteile).AsSplitQuery();
}
