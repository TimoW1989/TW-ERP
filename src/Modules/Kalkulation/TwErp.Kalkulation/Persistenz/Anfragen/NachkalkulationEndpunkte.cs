using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <param name="Bearbeiter">Null = der vorgeschlagene (bisheriger Bearbeiter, sonst Kalkulator der Anfrage).</param>
/// <param name="Bis">Null = die vorgeschlagene Frist.</param>
public sealed record Nachkalkulationsauftrag(IReadOnlyList<Positionsversion>? Positionen, Guid? Bearbeiter = null, DateOnly? Bis = null);

/// <summary>Neue Angaben in die Kalkulation übernehmen, mit den gelesenen Zeilenversionen von Position und Kalkulation.</summary>
/// <param name="Kalkulation">Freigegebene Version (es entsteht eine neue) oder die Version in Arbeit (sie wird geändert).</param>
public sealed record Uebernahmeauftrag(int Version, Guid Kalkulation, int Kalkulationsversion);

/// <summary>Preis einer Menge alt gegen neu; null = in dieser Fassung nicht gerechnet.</summary>
public sealed record Mengenvergleich(int Menge, decimal? Alt, decimal? Neu);

/// <summary>Version im Vergleich. <paramref name="Zeilenversion"/> gehört zu <paramref name="Id"/> und kommt beim Übernehmen zurück.</summary>
public sealed record Fassung(Guid Id, int Nummer, int Versionsnummer, int Zeilenversion, Versionsstatus Status);

/// <summary>Bisherige gegen neue Angaben nebeneinander, mit Preisen je Menge und ohne Kosten.</summary>
/// <param name="Offen">Die neuen Angaben stehen noch nicht in der Kalkulation; <paramref name="Preise"/> zeigt dann, was herauskäme.</param>
/// <param name="Grundlage">Version, aus der übernommen wird.</param>
/// <param name="NurMengen">Nur Mengen sind neu; ohne <paramref name="Pruefen"/> verteilen sich allein Rüstkosten und Material anders.</param>
/// <param name="Hindernis">Warum sich die neuen Angaben nicht übernehmen lassen.</param>
public sealed record Nachkalkulationsvergleich(int Version, Nachkalkulationsstand? Stand, IReadOnlyList<Angabenaenderung> Aenderungen, string? Von, DateTimeOffset? Am, DateOnly? Bis, bool Offen, Fassung Grundlage,
    int AltVersion, int AltPreiseinheit, int NeuPreiseinheit, IReadOnlyList<Mengenvergleich> Preise, bool NurMengen, IReadOnlyList<string> Pruefen, string? Hindernis);

/// <summary>Nachkalkulation einer Position: der Vertrieb verlangt sie oder nimmt sie zurück, der Kalkulator vergleicht und übernimmt.</summary>
internal static class NachkalkulationEndpunkte
{
    public static void MapNachkalkulation(this RouteGroupBuilder g)
    {
        g.MapPost("/{id:guid}/nachkalkulation", Anfragen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapPost("/{id:guid}/nachkalkulation/ruecknahme", Zuruecknehmen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapGet("/{id:guid}/positionen/{position:guid}/nachkalkulation", Vergleichen).Berechtigung(KalkulationBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/positionen/{position:guid}/nachkalkulation/uebernehmen", Uebernehmen).Berechtigung(KalkulationBerechtigungen.Aendern);
    }

    private static async Task<(List<AnfragepositionEintrag> Positionen, AnfrageEintrag? Kopf, IResult? Problem)> LadenAsync(Guid id, IReadOnlyList<Positionsversion>? gewaehlt, KalkulationDbContext db, CancellationToken ct)
    {
        var (a, problem) = await AnfrageEndpunkte.OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return ([], null, problem);
        }
        var versionen = (gewaehlt ?? []).Where(p => p is not null).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Version);
        if (versionen.Count is 0 or > Positionsregeln.PositionenMax)
        {
            return ([], null, AnfrageAntworten.Ungueltig("positionen", "Mindestens eine Position wählen."));
        }
        var ids = versionen.Keys.ToList();
        var positionen = await db.Anfragepositionen.Where(p => p.AnfrageId == id && ids.Contains(p.Id)).OrderBy(p => p.Position).ToListAsync(ct);
        return positionen.Count != versionen.Count ? ([], null, AnfrageAntworten.Konflikt("Die Anfrage"))
            : positionen.FirstOrDefault(p => p.Version != versionen[p.Id]) is { } geaendert ? ([], null, AnfrageAntworten.Konflikt($"Position {geaendert.Position}"))
            : (positionen, a, null);
    }

    private static async Task<IResult> Anfragen(Guid id, Nachkalkulationsauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (positionen, kopf, problem) = await LadenAsync(id, e.Positionen, db, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (e.Bis < Materialstamm.Heute())
        {
            return AnfrageAntworten.Ungueltig("bis", "Die Frist liegt in der Vergangenheit.");
        }
        Zustaendiger? person = null;
        if (e.Bearbeiter is { } wer && positionen.Any(p => Nachkalkulationen.Bearbeiter(p, kopf!).Id != wer)
            && (person = (await AnfrageEndpunkte.PersonenAsync(dienste, ct)).FirstOrDefault(p => p.Id == wer && p.Kalkulation)) is null)
        {
            return AnfrageAntworten.Ungueltig("bearbeiter", "Diese Person darf nicht kalkulieren.");
        }
        var versionen = await Nachkalkulationen.VersionenAsync(db, positionen, ct);
        var bis = e.Bis ?? await Nachkalkulationen.FristAsync(kopf!.Angebotsfrist, dienste, ct);
        var ich = await Kalkulationsbezug.IchAsync(dienste, ct);
        foreach (var p in positionen)
        {
            var version = p.Kalkulation is { } nummer ? Nachkalkulationen.Massgebend(versionen[nummer]) : null;
            if (p.NachkalkulationOffen)
            {
                return AnfrageAntworten.Gesperrt($"Zu Position {p.Position} läuft schon eine Nachkalkulation; sie nimmt die neuen Angaben mit.");
            }
            if (version is null || p.Stand is not (Positionsstand.Kalkuliert or Positionsstand.Freigegeben))
            {
                return AnfrageAntworten.Gesperrt($"Position {p.Position} ist noch nicht fertig kalkuliert; der Kalkulator sieht die neuen Angaben schon.");
            }
            if (Nachkalkulationen.Offen(p, kopf!, version).Count == 0)
            {
                return AnfrageAntworten.Gesperrt($"Position {p.Position}: Zu allen Angaben gibt es schon Preise.");
            }
            Nachkalkulationen.Anfragen(p, version, bis, ich);
            (p.BearbeiterId, p.Bearbeiter) = person is null ? Nachkalkulationen.Bearbeiter(p, kopf!) : (person.Id, person.Name);
            p.Geaendert(db);
        }
        return await SichernAsync(db, id, positionen, dienste, ct);
    }

    private static async Task<IResult> Zuruecknehmen(Guid id, Nachkalkulationsauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (positionen, kopf, problem) = await LadenAsync(id, e.Positionen, db, ct);
        if (problem is not null)
        {
            return problem;
        }
        foreach (var p in positionen)
        {
            if (p.Nachkalkulation != Nachkalkulationsstand.Angefragt)
            {
                return AnfrageAntworten.Gesperrt(p.Nachkalkulation == Nachkalkulationsstand.Begonnen
                    ? $"{p.Bearbeiter ?? "Der Kalkulator"} rechnet Position {p.Position} schon nach. Zurücknehmen geht nicht mehr; bitte direkt absprechen."
                    : $"Zu Position {p.Position} ist keine Nachkalkulation offen.");
            }
            Nachkalkulationen.Zuruecknehmen(p, kopf!);
            p.Geaendert(db);
        }
        return await SichernAsync(db, id, positionen, dienste, ct);
    }

    private static async Task<IResult> SichernAsync(KalkulationDbContext db, Guid id, List<AnfragepositionEintrag> positionen, IServiceProvider dienste, CancellationToken ct)
    {
        var was = positionen.Count == 1 ? $"Position {positionen[0].Position}" : "Eine der Positionen";
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt(was);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AnfrageAntworten.Gesperrt($"{was}: Den bisherigen Index hat inzwischen eine andere Position dieser Anfrage.");
        }
        return await AnfrageLeser.MappeAsync(db, a => a.Id == id, dienste, ct) is { } m ? Results.Ok(m) : AnfrageAntworten.NichtGefunden("Die Anfrage");
    }

    // ---------- Kalkulator ----------

    private static async Task<IResult> Vergleichen(Guid id, Guid position, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Anfragen.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct) is not { } kopf
            || await db.Anfragepositionen.AsNoTracking().FirstOrDefaultAsync(p => p.Id == position && p.AnfrageId == id, ct) is not { } p)
        {
            return AnfrageAntworten.NichtGefunden("Die Position");
        }
        if (p.Kalkulation is not { } nummer)
        {
            return Results.NoContent();
        }
        var versionen = await db.Kalkulationen.MitZeilen().AsNoTracking().Where(k => k.Nummer == nummer && (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben)).ToListAsync(ct);
        if (versionen.OrderBy(k => k.Status == Versionsstatus.InArbeit ? 0 : 1).FirstOrDefault() is not { } aktuell)
        {
            return Results.NoContent();
        }
        var stand = Nachkalkulationen.Vergleich(aktuell);
        var offen = Nachkalkulationen.Offen(p, kopf, stand);
        if (offen.Count == 0 && !p.NachkalkulationOffen)
        {
            return Results.NoContent();
        }
        // Alt ist, was vor der Nachkalkulation galt. Eine kalkulierte, nie freigegebene Version wird selbst geändert; ihr alter Preis steht dann nirgends mehr.
        var alt = versionen.FirstOrDefault(k => k.Versionsnummer == (p.Vorher?.Version ?? aktuell.Versionsnummer)) ?? aktuell;
        var angefragt = p.Angefragt(kopf);
        var (altMengen, gesamt) = (p.Vorher?.Mengen ?? stand.Mengen, Nachkalkulationen.Aenderungen(p, kopf, stand));
        var auftrag = aktuell.ZuAuftrag();
        List<string> pruefen = [];
        string? hindernis = null;
        IReadOnlyList<Staffelstufe> neu;
        if (offen.Count > 0)
        {
            (auftrag, IReadOnlyList<string> fehlt) = await UebertragenAsync(auftrag, offen, angefragt, p.Artikel, dienste, ct);
            pruefen.AddRange(fehlt);
            neu = [];
            try
            {
                neu = Kalkulationsrechnung.Staffel(auftrag, angefragt.Mengen, (await Schemabestand.LadenAsync(db, auftrag.Schema!, ct))?.ZuSchema());
            }
            catch (ArgumentException ex)
            {
                hindernis = $"Mit den neuen Angaben nicht rechenbar: {ex.Message.Split(" (Parameter")[0]}";
            }
        }
        else
        {
            neu = aktuell.LeseSchnappschuss()?.Staffel ?? [];
        }
        // Derselbe Werkstoff soll nicht zweimal dastehen: Was sich nicht übertragen ließ, sagt es genauer.
        pruefen.AddRange(Nachkalkulationsregeln.Pruefpunkte(auftrag, [.. gesamt.Where(a => pruefen.Count == 0 || a.Was is not (Kalkulationsangabe.Werkstoff or Kalkulationsangabe.Beistellung))], altMengen, angefragt.Mengen));
        var altPreise = alt == aktuell && offen.Count == 0 ? [] : (alt.LeseSchnappschuss()?.Staffel ?? []).ToDictionary(s => s.Losgroesse, s => s.PreisJePreiseinheit);
        var neuPreise = neu.ToDictionary(s => s.Losgroesse, s => s.PreisJePreiseinheit);
        return Results.Ok(new Nachkalkulationsvergleich(p.Version, p.Nachkalkulation, gesamt, p.NachkalkulationVon, p.NachkalkulationAm, p.NachkalkulationBis, offen.Count > 0,
            new(aktuell.Id, aktuell.Nummer, aktuell.Versionsnummer, aktuell.Version, aktuell.Status), alt.Versionsnummer, alt.Preiseinheit, auftrag.Preiseinheit,
            [.. altPreise.Keys.Union(neuPreise.Keys).Order().Select(m => new Mengenvergleich(m, altPreise.TryGetValue(m, out var a) ? a : null, neuPreise.TryGetValue(m, out var n) ? n : null))],
            gesamt.All(a => a.Was == Kalkulationsangabe.Mengen), pruefen, hindernis));
    }

    /// <summary>Neue Angaben in den Auftrag, Werkstoff und Gewicht aus dem heutigen Stamm.</summary>
    internal static async Task<(Kalkulationsauftrag Auftrag, IReadOnlyList<string> Offen)> UebertragenAsync(Kalkulationsauftrag auftrag, IReadOnlyList<Angabenaenderung> aenderungen, Rechengrundlage angefragt,
        string artikel, IServiceProvider dienste, CancellationToken ct)
    {
        var material = aenderungen.Any(a => a.Was is Kalkulationsangabe.Werkstoff or Kalkulationsangabe.Beistellung);
        var ziel = material ? await Teilwerkstoff.ZielAsync(angefragt.Werkstoff, (await Materialstamm.ArtikelAsync(dienste, [artikel], ct)).GetValueOrDefault(artikel),
            auftrag.Materialpositionen?.FirstOrDefault(p => p.Art == Materialart.Zuschnitt), dienste, ct) : null;
        var (neu, offen) = Nachkalkulationsregeln.Uebertragen(auftrag, aenderungen, angefragt, ziel);
        if (!material)
        {
            return (neu, offen);
        }
        var (ergaenzt, fehler) = await Materialstamm.ErgaenzenAsync(neu, auftrag, sichern: true, dienste, ct);
        return fehler is null ? (ergaenzt, offen) : (neu with { Materialpositionen = auftrag.Materialpositionen }, [.. offen, $"{fehler} Das Material ist nicht übernommen."]);
    }

    private static async Task<IResult> Uebernehmen(Guid id, Guid position, Uebernahmeauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (positionen, kopf, problem) = await LadenAsync(id, [new(position, e.Version)], db, ct);
        if (problem is not null)
        {
            return problem;
        }
        var p = positionen[0];
        if (Kalkulationsbezug.Fremd(p, dienste))
        {
            return AnfrageAntworten.Gesperrt(Kalkulationsbezug.FremdText(p));
        }
        if (await KalkulationEndpunkte.Laden(db, e.Kalkulation, ct, verfolgen: true) is not { } k || k.Nummer != p.Kalkulation)
        {
            return AnfrageAntworten.Konflikt($"Die Kalkulation zu Position {p.Position}");
        }
        if (k.Version != e.Kalkulationsversion || k.Status is not (Versionsstatus.InArbeit or Versionsstatus.Freigegeben))
        {
            return AnfrageAntworten.Konflikt($"Die Kalkulation zu Position {p.Position}");
        }
        var bisher = Nachkalkulationen.Vergleich(k);
        var offen = Nachkalkulationen.Offen(p, kopf!, bisher);
        if (offen.Count == 0)
        {
            return AnfrageAntworten.Gesperrt($"Position {p.Position}: Die neuen Angaben stehen schon in der Kalkulation.");
        }
        if (k.Status == Versionsstatus.Freigegeben)
        {
            var grund = $"Nachkalkulation: {string.Join("; ", offen.Select(o => o.Text))}";
            return await VersionEndpunkte.NeueVersion(k.Id, new Versionsaktion(k.Version, grund.Length > Versionsregeln.GrundMaxLaenge ? grund[..(Versionsregeln.GrundMaxLaenge - 1)] + "…" : grund, Anfrageposition: p.Id), db, dienste, ct);
        }
        var (auftrag, _) = await UebertragenAsync(k.ZuAuftrag(), offen, p.Angefragt(kopf!), p.Artikel, dienste, ct);
        var (vorbereitet, schema, unpassend) = await KalkulationEndpunkte.VorbereitenAsync(k, auftrag, db, dienste, ct);
        if (unpassend is not null)
        {
            return unpassend;
        }
        Nachkalkulationen.Uebernehmen(p, kopf!, bisher);
        p.Stand = Positionsstand.InArbeit;
        p.Geaendert(db);
        KalkulationEndpunkte.Uebernehmen(db, k, e.Kalkulationsversion, vorbereitet!, schema!, dienste);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt($"Position {p.Position} oder ihre Kalkulation");
        }
        return Results.Ok(await KalkulationEndpunkte.Detail(k, dienste, ct));
    }
}
