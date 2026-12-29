using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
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

    /// <summary>Wie die Ereignisse: legt nur an, wenn die Automatik eingeschaltet ist.</summary>
    public async Task AbgleichenAsync(string nummer, CancellationToken ct) => await AbgleichenAsync(nummer, await dienste.GetRequiredService<IAutomatiken>().IstAktivAsync(Definition.Kennung, ct), ct);

    /// <summary>Gleicht ab, ohne zu sichern; false, wenn es keinen bestätigten Auftrag mit der Nummer gibt.</summary>
    public async Task<bool> AbgleichenAsync(string nummer, bool anlegen, CancellationToken ct)
    {
        if (dienste.GetService<IAuftragAuskunft>() is not { } auskunft || await auskunft.LesenAsync(nummer, ct) is not { } auftrag)
        {
            return false;
        }
        var vorhanden = await db.Voll.Where(a => a.Auftrag == nummer).ToListAsync(ct);
        foreach (var p in auftrag.Positionen)
        {
            var zur = vorhanden.Where(a => a.Auftragsposition == p.Position).ToList();
            foreach (var t in p.Teilmengen)
            {
                if (zur.Find(a => a.Selbsttaetig && a.Einteilung == t.Nummer) is { } a)
                {
                    Angleichen(a, p, t);
                }
                else if (anlegen && !p.Storniert && !p.Erledigt && t.Geliefert < t.Menge && p.Inhalt is Positionsinhalt.Fertigteil or Positionsinhalt.Zuschnitt)
                {
                    var neu = await dienst.NeuAsync(Fertigungsart.Kunde, ct);
                    await dienst.AusAuftragAsync(neu, auftrag, p, ct);
                    (neu.Einteilung, neu.Endtermin, neu.Selbsttaetig) = (t.Nummer, t.Termin, true);
                    await dienst.UebernehmenAsync(neu, await dienst.PlanAsync(p.Kalkulation, p.Kalkulationsversion, p.Artikel, p.Index, ct), Stueck(t.Menge), ct);
                    db.Fertigungsauftraege.Add(neu);
                    zur.Add(neu);
                }
            }
            foreach (var a in zur.Where(a => Fertigungsregeln.Offen(a.Status)))
            {
                if (a.Selbsttaetig && (p.Storniert || !p.Teilmengen.Any(t => t.Nummer == a.Einteilung)))
                {
                    Storniert(a);
                }
                Halten(a, nummer, p.Halt && !p.Storniert ? p.Haltgrund ?? "Der Kundenauftrag ruht." : null);
            }
        }
        return true;
    }

    private static int Stueck(decimal menge) => (int)Math.Clamp(Math.Ceiling(menge), 1m, Fertigungsregeln.MengeMax);

    private void Angleichen(FertigungsauftragEintrag a, AuftragspositionInfo p, Auftragsteilmenge t)
    {
        if (!Fertigungsregeln.Offen(a.Status) || p.Storniert)
        {
            return;
        }
        var geaendert = false;
        if (a.Endtermin != t.Termin)
        {
            (a.Endtermin, geaendert) = (t.Termin, true);
        }
        var menge = Stueck(t.Menge);
        if (a.Status == Fertigungsstatus.Angelegt && a.Menge != menge)
        {
            a.Mengen(menge, a.Einstellteile, a.AusschussProzent);
            geaendert = true;
        }
        var teil = a.Artikel != p.Artikel || a.ArtikelIndex != p.Index;
        var wunsch = new Kundenwunsch(a.Menge == menge ? null : menge, teil ? p.Artikel : null, teil ? p.Index : null, teil ? p.Kalkulation : null, teil ? p.Kalkulationsversion : null);
        if (wunsch != a.Ablehnung && wunsch != (a.Offen ?? new()))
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
        else if (a.Offen?.Storno != true && !a.Ablehnung.Storno)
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
