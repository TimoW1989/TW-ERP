using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Abgleich mit der Bestellung, Klärung, Artikelzuordnung und zurückgegebene Freigabe unter <c>/api/auftrag/auftraege/{nummer}</c>.</summary>
internal static class AbgleichEndpunkte
{
    private const string Was = AuftragEndpunkte.Was;

    public static void MapAbgleich(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auftraege/{nummer}");
        g.MapPost("/abgleich", Entspricht).Berechtigung(AuftragBerechtigungen.Aendern);
        g.MapPost("/abweichungen", Abweichung).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapDelete("/abweichungen/{id:guid}", OhneAbweichung).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapPost("/klaerung", Klaerung).Berechtigung(AuftragBerechtigungen.Sehen).PrueftSelbst(AuftragBerechtigungen.KlaerungBearbeiten).PrueftSelbst(AuftragBerechtigungen.Aendern);
        g.MapGet("/artikelvorschlaege", Artikelvorschlaege).Berechtigung(AuftragBerechtigungen.Sehen);
        g.MapPost("/artikel", Artikel).Berechtigung(AuftragBerechtigungen.Sehen).PrueftSelbst(AuftragBerechtigungen.KlaerungBearbeiten).PrueftSelbst(AuftragBerechtigungen.Aendern);
        g.MapPost("/freigabe/zurueck", FreigabeZurueck).Berechtigung(AuftragBerechtigungen.Freigeben);
        g.MapPost("/freigabe/vorlegen", FreigabeVorlegen).Berechtigung(AuftragBerechtigungen.Aendern);
    }

    // ---- Abgleich ----

    /// <summary>„Bestellung entspricht“, ohne gleich zu bestätigen.</summary>
    private static async Task<IResult> Entspricht(string nummer, Versionseingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        a!.Abgleichen(dienst.Benutzername);
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }

    private static async Task<IResult> Abweichung(string nummer, AbweichungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        if (AuftragEndpunkte.Eingabefehler(await dienst.AbweichungAsync(a!, e, ct), dienste) is { } fehler)
        {
            return fehler;
        }
        return await SichernAsync(db, a!, e.Version, dienst, pruefung, ct);
    }

    private static async Task<IResult> OhneAbweichung(string nummer, Guid id, int version, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, version) is { } problem)
        {
            return problem;
        }
        if (a!.Abweichungen.FirstOrDefault(x => x.Id == id) is not { } zeile)
        {
            return Antworten.NichtGefunden("Abweichung", nummer);
        }
        if (a.Positionen.FirstOrDefault(x => x.Id == zeile.PositionId) is { } p && Auftragsdienst.VomArtikel(p, zeile))
        {
            return Antworten.Ungueltig(Was, "abweichung", Auftragsdienst.ArtikelBleibt(p));
        }
        return AuftragEndpunkte.Eingabefehler(([], await dienst.OhneAbweichungAsync(a, zeile, ct)), dienste) ?? await SichernAsync(db, a, version, dienst, pruefung, ct);
    }

    /// <summary>Sichert und gibt danach dem Modul Material weiter, was dort noch fehlt.</summary>
    private static async Task<IResult> SichernAsync(AuftragDbContext db, AuftragEintrag a, int gelesen, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        if (await RahmenEndpunkte.SichernAsync(db, a, () => Antworten.SichernAsync(db, Was, ct), ct) is { } konflikt)
        {
            return konflikt;
        }
        await dienst.FreigabeVorbereitenAsync(a, ct);
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    // ---- Klärung ----

    /// <summary>
    /// Ein Klärungspunkt einer Position. Jeder hat seinen eigenen Stand, damit Vertrieb und Arbeitsvorbereitung einander nicht stören. Fremdleistung, Erstmuster und die Rückfrage gehören der Arbeitsvorbereitung, Beistellung, Regenerat und die Antwort dem Vertrieb.
    /// </summary>
    private static async Task<IResult> Klaerung(string nummer, KlaerungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, null) is { } problem)
        {
            return problem;
        }
        if (a!.Positionen.FirstOrDefault(x => x.Nummer == e.Position) is not { } p || !Auftragsregeln.Liefert(p.Art) || e.Art is not { } art || !Enum.IsDefined(art) || art == Klaerungsart.Zeugnis)
        {
            return Antworten.Ungueltig("Klärung", "position", "Diesen Punkt gibt es an der Position nicht.");
        }
        var antwort = Auftragsregeln.Leer(e.Antwort);
        var vermerk = Auftragsregeln.Leer(e.Vermerk);
        var recht = art is Klaerungsart.Beistellung or Klaerungsart.Regenerat || (art == Klaerungsart.Rueckfrage && antwort is not null) ? AuftragBerechtigungen.Aendern : AuftragBerechtigungen.KlaerungBearbeiten;
        if (!await rechte.HatAsync(recht, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, recht, "Diesen Punkt klärt jemand anderes.");
        }
        var k = a.Klaerung(p, art);
        if ((k?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt($"Position {p.Nummer}", k?.Version);
        }
        var fehler = new Dictionary<string, string>();
        foreach (var (feld, text) in new[] { ("vermerk", vermerk), ("antwort", antwort) })
        {
            if (text?.Length > Klaerungsregel.VermerkMaxLaenge)
            {
                fehler[feld] = $"Höchstens {Klaerungsregel.VermerkMaxLaenge} Zeichen.";
            }
        }
        switch (art)
        {
            case Klaerungsart.Beistellung when !p.Beistellung:
                fehler["art"] = $"Zu Position {p.Nummer} stellt der Kunde kein Material bei.";
                break;
            case Klaerungsart.Beistellung when e.Erledigt && e.Tag is null && vermerk is null:
                fehler["tag"] = "Bitte den Tag eintragen, an dem das Material kommen soll, oder was vereinbart ist.";
                break;
            case Klaerungsart.Fremdleistung when e.Tage is < 0 or > Auftragsregeln.LieferzeitMaxAt:
                fehler["tage"] = $"Zwischen 0 und {Auftragsregeln.LieferzeitMaxAt} Arbeitstagen.";
                break;
            case Klaerungsart.Erstmuster when e.Erledigt && vermerk is null:
                fehler["vermerk"] = "Bitte kurz festhalten, wie die Bemusterung abläuft.";
                break;
            case Klaerungsart.Regenerat when e.Erledigt && vermerk is null:
                fehler["vermerk"] = "Bitte den Grund angeben, z. B. mit wem es beim Kunden abgesprochen ist.";
                break;
            case Klaerungsart.Rueckfrage when antwort is null && vermerk is null && !e.Erledigt:
                fehler["vermerk"] = "Bitte die Frage eintragen.";
                break;
            case Klaerungsart.Rueckfrage when antwort is not null && k is not { Erledigt: false }:
                fehler["antwort"] = "Es gibt keine offene Rückfrage.";
                break;
            default:
                break;
        }
        if (art == Klaerungsart.Beistellung && e.Menge is { } menge && Auftragsregeln.Mengenfehler(menge, p.Einheit) is { } meldung)
        {
            fehler["menge"] = meldung;
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig("Klärung", fehler);
        }
        var (von, am) = (dienst.Benutzername, DateTimeOffset.UtcNow);
        if (art == Klaerungsart.Fremdleistung && e.Tage is null or 0)
        {
            if (k is not null)
            {
                a.Klaerungspunkte.Remove(k);
            }
        }
        else
        {
            if (k is null)
            {
                k = new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Art = art, Version = 0 };
                a.Klaerungspunkte.Add(k);
            }
            k.Version++;
            if (antwort is not null)
            {
                (k.Antwort, k.AntwortVon, k.AntwortAm, k.Erledigt) = (antwort, von, am, true);
            }
            else if (art == Klaerungsart.Rueckfrage && e.Erledigt)
            {
                // Die Frage hat sich erledigt, bevor jemand geantwortet hat.
                k.Erledigt = true;
            }
            else
            {
                (k.Vermerk, k.Von, k.Am, k.Erledigt) = (vermerk, von, am, art == Klaerungsart.Fremdleistung || (e.Erledigt && art != Klaerungsart.Rueckfrage));
                (k.Tag, k.Menge, k.Tage) = (art == Klaerungsart.Beistellung ? e.Tag : null, art == Klaerungsart.Beistellung ? e.Menge : null, art == Klaerungsart.Fremdleistung ? e.Tage : null);
                (k.Antwort, k.AntwortVon, k.AntwortAm) = (null, null, null);
            }
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Wer gerade bestätigt, hat den Beleg mit dem bisherigen Stand schon erzeugt.
        await AuftragEndpunkte.SperreAsync(db, "termin", nummer, ct);
        var id = a.Id;
        if (!await db.Auftraege.AsNoTracking().AnyAsync(x => x.Id == id && x.Status == Auftragsstatus.Erfasst, ct))
        {
            return Antworten.Konflikt(Was, null);
        }
        try
        {
            if (await Antworten.SichernAsync(db, "Klärung", ct) is { } konflikt)
            {
                return konflikt;
            }
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.Konflikt($"Position {p.Nummer}", null);
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    // ---- Artikel ----

    /// <summary>Passende Artikel zu einem Teil ohne Artikel; was abweicht, steht dabei. Mit <paramref name="artikel"/> nur dieser, zum Gegenüberstellen vor dem Zuordnen.</summary>
    private static async Task<IResult> Artikelvorschlaege(string nummer, int position, string? artikel, Auftragsdienst dienst, CancellationToken ct) =>
        await dienst.LadeAsync(nummer, true, ct) is not { } a ? Antworten.NichtGefunden(Was, nummer)
        : a.Positionen.FirstOrDefault(p => p.Nummer == position) is { } p && Auftragspreise.TeilOhneArtikel(p) ? Results.Ok(await dienst.VorschlaegeAsync(a, p, Auftragsregeln.Leer(artikel), ct)) : Results.Ok(Array.Empty<Artikelvorschlag>());

    private static async Task<IResult> Artikel(string nummer, ArtikelEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (!await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct) && !await rechte.HatAsync(AuftragBerechtigungen.KlaerungBearbeiten, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.KlaerungBearbeiten, "Zum Zuordnen eines Artikels fehlt das Recht.");
        }
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        if (a!.Positionen.FirstOrDefault(x => x.Nummer == e.Position) is not { } p || Auftragsregeln.Leer(e.Artikel) is not { } artikel)
        {
            return Antworten.Ungueltig(Was, "artikel", "Bitte Position und Artikel angeben.");
        }
        var grund = Auftragsregeln.Leer(e.Grund);
        if (grund?.Length > Auftragsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "artikelgrund", $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.");
        }
        return await dienst.ArtikelSetzenAsync(a, p, artikel, grund, ct) is var (feld, text) ? Antworten.Ungueltig(Was, feld, text) : await SichernAsync(db, a, e.Version, dienst, pruefung, ct);
    }

    // ---- Freigabe zurückgeben ----

    /// <summary>Nicht so freigegeben: Der Auftrag geht mit dem Grund an den Vertrieb zurück.</summary>
    private static async Task<IResult> FreigabeZurueck(string nummer, RueckgabeEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        if (!a!.WartetAufFreigabe)
        {
            return Antworten.InVerwendung(Was, "Der Auftrag wartet nicht auf eine Freigabe.", "ist nicht zurückzugeben");
        }
        if (Auftragsregeln.Leer(e.Grund) is not { Length: <= Auftragsregeln.GrundMaxLaenge } grund)
        {
            return Antworten.Ungueltig(Was, "grund", $"Bitte sagen, was zu ändern ist, höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.");
        }
        (a.RueckgabeVon, a.RueckgabeAm, a.Rueckgabegrund, a.Rueckgabestand) = (dienst.Benutzername, DateTimeOffset.UtcNow, grund, a.Freigabepruefsumme);
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }

    /// <summary>Der Vertrieb legt denselben Preis noch einmal vor, z. B. nach einem Gespräch.</summary>
    private static async Task<IResult> FreigabeVorlegen(string nummer, Versionseingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AuftragEndpunkte.Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        if (!a!.Zurueckgegeben)
        {
            return Antworten.InVerwendung(Was, "Der Auftrag ist nicht zurückgegeben.", "lässt sich nicht erneut vorlegen");
        }
        (a.RueckgabeVon, a.RueckgabeAm, a.Rueckgabegrund, a.Rueckgabestand) = (null, null, null, null);
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }
}
