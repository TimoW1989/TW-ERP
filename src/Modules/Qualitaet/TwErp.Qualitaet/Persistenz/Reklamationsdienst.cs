using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Reklamationen anlegen, ändern und abschließen.</summary>
internal sealed class Reklamationsdienst(QualitaetDbContext db, Befunddienst befunde, INummernkreise nummern, IServiceProvider dienste)
{
    public const string Was = "Reklamation";

    /// <summary>Beanstandung von außen: Reklamation und Befund in einem Schritt.</summary>
    public async Task<IResult> AnlegenAsync(Meldeeingabe e, Reklamationsrichtung richtung, CancellationToken ct)
    {
        if (await SchonAngelegtAsync(e.Schluessel, ct) is { } schon)
        {
            return Angelegt(schon);
        }
        var kunde = richtung == Reklamationsrichtung.Kunde;
        var (fehler, daten) = await befunde.PruefenAsync(new(e.Schluessel, kunde ? Befundherkunft.Kunde : richtung == Reklamationsrichtung.Lieferant ? Befundherkunft.Wareneingang : Befundherkunft.Intern, e.Fehlerart ?? "")
        {
            Menge = e.Menge,
            Beschreibung = e.Beschreibung,
            Verursacher = richtung == Reklamationsrichtung.Lieferant ? Verursacher.Lieferant : Verursacher.Eigen,
            Fertigungsauftrag = e.Fertigungsauftrag,
            Artikel = e.Artikel,
            Index = e.Index,
            Charge = e.Charge,
        }, ct);
        var partner = await PartnerAsync(richtung, e.Partner, e.Partnername, fehler, ct);
        var auftrag = await AuftragAsync(e.Auftrag, null, fehler, ct);
        var referenz = Referenz(e.Fremdreferenz, fehler);
        var frist = e.Frist ?? befunde.Heute.AddDays((await befunde.EinstellungAsync(ct)).FristTage);
        FristPruefen(frist, fehler);
        if (fehler.Count > 0 || daten is null)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var r = await NeuAsync(e.Schluessel, richtung, partner, frist, ct);
        (r.Auftrag, r.Fremdreferenz) = (auftrag, referenz);
        var b = await befunde.HinzufuegenAsync(daten, ct);
        b.Reklamation = r;
        db.Reklamationen.Add(r);
        return await SichernAsync(r, ct);
    }

    /// <summary>Hängt einen Befund an eine neue oder vorhandene Reklamation.</summary>
    public async Task<IResult> ZuordnenAsync(string nummer, Zuordnung e, CancellationToken ct)
    {
        if (await SchonAngelegtAsync(e.Schluessel, ct) is { } schon)
        {
            return Angelegt(schon);
        }
        var fehler = new Dictionary<string, string>();
        ReklamationEintrag? neu = null;
        Guid? vorhandene = null;
        var ziel = Qualitaetsregeln.Leer(e.Nummer);
        if (ziel is not null)
        {
            vorhandene = await db.Reklamationen.AsNoTracking().Where(r => r.Nummer == ziel && r.Status == Reklamationsstatus.Offen).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
            if (vorhandene is null)
            {
                fehler["nummer"] = $"Eine offene Reklamation {ziel} gibt es nicht.";
            }
            else if (await db.Befunde.AsNoTracking().AnyAsync(b => b.Nummer == nummer && b.ReklamationId == vorhandene, ct))
            {
                // Dieselbe Eingabe noch einmal.
                return Angelegt(ziel);
            }
        }
        else if (e.Richtung is not { } richtung || !Enum.IsDefined(richtung))
        {
            fehler["richtung"] = "Bitte wählen, an wen sie geht.";
        }
        else
        {
            var partner = await PartnerAsync(richtung, e.Partner, e.Partnername, fehler, ct);
            if (e.Schluessel == Guid.Empty)
            {
                fehler["schluessel"] = "Der Schlüssel der Eingabe fehlt.";
            }
            neu = fehler.Count > 0 ? null : await NeuAsync(e.Schluessel, richtung, partner, befunde.Heute.AddDays((await befunde.EinstellungAsync(ct)).FristTage), ct);
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Befunddienst.Was, fehler);
        }
        var problem = await befunde.SchreibenAsync(nummer, e.Version, b =>
        {
            if (b.ReklamationId is not null)
            {
                return Antworten.InVerwendung(Befunddienst.Was, "Er gehört schon zu einer Reklamation.", "ist schon zugeordnet");
            }
            if (b.Status == Befundstatus.Zurueckgenommen)
            {
                return Antworten.InVerwendung(Befunddienst.Was, "Die Meldung dahinter ist zurückgenommen.", "ist erledigt");
            }
            if (neu is not null)
            {
                db.Reklamationen.Add(neu);
            }
            b.ReklamationId = neu?.Id ?? vorhandene;
            return null;
        }, ct, vorhandene is not { } id ? null : async () => await db.ReklamationOffenHaltenAsync(id, ct) ? null : Antworten.InVerwendung(Was, "Zum Ändern zuerst wieder öffnen.", "ist abgeschlossen"));
        // Dieselbe Eingabe kann zweimal zugleich gekommen sein; dann steht die Reklamation schon.
        return problem is null ? Angelegt(neu?.Nummer ?? ziel!) : neu is not null && await SchonAngelegtAsync(e.Schluessel, ct) is { } inzwischen ? Angelegt(inzwischen) : problem;
    }

    private Task<string?> SchonAngelegtAsync(Guid schluessel, CancellationToken ct) => db.Reklamationen.AsNoTracking().Where(r => r.Schluessel == schluessel).Select(r => r.Nummer).FirstOrDefaultAsync(ct);

    private static IResult Angelegt(string nummer) => Results.Created($"/api/qualitaet/reklamationen/{nummer}", new { nummer, hinweis = (string?)null });

    private async Task<ReklamationEintrag> NeuAsync(Guid schluessel, Reklamationsrichtung richtung, Partnerangabe partner, DateOnly frist, CancellationToken ct) => new()
    {
        Id = Guid.CreateVersion7(),
        Nummer = (await nummern.NaechsteAsync(Qualitaetsregeln.Reklamationskreis, ct)).Text,
        Richtung = richtung,
        Partner = partner.Partner,
        Partnername = partner.Text,
        Eingang = befunde.Heute,
        Frist = frist,
        Schluessel = schluessel,
        ErstelltVon = befunde.Benutzer,
        ErstelltAm = befunde.Jetzt,
        Version = 1,
    };

    private async Task<IResult> SichernAsync(ReklamationEintrag r, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Angelegt(r.Nummer);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            db.ChangeTracker.Clear();
            return await SchonAngelegtAsync(r.Schluessel, ct) is { } inzwischen ? Angelegt(inzwischen) : Antworten.Konflikt(Was, null);
        }
    }

    /// <summary>Nach außen geht nur etwas mit Partner; mit installiertem Partnerstamm aus dem Stamm, sonst als Text.</summary>
    private async Task<Partnerangabe> PartnerAsync(Reklamationsrichtung richtung, string? nummer, string? name, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (richtung == Reklamationsrichtung.Intern)
        {
            return new(null, null);
        }
        var bezug = richtung == Reklamationsrichtung.Kunde ? Partnerbezugsart.Kunde : Partnerbezugsart.Lieferant;
        var verzeichnis = dienste.GetService<IPartnerverzeichnis>();
        var (angabe, falsch) = await Partnerangabe.PruefenAsync(verzeichnis, new(Qualitaetsregeln.Leer(name), Qualitaetsregeln.Leer(nummer)), null, bezug, ct);
        if (falsch is not null)
        {
            fehler["partner"] = falsch;
        }
        else if (verzeichnis is not null ? angabe.Partner is null : angabe.Text is null)
        {
            fehler["partner"] = richtung == Reklamationsrichtung.Kunde ? "Bitte den Kunden wählen." : "Bitte den Lieferanten wählen.";
        }
        else if (angabe.Text?.Length > Qualitaetsregeln.TextMaxLaenge)
        {
            fehler["partner"] = $"Höchstens {Qualitaetsregeln.TextMaxLaenge} Zeichen.";
        }
        return angabe;
    }

    public async Task<string?> AuftragAsync(string? auftrag, string? bisher, Dictionary<string, string> fehler, CancellationToken ct)
    {
        var nummer = Qualitaetsregeln.Leer(auftrag);
        if (nummer is null || nummer == bisher)
        {
            return nummer;
        }
        if (nummer.Length > Qualitaetsregeln.NummerMaxLaenge || (dienste.GetService<IAuftragAuskunft>() is { } auskunft && await auskunft.LesenAsync(nummer, ct) is null))
        {
            fehler["auftrag"] = $"Einen bestätigten Kundenauftrag {Qualitaetsregeln.Kurz(nummer, Qualitaetsregeln.NummerMaxLaenge)} gibt es nicht.";
        }
        return nummer;
    }

    public static string? Referenz(string? text, Dictionary<string, string> fehler)
    {
        var referenz = Qualitaetsregeln.Leer(text);
        if (referenz?.Length > Qualitaetsregeln.TextMaxLaenge)
        {
            fehler["fremdreferenz"] = $"Höchstens {Qualitaetsregeln.TextMaxLaenge} Zeichen.";
        }
        return referenz;
    }

    public void FristPruefen(DateOnly frist, Dictionary<string, string> fehler)
    {
        if (frist < befunde.Heute || frist > befunde.Heute.AddDays(Reklamationsregeln.FristMaxTage))
        {
            fehler["frist"] = $"Ein Tag von heute bis {befunde.Heute.AddDays(Reklamationsregeln.FristMaxTage):dd.MM.yyyy}.";
        }
    }

    /// <summary>Sperrt die Reklamation, prüft den gesehenen Stand, ändert und sichert.</summary>
    /// <param name="auchAbgeschlossen">Sonst lässt sich nur eine offene ändern.</param>
    public async Task<IResult?> SchreibenAsync(string nummer, int version, Func<ReklamationEintrag, IResult?> tun, CancellationToken ct, bool auchAbgeschlossen = false)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.ReklamationSperrenAsync(nummer, ct) is not { } r)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (r.Version != version)
        {
            return Antworten.Konflikt(Was, r.Version);
        }
        if (r.Status == Reklamationsstatus.Abgeschlossen && !auchAbgeschlossen)
        {
            return Antworten.InVerwendung(Was, "Zum Ändern zuerst wieder öffnen.", "ist abgeschlossen");
        }
        if (tun(r) is { } abgelehnt)
        {
            return abgelehnt;
        }
        Antworten.NaechsteVersion(db, r, version);
        if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    public async Task<IResult?> AbschliessenAsync(string nummer, Abschlusseingabe e, CancellationToken ct)
    {
        if (e.Berechtigt is not { } berechtigt)
        {
            return Antworten.Ungueltig(Was, "berechtigt", "Bitte wählen, ob die Beanstandung berechtigt ist.");
        }
        return await SchreibenAsync(nummer, e.Version, r =>
        {
            var abschluss = Qualitaetsregeln.Leer(e.Abschluss) ?? r.Abschluss;
            if (abschluss?.Length > Qualitaetsregeln.BeschreibungMaxLaenge)
            {
                return Antworten.Ungueltig(Was, "abschluss", $"Höchstens {Befunddienst.Zahl(Qualitaetsregeln.BeschreibungMaxLaenge)} Zeichen.");
            }
            if (Hindernisse(r, berechtigt, abschluss) is { Count: > 0 } fehlt)
            {
                return Antworten.InVerwendung(Was, string.Join(" ", fehlt), "ist noch nicht fertig");
            }
            (r.Status, r.Berechtigt, r.Abschluss, r.AbgeschlossenAm, r.AbgeschlossenVon) = (Reklamationsstatus.Abgeschlossen, berechtigt, abschluss, befunde.Jetzt, befunde.Benutzer);
            // Für Ware, die nicht in der Klärung der Fertigung liegt, ist mit der Reklamation alles gesagt.
            foreach (var b in r.Befunde.Where(b => b.Status == Befundstatus.Offen))
            {
                b.AbgeschlossenAm = befunde.Jetzt;
                b.StatusNeu();
                Antworten.NaechsteVersion(db, b, b.Version);
            }
            var erster = r.Befunde.OrderBy(b => b.Nummer, StringComparer.Ordinal).FirstOrDefault();
            db.Veroeffentlichen(new ReklamationAbgeschlossen(r.Nummer, r.Richtung, berechtigt, r.Partner, erster?.Artikel, erster?.ArtikelIndex));
            return null;
        }, ct);
    }

    public static IReadOnlyList<string> Hindernisse(ReklamationEintrag r, bool berechtigt, string? abschluss) =>
    [
        .. r.Befunde.Where(InDerKlaerung).OrderBy(b => b.Nummer, StringComparer.Ordinal).Select(b => $"Über Befund {b.Nummer} ist noch nicht entschieden."),
        .. Reklamationsregeln.Hindernisse(berechtigt, r.Ursache, abschluss, [.. r.Massnahmen.Select(m => new Massnahmenstand(m.Nr, m.Art, m.Status))]),
    ];

    /// <summary>Hier liegt etwas im Haus, über das jemand entscheiden muss; eine Reklamation allein erledigt es nicht.</summary>
    private static bool InDerKlaerung(BefundEintrag b) => b.Status == Befundstatus.Beantragt || (b.Status == Befundstatus.Offen && (b is { ArbeitsgangId: not null, Menge: not null } || b.AuftragGesperrt || b.Entscheide.Exists(e => e.Stand == Entscheidstand.Vorgemerkt)));
}
