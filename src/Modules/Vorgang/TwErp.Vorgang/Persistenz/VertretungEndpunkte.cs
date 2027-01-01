using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Vorgang.Persistenz;

public sealed record Vertretungszeile(Guid Id, Guid PersonId, string Person, Guid VertreterId, string Vertreter, DateOnly Von, DateOnly Bis, bool Laeuft, bool Aenderbar, int Version);

/// <summary><paramref name="FuerAndere"/>: Der Benutzer darf die Abwesenheit von Kollegen eintragen, z. B. bei Krankheit.</summary>
public sealed record Vertretungsblatt(Guid Ich, bool FuerAndere, IReadOnlyList<Empfaengerperson> Personen, IReadOnlyList<Vertretungszeile> Vertretungen);

/// <param name="Person">null = der Benutzer selbst.</param>
public sealed record Vertretungseingabe(DateOnly? Von, DateOnly? Bis, Guid? Vertreter, Guid? Person = null);

/// <summary>Abwesenheit mit Vertreter unter <c>/api/vorgang/vertretungen</c> (Teil von SBWP).</summary>
internal static class VertretungEndpunkte
{
    private const string Was = "Vertretung";

    public static void MapVertretungen(this RouteGroupBuilder api)
    {
        api.MapGet("/vertretungen", Lesen).Berechtigung(VorgangBerechtigungen.AufgabeSehen);
        api.MapPost("/vertretungen", Anlegen).Berechtigung(VorgangBerechtigungen.AufgabeSehen).PrueftSelbst(VorgangBerechtigungen.VertretungPflegen);
        api.MapDelete("/vertretungen/{id:guid}", Loeschen).Berechtigung(VorgangBerechtigungen.AufgabeSehen).PrueftSelbst(VorgangBerechtigungen.VertretungPflegen);
    }

    private static async Task<IResult> Lesen(AufgabenEndpunkte.Zugriff z, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var (ich, heute, alle) = (z.Ich, Betriebsuhr.Tag(z.Jetzt), await z.HatAsync(VorgangBerechtigungen.VertretungPflegen, ct));
        var zeilen = await z.Db.Vertretungen.AsNoTracking().Where(v => v.Bis >= heute && (alle || v.PersonId == ich || v.VertreterId == ich)).OrderBy(v => v.Von).ThenBy(v => v.Person).ThenBy(v => v.Id).ToListAsync(ct);
        var rollen = (await verzeichnis.RollenAsync(ct)).Where(r => r.Schluessel.Contains(VorgangBerechtigungen.AufgabeSehen)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        return Results.Ok(new Vertretungsblatt(ich, alle, [.. (await verzeichnis.PersonenAsync(ct)).Where(p => p.Rollen.Any(rollen.Contains)).Select(p => new Empfaengerperson(p.Id, p.Name, p.Rollen))],
            [.. zeilen.Select(v => new Vertretungszeile(v.Id, v.PersonId, v.Person, v.VertreterId, v.Vertreter, v.Von, v.Bis, v.Von <= heute, alle || v.PersonId == ich, v.Version))]));
    }

    private static async Task<IResult> Anlegen(Vertretungseingabe e, AufgabenEndpunkte.Zugriff z, IBenutzerverzeichnis verzeichnis, IServiceProvider dienste, CancellationToken ct)
    {
        var person = e.Person ?? z.Ich;
        if (person != z.Ich && !await z.HatAsync(VorgangBerechtigungen.VertretungPflegen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, VorgangBerechtigungen.VertretungPflegen);
        }
        var heute = Betriebsuhr.Tag(z.Jetzt);
        var personen = (await verzeichnis.PersonenAsync(ct)).ToDictionary(p => p.Id);
        var rollen = (await verzeichnis.RollenAsync(ct)).Where(r => r.Schluessel.Contains(VorgangBerechtigungen.AufgabeSehen)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var fehler = new Dictionary<string, string>();
        if (!personen.TryGetValue(person, out var wer))
        {
            fehler["person"] = "Bitte die abwesende Person wählen.";
        }
        if (e.Vertreter is not { } v || !personen.TryGetValue(v, out var vertreter) || !vertreter.Rollen.Any(rollen.Contains) || v == person)
        {
            vertreter = null;
            fehler["vertreter"] = e.Vertreter == person ? "Niemand vertritt sich selbst." : "Bitte einen Kollegen wählen, der Aufgaben sehen darf.";
        }
        if (e.Von is not { } von)
        {
            von = default;
            fehler["von"] = "Bitte den ersten Tag angeben.";
        }
        if (e.Bis is not { } bis || bis < von || bis < heute || bis > heute.AddYears(1))
        {
            bis = default;
            fehler["bis"] = "Der letzte Tag liegt ab heute, nicht vor dem ersten und höchstens ein Jahr voraus.";
        }
        if (fehler.Count == 0 && await z.Db.Vertretungen.AsNoTracking().FirstOrDefaultAsync(x => x.PersonId == person && x.Von <= bis && x.Bis >= von, ct) is { } schon)
        {
            fehler["von"] = $"Vom {schon.Von:dd.MM.yyyy} bis {schon.Bis:dd.MM.yyyy} vertritt schon {schon.Vertreter}. Bitte diesen Eintrag zuerst entfernen.";
        }
        if (fehler.Count > 0 || wer is null || vertreter is null)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        z.Db.Vertretungen.Add(new() { Id = Guid.CreateVersion7(), PersonId = wer.Id, Person = wer.Name, VertreterId = vertreter.Id, Vertreter = vertreter.Name, Von = von, Bis = bis, ErstelltAm = z.Jetzt, Version = 1 });
        await z.Db.SaveChangesAsync(ct);
        return await Lesen(z, verzeichnis, ct);
    }

    private static async Task<IResult> Loeschen(Guid id, AufgabenEndpunkte.Zugriff z, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var (ich, alle) = (z.Ich, await z.HatAsync(VorgangBerechtigungen.VertretungPflegen, ct));
        // Ein zweiter Klick findet nichts mehr und ist trotzdem in Ordnung.
        if (await z.Db.Vertretungen.FirstOrDefaultAsync(v => v.Id == id && (alle || v.PersonId == ich), ct) is { } eintrag)
        {
            z.Db.Vertretungen.Remove(eintrag);
            try
            {
                await z.Db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Zweimal zugleich geklickt: Der andere Klick hat ihn schon entfernt.
                z.Db.ChangeTracker.Clear();
            }
        }
        return await Lesen(z, verzeichnis, ct);
    }
}
