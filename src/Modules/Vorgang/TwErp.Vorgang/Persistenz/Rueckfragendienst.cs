using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Neue Rückfrage, schon geprüft.</summary>
internal sealed record Rueckfrageauftrag(Guid Eingabe, Vorgangstyp Typ, string Schluessel, string Text, DateOnly? Datum, string Rolle, Personeninfo? Person, DateOnly? Frist, IReadOnlyList<Rueckfragebeleg> Belege);

/// <summary>
/// Führt Rückfragen: Jede Änderung schreibt Rückfrage, Verlauf und die Aufgaben dazu in einer Transaktion. Zu einer Rückfrage gehören bis zu drei Aufgaben, unterschieden am Anlass: beim Empfänger
/// (<c>RF-…</c>), beim Fragenden (<c>RF-…/A</c>) und zur Kenntnis (<c>RF-…/K</c>). Gesichert wird vom Aufrufer, wenn nichts anderes dasteht.
/// </summary>
internal sealed class Rueckfragendienst(VorgangDbContext db, Aufgabendienst aufgaben, Vorgangsvorgaben vorgaben, IBenutzerverzeichnis verzeichnis, INummernkreise nummern,
    IAktuellerBenutzer benutzer, IEnumerable<IRueckfragenobjekt> objekte, TimeProvider zeit) : IRueckfragen
{
    private const string AnAbsender = "/A";
    private const string ZurKenntnis = "/K";

    private string? _name;

    public static bool BeimEmpfaenger(AufgabeEintrag a) => a.RueckfrageId is not null && !a.Anlass.EndsWith(AnAbsender, StringComparison.Ordinal) && !NurZurKenntnis(a);

    public static bool NurZurKenntnis(AufgabeEintrag a) => a.Anlass.EndsWith(ZurKenntnis, StringComparison.Ordinal);

    private static bool BeimAbsender(AufgabeEintrag a) => a.Anlass.EndsWith(AnAbsender, StringComparison.Ordinal);

    // ---------- Aktionen ----------

    public async Task<RueckfrageEintrag> StellenAsync(Rueckfrageauftrag auftrag, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        var rollen = await verzeichnis.MeineRollenAsync(ct);
        var r = new RueckfrageEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = (await nummern.NaechsteAsync(Rueckfragenregeln.Nummernkreis, ct)).Text,
            Eingabe = auftrag.Eingabe,
            Typ = auftrag.Typ.Kennung,
            Objektschluessel = auftrag.Schluessel,
            Text = auftrag.Text,
            Datum = auftrag.Datum,
            AbsenderId = benutzer.Id ?? Guid.Empty,
            Absender = await NameAsync(ct),
            AbsenderRolle = (await verzeichnis.RollenAsync(ct)).Where(x => rollen.Contains(x.Name) && AufgabenEndpunkte.Bearbeitet(x, auftrag.Typ)).Select(x => x.Name).FirstOrDefault() ?? (rollen is [var erste, ..] ? erste : ""),
            ZurKenntnis = auftrag.Typ.Rueckfrage?.ZurKenntnis,
            Beteiligte = [benutzer.Id ?? Guid.Empty],
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        db.Rueckfragen.Add(r);
        db.Rueckfragebelege.AddRange(auftrag.Belege.Select(b => new RueckfragebelegEintrag { Id = Guid.CreateVersion7(), RueckfrageId = r.Id, Dokument = b.Dokument, Dokumentversion = b.Version, Bezeichnung = Rueckfragenregeln.Kurz(b.Bezeichnung, 300) }));
        await BeitragAsync(r, Beitragsart.Gestellt, r.Text, auftrag.Eingabe, ct, datum: r.Datum);
        await AnEmpfaengerAsync(r, auftrag, ct);
        return r;
    }

    /// <summary>Rückfrage für den Demomandanten im Namen von <paramref name="person"/>; eine Anmeldung gibt es beim Anlegen nicht.</summary>
    public async Task DemoAsync(Demofrage frage, string nummer, Personeninfo person, DateOnly frist, CancellationToken ct)
    {
        var typ = vorgaben.Typ(frage.Typ);
        var jetzt = zeit.GetUtcNow();
        _name = person.Name;
        var r = new RueckfrageEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = nummer,
            Eingabe = Guid.CreateVersion7(),
            Typ = typ.Kennung,
            Objektschluessel = frage.Schluessel,
            Text = frage.Text,
            Datum = frage.Datum,
            AbsenderId = person.Id,
            Absender = person.Name,
            AbsenderRolle = frage.Absenderrolle,
            ZurKenntnis = typ.Rueckfrage?.ZurKenntnis,
            Beteiligte = [person.Id],
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        db.Rueckfragen.Add(r);
        await BeitragAsync(r, Beitragsart.Gestellt, r.Text, r.Eingabe, ct, datum: r.Datum);
        await AnEmpfaengerAsync(r, new(r.Eingabe, typ, r.Objektschluessel, r.Text, r.Datum, (await vorgaben.TypAsync(typ.Kennung, ct)).Rolle, null, frist, []), ct);
        _name = null;
    }

    private async Task AnEmpfaengerAsync(RueckfrageEintrag r, Rueckfrageauftrag auftrag, CancellationToken ct)
    {
        (await aufgaben.StellenAsync(r.Typ, r.Objektschluessel, r.Nummer, auftrag.Typ.Bezeichnung, Fragetext(r, auftrag.Typ), auftrag.Rolle, auftrag.Person, auftrag.Frist, true, ct)).RueckfrageId = r.Id;
        // Wer selbst aus dieser Rolle fragt, muss davon nicht noch einmal erfahren.
        if (r.ZurKenntnis is { } rolle && rolle != auftrag.Rolle && rolle != r.AbsenderRolle)
        {
            (await aufgaben.StellenAsync(r.Typ, r.Objektschluessel, r.Nummer + ZurKenntnis, "Zur Kenntnis", Fragetext(r, auftrag.Typ), rolle, null, auftrag.Frist, false, ct)).RueckfrageId = r.Id;
        }
    }

    public async Task UebernehmenAsync(RueckfrageEintrag r, AufgabeEintrag aufgabe, Guid eingabe, CancellationToken ct)
    {
        await aufgaben.AnnehmenAsync(aufgabe);
        await BeitragAsync(r, Beitragsart.Uebernommen, null, Kennung(eingabe), ct);
        Geaendert(r);
    }

    /// <summary>Der Empfänger braucht noch etwas: Jetzt ist der Fragende dran.</summary>
    public async Task NachfragenAsync(RueckfrageEintrag r, Guid eingabe, string text, CancellationToken ct)
    {
        r.Status = Rueckfragestatus.Nachgefragt;
        await BeitragAsync(r, Beitragsart.Nachgefragt, text, Kennung(eingabe), ct);
        Geaendert(r);
        foreach (var a in (await AufgabenAsync(r.Id, ct)).Where(BeimEmpfaenger))
        {
            aufgaben.Beenden(a, $"Nachgefragt; wartet auf {r.Absender}.");
        }
        await AnAbsenderAsync(r, "Nachfrage", $"{r.Nummer}, {await NameAsync(ct)} fragt nach: {text}", ct);
    }

    /// <summary>Der Fragende ergänzt oder fragt nach einer Antwort weiter: Jetzt ist wieder der Empfänger dran, mit neuer Frist.</summary>
    public async Task ErgaenzenAsync(RueckfrageEintrag r, Guid eingabe, string text, CancellationToken ct)
    {
        (r.Status, r.Antwort, r.BeantwortetAm, r.BeantwortetVon, r.GelesenAm) = (Rueckfragestatus.Offen, null, null, null, null);
        await BeitragAsync(r, Beitragsart.Ergaenzt, text, Kennung(eingabe), ct);
        Geaendert(r);
        var titel = vorgaben.Typ(r.Typ).Bezeichnung;
        foreach (var a in await AufgabenAsync(r.Id, ct))
        {
            if (BeimEmpfaenger(a))
            {
                await aufgaben.StellenAsync(r.Typ, r.Objektschluessel, a.Anlass, titel, Rueckfragenregeln.Kurz($"{r.Nummer}, {await NameAsync(ct)}: {text}", Aufgabenregeln.TextMaxLaenge), a.Rolle, null, null, true, ct);
            }
            else if (BeimAbsender(a))
            {
                aufgaben.Beenden(a, "Beantwortet.");
            }
        }
    }

    public async Task AntwortenAsync(RueckfrageEintrag r, Guid eingabe, string? text, Rueckfrageoption? option, DateOnly? datum, CancellationToken ct)
    {
        var wer = await NameAsync(ct);
        (r.Status, r.Antwort, r.Entscheidung, r.Entscheidungsdatum) = (Rueckfragestatus.Beantwortet, text, option?.Kennung, option?.MitDatum == true ? datum : null);
        (r.BeantwortetVon, r.BeantwortetAm, r.GelesenAm, r.FolgeOffen) = (wer, zeit.GetUtcNow(), null, option?.Folge is not null);
        await BeitragAsync(r, Beitragsart.Beantwortet, text, Kennung(eingabe), ct, option?.Kennung, r.Entscheidungsdatum);
        Geaendert(r);
        var kurz = option is null ? "Beantwortet." : $"{option.Bezeichnung}{(r.Entscheidungsdatum is { } d ? $": {d:dd.MM.yyyy}" : "")}.";
        foreach (var a in (await AufgabenAsync(r.Id, ct)).Where(a => !BeimAbsender(a)))
        {
            aufgaben.Beenden(a, kurz);
        }
        await AnAbsenderAsync(r, "Antwort", $"{r.Nummer}, {wer}: {string.Join(" ", new[] { option is null ? null : kurz, text, option?.Folge is { } folge ? $"Noch zu tun: {folge}." : null }.Where(x => !string.IsNullOrEmpty(x)))}", ct);
        if (option is not null)
        {
            db.Veroeffentlichen(new RueckfrageEntschieden(r.Nummer, r.Typ, r.Objektschluessel, option.Kennung, r.Entscheidungsdatum, wer));
        }
    }

    public async Task ZurueckziehenAsync(RueckfrageEintrag r, Guid eingabe, string? grund, CancellationToken ct)
    {
        r.Status = Rueckfragestatus.Zurueckgezogen;
        await BeitragAsync(r, Beitragsart.Zurueckgezogen, grund, Kennung(eingabe), ct);
        Geaendert(r);
        foreach (var a in await AufgabenAsync(r.Id, ct))
        {
            aufgaben.Beenden(a, $"{r.Absender} hat die Rückfrage zurückgezogen.", zurueckgezogen: true);
        }
    }

    /// <summary>
    /// Der Benutzer hat die Rückfrage vor sich. Für den Fragenden ist die Antwort damit erledigt, wenn nichts mehr zu tun ist; wer sie zur Kenntnis bekam, hat sie zur Kenntnis genommen.
    /// </summary>
    /// <returns>true, wenn sich etwas geändert hat.</returns>
    public async Task<bool> GelesenAsync(RueckfrageEintrag r, IReadOnlyCollection<string> rollen, CancellationToken ct)
    {
        var zugehoerig = await AufgabenAsync(r.Id, ct);
        var geaendert = false;
        if (r.Status == Rueckfragestatus.Beantwortet && r.GelesenAm is null && r.AbsenderId == benutzer.Id)
        {
            r.GelesenAm = zeit.GetUtcNow();
            await BeitragAsync(r, Beitragsart.Gelesen, null, null, ct);
            Geaendert(r);
            AbsenderFertig(r, zugehoerig, "Gelesen.");
            geaendert = true;
        }
        foreach (var a in zugehoerig.Where(a => NurZurKenntnis(a) && Aufgabenregeln.IstOffen(a.Status) && rollen.Contains(a.Rolle) && r.AbsenderId != benutzer.Id))
        {
            aufgaben.Beenden(a, "Zur Kenntnis genommen.");
            geaendert = true;
        }
        return geaendert;
    }

    public async Task FolgeErledigtAsync(string nummer, string wie, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wie);
        for (var versuch = 1; ; versuch++)
        {
            if (await db.Rueckfragen.FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { FolgeOffen: true } r)
            {
                return;
            }
            r.FolgeOffen = false;
            await BeitragAsync(r, Beitragsart.Folge, wie, null, ct);
            Geaendert(r);
            AbsenderFertig(r, await AufgabenAsync(r.Id, ct), wie);
            if (await SichernAsync(letzter: versuch == 5, ct))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Was an Objekten hängt, an denen nichts mehr zu klären ist, endet hier; sonst bliebe es für immer offen. Läuft im Fristenwächter.
    /// </summary>
    public async Task<int> HinfaelligeAsync(CancellationToken ct)
    {
        var offene = await db.Rueckfragen.Where(r => r.Status == Rueckfragestatus.Offen || r.Status == Rueckfragestatus.Nachgefragt || r.FolgeOffen).OrderBy(r => r.ErstelltAm).ToListAsync(ct);
        var anzahl = 0;
        foreach (var gruppe in offene.Where(r => vorgaben.Kennt(r.Typ)).GroupBy(r => (Modul: r.Typ.Split('.')[0], Art: vorgaben.Typ(r.Typ).Objektart)))
        {
            if (objekte.FirstOrDefault(o => o.Modul == gruppe.Key.Modul) is not { } modul)
            {
                continue;
            }
            var gruende = await modul.AbgeschlosseneAsync(gruppe.Key.Art, [.. gruppe.Select(r => r.Objektschluessel).Distinct()], ct);
            foreach (var r in gruppe.Where(r => gruende.ContainsKey(r.Objektschluessel)))
            {
                var grund = gruende[r.Objektschluessel];
                var zugehoerig = await AufgabenAsync(r.Id, ct);
                if (Rueckfragenregeln.IstOffen(r.Status))
                {
                    r.Status = Rueckfragestatus.Hinfaellig;
                    foreach (var a in zugehoerig)
                    {
                        aufgaben.Beenden(a, grund, zurueckgezogen: true);
                    }
                }
                else
                {
                    r.FolgeOffen = false;
                    AbsenderFertig(r, zugehoerig, grund);
                }
                await BeitragAsync(r, Beitragsart.Hinfaellig, grund, null, ct);
                Geaendert(r);
                anzahl++;
            }
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return anzahl;
    }

    // ---------- Aktionen an der Aufgabe (SBWP) ----------

    /// <summary>Annehmen, Weitergeben und Zurückstellen in SBWP stehen auch im Verlauf der Rückfrage; ohne Rückfrage geschieht nichts.</summary>
    public async Task VermerkenAsync(AufgabeEintrag a, Beitragsart art, string? text, CancellationToken ct)
    {
        if (a.RueckfrageId is not { } id || !BeimEmpfaenger(a) || await db.Rueckfragen.FirstOrDefaultAsync(r => r.Id == id, ct) is not { } r)
        {
            return;
        }
        await BeitragAsync(r, art, text, null, ct);
        Geaendert(r);
    }

    /// <summary>„Erledigen“ an der Aufgabe einer Rückfrage; beim Empfänger geht das nur mit einer Antwort. Liefert den Hinderungsgrund.</summary>
    public async Task<string?> AufgabeErledigtAsync(AufgabeEintrag a, CancellationToken ct)
    {
        if (a.RueckfrageId is not { } id || await db.Rueckfragen.FirstOrDefaultAsync(r => r.Id == id, ct) is not { } r)
        {
            return null;
        }
        if (BeimEmpfaenger(a) || (BeimAbsender(a) && r.Status == Rueckfragestatus.Nachgefragt))
        {
            return "Jemand wartet auf die Antwort. Bitte an der Rückfrage antworten.";
        }
        if (BeimAbsender(a))
        {
            r.GelesenAm ??= zeit.GetUtcNow();
            r.FolgeOffen = false;
            await BeitragAsync(r, Beitragsart.Folge, "Von Hand erledigt.", null, ct);
            Geaendert(r);
        }
        return null;
    }

    // ---------- Bausteine ----------

    public Task<List<AufgabeEintrag>> AufgabenAsync(Guid rueckfrage, CancellationToken ct) => db.Aufgaben.Where(a => a.RueckfrageId == rueckfrage).OrderBy(a => a.ErstelltAm).ThenBy(a => a.Anlass).ToListAsync(ct);

    /// <summary>Name der Person, wie Kollegen sie kennen; die Aufgabenliste nennt ihn auch.</summary>
    public async Task<string> NameAsync(CancellationToken ct) =>
        _name ??= benutzer.Id is null ? "System" : (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == benutzer.Id)?.Name ?? benutzer.Name;

    private void AbsenderFertig(RueckfrageEintrag r, IEnumerable<AufgabeEintrag> zugehoerig, string grund)
    {
        if (r.FolgeOffen || r.GelesenAm is null)
        {
            return;
        }
        foreach (var a in zugehoerig.Where(BeimAbsender))
        {
            aufgaben.Beenden(a, grund);
        }
    }

    /// <summary>
    /// Zurück zum Fragenden. Wer keine Aufgabenliste hat (Werker am Gerät), liest die Antwort am Objekt. Gibt es ihn nicht mehr, bekommt sie seine Rolle.
    /// </summary>
    private async Task AnAbsenderAsync(RueckfrageEintrag r, string vorsatz, string text, CancellationToken ct)
    {
        var typ = vorgaben.Typ(r.Typ);
        var person = (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == r.AbsenderId);
        var rollen = await verzeichnis.RollenAsync(ct);
        var liest = person is null ? [r.AbsenderRolle] : person.Rollen;
        if (!rollen.Any(x => liest.Contains(x.Name) && x.Schluessel.Contains(VorgangBerechtigungen.AufgabeSehen)))
        {
            return;
        }
        var a = await aufgaben.StellenAsync(r.Typ, r.Objektschluessel, r.Nummer + AnAbsender, Rueckfragenregeln.Kurz($"{vorsatz}: {typ.Bezeichnung}", Aufgabenregeln.TitelMaxLaenge),
            Rueckfragenregeln.Kurz(text, Aufgabenregeln.TextMaxLaenge), r.AbsenderRolle, person, null, false, ct);
        (a.RueckfrageId, a.Persoenlich, a.ZustaendigId, a.Zustaendig) = (r.Id, person is not null, person?.Id, person?.Name);
    }

    private static string Fragetext(RueckfrageEintrag r, Vorgangstyp typ) => Rueckfragenregeln.Kurz(
        $"{r.Nummer}, {r.Absender}: {(r.Datum is { } d ? $"{typ.Rueckfrage?.Datumsfeld} {d:dd.MM.yyyy}. " : "")}{r.Text}", Aufgabenregeln.TextMaxLaenge);

    private async Task BeitragAsync(RueckfrageEintrag r, Beitragsart art, string? text, Guid? eingabe, CancellationToken ct, string? entscheidung = null, DateOnly? datum = null)
    {
        db.Rueckfragebeitraege.Add(new()
        {
            Id = Guid.CreateVersion7(),
            RueckfrageId = r.Id,
            Zeit = zeit.GetUtcNow(),
            Art = art,
            Wer = await NameAsync(ct),
            Text = text,
            Eingabe = eingabe,
            Entscheidung = entscheidung,
            Datum = datum,
        });
        if (benutzer.Id is { } ich && !r.Beteiligte.Contains(ich))
        {
            r.Beteiligte = [.. r.Beteiligte, ich];
        }
    }

    private static Guid? Kennung(Guid eingabe) => eingabe == Guid.Empty ? null : eingabe;

    private void Geaendert(RueckfrageEintrag r)
    {
        r.GeaendertAm = zeit.GetUtcNow();
        r.Version++;
    }

    /// <summary>false: jemand war gleichzeitig dran; der Aufrufer beginnt mit dem neuen Stand von vorn. Beim letzten Versuch wirft er.</summary>
    public async Task<bool> SichernAsync(bool letzter, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException) when (!letzter)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
