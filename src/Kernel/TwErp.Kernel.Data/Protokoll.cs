using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data;

/// <summary>
/// Entität wird im Änderungsprotokoll (<c>&lt;schema&gt;.aenderung</c>) geführt: Anlegen, Ändern (geänderte Felder mit alt/neu),
/// Löschen. Abhängige Zeilen (Arbeitsgänge, eigene Typen) laufen unter dem Schlüssel des Kopfes.
/// </summary>
/// <param name="objektart">Klartext der Objektart, z. B. „Kalkulation“.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ProtokolliertAttribute(string objektart) : Attribute
{
    public string Objektart { get; } = objektart;

    /// <summary>Eigenschaft, deren Wert den Satz fachlich bezeichnet (z. B. <c>Nummer</c>); ohne Angabe der Primärschlüssel.</summary>
    public string? Schluessel { get; set; }
}

/// <summary>Bezeichnung einer abhängigen Zeile im Protokoll, z. B. „Arbeitsgang 10“ (<see cref="Bezeichner"/> = <c>Nummer</c>).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ProtokollTeilAttribute(string bezeichnung) : Attribute
{
    public string Bezeichnung { get; } = bezeichnung;

    public string? Bezeichner { get; set; }
}

/// <summary>Eigenschaft oder abhängige Zeilen (an der Navigation) erscheinen nie im Protokoll. Ohnehin ausgelassen: Version, ErstelltAm, GeaendertAm, Position, Mandant, Schlüssel.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class NichtProtokolliertAttribute : Attribute;

/// <summary>Nur „geändert“, ohne alt/neu (große jsonb-Details, Geheimnisse).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class OhneWertAttribute : Attribute;

/// <summary>Ein gesetzter Wert steht schon in der Zeile „Angelegt“ (Begründungen, die auch ohne spätere Änderung sichtbar sein müssen).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class AuchBeimAnlegenAttribute : Attribute;

/// <summary>Wert ist sensibel: alt/neu sieht nur, wer diese Feldberechtigung hat (an Eigenschaft oder Navigation).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class FeldberechtigungAttribute(string schluessel) : Attribute
{
    public string Schluessel { get; } = schluessel;
}

/// <summary>Eine Zeile in <c>&lt;schema&gt;.aenderung</c>.</summary>
public sealed class Aenderung
{
    public Guid Id { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public string? MandantNummer { get; set; }

    public Guid? BenutzerId { get; set; }

    public string BenutzerName { get; set; } = "";

    public string Objektart { get; set; } = "";

    public string Objektschluessel { get; set; } = "";

    /// <summary><see cref="Aenderungsaktion"/>.</summary>
    public string Aktion { get; set; } = "";

    /// <summary>jsonb: Liste von <see cref="AenderungFeld"/>.</summary>
    public string Aenderungen { get; set; } = "[]";
}

public static class Aenderungsaktion
{
    public const string Angelegt = "Angelegt";
    public const string Geaendert = "Geändert";
    public const string Geloescht = "Gelöscht";
    public const string Hinweis = "Hinweis";
}

/// <summary>Ein geändertes Feld. Ohne Wert (<see cref="OhneWertAttribute"/>) sind <paramref name="Alt"/> und <paramref name="Neu"/> null.</summary>
public sealed record AenderungFeld(string Feld, string? Alt, string? Neu, string? Berechtigung = null);

/// <summary>Geändertes Feld in der Ausgabe (ohne den internen Schlüssel der Feldberechtigung).</summary>
public sealed record AenderungFeldAusgabe(string Feld, string? Alt, string? Neu);

/// <summary>Protokollzeile für die Oberfläche; Felder ohne Feldberechtigung des Lesers sind entfernt.</summary>
/// <param name="VomSystem">Hintergrundarbeit statt eines Benutzers (Automatik, Ereignis, Start).</param>
/// <param name="Automatik">Kennung der Automatik, die gehandelt hat (Leitplanke F16); sonst null.</param>
/// <param name="AutomatikBezeichnung">Ihr Klartext aus dem Manifest; null, wenn das Modul nicht mehr installiert ist.</param>
public sealed record AenderungAusgabe(
    Guid Id,
    DateTimeOffset Zeit,
    string Modul,
    string? Mandant,
    string Benutzer,
    string Objektart,
    string Objektschluessel,
    string Aktion,
    IReadOnlyList<AenderungFeldAusgabe> Felder,
    int Verborgen,
    bool VomSystem = false,
    string? Automatik = null,
    string? AutomatikBezeichnung = null);

/// <summary>Filter für das Protokoll; alle Angaben optional.</summary>
/// <param name="Teilart">Mit <paramref name="Objektart"/> und <paramref name="Objektschluessel"/>: dazu die Teile dieser Art, deren Schlüssel mit „Schlüssel/“ beginnt (Anfrage 1000001 und Position 1000001/3).</param>
public sealed record AenderungFilter(string? Objektart = null, string? Objektschluessel = null, string? Benutzer = null, DateTimeOffset? Von = null, DateTimeOffset? Bis = null, int Anzahl = 200, string? Teilart = null);

/// <summary>Liest das Änderungsprotokoll eines Schemas (je DbContext registriert); der Kern führt sie zusammen.</summary>
public interface IAenderungsleser
{
    /// <summary>Logisches Schema (Modulkennung).</summary>
    string Modul { get; }

    Task<IReadOnlyList<AenderungAusgabe>> LesenAsync(AenderungFilter filter, CancellationToken ct = default);
}

/// <summary>Schaltet das Protokoll für diesen Scope aus (Demodaten, Zurücksetzen).</summary>
public sealed class Protokollschalter
{
    public bool Aus { get; set; }
}

internal sealed class Aenderungsleser<TContext>(TContext db, IBerechtigungen rechte) : IAenderungsleser
    where TContext : ModulDbContext
{
    public string Modul => db.LogischesSchema;

    public Task<IReadOnlyList<AenderungAusgabe>> LesenAsync(AenderungFilter filter, CancellationToken ct = default) =>
        Aenderungsprotokoll.LesenAsync(db, filter, rechte, ct);
}

/// <summary>Erfassen beim Sichern und Lesen für die Anzeige.</summary>
public static class Aenderungsprotokoll
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Protokollzeilen des aktiven Mandanten, neueste zuerst, ohne sensible Felder ohne Feldberechtigung.</summary>
    public static async Task<IReadOnlyList<AenderungAusgabe>> LesenAsync(ModulDbContext db, AenderungFilter filter, IBerechtigungen rechte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(rechte);
        var mandant = db.MandantNummer;
        var abfrage = db.Aenderungen.AsNoTracking().Where(a => a.MandantNummer == mandant);
        if (filter is { Teilart: { Length: > 0 } teilart, Objektart: { } kopfart, Objektschluessel: { Length: > 0 } kopf })
        {
            var teile = kopf + "/";
            abfrage = abfrage.Where(a => (a.Objektart == kopfart && a.Objektschluessel == kopf) || (a.Objektart == teilart && a.Objektschluessel.StartsWith(teile)));
        }
        else
        {
            if (!string.IsNullOrEmpty(filter.Objektart))
            {
                abfrage = abfrage.Where(a => a.Objektart == filter.Objektart);
            }
            if (!string.IsNullOrEmpty(filter.Objektschluessel))
            {
                abfrage = abfrage.Where(a => a.Objektschluessel == filter.Objektschluessel);
            }
        }
        if (!string.IsNullOrEmpty(filter.Benutzer))
        {
            abfrage = abfrage.Where(a => a.BenutzerName == filter.Benutzer);
        }
        if (filter.Von is { } von)
        {
            abfrage = abfrage.Where(a => a.Zeit >= von);
        }
        if (filter.Bis is { } bis)
        {
            abfrage = abfrage.Where(a => a.Zeit <= bis);
        }
        var zeilen = await abfrage.OrderByDescending(a => a.Zeit).ThenByDescending(a => a.Id).Take(Math.Clamp(filter.Anzahl, 1, 1000)).ToListAsync(ct);
        var schluessel = await rechte.SchluesselAsync(ct);
        var automatiken = db.Dienst<ModuleCatalog>()?.Automatiken;
        return [.. zeilen.Select(a =>
        {
            var felder = JsonSerializer.Deserialize<List<AenderungFeld>>(a.Aenderungen, Json) ?? [];
            var sichtbar = felder.Where(f => f.Berechtigung is null || schluessel.Contains(f.Berechtigung)).Select(f => new AenderungFeldAusgabe(f.Feld, f.Alt, f.Neu)).ToList();
            // Ein Benutzer hat immer eine Id; nur ohne sie darf der Name als Kennung des Systems gelten.
            var vomSystem = a.BenutzerId is null && a.BenutzerName.StartsWith(Systemkontext.Benutzername, StringComparison.Ordinal);
            var automatik = vomSystem ? Systemkontext.AutomatikAus(a.BenutzerName) : null;
            return new AenderungAusgabe(a.Id, a.Zeit, db.LogischesSchema, a.MandantNummer, a.BenutzerName, a.Objektart, a.Objektschluessel, a.Aktion, sichtbar, felder.Count - sichtbar.Count,
                vomSystem, automatik, automatik is null ? null : automatiken?.GetValueOrDefault(automatik)?.Bezeichnung);
        })];
    }

    /// <summary>Eine freie Zeile, z. B. „Demomandant zurückgesetzt“.</summary>
    public static void Hinweis(ModulDbContext db, string objektart, string objektschluessel, string text)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.Aenderungen.Add(db.NeueZeile(objektart, objektschluessel, Aenderungsaktion.Hinweis, null, [new AenderungFeld("Hinweis", null, text)]));
    }

    internal static string Serialisieren(IReadOnlyList<AenderungFeld> felder) => JsonSerializer.Serialize(felder, Json);

    /// <summary>Zeilen für alle protokollierten Köpfe, die sich im ChangeTracker geändert haben (Kopf, eigene Typen, Kinder).</summary>
    internal static List<Aenderung> Erfassen(ModulDbContext db)
    {
        var alle = db.ChangeTracker.Entries().ToList();
        var kinder = new Kindersuche(alle);
        var zeilen = new List<Aenderung>();
        foreach (var kopf in alle.Where(e => e.Entity is not Aenderung && e.State != EntityState.Detached))
        {
            if (kopf.Metadata.ClrType.GetCustomAttribute<ProtokolliertAttribute>() is not { } art)
            {
                continue;
            }
            var alt = kopf.State == EntityState.Added ? null : Bild(kopf, kinder, neu: false);
            var neu = kopf.State == EntityState.Deleted ? null : Bild(kopf, kinder, neu: true);
            var schluesselEigenschaft = art.Schluessel ?? kopf.Metadata.FindPrimaryKey()!.Properties[0].Name;
            var objektschluessel = Lies(kopf, schluesselEigenschaft, neu: kopf.State != EntityState.Deleted) ?? "";
            var mandant = kopf.Entity is IMandantEigen m ? m.MandantNummer : null;

            if (alt is null)
            {
                zeilen.Add(db.NeueZeile(art.Objektart, objektschluessel, Aenderungsaktion.Angelegt, mandant,
                    [.. neu!.Where(f => f.Value is { BeimAnlegen: true, Wert: not null }).Select(f => new AenderungFeld(f.Key, null, f.Value.Wert, f.Value.Berechtigung))]));
            }
            else if (neu is null)
            {
                zeilen.Add(db.NeueZeile(art.Objektart, objektschluessel, Aenderungsaktion.Geloescht, mandant, []));
            }
            else
            {
                var felder = new List<AenderungFeld>();
                foreach (var feld in alt.Keys.Union(neu.Keys))
                {
                    var a = alt.GetValueOrDefault(feld);
                    var n = neu.GetValueOrDefault(feld);
                    if (a?.Wert == n?.Wert && (a is not null) == (n is not null))
                    {
                        continue;
                    }
                    var info = n ?? a!;
                    // Neue oder entfernte Zeile: ein leeres Feld ist keine Änderung (sonst stünde „leer → leer“ als „geändert“ da).
                    if (info.Wert is null && (a is null || n is null))
                    {
                        continue;
                    }
                    felder.Add(info.OhneWert
                        ? new AenderungFeld(feld, null, null, info.Berechtigung)
                        : new AenderungFeld(feld, a?.Wert, n?.Wert, info.Berechtigung));
                }
                if (felder.Count > 0)
                {
                    zeilen.Add(db.NeueZeile(art.Objektart, objektschluessel, Aenderungsaktion.Geaendert, mandant, felder));
                }
            }
        }
        return zeilen;
    }

    private sealed record Feldwert(string? Wert, bool OhneWert, string? Berechtigung, bool BeimAnlegen = false);

    /// <summary>
    /// Abhängige Zeilen je Kopf, einmal je Beziehung nach dem Fremdschlüssel sortiert: Tausend Köpfe in einem Sichern vergleichen sonst jeden mit jedem.
    /// </summary>
    private sealed class Kindersuche(List<EntityEntry> alle)
    {
        private readonly ILookup<IEntityType, EntityEntry> _jeTyp = alle.ToLookup(e => e.Metadata);
        private readonly Dictionary<(INavigation, bool), ILookup<object?[], EntityEntry>> _jeBeziehung = [];

        public IReadOnlyList<EntityEntry> Zu(EntityEntry kopf, INavigation nav, bool neu)
        {
            var fk = nav.ForeignKey;
            if (!_jeBeziehung.TryGetValue((nav, neu), out var suche))
            {
                suche = _jeTyp[nav.TargetEntityType].Where(e => neu ? e.State != EntityState.Deleted : e.State != EntityState.Added)
                    .ToLookup(e => Werte(e, fk.Properties, neu), Schluesselvergleich.Einer);
                _jeBeziehung[(nav, neu)] = suche;
            }
            return [.. suche[Werte(kopf, fk.PrincipalKey.Properties, neu)]];
        }

        private static object?[] Werte(EntityEntry e, IReadOnlyList<IProperty> eigenschaften, bool neu)
        {
            var werte = neu ? e.CurrentValues : e.OriginalValues;
            return [.. eigenschaften.Select(p => werte[p])];
        }

        private sealed class Schluesselvergleich : IEqualityComparer<object?[]>
        {
            public static Schluesselvergleich Einer { get; } = new();

            public bool Equals(object?[]? x, object?[]? y) => x is not null && y is not null && x.SequenceEqual(y);

            public int GetHashCode(object?[] werte)
            {
                var hash = new HashCode();
                foreach (var w in werte)
                {
                    hash.Add(w);
                }
                return hash.ToHashCode();
            }
        }
    }

    private static IEnumerable<INavigation> Teile(IEntityType kopf) => kopf.GetNavigations().Where(n => !n.IsOnDependent && n.PropertyInfo?.GetCustomAttribute<NichtProtokolliertAttribute>() is null);

    /// <summary>Flaches Bild des Kopfes samt abhängiger Zeilen: „Feld“, „Zuschlaege.GewinnProzent“, „Arbeitsgang 10.StundensatzEuro“.</summary>
    private static Dictionary<string, Feldwert> Bild(EntityEntry kopf, Kindersuche suche, bool neu)
    {
        var bild = new Dictionary<string, Feldwert>(StringComparer.Ordinal);
        Eigenschaften(kopf, neu, "", null, bild, null);
        foreach (var nav in Teile(kopf.Metadata))
        {
            var navBerechtigung = nav.PropertyInfo?.GetCustomAttribute<FeldberechtigungAttribute>()?.Schluessel;
            var teil = nav.TargetEntityType.ClrType.GetCustomAttribute<ProtokollTeilAttribute>();
            var fk = nav.ForeignKey;
            var kinder = suche.Zu(kopf, nav, neu);
            var vergeben = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (kind, i) in kinder.Select((k, i) => (k, i + 1)))
            {
                var name = nav.IsCollection
                    ? $"{teil?.Bezeichnung ?? nav.Name} {(teil?.Bezeichner is { } b ? Lies(kind, b, neu) : i.ToString(CultureInfo.InvariantCulture))}"
                    : nav.Name;
                var eindeutig = name;
                for (var n = 2; !vergeben.Add(eindeutig); n++)
                {
                    eindeutig = $"{name} ({n})";
                }
                var vorher = bild.Count;
                Eigenschaften(kind, neu, eindeutig + ".", navBerechtigung, bild, fk);
                if (bild.Count == vorher)
                {
                    // Zeile nur aus Schlüsseln (z. B. Zuordnung Benutzer ↔ Mandant): ihr Dasein ist die Information.
                    bild[eindeutig] = new Feldwert("vorhanden", false, navBerechtigung);
                }
            }
        }
        return bild;
    }

    /// <summary>Immer ausgelassen: Schlüssel, Bezug zum Kopf, Schattenfelder, Concurrency-Token, Mandant und diese Verwaltungsfelder.</summary>
    private static readonly HashSet<string> Verwaltungsfelder = new(StringComparer.Ordinal)
    {
        nameof(IMandantEigen.MandantNummer), "Version", "ErstelltAm", "GeaendertAm", "Position",
    };

    /// <summary>Wert einer Eigenschaft: gemappt aus den Werten, sonst (berechnete Eigenschaft) vom Objekt.</summary>
    private static string? Lies(EntityEntry eintrag, string name, bool neu) =>
        eintrag.Metadata.FindProperty(name) is { } p
            ? Text((neu ? eintrag.CurrentValues : eintrag.OriginalValues)[p])
            : Text(eintrag.Entity.GetType().GetProperty(name)?.GetValue(eintrag.Entity));

    private static bool Gefuehrt(IProperty p, IForeignKey? bezug, ModulDbContext? db) =>
        !p.IsKey() && bezug?.Properties.Contains(p) != true && !p.IsShadowProperty() && !p.IsConcurrencyToken && p.PropertyInfo is { } info
        && !Verwaltungsfelder.Contains(info.Name) && info.GetCustomAttribute<NichtProtokolliertAttribute>() is null && db?.NichtProtokolliert(p) != true;

    /// <summary>Jedes Feld, das das Protokoll dieses Schemas nennen kann: Objektart, Name wie in der Zeile (Teile mit „1“) und die Kennwörter einer Aufzählung. Damit prüft der Browser, dass für jedes ein Klartext da ist.</summary>
    public static IEnumerable<(string Objektart, string Feld, IReadOnlyList<string> Werte)> Felder(ModulDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        foreach (var kopf in db.Model.GetEntityTypes())
        {
            if (kopf.ClrType.GetCustomAttribute<ProtokolliertAttribute>() is not { } art)
            {
                continue;
            }
            var teile = Teile(kopf).Select(n => (Typ: n.TargetEntityType, Bezug: (IForeignKey?)n.ForeignKey,
                Vorn: (n.IsCollection ? $"{n.TargetEntityType.ClrType.GetCustomAttribute<ProtokollTeilAttribute>()?.Bezeichnung ?? n.Name} 1" : n.Name) + "."));
            foreach (var (typ, bezug, vorn) in teile.Prepend((kopf, null, "")))
            {
                foreach (var p in typ.GetProperties().Where(p => Gefuehrt(p, bezug, db)))
                {
                    var klasse = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                    yield return (art.Objektart, vorn + p.Name, klasse.IsEnum ? Enum.GetNames(klasse) : []);
                }
            }
        }
    }

    private static void Eigenschaften(EntityEntry eintrag, bool neu, string praefix, string? berechtigung, Dictionary<string, Feldwert> bild, IForeignKey? bezug)
    {
        var werte = neu ? eintrag.CurrentValues : eintrag.OriginalValues;
        foreach (var p in eintrag.Metadata.GetProperties())
        {
            if (!Gefuehrt(p, bezug, eintrag.Context as ModulDbContext) || p.PropertyInfo is not { } info)
            {
                continue;
            }
            var ohneWert = info.GetCustomAttribute<OhneWertAttribute>() is not null || (eintrag.Context as ModulDbContext)?.OhneWert(p) == true;
            var text = Text(werte[p]);
            if (text is not null && p.GetColumnType() == "jsonb")
            {
                // jsonb ordnet Schlüssel und Leerraum neu: nur inhaltliche Unterschiede zählen.
                text = Kanonisch(text);
            }
            bild[praefix + p.Name] = new Feldwert(text, ohneWert, info.GetCustomAttribute<FeldberechtigungAttribute>()?.Schluessel ?? berechtigung,
                info.GetCustomAttribute<AuchBeimAnlegenAttribute>() is not null);
        }
    }

    private static string Kanonisch(string json)
    {
        try
        {
            return Sortiert(JsonNode.Parse(json))?.ToJsonString() ?? "null";
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static JsonNode? Sortiert(JsonNode? knoten) => knoten switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sortiert(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Sortiert)]),
        null => null,
        // jsonb behält Nullen am Ende (6.50): dieselbe Zahl ist keine Änderung.
        JsonValue v when v.GetValueKind() == JsonValueKind.Number && decimal.TryParse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var zahl) =>
            JsonValue.Create(zahl / 1.0000000000000000000000000000m),
        _ => knoten.DeepClone(),
    };

    private static string? Text(object? wert) => wert switch
    {
        null => null,
        decimal d => d.ToString("G29", CultureInfo.InvariantCulture),
        bool b => b ? "ja" : "nein",
        DateTimeOffset z => z.ToString("O", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => wert.ToString(),
    };
}
