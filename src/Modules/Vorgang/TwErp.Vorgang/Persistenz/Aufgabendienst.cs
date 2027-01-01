using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Zahlen eines Abgleichs oder Durchlaufs.</summary>
public sealed record Waechterergebnis(int Angelegt = 0, int Geoeffnet = 0, int Erledigt = 0, int Eskaliert = 0, int Fehler = 0)
{
    public static Waechterergebnis operator +(Waechterergebnis a, Waechterergebnis b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return new(a.Angelegt + b.Angelegt, a.Geoeffnet + b.Geoeffnet, a.Erledigt + b.Erledigt, a.Eskaliert + b.Eskaliert, a.Fehler + b.Fehler);
    }
}

/// <summary>Führt Aufgaben im aktiven Mandanten; jede Änderung schreibt ihren Verlaufseintrag in derselben Transaktion.</summary>
internal sealed class Aufgabendienst(VorgangDbContext db, Vorgangsvorgaben vorgaben, IBenutzerverzeichnis verzeichnis, IAktuellerBenutzer benutzer, TimeProvider zeit) : IAufgaben
{
    /// <summary>Je Schreibvorgang so viele Aufgaben: auch ein großer Nachholbedarf bleibt in kleinen Transaktionen.</summary>
    private const int Block = 500;

    // ---------- Vertrag ----------

    public async Task<Guid> AnlegenAsync(Aufgabenauftrag auftrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        Pruefe(auftrag.Schluessel, auftrag.Anlass, auftrag.Text);
        for (var versuch = 1; ; versuch++)
        {
            var a = await db.Aufgaben.FirstOrDefaultAsync(x => x.Typ == auftrag.Typ && x.Objektschluessel == auftrag.Schluessel && x.Anlass == auftrag.Anlass, ct);
            if (a is not null && (Aufgabenregeln.IstOffen(a.Status) || !a.VomSystemAbgeschlossen))
            {
                return a.Id;
            }
            var typ = await vorgaben.TypAsync(auftrag.Typ, ct);
            var stunden = auftrag.FristStunden ?? typ.FristStunden;
            if (a is null)
            {
                a = await NeuAsync(typ, auftrag.Schluessel, auftrag.Anlass, auftrag.Text, null, stunden, auftrag.FristTag, ct);
                a.Rolle = auftrag.Rolle ?? a.Rolle;
                if (auftrag.Person is { } person)
                {
                    var p = (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(x => x.Id == person)
                        ?? throw new ArgumentException("Die zuständige Person gibt es im Mandanten nicht oder sie ist nicht aktiv.", nameof(auftrag));
                    (a.ZustaendigId, a.Zustaendig) = (p.Id, p.Name);
                }
            }
            else
            {
                await WiederOeffnenAsync(a, typ, auftrag.Text, stunden, auftrag.FristTag, ct);
            }
            if (await SichernAsync(letzter: versuch == 5, ct))
            {
                return a.Id;
            }
        }
    }

    public async Task<int> ErledigenAsync(string typ, string schluessel, string? anlass, string grund, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(grund);
        for (var versuch = 1; ; versuch++)
        {
            var offene = await Offene().Where(a => a.Typ == typ && a.Objektschluessel == schluessel && (anlass == null || a.Anlass == anlass)).ToListAsync(ct);
            foreach (var a in offene)
            {
                Abschliessen(a, Aufgabenstatus.Erledigt, grund, vomSystem: true);
            }
            if (await SichernAsync(letzter: versuch == 5, ct))
            {
                return offene.Count;
            }
        }
    }

    public async Task<int> KommentierenAsync(string typ, string schluessel, string text, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        for (var versuch = 1; ; versuch++)
        {
            var offene = await Offene().Where(a => a.Typ == typ && a.Objektschluessel == schluessel).ToListAsync(ct);
            foreach (var a in offene)
            {
                Kommentieren(a, text.Trim()[..Math.Min(text.Trim().Length, Aufgabenregeln.KommentarMaxLaenge)]);
            }
            if (await SichernAsync(letzter: versuch == 5, ct))
            {
                return offene.Count;
            }
        }
    }

    public async Task<IReadOnlyList<Aufgabeninfo>> OffeneAsync(string typ, IReadOnlyCollection<string> schluessel, CancellationToken ct = default) =>
        [.. (await Offene().AsNoTracking().Where(a => a.Typ == typ && schluessel.Contains(a.Objektschluessel)).OrderBy(a => a.Frist).ThenBy(a => a.Objektschluessel).ThenBy(a => a.Id).ToListAsync(ct))
            .Select(a => new Aufgabeninfo(a.Id, a.Typ, a.Objektschluessel, a.Anlass, a.Text, a.Status, a.Rolle, a.Zustaendig, a.Frist))];

    // ---------- Wächter ----------

    /// <summary>
    /// Bestand der Automatik an das Soll angleichen; <paramref name="schluessel"/> null = alle Objekte. Ausgeschaltet
    /// (<paramref name="aktiv"/> false) zieht sie ihre offenen Aufgaben zurück.
    /// </summary>
    public async Task<Waechterergebnis> AbgleichenAsync(IAufgabenquelle quelle, IReadOnlyCollection<string>? schluessel, bool aktiv, CancellationToken ct)
    {
        var soll = aktiv ? await quelle.SollAsync(schluessel, ct) : [];
        var gewollt = soll.Select(s => s.Schluessel).Distinct().ToList();
        var bestand = db.Aufgaben.AsNoTracking().Where(a => a.Automatik == quelle.Automatik && a.Typ == quelle.Typ);
        if (schluessel is not null)
        {
            bestand = bestand.Where(a => schluessel.Contains(a.Objektschluessel));
        }
        var ist = await bestand
            .Where(a => a.Status == Aufgabenstatus.Offen || a.Status == Aufgabenstatus.InArbeit || a.Status == Aufgabenstatus.Zurueckgestellt || gewollt.Contains(a.Objektschluessel))
            .Select(a => new Aufgabenist(a.Id, a.Objektschluessel, a.Anlass, a.Text, a.Status, a.VomSystemAbgeschlossen, a.Titel, a.Bedarf)).ToListAsync(ct);
        var plan = Abgleich.Planen(soll, ist);
        if (plan.Leer)
        {
            return new();
        }
        var typ = await vorgaben.TypAsync(quelle.Typ, ct);
        var personen = plan.Anlegen.Any(s => s.Person is not null) ? (await verzeichnis.PersonenAsync(ct)).ToDictionary(p => p.Id) : [];
        foreach (var block in plan.Anlegen.Chunk(Block))
        {
            foreach (var s in block)
            {
                Pruefe(s.Schluessel, s.Anlass, s.Text);
                var a = await NeuAsync(typ, s.Schluessel, s.Anlass, s.Text, quelle.Automatik, typ.FristStunden, s.FristTag, ct);
                (a.Titel, a.Bedarf) = (s.Titel, s.Bedarf);
                if (s.Person is { } person && personen.TryGetValue(person, out var p))
                {
                    (a.ZustaendigId, a.Zustaendig) = (p.Id, p.Name);
                }
            }
            await BlockSichernAsync(ct);
        }
        await JeBlockAsync(plan.Oeffnen.ToDictionary(o => o.Id, o => o.Soll), (a, s) =>
        {
            (a.Titel, a.Bedarf) = (s.Titel, s.Bedarf);
            return WiederOeffnenAsync(a, typ, s.Text, typ.FristStunden, s.FristTag, ct);
        }, ct);
        await JeBlockAsync(plan.Texte.ToDictionary(t => t.Id, t => t.Soll), (a, s) =>
        {
            (a.Text, a.Titel, a.Bedarf) = (s.Text, s.Titel, s.Bedarf);
            Geaendert(a);
            return Task.CompletedTask;
        }, ct);
        var grund = !aktiv ? "Die Automatik wurde ausgeschaltet." : typ.Typ.ErledigtSichSobald is { } sobald ? $"Der Anlass besteht nicht mehr: {sobald}." : "Der Anlass besteht nicht mehr.";
        await JeBlockAsync(plan.Abschliessen.ToDictionary(id => id, _ => grund), (a, g) =>
        {
            Abschliessen(a, aktiv ? Aufgabenstatus.Erledigt : Aufgabenstatus.Zurueckgezogen, g, vomSystem: true);
            return Task.CompletedTask;
        }, ct);
        return new(plan.Anlegen.Count, plan.Oeffnen.Count, plan.Abschliessen.Count);
    }

    /// <summary>
    /// Überschrittene Fristen an die nächste Rolle geben. Je Lauf steigt jede Aufgabe höchstens eine Stufe, und die nächste Stufe zählt ab
    /// jetzt: nach einem Stillstand laufen nicht alle versäumten Stufen auf einmal ab.
    /// </summary>
    public async Task<int> EskalierenAsync(CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        var anzahl = 0;
        Dictionary<string, Rolleninfo>? rollen = null;
        while (true)
        {
            var faellig = await Offene().Where(a => a.EskaliertAb <= jetzt).OrderBy(a => a.EskaliertAb).ThenBy(a => a.Id).Take(Block).ToListAsync(ct);
            foreach (var a in faellig)
            {
                a.EskaliertAb = null;
                if (!vorgaben.Kennt(a.Typ) || await vorgaben.TypAsync(a.Typ, ct) is not { EskalationStunden: > 0 } typ)
                {
                    continue;
                }
                rollen ??= (await verzeichnis.RollenAsync(ct)).ToDictionary(r => r.Name);
                // Wer das Objekt nicht sehen darf, kann nichts tun: diese Stufe überspringen, statt sie ungesehen verstreichen zu lassen.
                var naechste = await vorgaben.NaechsteRolleAsync(a.Rolle, a.EskalationsRolle, ct);
                while (naechste is not null && !(rollen.TryGetValue(naechste, out var r) && AufgabenEndpunkte.Geeignet(r, typ.Typ)))
                {
                    naechste = await vorgaben.NaechsteRolleAsync(a.Rolle, naechste, ct);
                }
                if (naechste is null)
                {
                    continue;
                }
                a.EskalationsRolle = naechste;
                a.Eskalationsstufe++;
                a.EskaliertAb = await (await vorgaben.ArbeitszeitAsync(ct)).NachAsync(jetzt, typ.EskalationStunden);
                Geaendert(a);
                Verlauf(a, Verlaufsart.Eskaliert, $"Die Frist ist überschritten; die Aufgabe liegt jetzt auch bei „{naechste}“.");
                if (a.RueckfrageId is { } rueckfrage)
                {
                    db.Rueckfragebeitraege.Add(new() { Id = Guid.CreateVersion7(), RueckfrageId = rueckfrage, Zeit = jetzt, Art = Beitragsart.Eskaliert, Wer = "System", Text = $"Die Frist ist überschritten; die Rückfrage liegt jetzt auch bei „{naechste}“." });
                }
                anzahl++;
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            if (faellig.Count < Block)
            {
                return anzahl;
            }
        }
    }

    // ---------- Aktionen am Bildschirm ----------

    public async Task AnnehmenAsync(AufgabeEintrag a)
    {
        var name = (await verzeichnis.PersonenAsync()).FirstOrDefault(p => p.Id == benutzer.Id)?.Name ?? benutzer.Name;
        (a.ZustaendigId, a.Zustaendig, a.Status, a.WiedervorlageAm) = (benutzer.Id, name, Aufgabenstatus.InArbeit, null);
        Geaendert(a);
        Verlauf(a, Verlaufsart.Angenommen, null);
    }

    public void Weitergeben(AufgabeEintrag a, string? rolle, Personeninfo? person, string? kommentar)
    {
        a.Rolle = rolle ?? a.Rolle;
        a.Persoenlich = a.Persoenlich && person is not null;
        (a.ZustaendigId, a.Zustaendig, a.Status, a.WiedervorlageAm) = (person?.Id, person?.Name, Aufgabenstatus.Offen, null);
        Geaendert(a);
        Verlauf(a, Verlaufsart.Weitergegeben, $"An {person?.Name ?? $"„{a.Rolle}“"}{(kommentar is null ? "." : $": {kommentar}")}");
    }

    /// <summary>Bis zum Morgen des Tages ausblenden; eine Eskalation wartet mindestens bis nach der Wiedervorlage.</summary>
    public async Task ZurueckstellenAsync(AufgabeEintrag a, DateOnly bis, string grund, CancellationToken ct)
    {
        var arbeitszeit = await vorgaben.ArbeitszeitAsync(ct);
        var wieder = await arbeitszeit.BeginnAsync(bis);
        (a.Status, a.WiedervorlageAm) = (Aufgabenstatus.Zurueckgestellt, wieder);
        if (a.EskaliertAb is { } ab)
        {
            var typ = await vorgaben.TypAsync(a.Typ, ct);
            var fruehestens = await arbeitszeit.NachAsync(wieder, typ.EskalationStunden);
            a.EskaliertAb = ab > fruehestens ? ab : fruehestens;
        }
        Geaendert(a);
        Verlauf(a, Verlaufsart.Zurueckgestellt, $"Bis {bis:dd.MM.yyyy}: {grund}");
    }

    public void Kommentieren(AufgabeEintrag a, string text)
    {
        Geaendert(a);
        Verlauf(a, Verlaufsart.Kommentar, text);
    }

    public void VonHandErledigen(AufgabeEintrag a, string? grund) => Abschliessen(a, Aufgabenstatus.Erledigt, grund, vomSystem: false);

    public async Task VonHandOeffnenAsync(AufgabeEintrag a, string? kommentar, CancellationToken ct)
    {
        var typ = await vorgaben.TypAsync(a.Typ, ct);
        Offen(a);
        a.EskaliertAb = await EskalationAbAsync(typ, a.Frist, ct);
        Verlauf(a, Verlaufsart.Geoeffnet, kommentar);
    }

    /// <summary>Neue zuständige Rolle für einen Typ: offene Aufgaben der bisherigen ziehen mit, sonst blieben sie liegen. Gesichert vom Aufrufer.</summary>
    public async Task RolleUmziehenAsync(string typ, string von, string nach, CancellationToken ct)
    {
        // Wartet die Rückfrage gerade auf den Fragenden, ist die Aufgabe beim Empfänger zu und geht danach wieder auf.
        var wartende = db.Rueckfragen.Where(r => r.Status == Rueckfragestatus.Nachgefragt).Select(r => (Guid?)r.Id);
        foreach (var a in await db.Aufgaben.Where(a => a.Typ == typ && a.Rolle == von && !a.Persoenlich
            && (a.Status == Aufgabenstatus.Offen || a.Status == Aufgabenstatus.InArbeit || a.Status == Aufgabenstatus.Zurueckgestellt || wartende.Contains(a.RueckfrageId))).ToListAsync(ct))
        {
            a.Rolle = nach;
            Geaendert(a);
            Verlauf(a, Verlaufsart.Weitergegeben, $"Zuständig ist jetzt „{nach}“ (Einstellung geändert).");
        }
    }

    // ---------- Rückfragen und Aufgaben von Hand ----------

    /// <summary>
    /// Aufgabe stellen oder, wenn es sie zu diesem Anlass schon gab, mit neuem Text wieder öffnen. Gesichert vom Aufrufer, zusammen mit dem, was sie auslöst.
    /// </summary>
    /// <param name="person">Zuständige Person; null = die Rolle.</param>
    /// <param name="eskaliert">Nach der Frist an die nächste Rolle geben.</param>
    public async Task<AufgabeEintrag> StellenAsync(string kennung, string schluessel, string anlass, string titel, string text, string rolle, Personeninfo? person, DateOnly? tag, bool eskaliert, CancellationToken ct)
    {
        Pruefe(schluessel, anlass, text, schluesselPflicht: false);
        var typ = await vorgaben.TypAsync(kennung, ct);
        var a = await db.Aufgaben.FirstOrDefaultAsync(x => x.Typ == kennung && x.Objektschluessel == schluessel && x.Anlass == anlass, ct);
        if (a is null)
        {
            a = await NeuAsync(typ, schluessel, anlass, text, null, typ.FristStunden, tag, ct);
            (a.Rolle, a.ZustaendigId, a.Zustaendig) = (rolle, person?.Id, person?.Name);
        }
        else
        {
            await WiederOeffnenAsync(a, typ, text, typ.FristStunden, tag, ct);
        }
        a.Titel = titel;
        a.EskaliertAb = eskaliert ? a.EskaliertAb : null;
        return a;
    }

    /// <summary>Abschließen, weil sich die Sache anderswo erledigt hat; eine schon abgeschlossene bleibt, wie sie ist. Gesichert vom Aufrufer.</summary>
    public void Beenden(AufgabeEintrag a, string grund, bool zurueckgezogen = false)
    {
        if (Aufgabenregeln.IstOffen(a.Status))
        {
            Abschliessen(a, zurueckgezogen ? Aufgabenstatus.Zurueckgezogen : Aufgabenstatus.Erledigt, grund, vomSystem: true);
        }
    }

    // ---------- Bausteine ----------

    private IQueryable<AufgabeEintrag> Offene() =>
        db.Aufgaben.Where(a => a.Status == Aufgabenstatus.Offen || a.Status == Aufgabenstatus.InArbeit || a.Status == Aufgabenstatus.Zurueckgestellt);

    private async Task<AufgabeEintrag> NeuAsync(Typvorgabe typ, string schluessel, string anlass, string text, string? automatik, int stunden, DateOnly? tag, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        var a = new AufgabeEintrag
        {
            Id = Guid.CreateVersion7(),
            Typ = typ.Typ.Kennung,
            Objektschluessel = schluessel,
            Anlass = anlass,
            Text = text,
            Automatik = automatik,
            AngelegtVon = benutzer.Name,
            Rolle = typ.Rolle,
            Frist = await FristAsync(stunden, tag, ct),
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        a.EskaliertAb = await EskalationAbAsync(typ, a.Frist, ct);
        db.Aufgaben.Add(a);
        Verlauf(a, Verlaufsart.Angelegt, text);
        return a;
    }

    private async Task WiederOeffnenAsync(AufgabeEintrag a, Typvorgabe typ, string text, int stunden, DateOnly? tag, CancellationToken ct)
    {
        Offen(a);
        a.Text = text;
        a.Frist = await FristAsync(stunden, tag, ct);
        a.EskaliertAb = await EskalationAbAsync(typ, a.Frist, ct);
        Verlauf(a, Verlaufsart.Geoeffnet, "Der Anlass besteht wieder.");
    }

    private void Offen(AufgabeEintrag a)
    {
        a.Status = a.ZustaendigId is null ? Aufgabenstatus.Offen : Aufgabenstatus.InArbeit;
        (a.ErledigtAm, a.ErledigtVon, a.VomSystemAbgeschlossen, a.WiedervorlageAm) = (null, null, false, null);
        (a.Eskalationsstufe, a.EskalationsRolle) = (0, null);
        Geaendert(a);
    }

    private void Abschliessen(AufgabeEintrag a, Aufgabenstatus status, string? grund, bool vomSystem)
    {
        (a.Status, a.ErledigtAm, a.ErledigtVon, a.VomSystemAbgeschlossen) = (status, zeit.GetUtcNow(), benutzer.Name, vomSystem);
        (a.EskaliertAb, a.WiedervorlageAm) = (null, null);
        Geaendert(a);
        Verlauf(a, status == Aufgabenstatus.Zurueckgezogen ? Verlaufsart.Zurueckgezogen : Verlaufsart.Erledigt, grund);
    }

    private async Task<DateTimeOffset> FristAsync(int stunden, DateOnly? tag, CancellationToken ct)
    {
        var arbeitszeit = await vorgaben.ArbeitszeitAsync(ct);
        return tag is { } t ? arbeitszeit.Ende(t) : await arbeitszeit.NachAsync(zeit.GetUtcNow(), stunden);
    }

    /// <summary>Eine Frist, die schon beim Anlegen vorbei ist, eskaliert erst nach derselben Wartezeit ab jetzt.</summary>
    private async Task<DateTimeOffset?> EskalationAbAsync(Typvorgabe typ, DateTimeOffset frist, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        return typ.EskalationStunden == 0 ? null : await (await vorgaben.ArbeitszeitAsync(ct)).NachAsync(frist > jetzt ? frist : jetzt, typ.EskalationStunden);
    }

    private void Geaendert(AufgabeEintrag a)
    {
        a.GeaendertAm = zeit.GetUtcNow();
        a.Version++;
    }

    private void Verlauf(AufgabeEintrag a, Verlaufsart art, string? text) => db.Verlauf.Add(new VerlaufEintrag
    {
        Id = Guid.CreateVersion7(),
        AufgabeId = a.Id,
        Zeit = zeit.GetUtcNow(),
        Art = art,
        Wer = benutzer.Name,
        VomSystem = benutzer.Id is null,
        Text = text,
    });

    private static void Pruefe(string schluessel, string anlass, string text, bool schluesselPflicht = true)
    {
        if (schluesselPflicht)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(schluessel);
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(anlass);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (schluessel.Length > Aufgabenregeln.SchluesselMaxLaenge || anlass.Length > Aufgabenregeln.AnlassMaxLaenge || text.Length > Aufgabenregeln.TextMaxLaenge)
        {
            throw new ArgumentException($"Aufgabe zu {schluessel}: Schlüssel, Anlass oder Text ist zu lang.", nameof(text));
        }
    }

    private async Task JeBlockAsync<T>(Dictionary<Guid, T> werte, Func<AufgabeEintrag, T, Task> aendern, CancellationToken ct)
    {
        foreach (var ids in werte.Keys.Chunk(Block))
        {
            foreach (var a in await db.Aufgaben.Where(a => ids.Contains(a.Id)).ToListAsync(ct))
            {
                await aendern(a, werte[a.Id]);
            }
            await BlockSichernAsync(ct);
        }
    }

    private async Task BlockSichernAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>false: jemand war gleichzeitig dran; der Aufrufer beginnt mit dem neuen Stand von vorn. Beim letzten Versuch wirft er.</summary>
    private async Task<bool> SichernAsync(bool letzter, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (!letzter && (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
