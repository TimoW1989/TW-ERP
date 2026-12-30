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

    /// <summary>So oft wird neu verglichen, wenn jemand dazwischenkam. Jeder Fehlversuch heißt, dass ein anderer fertig geworden ist; mehr als eine Handvoll zugleich gibt es an einem Auftrag nicht.</summary>
    public const int Versuche = 10;

    /// <summary>Fertigungsaufträge des Kundenauftrags beim Vergleich; beim Sichern müssen es dieselben sein. Der Lieferstand gehört dazu, denn er ändert sich ohne neue Version.</summary>
    private HashSet<(string Nummer, int Menge, bool Abgebrochen, string? Stand)>? _gelesen;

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
    /// Nachdem ein Mensch einen Fertigungsauftrag angelegt, geändert oder abgebrochen hat: Der selbsttätige Rest derselben Position gleicht aus, was jener jetzt mehr oder weniger beiträgt. Neu entsteht hier nichts.
    /// </summary>
    /// <param name="neu">Er ist gerade angelegt.</param>
    /// <param name="menge">Seine Menge ist gerade geändert und damit entschieden.</param>
    public async Task NachziehenAsync(string nummer, bool neu, bool menge, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => a.Auftrag).FirstOrDefaultAsync(ct) is not { } auftrag)
        {
            return;
        }
        for (var versuch = 0; versuch < Versuche; versuch++)
        {
            db.ChangeTracker.Clear();
            await AbgleichenAsync(auftrag, Anlass.Keiner, null, ct, neu ? nummer : null, menge ? nummer : null);
            if (await SichernAsync(auftrag, FertigungsauftragEintrag.Objektart, ct) is null)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Vor dem Ändern oder Abbrechen: Was bis hier versandt ist, stammt aus den Aufträgen, wie sie jetzt sind. Eine Lieferung selbst meldet kein Ereignis; ohne diesen Schritt zählte sie nach einem Abbruch zum falschen.
    /// </summary>
    public async Task FesthaltenAsync(string fertigungsauftrag, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == fertigungsauftrag).Select(a => a.Auftrag).FirstOrDefaultAsync(ct) is { } nummer)
        {
            // Gelesen wird vor der Transaktion; kam etwas dazwischen, noch einmal.
            for (var versuch = 0; versuch < Versuche; versuch++)
            {
                db.ChangeTracker.Clear();
                var vorhanden = await db.Voll.Where(a => a.Auftrag == nummer).ToListAsync(ct);
                _gelesen = [.. vorhanden.Select(a => (a.Nummer, a.Menge, a.Status == Fertigungsstatus.Abgebrochen, a.Kundenstand))];
                if (dienste.GetService<IAuftragAuskunft>() is not { } auskunft || await auskunft.LesenAsync(nummer, ct) is not { } auftrag)
                {
                    break;
                }
                foreach (var p in auftrag.Positionen.Where(p => !p.Storniert))
                {
                    var zur = vorhanden.Where(a => a.Auftragsposition == p.Position).ToList();
                    var deckung = new Deckungsrechnung(p.Teilmengen.Select(Bedarf), zur.Select(Deckung));
                    foreach (var a in zur.Where(a => deckung.Schritte.ContainsKey(a.Nummer) && (a.Stand.Versandt is not null || p.Teilmengen.Any(t => t.Geliefert > 0m))))
                    {
                        Merken(a, a.Stand with { Geliefert = 0, Ausgeliefert = deckung.Schritte[a.Nummer].Ausgeliefert, Versandt = deckung.Versandt });
                    }
                }
                if (!db.ChangeTracker.HasChanges() || await SichernAsync(nummer, FertigungsauftragEintrag.Objektart, ct) is null)
                {
                    break;
                }
            }
        }
        db.ChangeTracker.Clear();
        _gelesen = null;
    }

    /// <summary>
    /// Vor der Freigabe: Die Karte in der Werkstatt nennt, was der Kunde jetzt noch braucht. Kam etwas aus dem Lager, wird ein selbsttätiger hier kleiner, und am von Hand angelegten fragt es. Zugleich ist damit festgehalten, was schon versandt ist.
    /// </summary>
    public async Task VorFreigabeAsync(IReadOnlyCollection<string> nummern, CancellationToken ct)
    {
        var auftraege = await db.Fertigungsauftraege.AsNoTracking().Where(a => nummern.Contains(a.Nummer) && a.Auftrag != null).Select(a => a.Auftrag!).Distinct().ToListAsync(ct);
        foreach (var nummer in auftraege.Order(StringComparer.Ordinal))
        {
            for (var versuch = 0; versuch < Versuche; versuch++)
            {
                db.ChangeTracker.Clear();
                await AbgleichenAsync(nummer, Anlass.Keiner, null, ct);
                if (!db.ChangeTracker.HasChanges() || await SichernAsync(nummer, FertigungsauftragEintrag.Objektart, ct) is null)
                {
                    break;
                }
            }
        }
        db.ChangeTracker.Clear();
        _gelesen = null;
    }

    private async Task<HashSet<(string, int, bool, string?)>> VorhandeneAsync(string auftrag, CancellationToken ct) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Auftrag == auftrag).Select(a => new { a.Nummer, a.Menge, Ab = a.Status == Fertigungsstatus.Abgebrochen, a.Kundenstand }).ToListAsync(ct)).Select(a => (a.Nummer, a.Menge, a.Ab, a.Kundenstand))];

    /// <summary>Anlegen und Ausblenden zum selben Kundenauftrag laufen nacheinander, bis zum Ende der Transaktion.</summary>
    public static Task SperrenAsync(FertigungDbContext db, string auftrag, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "ohne-auftrag", auftrag)}, 0))", ct);

    public static Teilbedarf Bedarf(Auftragsteilmenge t) => new(t.Nummer, t.Menge, t.Geliefert, t.Erledigt);

    /// <summary>Fertigungsaufträge der Kundenaufträge je Position, auch abgebrochene: Was aus ihnen versandt ist, bleibt versandt.</summary>
    public static async Task<ILookup<(string Auftrag, int Position), Deckung>> DeckungenAsync(FertigungDbContext db, IReadOnlyCollection<string> auftraege, CancellationToken ct) =>
        (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Auftrag != null && a.Auftragsposition != null && auftraege.Contains(a.Auftrag)).OrderBy(a => a.Nummer)
            .Select(a => new
            {
                a.Auftrag,
                a.Auftragsposition,
                a.Nummer,
                a.Selbsttaetig,
                a.Einteilung,
                a.Status,
                a.Menge,
                a.Kundenstand,
                a.Wunsch,
                Gut = a.Status == Fertigungsstatus.Abgeschlossen ? a.Arbeitsgaenge.Where(g => g.Status != Gangstatus.Entfallen).OrderByDescending(g => g.Folge).ThenByDescending(g => g.Nummer).Select(g => (int?)g.Gut).FirstOrDefault() : null,
            }).ToListAsync(ct))
        .ToLookup(a => (a.Auftrag!, a.Auftragsposition!.Value), a => Deckung(a.Nummer, a.Selbsttaetig, a.Einteilung, a.Status, a.Menge, Fertigungsjson.Lies<Kundenstand>(a.Kundenstand), Fertigungsjson.Lies<Kundenwunsch>(a.Wunsch), a.Gut));

    private static Deckung Deckung(string nummer, bool selbsttaetig, int? einteilung, Fertigungsstatus status, int menge, Kundenstand? stand, Kundenwunsch? wunsch, int? gut) =>
        new(nummer, selbsttaetig, einteilung, status, menge, stand?.Menge ?? menge, stand?.Geliefert ?? 0, stand?.Ausgeliefert ?? 0m, stand?.Versandt, wunsch?.Menge, gut);

    public static Deckung Deckung(FertigungsauftragEintrag a) => Deckung(a.Nummer, a.Selbsttaetig, a.Einteilung, a.Status, a.Menge, a.Stand, a.Offen, a.Status == Fertigungsstatus.Abgeschlossen ? a.Letzter?.Gut : null);

    /// <summary>Gleicht ab, ohne zu sichern; null, wenn es keinen bestätigten Auftrag mit der Nummer gibt, sonst das Ergebnis je gewählter Position.</summary>
    private async Task<List<Anlegeergebnis>?> AbgleichenAsync(string nummer, Anlass anlass, IReadOnlySet<int>? auswahl, CancellationToken ct, string? neuer = null, string? geaenderter = null)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await SperrenAsync(db, nummer, ct);
        }
        // Zuerst die Fertigungsaufträge, dann den Kundenauftrag: Andersherum überschriebe eine ältere Kundenmenge, was ein Ereignis dazwischen schon nachgezogen hat.
        var vorhanden = await db.Voll.Where(a => a.Auftrag == nummer).ToListAsync(ct);
        _gelesen = [.. vorhanden.Select(a => (a.Nummer, a.Menge, a.Status == Fertigungsstatus.Abgebrochen, a.Kundenstand))];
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
            var deckung = new Deckungsrechnung(p.Teilmengen.Select(Bedarf), zur.Select(Deckung), neuer, geaenderter);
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
            foreach (var a in p.Storniert ? [] : zur.ToList())
            {
                Angleichen(a, p, a.Selbsttaetig ? p.Teilmengen.FirstOrDefault(t => t.Nummer == a.Einteilung) : null, deckung);
            }
            foreach (var t in p.Teilmengen)
            {
                var bisher = zur.Where(a => a.Selbsttaetig && a.Einteilung == t.Nummer).ToList();
                if (anlegen && fehlend.TryGetValue(t.Nummer, out var f) && (nachgeholt || !bisher.Exists(a => a.Status == Fertigungsstatus.Abgebrochen && !a.Stand.Entbehrlich)))
                {
                    var menge = Stueck(f.Rest);
                    var neu = await dienst.NeuAsync(Fertigungsart.Kunde, ct);
                    await dienst.AusAuftragAsync(neu, auftrag, p, ct);
                    (neu.Einteilung, neu.Endtermin, neu.Selbsttaetig) = (t.Nummer, t.Termin, true);
                    await dienst.UebernehmenAsync(neu, await plan.Value, menge, ct);
                    neu.Stand = new(menge, t.Termin, p.Artikel, p.Index, Angerechnet: f.Angerechnet.Count > 0 ? f.Angerechnet : null, Versandt: deckung.Versandt);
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

    /// <param name="t">Teillieferung eines selbsttätigen; null an einem von Hand angelegten, der weder Termin noch Teil des Kunden folgt.</param>
    private void Angleichen(FertigungsauftragEintrag a, AuftragspositionInfo p, Auftragsteilmenge? t, Deckungsrechnung deckung)
    {
        if (!deckung.Schritte.TryGetValue(a.Nummer, out var schritt))
        {
            return;
        }
        var geaendert = false;
        var stand = a.Stand with { Menge = schritt.Soll, Geliefert = 0, Ausgeliefert = schritt.Ausgeliefert, Versandt = deckung.Versandt, Angerechnet = schritt.Angerechnet.Count > 0 ? schritt.Angerechnet : null };
        if (!Fertigungsregeln.Offen(a.Status))
        {
            Merken(a, stand);
            return;
        }
        if (schritt.Menge == 0)
        {
            dienst.Abbrechen(a, Entbehrlich(stand));
            Merken(a, stand with { Entbehrlich = true });
            Fortschreiben(a);
            return;
        }
        if (t is not null && stand.Termin != t.Termin)
        {
            geaendert = a.Endtermin != t.Termin;
            (a.Endtermin, stand) = (t.Termin, stand with { Termin = t.Termin });
        }
        if (schritt.Menge is { } menge)
        {
            a.Mengen(menge, a.Einstellteile, a.AusschussProzent);
            geaendert = true;
        }
        if (t is null || (a.Artikel == p.Artikel && a.ArtikelIndex == p.Index))
        {
            stand = stand with { Artikel = p.Artikel, Index = p.Index };
        }
        Merken(a, stand);
        var teil = stand.Artikel != p.Artikel || stand.Index != p.Index;
        var wunsch = new Kundenwunsch(schritt.Frage, teil ? p.Artikel : null, teil ? p.Index : null, teil ? p.Kalkulation : null, teil ? p.Kalkulationsversion : null, Bestellt: schritt.Frage is null ? null : deckung.Bestellt);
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

    private static void Merken(FertigungsauftragEintrag a, Kundenstand stand)
    {
        if (Fertigungsjson.Schreibe(stand) != Fertigungsjson.Schreibe(a.Stand))
        {
            a.Stand = stand;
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
