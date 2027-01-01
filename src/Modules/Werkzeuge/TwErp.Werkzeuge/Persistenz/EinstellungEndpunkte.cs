using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Klassen, Lagerorte und Vorgaben; die Seite dazu ist OWZ1.</summary>
internal static partial class EinstellungEndpunkte
{
    private const string Was = "Einstellung";
    private const string Klasse = "Klasse";
    private const string Ort = "Lagerort";
    private const int OrteAufEinmal = 100;
    private const int OrteMax = 5000;

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", Lesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        api.MapGet("/klassen", Klassen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        api.MapPut("/klassen/{schluessel}", KlassePflegen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        api.MapGet("/lagerorte", Lagerorte).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        api.MapPost("/lagerorte", OrtAnlegen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        api.MapPut("/lagerorte/{id:guid}", OrtAendern).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        api.MapDelete("/lagerorte/{id:guid}", OrtLoeschen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
    }

    // ---- Vorgaben ----

    private static async Task<IResult> Lesen(WerkzeugeDbContext db, CancellationToken ct)
    {
        var e = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        return Results.Ok(new Einstellungsausgabe(e.Version, e.VerbrauchTage, e.LieferzeitTage, e.SicherheitTage));
    }

    private static async Task<IResult> Aendern(Einstellungseingabe e, WerkzeugeDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.VerbrauchTage is not (>= 10 and <= 250))
        {
            fehler["verbrauchTage"] = "Von 10 bis 250 Arbeitstagen.";
        }
        if (e.LieferzeitTage is not (>= 0 and <= 250))
        {
            fehler["lieferzeitTage"] = "Von 0 bis 250 Arbeitstagen.";
        }
        if (e.SicherheitTage is not (>= 0 and <= 250))
        {
            fehler["sicherheitTage"] = "Von 0 bis 250 Arbeitstagen.";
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
        (satz.VerbrauchTage, satz.LieferzeitTage, satz.SicherheitTage) = (e.VerbrauchTage!.Value, e.LieferzeitTage!.Value, e.SicherheitTage!.Value);
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? await Lesen(db, ct);
    }

    // ---- Klassen ----

    private static async Task<IResult> Klassen(WerkzeugeDbContext db, CancellationToken ct)
    {
        var eigene = await db.Klassen.AsNoTracking().ToListAsync(ct);
        var version = eigene.ToDictionary(k => k.Schluessel, k => k.Version, StringComparer.Ordinal);
        return Results.Ok(Klassenkatalog.Mit(eigene.Select(Werkzeugdienst.Klasse)).Select(k =>
        {
            var abWerk = Klassenkatalog.AbWerk.FirstOrDefault(w => w.Schluessel == k.Schluessel);
            return new Klassenzeile(k.Schluessel, version.GetValueOrDefault(k.Schluessel), abWerk is not null, k.Bezeichnung, k.Art, k.Standgroessenart, k.Standgroesse, k.Standgroesse is not null && abWerk?.Standgroesse == k.Standgroesse && abWerk?.Standgroessenart == k.Standgroessenart,
                k.Merkmale, k.Gesperrt);
        }));
    }

    /// <summary>Legt eine Klasse an oder ändert sie. Werte zu entfernten Merkmalen bleiben an den Komponenten stehen.</summary>
    private static async Task<IResult> KlassePflegen(string schluessel, Klasseneingabe e, WerkzeugeDbContext db, CancellationToken ct)
    {
        var da = await db.Klassen.FirstOrDefaultAsync(k => k.Schluessel == schluessel, ct);
        if ((da?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Klasse, da?.Version);
        }
        var fehler = Stammpruefung.Pruefen(e);
        if (!Schluesselmuster().IsMatch(schluessel))
        {
            fehler["schluessel"] = "Großbuchstaben, Ziffern und Unterstrich, höchstens 40 Zeichen.";
        }
        var bisherige = da is null ? Klassenkatalog.AbWerk.FirstOrDefault(k => k.Schluessel == schluessel) : Werkzeugdienst.Klasse(da);
        if (bisherige is not null && bisherige.Standgroessenart != e.Standgroessenart && !fehler.ContainsKey("standgroessenart") && await BelegtAsync(db, schluessel, ct))
        {
            // Aus 60 Minuten würden sonst 60 Meter.
            fehler["standgroessenart"] = "Zu dieser Klasse stehen schon eigene Standgrößen an Komponenten oder Werkzeugen. Bitte eine neue Klasse anlegen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Klasse, fehler);
        }
        if (da is null)
        {
            db.Klassen.Add(da = new() { Id = Guid.CreateVersion7(), Schluessel = schluessel, Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, da, e.Version);
        }
        (da.Bezeichnung, da.Art, da.Standgroessenart, da.Standgroesse, da.Gesperrt) = (e.Bezeichnung!.Trim(), e.Art!.Value, e.Standgroessenart, e.Standgroesse, e.Gesperrt);
        da.Merkmale = JsonSerializer.Serialize((e.Merkmale ?? []).Select(m => new Merkmal(m.Kuerzel, m.Bezeichnung.Trim(), m.IstText ? null : Werkzeugregeln.Leer(m.Einheit), m.IstText)), JsonSerializerOptions.Web);
        return await Antworten.SichernOderKonfliktAsync(db, Klasse, ct) ?? await Klassen(db, ct);
    }

    private static async Task<bool> BelegtAsync(WerkzeugeDbContext db, string klasse, CancellationToken ct) =>
        await db.Komponenten.AnyAsync(k => k.Klasse == klasse && (k.Standgroesse != null || k.StandgroesseNachSchliff != null), ct)
        || await db.Komplettwerkzeuge.AnyAsync(t => t.Klasse == klasse && t.Standgroesse != null, ct)
        || await db.Listenversionen.AnyAsync(v => v.Zeilen.Any(z => z.EingriffJeTeil != null && db.Komplettwerkzeuge.Any(t => t.Id == z.KomplettwerkzeugId && t.Klasse == klasse)), ct);

    // ---- Lagerorte ----

    private static async Task<IResult> Lagerorte(WerkzeugeDbContext db, CancellationToken ct)
    {
        var stueck = await db.Bestaende.AsNoTracking().GroupBy(b => b.LagerortId).Select(g => new { g.Key, Menge = g.Sum(b => b.Menge) }).ToDictionaryAsync(g => g.Key, g => g.Menge, ct);
        var alle = await db.Lagerorte.AsNoTracking().ToListAsync(ct);
        return Results.Ok(alle.OrderBy(l => l.Pfad, Natuerlich.Vergleich).Select(l => new Lagerortzeile(l.Id, l.Version, l.ElternId, l.Art, l.Bezeichnung, l.Pfad, l.Arbeitsplatz, l.Gesperrt, stueck.GetValueOrDefault(l.Id))));
    }

    private static async Task<IResult> OrtAnlegen(Lagerorteingabe e, WerkzeugeDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = await OrtPruefenAsync(e, null, dienste, ct);
        var anzahl = e.Anzahl ?? 1;
        if (anzahl is < 1 or > OrteAufEinmal)
        {
            fehler["anzahl"] = $"Von 1 bis {OrteAufEinmal}.";
        }
        LagerortEintrag? eltern = null;
        if (e.ElternId is { } id)
        {
            eltern = await db.Lagerorte.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
            if (eltern is null)
            {
                fehler["elternId"] = "Den Lagerort darüber gibt es nicht mehr.";
            }
            else if (eltern.Pfad.Split(" / ").Length >= Werkzeugregeln.LagerortTiefe)
            {
                fehler["elternId"] = $"Mehr als {Werkzeugregeln.LagerortTiefe} Ebenen gibt es nicht.";
            }
            else if (eltern.Gesperrt && !e.Gesperrt)
            {
                fehler["elternId"] = $"{eltern.Pfad} ist gesperrt.";
            }
        }
        if (await db.Lagerorte.CountAsync(ct) + anzahl > OrteMax)
        {
            fehler["anzahl"] = $"Höchstens {Werkzeugregeln.Zahl(OrteMax)} Lagerorte.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Ort, fehler);
        }
        var namen = anzahl == 1 ? [e.Bezeichnung!.Trim()] : Enumerable.Range(1, anzahl).Select(i => $"{e.Bezeichnung!.Trim()} {i}").ToList();
        db.Lagerorte.AddRange(namen.Select(n => new LagerortEintrag { Id = Guid.CreateVersion7(), ElternId = eltern?.Id, Art = e.Art!.Value, Bezeichnung = n, Pfad = Pfad(eltern?.Pfad, n), Arbeitsplatz = Maschine(e), Gesperrt = e.Gesperrt, Version = 1 }));
        return await Antworten.SichernAsync(db, Ort, "bezeichnung", anzahl == 1 ? "Den gibt es dort schon." : "Einen davon gibt es dort schon.", ct) ?? await Lagerorte(db, ct);
    }

    /// <summary>Sperren und Entsperren gelten für alles darunter: Ein gesperrter Schrank mit offenen Fächern nähme weiter Ware an.</summary>
    private static async Task<IResult> OrtAendern(Guid id, Lagerorteingabe e, WerkzeugeDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var unter = await Komponentenliste.UnterAsync(db, id, ct);
        await db.OrteSperrenAsync(unter, ct);
        if (await db.Lagerorte.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } l)
        {
            return Antworten.NichtGefunden(Ort, "");
        }
        if (l.Version != e.Version)
        {
            return Antworten.Konflikt(Ort, l.Version);
        }
        var fehler = await OrtPruefenAsync(e, l.Arbeitsplatz, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Ort, fehler);
        }
        if (e.Gesperrt && !l.Gesperrt && await db.Bestaende.Where(b => unter.Contains(b.LagerortId)).Join(db.Lagerorte, b => b.LagerortId, o => o.Id, (b, o) => o.Pfad).FirstOrDefaultAsync(ct) is { } voll)
        {
            return Antworten.InVerwendung(Ort, $"In {voll} liegt noch etwas. Bitte zuerst umlagern.", "ist nicht leer");
        }
        if (e.Gesperrt && !l.Gesperrt && await db.Exemplare.Where(x => x.LagerortId != null && unter.Contains(x.LagerortId.Value)).Select(x => x.Kennzeichen).FirstOrDefaultAsync(ct) is { } halter)
        {
            return Antworten.InVerwendung(Ort, $"Dort liegt noch das Werkzeug {halter}. Bitte zuerst umlagern.", "ist nicht leer");
        }
        if (!e.Gesperrt && l.Gesperrt && await db.Lagerorte.AnyAsync(o => o.Id == l.ElternId && o.Gesperrt, ct))
        {
            return Antworten.InVerwendung(Ort, "Der Lagerort darüber ist gesperrt. Bitte zuerst dort die Sperre aufheben.", "bleibt gesperrt");
        }
        var umschalten = e.Gesperrt != l.Gesperrt;
        var alt = l.Pfad;
        (l.Art, l.Bezeichnung, l.Arbeitsplatz, l.Gesperrt) = (e.Art!.Value, e.Bezeichnung!.Trim(), Maschine(e), e.Gesperrt);
        l.Pfad = Pfad(alt.LastIndexOf(" / ", StringComparison.Ordinal) is >= 0 and var i ? alt[..i] : null, l.Bezeichnung);
        if (l.Pfad != alt || umschalten)
        {
            // Der Weg steht an jeder Ebene darunter.
            foreach (var o in await db.Lagerorte.Where(x => unter.Contains(x.Id) && x.Id != id).ToListAsync(ct))
            {
                (o.Pfad, o.Gesperrt) = (l.Pfad + o.Pfad[alt.Length..], umschalten ? e.Gesperrt : o.Gesperrt);
                Antworten.NaechsteVersion(db, o, o.Version);
            }
        }
        Antworten.NaechsteVersion(db, l, e.Version);
        if (await Antworten.SichernAsync(db, Ort, "bezeichnung", "Den gibt es dort schon.", ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await Lagerorte(db, ct);
    }

    private static async Task<IResult> OrtLoeschen(Guid id, int version, WerkzeugeDbContext db, CancellationToken ct)
    {
        if (await db.Lagerorte.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } l)
        {
            return Antworten.NichtGefunden(Ort, "");
        }
        if (l.Version != version)
        {
            return Antworten.Konflikt(Ort, l.Version);
        }
        if (await db.Lagerorte.AnyAsync(x => x.ElternId == id, ct))
        {
            return Antworten.InVerwendung(Ort, "Darunter gibt es noch andere. Bitte zuerst diese löschen.");
        }
        if (await db.Buchungen.AnyAsync(b => b.VonLagerortId == id || b.NachLagerortId == id, ct) || await db.Exemplarbewegungen.AnyAsync(b => b.LagerortId == id, ct))
        {
            return Antworten.InVerwendung(Ort, "Dort ist schon gebucht worden. Bitte sperren statt löschen.");
        }
        db.Lagerorte.Remove(l);
        return await Antworten.SichernAsync(db, Ort, ct) ?? Results.NoContent();
    }

    private static async Task<Dictionary<string, string>> OrtPruefenAsync(Lagerorteingabe e, string? bisherigerPlatz, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (Werkzeugregeln.Leer(e.Bezeichnung) is not { Length: <= 50 } name || name.Contains('/', StringComparison.Ordinal))
        {
            fehler["bezeichnung"] = "Bitte bezeichnen, höchstens 50 Zeichen, ohne Schrägstrich.";
        }
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            fehler["art"] = "Bitte die Art wählen.";
        }
        else if (Maschine(e) is { } platz && platz != bisherigerPlatz && (platz.Length > 20 || (dienste.GetService<IArbeitsplatzAuskunft>() is { } a && !(await a.LesenAsync([platz], ct)).ContainsKey(platz))))
        {
            fehler["arbeitsplatz"] = $"Den Arbeitsplatz {platz} gibt es nicht.";
        }
        return fehler;
    }

    private static string? Maschine(Lagerorteingabe e) => e.Art == Lagerortart.Maschine ? Werkzeugregeln.Leer(e.Arbeitsplatz) : null;

    private static string Pfad(string? eltern, string name) => eltern is null ? name : $"{eltern} / {name}";

    [GeneratedRegex("^[A-Z0-9_]{1,40}$")]
    private static partial Regex Schluesselmuster();
}

/// <summary>„Fach 2“ vor „Fach 10“.</summary>
internal static class Natuerlich
{
    public static IComparer<string> Vergleich { get; } = Comparer<string>.Create((a, b) =>
    {
        var (i, j) = (0, 0);
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                var (x, y) = (Ziffern(a, ref i), Ziffern(b, ref j));
                var zahl = x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y);
                if (zahl != 0)
                {
                    return zahl;
                }
                continue;
            }
            var zeichen = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
            if (zeichen != 0)
            {
                return zeichen;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j) is not 0 and var rest ? rest : string.CompareOrdinal(a, b);
    });

    private static string Ziffern(string text, ref int stelle)
    {
        var beginn = stelle;
        while (stelle < text.Length && char.IsAsciiDigit(text[stelle]))
        {
            stelle++;
        }
        return text[beginn..stelle].TrimStart('0');
    }
}
