using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;

namespace TwErp.Fertigung.Persistenz;

/// <summary>
/// Hält die Fertigungsaufträge am Stand ihres Kundenauftrags. Jedes Ereignis des Auftrags führt hierher und vergleicht mit dem, was jetzt gilt: Doppelte und vertauschte Ereignisse schaden so nicht.
/// </summary>
internal sealed class Auftragsabgleich(FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste)
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.auftrag.anlegen", "Fertigungsaufträge aus Aufträgen anlegen",
        "Legt zu jedem bestätigten Kundenauftrag je Teil und Teillieferung einen Fertigungsauftrag mit Arbeitsplan und Material der Kalkulation an. Freigegeben wird er immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten legt keine weiteren an; vorhandene bleiben. Ein angelegter Auftrag lässt sich in CO02 abbrechen.");

    /// <summary>Fertigungsaufträge des Kundenauftrags beim Vergleich; beim Sichern müssen es dieselben sein.</summary>
    private HashSet<(string Nummer, int Menge, bool Abgebrochen)>? _gelesen;

    /// <summary>Wer die fehlenden Aufträge haben will.</summary>
    private enum Anlass
    {
        /// <summary>Die Automatik ist aus: nur Vorhandenes angleichen.</summary>
        Keiner,

        /// <summary>Ein Ereignis; was jemand abgebrochen hat, kommt nicht von selbst wieder.</summary>
        Ereignis,

        /// <summary>„Alle fehlenden anlegen“ in CO01.</summary>
        Kundenauftrag,

        /// <summary>In CO05 gewählte Positionen, auch freie Teile; ohne Arbeitsplan entsteht nichts.</summary>
        Auswahl,
    }

    /// <summary>Wie die Ereignisse: legt nur an, wenn die Automatik eingeschaltet ist.</summary>
    public async Task AbgleichenAsync(string nummer, CancellationToken ct) =>
        await AbgleichenAsync(nummer, await dienste.GetRequiredService<IAutomatiken>().IstAktivAsync(Definition.Kennung, ct) ? Anlass.Ereignis : Anlass.Keiner, null, ct);

    /// <summary>Legt alle fehlenden an, ohne zu sichern; false, wenn es keinen bestätigten Auftrag mit der Nummer gibt.</summary>
    public async Task<bool> AlleFehlendenAsync(string nummer, CancellationToken ct) => await AbgleichenAsync(nummer, Anlass.Kundenauftrag, null, ct) is not null;

    /// <summary>Legt die fehlenden zu den gewählten Positionen an, ohne zu sichern, und sagt je Position, was daraus geworden ist.</summary>
    public async Task<IReadOnlyList<Anlegeergebnis>> NachholenAsync(string nummer, IReadOnlySet<int> positionen, CancellationToken ct)
    {
        var ergebnis = await AbgleichenAsync(nummer, Anlass.Auswahl, positionen, ct);
        return [.. positionen.Order().Select(p => ergebnis is null ? new Anlegeergebnis(nummer, p, [], $"Einen bestätigten Auftrag {nummer} gibt es nicht.")
            : ergebnis.Find(e => e.Auftragsposition == p) ?? new(nummer, p, [], "Diese Position gibt es nicht mehr."))];
    }

    /// <summary>
    /// Sichert, was angelegt ist. Hat inzwischen jemand eine der Positionen ausgeblendet oder selbst einen Fertigungsauftrag angelegt, geändert oder abgebrochen, entsteht nichts, und der Aufrufer erfährt es als Konflikt.
    /// Die Sperre beginnt erst hier: Gelesen ist vorher, eine zweite Verbindung braucht es in der Transaktion nicht.
    /// </summary>
    public async Task<IResult?> SichernAsync(string nummer, string was, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperrenAsync(db, nummer, ct);
        if (_gelesen is not null && !_gelesen.SetEquals(await VorhandeneAsync(nummer, ct)))
        {
            return Antworten.Konflikt(was, null);
        }
        var positionen = db.ChangeTracker.Entries<FertigungsauftragEintrag>().Where(x => x.State == EntityState.Added && x.Entity.Auftragsposition != null).Select(x => x.Entity.Auftragsposition!.Value).ToList();
        if (positionen.Count > 0 && await db.OhneAuftrag.AsNoTracking().AnyAsync(o => o.Auftrag == nummer && positionen.Contains(o.Auftragsposition), ct))
        {
            return Antworten.Konflikt(was, null);
        }
        if (await Antworten.SichernOderKonfliktAsync(db, was, ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    /// <summary>
    /// Nach dem Ändern oder Abbrechen eines von Hand angelegten: Der selbsttätige Rest daneben gleicht aus, was jener nicht mehr beiträgt. Neu entsteht hier nichts.
    /// </summary>
    public async Task NachziehenAsync(string nummer, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer && !a.Selbsttaetig).Select(a => a.Auftrag).FirstOrDefaultAsync(ct) is not { } auftrag)
        {
            return;
        }
        for (var versuch = 0; versuch < 3; versuch++)
        {
            db.ChangeTracker.Clear();
            await AbgleichenAsync(auftrag, Anlass.Keiner, null, ct);
            if (await SichernAsync(auftrag, FertigungsauftragEintrag.Objektart, ct) is null)
            {
                return;
            }
        }
    }

    private async Task<HashSet<(string, int, bool)>> VorhandeneAsync(string auftrag, CancellationToken ct) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Auftrag == auftrag).Select(a => new { a.Nummer, a.Menge, Ab = a.Status == Fertigungsstatus.Abgebrochen }).ToListAsync(ct)).Select(a => (a.Nummer, a.Menge, a.Ab))];

    /// <summary>Anlegen und Ausblenden zum selben Kundenauftrag laufen nacheinander, bis zum Ende der Transaktion.</summary>
    public static Task SperrenAsync(FertigungDbContext db, string auftrag, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "ohne-auftrag", auftrag)}, 0))", ct);

    public static Teilbedarf Bedarf(Auftragsteilmenge t) => new(t.Nummer, t.Menge, t.Geliefert, t.Erledigt);

    public static Deckung Deckung(string nummer, bool selbsttaetig, int? einteilung, Fertigungsstatus status, int menge, Kundenstand? stand) =>
        new(nummer, selbsttaetig, einteilung, status, menge, stand?.Menge ?? menge, stand?.Geliefert ?? 0, stand?.Angerechnet ?? []);

    private static Deckung Deckung(FertigungsauftragEintrag a) => Deckung(a.Nummer, a.Selbsttaetig, a.Einteilung, a.Status, a.Menge, a.Stand);

    /// <summary>Gleicht ab, ohne zu sichern; null, wenn es keinen bestätigten Auftrag mit der Nummer gibt, sonst das Ergebnis je gewählter Position.</summary>
    private async Task<List<Anlegeergebnis>?> AbgleichenAsync(string nummer, Anlass anlass, IReadOnlySet<int>? auswahl, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await SperrenAsync(db, nummer, ct);
        }
        // Zuerst die Fertigungsaufträge, dann den Kundenauftrag: Andersherum überschriebe eine ältere Kundenmenge, was ein Ereignis dazwischen schon nachgezogen hat.
        var vorhanden = await db.Voll.Where(a => a.Auftrag == nummer).ToListAsync(ct);
        _gelesen = [.. vorhanden.Select(a => (a.Nummer, a.Menge, a.Status == Fertigungsstatus.Abgebrochen))];
        if (dienste.GetService<IAuftragAuskunft>() is not { } auskunft || await auskunft.LesenAsync(nummer, ct) is not { } auftrag)
        {
            return null;
        }
        List<Anlegeergebnis> ergebnis = [];
        // Ein Mensch darf nach einem Abbruch neu anlegen, ein Ereignis nur, wenn das Programm selbst abgebrochen hat.
        var nachgeholt = anlass is Anlass.Kundenauftrag or Anlass.Auswahl;
        var ohne = anlass == Anlass.Keiner ? [] : await db.OhneAuftrag.AsNoTracking().Where(o => o.Auftrag == nummer).ToDictionaryAsync(o => o.Auftragsposition, ct);
        foreach (var p in auftrag.Positionen)
        {
            var zur = vorhanden.Where(a => a.Auftragsposition == p.Position).ToList();
            var plan = new Lazy<Task<Arbeitsplan?>>(() => dienst.PlanAsync(p.Kalkulation, p.Kalkulationsversion, p.Artikel, p.Index, ct));
            var gewaehlt = auswahl?.Contains(p.Position) == true;
            var deckung = new Deckungsrechnung(p.Teilmengen.Select(Bedarf), zur.Select(Deckung));
            var fehlend = deckung.Fehlend.ToDictionary(f => f.Nummer);
            var hindernis = gewaehlt ? Hindernis(p, zur, fehlend.Count > 0, ohne.GetValueOrDefault(p.Position)) ?? (p.Masse is null && await plan.Value is null ? OhnePlan : null) : null;
            var anlegen = !p.Storniert && !p.Erledigt && !ohne.ContainsKey(p.Position) && anlass switch
            {
                Anlass.Keiner => false,
                Anlass.Auswahl => gewaehlt && hindernis is null,
                _ => p.Inhalt is Positionsinhalt.Fertigteil or Positionsinhalt.Zuschnitt,
            };
            List<string> angelegt = [];
            List<Anrechnung> angerechnet = [];
            foreach (var t in p.Teilmengen)
            {
                var bisher = zur.Where(a => a.Selbsttaetig && a.Einteilung == t.Nummer).ToList();
                if ((bisher.Find(a => Fertigungsregeln.Offen(a.Status)) ?? (nachgeholt ? null : bisher.Find(a => a.Status == Fertigungsstatus.Abgebrochen && !a.Stand.Entbehrlich))) is { } a)
                {
                    Angleichen(a, p, t, deckung);
                }
                else if (anlegen && fehlend.TryGetValue(t.Nummer, out var f))
                {
                    var (geliefert, menge) = ((int)Math.Clamp(f.Gedeckt, 0m, Fertigungsregeln.MengeMax), Stueck(f.Rest));
                    var neu = await dienst.NeuAsync(Fertigungsart.Kunde, ct);
                    await dienst.AusAuftragAsync(neu, auftrag, p, ct);
                    (neu.Einteilung, neu.Endtermin, neu.Selbsttaetig) = (t.Nummer, t.Termin, true);
                    await dienst.UebernehmenAsync(neu, await plan.Value, menge, ct);
                    neu.Stand = new(menge, t.Termin, p.Artikel, p.Index, geliefert, Angerechnet: f.Angerechnet.Count > 0 ? f.Angerechnet : null);
                    angerechnet.AddRange(f.Angerechnet);
                    db.Fertigungsauftraege.Add(neu);
                    zur.Add(neu);
                    angelegt.Add(neu.Nummer);
                }
            }
            if (gewaehlt)
            {
                ergebnis.Add(new(nummer, p.Position, angelegt, angelegt.Count > 0 ? null : hindernis ?? "Es ist nichts mehr zu fertigen.", angerechnet));
            }
            foreach (var a in zur.Where(a => Fertigungsregeln.Offen(a.Status)))
            {
                if (p.Storniert || (a.Selbsttaetig && !p.Teilmengen.Any(t => t.Nummer == a.Einteilung)))
                {
                    Storniert(a);
                }
                Halten(a, nummer, p.Halt && !p.Storniert ? p.Haltgrund ?? "Der Kundenauftrag ruht." : null);
            }
        }
        return ergebnis;
    }

    private const string OhnePlan = "Es gibt keinen Arbeitsplan. Erst die Kalkulation freigeben oder den Auftrag in CO01 einzeln anlegen.";

    /// <summary>Warum zu einer gewählten Position nichts entsteht; null, wenn nichts dagegen spricht.</summary>
    private static string? Hindernis(AuftragspositionInfo p, List<FertigungsauftragEintrag> zur, bool fehlt, OhneAuftragEintrag? ohne) =>
        p.Storniert ? "Die Position ist storniert."
        : !fehlt && zur.Find(a => a.Status != Fertigungsstatus.Abgebrochen) is { } da ? $"Es gibt schon den Fertigungsauftrag {da.Nummer}."
        : p.Erledigt ? "Die Position ist schon geliefert."
        : ohne is not null ? $"Ausgeblendet: kein Fertigungsauftrag nötig ({ohne.Von})."
        : p.Inhalt == Positionsinhalt.Handelsware ? "Handelsware wird nicht gefertigt."
        : null;

    private static int Stueck(decimal menge) => (int)Math.Clamp(Math.Ceiling(menge), 1m, Fertigungsregeln.MengeMax);

    /// <summary>Warum ein Rest nicht mehr gebraucht wird.</summary>
    public static string Entbehrlich(Kundenstand stand) =>
        stand.Angerechnet is { Count: > 0 } angerechnet ? $"Die Menge ist schon gedeckt durch {string.Join(", ", angerechnet.Select(x => x.Nummer))}." : "Die Menge ist schon geliefert.";

    private void Angleichen(FertigungsauftragEintrag a, AuftragspositionInfo p, Auftragsteilmenge t, Deckungsrechnung deckung)
    {
        if (!Fertigungsregeln.Offen(a.Status) || p.Storniert)
        {
            return;
        }
        var geaendert = false;
        var gesichert = a.Stand;
        var neu = deckung.Ausgleichen(t.Nummer, a.Nummer);
        var alt = gesichert with { Menge = neu.Bisher, Geliefert = neu.Geliefert };
        var stand = neu.Angerechnet.SequenceEqual(alt.Angerechnet ?? []) ? alt : alt with { Angerechnet = neu.Angerechnet.Count > 0 ? neu.Angerechnet : null };
        if (neu.Menge <= 0m && a.Status == Fertigungsstatus.Angelegt && a.Menge == alt.Menge)
        {
            dienst.Abbrechen(a, Entbehrlich(stand));
            a.Stand = stand with { Entbehrlich = true };
            Fortschreiben(a);
            return;
        }
        var menge = neu.Menge <= 0m ? 0 : Stueck(neu.Menge);
        if (alt.Termin != t.Termin)
        {
            geaendert = a.Endtermin != t.Termin;
            (a.Endtermin, stand) = (t.Termin, stand with { Termin = t.Termin });
        }
        // Ohne eigene Menge der Arbeitsvorbereitung folgt er bis zur Freigabe still; sonst entscheidet sie.
        if (a.Status == Fertigungsstatus.Angelegt && a.Menge == alt.Menge && alt.Menge != menge)
        {
            a.Mengen(menge, a.Einstellteile, a.AusschussProzent);
            geaendert = true;
        }
        if (a.Menge == menge)
        {
            stand = stand with { Menge = menge };
        }
        if (a.Artikel == p.Artikel && a.ArtikelIndex == p.Index)
        {
            stand = stand with { Artikel = p.Artikel, Index = p.Index };
        }
        if (stand != gesichert)
        {
            a.Stand = stand;
        }
        var teil = stand.Artikel != p.Artikel || stand.Index != p.Index;
        var wunsch = new Kundenwunsch(stand.Menge == menge ? null : menge, teil ? p.Artikel : null, teil ? p.Index : null, teil ? p.Kalkulation : null, teil ? p.Kalkulationsversion : null);
        if (wunsch != (a.Offen ?? new()))
        {
            (a.Wunsch, geaendert) = (wunsch.Leer ? null : Fertigungsjson.Schreibe(wunsch), true);
        }
        if (geaendert)
        {
            Fortschreiben(a);
            dienst.GeaendertMelden(a);
        }
    }

    /// <summary>Vor der Freigabe ist nichts geschehen, also abbrechen; danach entscheidet die Arbeitsvorbereitung über Teile und Material.</summary>
    private void Storniert(FertigungsauftragEintrag a)
    {
        if (a.Status == Fertigungsstatus.Angelegt)
        {
            dienst.Abbrechen(a, "Der Kunde hat storniert.");
            Fortschreiben(a);
        }
        else if (a.Offen?.Storno != true && !a.Stand.Storno)
        {
            a.Wunsch = Fertigungsjson.Schreibe(new Kundenwunsch(Storno: true));
            Fortschreiben(a);
        }
    }

    private void Halten(FertigungsauftragEintrag a, string auftrag, string? grund)
    {
        if (!Fertigungsregeln.Offen(a.Status))
        {
            return;
        }
        if (Haltdienst.Aendern(db, a, new("auftrag", "Auftrag", auftrag), grund, dienst.Jetzt))
        {
            Fortschreiben(a);
            dienst.GeaendertMelden(a);
        }
    }

    private void Fortschreiben(FertigungsauftragEintrag a)
    {
        if (db.Entry(a).State != EntityState.Added)
        {
            Antworten.NaechsteVersion(db, a, db.Entry(a).Property(x => x.Version).OriginalValue);
            a.GeaendertAm = dienst.Jetzt;
        }
    }
}

internal sealed class AuftragFreigegebenBehandler(FertigungDbContext db, Auftragsabgleich abgleich) : Ereignisbehandler<AuftragFreigegeben, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(AuftragFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct) => abgleich.AbgleichenAsync(ereignis.Nummer, ct);
}

internal sealed class AuftragGeaendertBehandler(FertigungDbContext db, Auftragsabgleich abgleich) : Ereignisbehandler<AuftragGeaendert, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(AuftragGeaendert ereignis, Ereigniskontext kontext, CancellationToken ct) => abgleich.AbgleichenAsync(ereignis.Nummer, ct);
}

internal sealed class AuftragStorniertBehandler(FertigungDbContext db, Auftragsabgleich abgleich) : Ereignisbehandler<AuftragStorniert, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(AuftragStorniert ereignis, Ereigniskontext kontext, CancellationToken ct) => abgleich.AbgleichenAsync(ereignis.Nummer, ct);
}
