using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Was sich am Objekt fragen lässt. <paramref name="Frist"/> ist der Vorschlag, wenn jetzt gefragt wird.</summary>
public sealed record Rueckfragetyp(string Typ, string Bezeichnung, string Rolle, DateTimeOffset Frist, string? Datumsfeld, bool AmTerminal, IReadOnlyList<string> Stichworte);

public sealed record Rueckfragebeitrag(Guid Id, DateTimeOffset Zeit, string Art, string Wer, string? Text, string? Entscheidung, DateOnly? Datum);

/// <summary>Was der Benutzer mit der Rückfrage gerade tun kann.</summary>
public sealed record Rueckfragerechte(bool Uebernehmen, bool Antworten, bool Nachfragen, bool Ergaenzen, bool Zurueckziehen);

/// <summary>
/// Rückfrage für einen Beteiligten. <paramref name="Neu"/>: Der Benutzer hat gefragt und die Antwort noch nicht gelesen. <paramref name="Kenntnis"/>: Er soll nur davon wissen; mit dem Lesen ist das erledigt. <paramref name="Folge"/> nennt, was nach der Entscheidung noch zu tun ist.
/// </summary>
public sealed record Rueckfrageausgabe(Guid Id, string Nummer, string Typ, string TypBezeichnung, string Schluessel, string Objekt, string? Transaktion, string Text, string? Datumsfeld, DateOnly? Datum, string Absender, bool Meine,
    DateTimeOffset ErstelltAm, Rueckfragestatus Status, string Rolle, string? Zustaendig, bool Uebernommen, DateTimeOffset? Frist, bool Ueberfaellig, string? Entscheidung, DateOnly? Entscheidungsdatum, string? Antwort,
    string? BeantwortetVon, DateTimeOffset? BeantwortetAm, bool Neu, bool Kenntnis, string? Folge, IReadOnlyList<Rueckfrageoption> Optionen, Rueckfragerechte Darf, IReadOnlyList<Rueckfragebeleg> Belege, IReadOnlyList<Rueckfragebeitrag> Verlauf, int Version);

/// <summary>Karte „Rückfragen“ an einem Objekt. <paramref name="Geschlossen"/> nennt den Grund, wenn sich nichts mehr fragen lässt.</summary>
public sealed record Rueckfragenblatt(IReadOnlyList<Rueckfragetyp> Typen, string? Geschlossen, IReadOnlyList<Rueckfragebeleg> Belege, IReadOnlyList<Rueckfrageausgabe> Rueckfragen);

/// <summary>Zeichen in einer Liste: offene Rückfragen und ungelesene Antworten, an denen der Benutzer beteiligt ist.</summary>
public sealed record Rueckfragezeichen(string Schluessel, int Offen, int Neu);

/// <param name="Eingabe">Kennung des Browsers: doppelt gesendet zählt einmal.</param>
/// <param name="Rolle">Statt der Vorgabe des Typs; oder <paramref name="Person"/>.</param>
/// <param name="Frist">Tag statt der Vorgabe des Typs.</param>
public sealed record Rueckfrageeingabe(Guid Eingabe, string? Typ, string? Schluessel, string? Text, DateOnly? Datum = null, string? Rolle = null, Guid? Person = null, DateOnly? Frist = null, IReadOnlyList<Belegeingabe>? Belege = null);

public sealed record Belegeingabe(Guid Dokument, int Version);

public sealed record Antworteingabe(int Version, Guid Eingabe, string? Text = null, string? Option = null, DateOnly? Datum = null);

/// <summary>Rückfragen am Objekt unter <c>/api/vorgang/rueckfragen</c>.</summary>
internal static class RueckfragenEndpunkte
{
    private const string Was = "Rückfrage";
    private const int Hoechstens = 100;
    private const int SchluesselHoechstens = 200;

    public static void MapRueckfragen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/rueckfragen");
        g.MapGet("", Blatt).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapGet("/offen", Offen).Berechtigung(VorgangBerechtigungen.RueckfrageSehen).Hintergrundabfrage();
        g.MapGet("/empfaenger", Empfaenger).Berechtigung(VorgangBerechtigungen.RueckfrageStellen);
        g.MapPost("", Stellen).Berechtigung(VorgangBerechtigungen.RueckfrageStellen);
        g.MapGet("/{id:guid}", Lesen).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapPost("/{id:guid}/uebernehmen", (Guid id, Antworteingabe e, Zugang z, Rueckfragendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Rueckfrageaktion.Uebernehmen, async (r, a) => { await d.UebernehmenAsync(r, a!, e.Eingabe, ct); return null; }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        g.MapPost("/{id:guid}/nachfragen", Nachfragen).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapPost("/{id:guid}/antworten", Beantworten).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapPost("/{id:guid}/zurueckziehen", (Guid id, Antworteingabe e, Zugang z, Rueckfragendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Rueckfrageaktion.Zurueckziehen, async (r, _) =>
            {
                if (Rueckfragenregeln.Textfehler(e.Text, false, "") is { } fehler)
                {
                    return Antworten.Ungueltig(Was, "text", fehler);
                }
                await d.ZurueckziehenAsync(r, e.Eingabe, Leer(e.Text), ct);
                return null;
            }, ct)).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
        g.MapPost("/{id:guid}/gelesen", Gelesen).Berechtigung(VorgangBerechtigungen.RueckfrageSehen);
    }

    /// <summary>
    /// Was der Benutzer an Rückfragen sieht: Er ist beteiligt (Fragender, Empfänger, zur Kenntnis, Vertreter) oder gehört zur Leitung, und er darf das Objekt sehen. Jede Abfrage beginnt hier.
    /// </summary>
    internal sealed class Zugang(AufgabenEndpunkte.Zugriff z, Rueckfragendienst dienst, IEnumerable<IRueckfragenobjekt> objekte)
    {
        private Func<AufgabeEintrag, bool>? _gruppe;

        public VorgangDbContext Db => z.Db;

        public AufgabenEndpunkte.Zugriff Z => z;

        public async Task<IQueryable<RueckfrageEintrag>> SichtbarAsync(CancellationToken ct)
        {
            // Erst das Recht an der Objektart, dann die Beteiligung.
            var typen = await z.TypenAsync(ct);
            var abfrage = z.Db.Rueckfragen.Where(r => typen.Contains(r.Typ));
            if (await z.HatAsync(VorgangBerechtigungen.AlleSehen, ct))
            {
                return abfrage;
            }
            var (ich, rollen, vertretene) = (z.Ich, await z.RollenAsync(ct), await z.VertreteneAsync(ct));
            // Am Gerät fragt eine Schicht, und die nächste braucht die Antwort: Dort sieht sie die ganze Rolle.
            var amGeraet = typen.Where(t => z.Typ(t).Rueckfrage is { AmTerminal: true }).ToList();
            var aufgaben = z.Db.Aufgaben.Where(a => a.ZustaendigId == ich || (a.ZustaendigId != null && vertretene.Contains(a.ZustaendigId.Value))
                || (!a.Persoenlich && rollen.Contains(a.Rolle)) || (a.EskalationsRolle != null && rollen.Contains(a.EskalationsRolle)));
            return abfrage.Where(r => r.AbsenderId == ich || vertretene.Contains(r.AbsenderId) || r.Beteiligte.Contains(ich) || (amGeraet.Contains(r.Typ) && rollen.Contains(r.AbsenderRolle)) || aufgaben.Any(a => a.RueckfrageId == r.Id));
        }

        /// <summary>Rückfrage samt Objekt; null, wenn es sie nicht gibt, der Benutzer nicht dazugehört oder das Objekt nicht sehen darf.</summary>
        public async Task<(RueckfrageEintrag Frage, Objektanzeige Objekt)?> FindeAsync(Guid id, CancellationToken ct) =>
            await (await SichtbarAsync(ct)).FirstOrDefaultAsync(r => r.Id == id, ct) is { } r && await ObjektAsync(r.Typ, r.Objektschluessel, ct) is { } o ? (r, o) : null;

        public Task<Objektanzeige?> ObjektAsync(string typ, string schluessel, CancellationToken ct) => z.ObjektAsync(typ.Split('.')[0], z.Typ(typ).Objektart, schluessel, ct);

        public IRueckfragenobjekt? Modul(string modul) => objekte.FirstOrDefault(o => o.Modul == modul);

        /// <summary>Warum an diesem Objekt nichts mehr zu klären ist; null, wenn es offen ist oder niemand es weiß.</summary>
        public async Task<string?> GeschlossenAsync(string typ, string schluessel, CancellationToken ct) =>
            Modul(typ.Split('.')[0]) is { } m ? (await m.AbgeschlosseneAsync(z.Typ(typ).Objektart, [schluessel], ct)).GetValueOrDefault(schluessel) : null;

        /// <summary>
        /// Auf welcher Seite der Benutzer steht; <paramref name="empfaenger"/> ist die Aufgabe beim Empfänger. Bewirkt die Antwort etwas am Objekt, braucht es das Recht dafür: Weder ein frei gewählter Empfänger noch ein Vertreter bekommt es dazu.
        /// </summary>
        public async Task<Rueckfrageseite> SeiteAsync(RueckfrageEintrag r, AufgabeEintrag? empfaenger, CancellationToken ct) => new(
            (r.AbsenderId == z.Ich || (await z.VertreteneAsync(ct)).Contains(r.AbsenderId)) && await z.HatAsync(VorgangBerechtigungen.RueckfrageStellen, ct),
            empfaenger is not null && await z.HatAsync(VorgangBerechtigungen.AufgabeBearbeiten, ct) && (z.Typ(r.Typ).Rueckfrage?.Antwortrecht is not { } recht || await z.HatAsync(recht, ct))
                && (await z.HatAsync(VorgangBerechtigungen.AlleSehen, ct) || (_gruppe ??= (await z.GruppeAsync(ct)).Compile())(empfaenger)));

        public async Task<List<Rueckfrageausgabe>> AusgabenAsync(IReadOnlyList<RueckfrageEintrag> fragen, Func<RueckfrageEintrag, Objektanzeige> objekt, CancellationToken ct)
        {
            var ids = fragen.Select(r => r.Id).ToList();
            var alle = await z.Db.Aufgaben.AsNoTracking().Where(a => a.RueckfrageId != null && ids.Contains(a.RueckfrageId.Value)).ToListAsync(ct);
            var aufgaben = alle.Where(Rueckfragendienst.BeimEmpfaenger).ToDictionary(a => a.RueckfrageId!.Value);
            var rollen = await z.RollenAsync(ct);
            var kenntnis = alle.Where(a => Rueckfragendienst.NurZurKenntnis(a) && Aufgabenregeln.IstOffen(a.Status) && rollen.Contains(a.Rolle)).Select(a => a.RueckfrageId!.Value).ToHashSet();
            var verlauf = (await z.Db.Rueckfragebeitraege.AsNoTracking().Where(b => ids.Contains(b.RueckfrageId)).OrderBy(b => b.Zeit).ThenBy(b => b.Id).ToListAsync(ct)).ToLookup(b => b.RueckfrageId);
            var belege = (await z.Db.Rueckfragebelege.AsNoTracking().Where(b => ids.Contains(b.RueckfrageId)).OrderBy(b => b.Bezeichnung).ThenBy(b => b.Id).ToListAsync(ct)).ToLookup(b => b.RueckfrageId);
            var ausgaben = new List<Rueckfrageausgabe>();
            var geschlossen = new Dictionary<(string Modul, string Schluessel), bool>();
            foreach (var r in fragen)
            {
                var ort = (r.Typ.Split('.')[0], r.Objektschluessel);
                if (!geschlossen.TryGetValue(ort, out var zu))
                {
                    geschlossen[ort] = zu = await GeschlossenAsync(r.Typ, r.Objektschluessel, ct) is not null;
                }
                var typ = z.Typ(r.Typ);
                var optionen = typ.Rueckfrage?.Optionen ?? [];
                string? Text(string? kennung) => kennung is null ? null : optionen.FirstOrDefault(o => o.Kennung == kennung)?.Bezeichnung ?? kennung;
                var a = aufgaben.GetValueOrDefault(r.Id);
                var seite = await SeiteAsync(r, a, ct);
                var o = objekt(r);
                var offen = Rueckfragenregeln.IstOffen(r.Status);
                bool Geht(Rueckfrageaktion aktion) => (!zu || aktion == Rueckfrageaktion.Zurueckziehen) && Rueckfragenregeln.Geht(aktion, r.Status, seite, r.Entscheidung is not null);
                ausgaben.Add(new(r.Id, r.Nummer, r.Typ, typ.Bezeichnung, r.Objektschluessel, o.Bezeichnung, o.Transaktion, r.Text, typ.Rueckfrage?.Datumsfeld, r.Datum, r.Absender, r.AbsenderId == z.Ich, r.ErstelltAm, r.Status,
                    a?.Rolle ?? "", a?.Zustaendig, a is { Status: Aufgabenstatus.InArbeit or Aufgabenstatus.Zurueckgestellt, ZustaendigId: not null }, offen ? a?.Frist : null, r.Status == Rueckfragestatus.Offen && a?.Frist < z.Jetzt,
                    Text(r.Entscheidung), r.Entscheidungsdatum, r.Antwort, r.BeantwortetVon, r.BeantwortetAm, r.Status == Rueckfragestatus.Beantwortet && r.GelesenAm is null && r.AbsenderId == z.Ich, r.AbsenderId != z.Ich && kenntnis.Contains(r.Id),
                    r.FolgeOffen ? optionen.FirstOrDefault(x => x.Kennung == r.Entscheidung)?.Folge : null, optionen,
                    new(Geht(Rueckfrageaktion.Uebernehmen) && a?.ZustaendigId != z.Ich, Geht(Rueckfrageaktion.Antworten), Geht(Rueckfrageaktion.Nachfragen), Geht(Rueckfrageaktion.Ergaenzen), Geht(Rueckfrageaktion.Zurueckziehen)),
                    [.. belege[r.Id].Select(b => new Rueckfragebeleg(b.Dokument, b.Dokumentversion, b.Bezeichnung))],
                    [.. verlauf[r.Id].Select(b => new Rueckfragebeitrag(b.Id, b.Zeit, b.Art.ToString(), b.Wer, b.Text, Text(b.Entscheidung), b.Datum))], r.Version));
            }
            return ausgaben;
        }

        public Task<List<AufgabeEintrag>> AufgabenAsync(Guid id, CancellationToken ct) => dienst.AufgabenAsync(id, ct);
    }

    // ---------- Lesen ----------

    private static async Task<IResult> Blatt(string? modul, string? objektart, string? schluessel, Zugang z, Vorgangsvorgaben vorgaben, ModuleCatalog katalog, CancellationToken ct)
    {
        if (modul is null || objektart is null || string.IsNullOrWhiteSpace(schluessel) || await z.Z.ObjektAsync(modul, objektart, schluessel, ct) is not { } objekt)
        {
            return Antworten.ObjektNichtGefunden();
        }
        var typen = (await z.Z.TypenAsync(ct)).Select(z.Z.Typ).Where(t => t.Objektart == objektart && t.Kennung.StartsWith(modul + ".", StringComparison.Ordinal)).ToList();
        var fragbar = typen.Where(t => t.Rueckfrage is not null).ToDictionary(t => t.Kennung);
        var kennungen = fragbar.Keys.ToList();
        var fragen = await (await z.SichtbarAsync(ct)).AsNoTracking().Where(r => r.Objektschluessel == schluessel && kennungen.Contains(r.Typ))
            .OrderBy(r => r.Status == Rueckfragestatus.Offen || r.Status == Rueckfragestatus.Nachgefragt ? 0 : 1).ThenByDescending(r => r.GeaendertAm).ThenByDescending(r => r.Id).Take(Hoechstens).ToListAsync(ct);
        List<Rueckfragetyp> wahl = [];
        string? grund = null;
        if (fragbar.Count > 0 && await z.Z.HatAsync(VorgangBerechtigungen.RueckfrageStellen, ct))
        {
            var fach = z.Modul(modul);
            grund = fach is null ? null : (await fach.AbgeschlosseneAsync(objektart, [schluessel], ct)).GetValueOrDefault(schluessel);
            var unpassend = grund is null && fach is not null ? await fach.UnpassendeAsync(objektart, schluessel, ct) : [];
            var rollen = await z.Z.RollenAsync(ct);
            var arbeitszeit = await vorgaben.ArbeitszeitAsync(ct);
            // Reihenfolge wie im Manifest: das Häufigste zuerst.
            foreach (var t in grund is null ? katalog.Vorgangstypen.Values.Where(t => fragbar.ContainsKey(t.Kennung) && !unpassend.Contains(t.Kennung)) : [])
            {
                var wirksam = await vorgaben.TypAsync(t.Kennung, ct);
                // Wer nur die Rolle hat, an die es geht, fragte sich selbst.
                if (rollen.All(r => r == wirksam.Rolle) && rollen.Count > 0)
                {
                    continue;
                }
                wahl.Add(new(t.Kennung, t.Bezeichnung, wirksam.Rolle, await arbeitszeit.NachAsync(z.Z.Jetzt, wirksam.FristStunden), t.Rueckfrage!.Datumsfeld, t.Rueckfrage.AmTerminal, t.Rueckfrage.Stichworte));
            }
        }
        var belege = wahl.Count > 0 && z.Modul(modul) is { } m ? await m.BelegeAsync(objektart, schluessel, ct) : [];
        return Results.Ok(new Rueckfragenblatt(wahl, grund, belege, await z.AusgabenAsync(fragen, _ => objekt, ct)));
    }

    /// <summary>Zeichen für die Zeilen einer Listenseite in einer Abfrage. Die Nummern hat der Benutzer aus der Liste, sie verrät nichts über fremde.</summary>
    private static async Task<IResult> Offen(string? modul, string? objektart, string[]? schluessel, Zugang z, CancellationToken ct)
    {
        if (modul is null || objektart is null || schluessel is not { Length: > 0 and <= SchluesselHoechstens })
        {
            return Antworten.Ungueltig(Was, "schluessel", $"Bitte Modul, Objektart und 1 bis {SchluesselHoechstens} Nummern angeben.");
        }
        var typen = (await z.Z.TypenAsync(ct)).Where(k => z.Z.Typ(k) is { Rueckfrage: not null } t && t.Objektart == objektart && k.StartsWith(modul + ".", StringComparison.Ordinal)).ToList();
        var ich = z.Z.Ich;
        var zeichen = await (await z.SichtbarAsync(ct)).AsNoTracking()
            .Where(r => typen.Contains(r.Typ) && schluessel.Contains(r.Objektschluessel)
                && (r.Status == Rueckfragestatus.Offen || r.Status == Rueckfragestatus.Nachgefragt || (r.Status == Rueckfragestatus.Beantwortet && r.GelesenAm == null && r.AbsenderId == ich)))
            .GroupBy(r => r.Objektschluessel).Select(g => new Rueckfragezeichen(g.Key, g.Count(r => r.Status != Rueckfragestatus.Beantwortet), g.Count(r => r.Status == Rueckfragestatus.Beantwortet))).ToListAsync(ct);
        return Results.Ok(zeichen.OrderBy(x => x.Schluessel, StringComparer.Ordinal));
    }

    private static async Task<IResult> Lesen(Guid id, Zugang z, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is var (r, o) ? Results.Ok((await z.AusgabenAsync([r], _ => o, ct))[0]) : Antworten.RueckfrageNichtGefunden();

    private static async Task<IResult> Aenderungen(Guid id, Zugang z, IBerechtigungen rechte, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is not null ? Results.Ok(await Aenderungsprotokoll.LesenAsync(z.Db, new AenderungFilter(Was, id.ToString()), rechte, ct)) : Antworten.RueckfrageNichtGefunden();

    private static async Task<IResult> Empfaenger(string? typ, Zugang z, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        typ is not null && (await z.Z.TypenAsync(ct)).Contains(typ) && z.Z.Typ(typ).Rueckfrage is not null
            ? Results.Ok(await AufgabenEndpunkte.EmpfaengerAsync(z.Z.Typ(typ), z.Z.Typ(typ).Rueckfrage?.Antwortrecht, verzeichnis, ct)) : Antworten.ObjektNichtGefunden();

    // ---------- Stellen ----------

    private static async Task<IResult> Stellen(Rueckfrageeingabe e, Zugang z, Rueckfragendienst dienst, Vorgangsvorgaben vorgaben, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        if (e.Typ is null || e.Schluessel is null || !(await z.Z.TypenAsync(ct)).Contains(e.Typ) || z.Z.Typ(e.Typ) is not { Rueckfrage: { } art } typ || await z.ObjektAsync(e.Typ, e.Schluessel, ct) is not { } objekt)
        {
            return Antworten.ObjektNichtGefunden();
        }
        if (await z.Db.Rueckfragen.AsNoTracking().FirstOrDefaultAsync(r => r.Eingabe == e.Eingabe, ct) is { } schon)
        {
            // Dieselbe Eingabe noch einmal: Die erste Antwort kam nicht an.
            return schon.AbsenderId == z.Z.Ich && schon.Objektschluessel == e.Schluessel ? Results.Ok((await z.AusgabenAsync([schon], _ => objekt, ct))[0]) : Antworten.RueckfrageNichtGefunden();
        }
        var modul = typ.Kennung.Split('.')[0];
        var fach = z.Modul(modul);
        if (await z.GeschlossenAsync(typ.Kennung, e.Schluessel, ct) is { } geschlossen)
        {
            return Antworten.Ungueltig(Was, "objekt", $"{geschlossen} Hier lässt sich nichts mehr fragen.");
        }
        if (fach is not null && (await fach.UnpassendeAsync(typ.Objektart, e.Schluessel, ct)).Contains(typ.Kennung))
        {
            return Antworten.Ungueltig(Was, "objekt", $"„{typ.Bezeichnung}“ gibt es hier nicht.");
        }
        var fehler = new Dictionary<string, string>();
        var heute = Betriebsuhr.Tag(z.Z.Jetzt);
        if (e.Eingabe == Guid.Empty)
        {
            fehler["eingabe"] = "Die Kennung der Eingabe fehlt.";
        }
        if (Rueckfragenregeln.Textfehler(e.Text, true, "Bitte die Frage schreiben.") is { } text)
        {
            fehler["text"] = text;
        }
        if (art.Datumsfeld is not null && Rueckfragenregeln.Tagfehler(e.Datum, heute) is { } tag)
        {
            fehler["datum"] = tag;
        }
        if (e.Frist is { } f && (f < heute || f > heute.AddYears(1)))
        {
            fehler["frist"] = "Einen Tag ab heute und höchstens ein Jahr voraus wählen.";
        }
        var belege = new List<Rueckfragebeleg>();
        if (e.Belege is { Count: > 0 } verlangt && !verlangt.Contains(null!))
        {
            var vorhanden = fach is null ? [] : await fach.BelegeAsync(typ.Objektart, e.Schluessel, ct);
            belege.AddRange(vorhanden.Where(b => verlangt.Any(v => v.Dokument == b.Dokument && v.Version == b.Version)));
            if (belege.Count != verlangt.Distinct().Count() || belege.Count > Rueckfragenregeln.BelegeHoechstens)
            {
                fehler["belege"] = "Ein Dokument liegt nicht mehr in dieser Version am Objekt. Bitte neu laden und noch einmal wählen.";
            }
        }
        else if (e.Belege is { Count: > 0 })
        {
            fehler["belege"] = "Die Angabe der Dokumente ist unvollständig.";
        }
        var vorgabe = (await vorgaben.TypAsync(typ.Kennung, ct)).Rolle;
        var (rolle, person) = (e.Rolle ?? vorgabe, (Empfaengerperson?)null);
        if (e.Rolle is not null || e.Person is not null)
        {
            var erlaubt = await AufgabenEndpunkte.EmpfaengerAsync(typ, art.Antwortrecht, verzeichnis, ct);
            person = erlaubt.Personen.FirstOrDefault(p => p.Id == e.Person);
            if (person is not null)
            {
                rolle = person.Rollen.Contains(vorgabe) ? vorgabe : person.Rollen.FirstOrDefault(erlaubt.Rollen.Contains) ?? vorgabe;
            }
            if ((e.Rolle is not null && e.Person is not null) || (e.Person is not null && person is null) || !erlaubt.Rollen.Contains(rolle))
            {
                fehler["empfaenger"] = art.Antwortrecht is null ? "Der Empfänger darf Aufgaben oder das Objekt dazu nicht sehen." : "Der Empfänger darf das nicht entscheiden. Bitte jemand anderen wählen.";
            }
            else if (person?.Id == z.Z.Ich)
            {
                fehler["empfaenger"] = "Sich selbst fragt man nicht. Für Eigenes gibt es „Aufgabe anlegen“.";
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        try
        {
            var r = await dienst.StellenAsync(new(e.Eingabe, typ, e.Schluessel, e.Text!.Trim(), art.Datumsfeld is null ? null : e.Datum, rolle, person is null ? null : new(person.Id, person.Name, person.Rollen), e.Frist, belege), ct);
            await z.Db.SaveChangesAsync(ct);
            return Results.Ok((await z.AusgabenAsync([r], _ => objekt, ct))[0]);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Zweimal zugleich gesendet: Die andere Anfrage war schneller.
            z.Db.ChangeTracker.Clear();
            return await z.Db.Rueckfragen.AsNoTracking().FirstOrDefaultAsync(r => r.Eingabe == e.Eingabe && r.AbsenderId == z.Z.Ich, ct) is { } andere
                ? Results.Ok((await z.AusgabenAsync([andere], _ => objekt, ct))[0]) : Antworten.Konflikt("Die Rückfrage", null);
        }
    }

    // ---------- Antworten ----------

    /// <summary>
    /// Gemeinsamer Ablauf: finden, Wiederholung erkennen, Stand und Seite prüfen, ausführen, sichern. Eine überholte Eingabe bekommt 409 mit Grund, der Text bleibt auf dem Bildschirm.
    /// </summary>
    private static async Task<IResult> AktionAsync(Guid id, Antworteingabe e, Zugang z, Rueckfrageaktion aktion, Func<RueckfrageEintrag, AufgabeEintrag?, Task<IResult?>> ausfuehren, CancellationToken ct)
    {
        if (await z.FindeAsync(id, ct) is not var (r, objekt))
        {
            return Antworten.RueckfrageNichtGefunden();
        }
        if (e.Eingabe != Guid.Empty && await z.Db.Rueckfragebeitraege.AnyAsync(b => b.RueckfrageId == id && b.Eingabe == e.Eingabe, ct))
        {
            return Results.Ok((await z.AusgabenAsync([r], _ => objekt, ct))[0]);
        }
        var empfaenger = (await z.AufgabenAsync(id, ct)).FirstOrDefault(Rueckfragendienst.BeimEmpfaenger);
        var seite = await z.SeiteAsync(r, empfaenger, ct);
        if (!Rueckfragenregeln.Geht(aktion, r.Status, seite, r.Entscheidung is not null))
        {
            return Rueckfragenregeln.Abgeschlossen(r.Status) is { } grund ? Antworten.Ueberholt(grund, r.Version)
                : r.Version != e.Version ? Antworten.Konflikt("Die Rückfrage", r.Version)
                : Results.Problem(title: "Das geht hier nicht", detail: "Dafür ist gerade jemand anderes zuständig.", statusCode: StatusCodes.Status403Forbidden);
        }
        if (r.Version != e.Version)
        {
            return Antworten.Konflikt("Die Rückfrage", r.Version);
        }
        if (aktion != Rueckfrageaktion.Zurueckziehen && await z.GeschlossenAsync(r.Typ, r.Objektschluessel, ct) is { } zu)
        {
            return Antworten.Ueberholt(zu, r.Version);
        }
        if (await ausfuehren(r, empfaenger) is { } problem)
        {
            return problem;
        }
        try
        {
            await z.Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            z.Db.ChangeTracker.Clear();
            // Dieselbe Eingabe zweimal zugleich gesendet: Die andere Anfrage war schneller, getan ist es trotzdem.
            return e.Eingabe != Guid.Empty && await z.Db.Rueckfragebeitraege.AnyAsync(b => b.RueckfrageId == id && b.Eingabe == e.Eingabe, ct) && await z.FindeAsync(id, ct) is var (stand, _)
                ? Results.Ok((await z.AusgabenAsync([stand], _ => objekt, ct))[0]) : Antworten.Konflikt("Die Rückfrage", null);
        }
        return Results.Ok((await z.AusgabenAsync([r], _ => objekt, ct))[0]);
    }

    /// <summary>Der Empfänger fragt den Fragenden, oder der Fragende hakt nach einer Antwort nach.</summary>
    private static Task<IResult> Nachfragen(Guid id, Antworteingabe e, Zugang z, Rueckfragendienst d, CancellationToken ct) =>
        AktionAsync(id, e, z, Rueckfrageaktion.Nachfragen, async (r, _) =>
        {
            if (Rueckfragenregeln.Textfehler(e.Text, true, "Bitte schreiben, was noch fehlt.") is { } fehler)
            {
                return Antworten.Ungueltig(Was, "text", fehler);
            }
            await (r.Status == Rueckfragestatus.Beantwortet ? d.ErgaenzenAsync(r, e.Eingabe, e.Text!.Trim(), ct) : d.NachfragenAsync(r, e.Eingabe, e.Text!.Trim(), ct));
            return null;
        }, ct);

    /// <summary>Nach einer Nachfrage antwortet der Fragende dem Empfänger, sonst der Empfänger dem Fragenden.</summary>
    private static async Task<IResult> Beantworten(Guid id, Antworteingabe e, Zugang z, Rueckfragendienst d, Vorgangsvorgaben vorgaben, CancellationToken ct)
    {
        var ergaenzt = await z.FindeAsync(id, ct) is ({ Status: Rueckfragestatus.Nachgefragt } r, _) && (await z.SeiteAsync(r, null, ct)).Absender;
        return await AktionAsync(id, e, z, ergaenzt ? Rueckfrageaktion.Ergaenzen : Rueckfrageaktion.Antworten, async (frage, _) =>
        {
            if (ergaenzt)
            {
                if (Rueckfragenregeln.Textfehler(e.Text, true, "Bitte eine Antwort schreiben.") is { } text)
                {
                    return Antworten.Ungueltig(Was, "text", text);
                }
                await d.ErgaenzenAsync(frage, e.Eingabe, e.Text!.Trim(), ct);
                return null;
            }
            var art = z.Z.Typ(frage.Typ).Rueckfrage ?? new();
            if (Rueckfragenregeln.Antwortfehler(art, e.Option, e.Datum, e.Text, Betriebsuhr.Tag(z.Z.Jetzt), frage.Datum) is { Count: > 0 } fehler)
            {
                return Antworten.Ungueltig(Was, fehler);
            }
            var option = art.Optionen.FirstOrDefault(o => o.Kennung == e.Option);
            // An einem freien Tag ließe sich der Termin danach am Objekt nicht übernehmen.
            if (option?.MitDatum == true && e.Datum is { } tag && !await vorgaben.IstArbeitstagAsync(tag, ct))
            {
                return Antworten.Ungueltig(Was, "datum", $"Der {tag:dd.MM.yyyy} ist kein Arbeitstag.");
            }
            await d.AntwortenAsync(frage, e.Eingabe, Leer(e.Text), option, e.Datum, ct);
            return null;
        }, ct);
    }

    private static async Task<IResult> Gelesen(Guid id, Zugang z, Rueckfragendienst d, CancellationToken ct)
    {
        for (var versuch = 1; ; versuch++)
        {
            if (await z.FindeAsync(id, ct) is not var (r, objekt))
            {
                return Antworten.RueckfrageNichtGefunden();
            }
            await d.GelesenAsync(r, await z.Z.RollenAsync(ct), ct);
            if (await d.SichernAsync(letzter: versuch == 5, ct))
            {
                return Results.Ok((await z.AusgabenAsync([r], _ => objekt, ct))[0]);
            }
        }
    }

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
