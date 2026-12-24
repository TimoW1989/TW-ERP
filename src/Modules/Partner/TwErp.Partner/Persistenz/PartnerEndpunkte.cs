using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Partnerstamm (BP01–BP03) unter <c>/api/partner</c>.</summary>
internal static class PartnerEndpunkte
{
    public const string Was = "Partner";

    public static void MapPartner(this RouteGroupBuilder api)
    {
        api.MapGet("", Suchen).Seitenweise<PartnerZeile>(Sortierung).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapPost("", Anlegen).Berechtigung(PartnerBerechtigungen.StammAnlegen);
        api.MapPost("/dubletten", async (Dublettenanfrage a, Dublettensuche suche, CancellationToken ct) => Results.Ok(await suche.SucheAsync(a, ct))).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapGet("/betreuer", async (IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
            Results.Ok((await verzeichnis.PersonenAsync(ct)).Select(p => new { p.Id, p.Name }))).Berechtigung(PartnerBerechtigungen.StammAendern);
        api.MapGet("/nummer/{nummer}", async (string nummer, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct) =>
            await db.Partner.Where(p => p.Nummer == nummer).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct) is { } id
                ? await LesenAsync(id, db, dienste, ct)
                : Results.Problem(title: "Partner nicht gefunden", detail: $"Den Partner {nummer} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound)).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapGet("/{id:guid}", LesenAsync).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapPut("/{id:guid}", Aendern).Berechtigung(PartnerBerechtigungen.StammAendern);
        api.MapDelete("/{id:guid}", Loeschen).Berechtigung(PartnerBerechtigungen.StammLoeschen);
        api.MapPost("/{id:guid}/rollen/{rolle}/aktivieren", Aktivieren).Berechtigung(PartnerBerechtigungen.StammAendern);
        api.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(PartnerBerechtigungen.StammSehen);
    }

    /// <summary>Feste Auswahllisten (ohne Datenbank).</summary>
    public static object Stamm() => new
    {
        Laender = Laender.Alle.Select(l => new { Wert = l.Kennung, Text = l.Name, l.Eu, l.Sprache }),
        Sprachen = Laender.Sprachen.Select(s => new Auswahl(s.Kennung, s.Name)),
        Laender.Waehrungen,
        Steuerfaelle = Enum.GetValues<Steuerfall>().Select(s => new Auswahl(s.ToString(), Partnerregeln.Text(s))),
        Adressarten = Enum.GetValues<Adressart>().Select(a => new Auswahl(a.ToString(), Partnerregeln.Text(a))),
        Aufgaben = Enum.GetValues<Kontaktaufgabe>().Select(a => new Auswahl(a.ToString(), Partnerregeln.Text(a))),
        Belege = Enum.GetValues<Empfangsbeleg>().Select(b => new Auswahl(b.ToString(), Partnerregeln.Text(b))),
        Versandarten = Partnerregeln.Versandarten.Select(v => new Auswahl(v.Wert, v.Text)),
        Verfahren = Partnerregeln.Verfahren.Select(v => new Auswahl(v.Wert, v.Text)),
        Sperren = Enum.GetValues<Sperrart>().Select(s => new Auswahl(s.ToString(), Sperrregel.Text(s))),
        Sperrgruende = Enum.GetValues<Sperrgrundart>().Select(g => new Auswahl(g.ToString(), Sperrregel.Text(g))),
        Vorgaben = Vorgaben.Katalog.Select(d => new { Wert = d.Art, Text = d.Bezeichnung, d.Eingabe, Werte = d.Werte.Select(w => new Auswahl(w.Wert, w.Text)), d.Automatisch, d.Pruefpunkt }),
    };

    private static readonly Listensortierung<PartnerEintrag> Sortierung = new Listensortierung<PartnerEintrag>("name", p => p.Id)
        .Mit("nummer", p => p.Nummer)
        .Mit("name", p => p.Name)
        .Mit("ort", p => p.Ort, p => p.Ort == null)
        .Mit("betreuer", p => p.Betreuer, p => p.Betreuer == null)
        .Mit("geaendertAm", p => p.GeaendertAm);

    /// <summary>Ohne Partner mit wirksamer Stammsatzsperre.</summary>
    public static IQueryable<PartnerEintrag> OhneGesperrte(PartnerDbContext db, IQueryable<PartnerEintrag> abfrage)
    {
        var gesperrt = PartnerAuskunft.WirksameSperren(db).Where(s => s.Art == nameof(Sperrart.Stammsatzsperre));
        return abfrage.Where(p => !gesperrt.Any(s => s.PartnerId == p.Id));
    }

    /// <summary>
    /// Partner seitenweise. Filter Rolle und Status (zusammen: Status dieser Rolle), Betreuer; gesperrte Stammsätze nur mit
    /// <paramref name="gesperrte"/> oder wenn ihre Nummern genannt sind.
    /// </summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Partnerrolle? rolle, Rollenstatus? status, Guid? betreuer, bool? gesperrte, PartnerDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var nummern = anfrage.NurNummern;
        var alle = nummern.Count > 0 ? db.Partner.AsNoTracking().Where(p => nummern.Contains(p.Nummer))
            : gesperrte == true ? db.Partner.AsNoTracking()
            : OhneGesperrte(db, db.Partner.AsNoTracking());
        var abfrage = Partnersuche.Filtern(db, alle, anfrage.Suche, await rechte.HatAsync(PartnerBerechtigungen.AnsprechpartnerSehen, ct), await rechte.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct));
        if (rolle is not null || status is not null)
        {
            var (r, s) = (rolle?.ToString(), status?.ToString());
            abfrage = abfrage.Where(p => p.Rollen.Any(x => (r == null || x.Rolle == r) && (s == null || x.Status == s)));
        }
        if (betreuer is { } b)
        {
            abfrage = abfrage.Where(p => p.BetreuerId == b);
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Include(p => p.Rollen), ct, Partnersuche.NachTreffer(db, anfrage.Suche));
        var ids = seite.Zeilen.Select(p => p.Id).ToList();
        var sperren = (await PartnerAuskunft.WirksameSperren(db).Where(x => ids.Contains(x.PartnerId)).OrderBy(x => x.ErstelltAm).Select(x => new { x.PartnerId, x.Art, x.Sperrgrund }).ToListAsync(ct))
            .ToLookup(x => x.PartnerId, x => (Art: Enum.Parse<Sperrart>(x.Art), x.Sperrgrund));
        // Ohne Zentrale die Nummer des ersten aktiven Ansprechpartners: In der Liste sucht man, wen man anruft.
        var personen = (await db.Ansprechpartner.AsNoTracking().Where(a => ids.Contains(a.PartnerId) && !a.Inaktiv).OrderBy(a => a.Nummer).Select(a => new { a.PartnerId, a.Telefon, a.Mobil }).ToListAsync(ct))
            .ToLookup(a => a.PartnerId, a => a.Telefon ?? a.Mobil);
        return Results.Ok(seite.Mit<PartnerZeile>([.. seite.Zeilen.Select(p => new PartnerZeile(p.Id, p.Nummer, p.Name, p.Name2, p.Kurzname, p.Plz, p.Ort, p.Land, p.Telefon ?? personen[p.Id].FirstOrDefault(t => t is not null), Kurz(p.Rollen),
            [.. sperren[p.Id].Select(x => x.Art).Order()], p.Betreuer, p.GeaendertAm)
        {
            Sperrgrund = sperren[p.Id].Where(x => x.Art == Sperrart.Stammsatzsperre).Select(x => Sperrregel.Text(Enum.Parse<Sperrgrundart>(x.Sperrgrund))).FirstOrDefault(),
            NurVorschlag = nummern.Count == 0 && Partnersuche.NurVorschlag(p, anfrage.Suche),
        })]));
    }

    public static IReadOnlyList<RolleKurz> Kurz(IEnumerable<RolleEintrag> rollen) =>
        [.. rollen.Select(r => new RolleKurz(Enum.Parse<Partnerrolle>(r.Rolle), Enum.Parse<Rollenstatus>(r.Status))).OrderBy(r => r.Rolle)];

    /// <summary>„A,B“ → [A, B].</summary>
    public static IReadOnlyList<string> Liste(string? text) => text?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];

    public static string? Verkettet<T>(IEnumerable<T>? werte) => werte is null ? null : string.Join(',', werte.Distinct().Order()) is { Length: > 0 } s ? s : null;

    internal static async Task<IResult> LesenAsync(Guid id, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await AusgabeAsync(id, db, dienste, ct) is { } a ? Results.Ok(a) : Antworten.NichtGefunden(Was, id);

    internal static async Task<PartnerAusgabe?> AusgabeAsync(Guid id, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Partner.AsNoTracking().Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } p)
        {
            return null;
        }
        var heute = PartnerAuskunft.Heute();
        var adressen = await db.Adressen.AsNoTracking().Where(a => a.PartnerId == id).OrderBy(a => a.NichtMehrVerwenden).ThenBy(a => a.Nummer).ToListAsync(ct);
        var personen = await db.Ansprechpartner.AsNoTracking().Where(a => a.PartnerId == id).OrderBy(a => a.Inaktiv).ThenBy(a => a.Nummer).ToListAsync(ct);
        var sperren = await db.Sperren.AsNoTracking().Where(s => s.PartnerId == id && s.AufgehobenAm == null).OrderBy(s => s.ErstelltAm).ToListAsync(ct);
        var wirksam = sperren.Where(s => Sperrregel.Wirksam(s.Bis, false, heute)).Select(s => Enum.Parse<Sperrart>(s.Art)).ToList();
        var rollen = p.Rollen.OrderBy(r => Enum.Parse<Partnerrolle>(r.Rolle)).ToList();
        List<Partnerrolle> arten = [.. rollen.Select(r => Enum.Parse<Partnerrolle>(r.Rolle))];
        return new(p.Id, p.Nummer, p.Name, p.Name2, p.Kurzname, p.Land, p.Sprache, Laender.Sprache(p.Sprache, p.Land), p.Waehrung, p.BetreuerId, p.Betreuer, p.Telefon, p.EMail, p.UstIdNr, p.Steuernummer,
            p.Steuerfall is { } s ? Enum.Parse<Steuerfall>(s) : null, PartnerAuskunft.WirksamerSteuerfall(p), p.Debitorennummer, p.Kreditorennummer, p.Bemerkung, p.Dublettengrund, p.ErsetztDurch,
            [.. rollen.Select(r => new RolleAusgabe(Enum.Parse<Partnerrolle>(r.Rolle), Enum.Parse<Rollenstatus>(r.Status), r.Zahlungsbedingung, r.Lieferbedingung, r.Versandart, r.Regelspediteur, r.UnsereKundennummer,
                r.MindestbestellwertEuro, r.RegelLieferzeitTage, Liste(r.Verfahren), r.MindestauftragswertEuro, Fehlt(p, r, adressen)))],
            [.. adressen.Select(TeilEndpunkte.Ausgabe)], [.. personen.Select(TeilEndpunkte.Ausgabe)],
            [.. sperren.Select(x => new SperreAusgabe(x.Id, Enum.Parse<Sperrart>(x.Art), Sperrregel.Text(Enum.Parse<Sperrart>(x.Art)), x.Sperrgrund, x.Sperrtext, x.Bis, Sperrregel.Wirksam(x.Bis, false, heute), x.ErstelltAm, x.GesetztVon, x.Version))],
            [.. Sperrregel.Betroffen(arten).Select(v => Sperrregel.Pruefe(v, wirksam))],
            await VorgabenEndpunkte.AusgabenAsync(p.Id, db, dienste, ct), await EinstellungEndpunkte.StandardAsync(db, ct), p.ErstelltAm, p.GeaendertAm, p.Version);
    }

    /// <summary>Was der Rolle zum Status „aktiv“ fehlt; bei aktiven Rollen nichts.</summary>
    internal static IReadOnlyList<string> Fehlt(PartnerEintrag p, RolleEintrag r, IReadOnlyList<AdresseEintrag> adressen)
    {
        if (r.Status == nameof(Rollenstatus.Aktiv))
        {
            return [];
        }
        var rolle = Enum.Parse<Partnerrolle>(r.Rolle);
        var beleg = PartnerAuskunft.Vorbelegt(adressen, rolle == Partnerrolle.Kunde ? Adressart.Rechnung : Adressart.Haupt);
        return Partnerregeln.Fehlt(rolle, beleg is { Strasse: not null, Plz: not null, Ort: not null }, r.Zahlungsbedingung is not null, r.Lieferbedingung is not null, PartnerAuskunft.WirksamerSteuerfall(p) is not null);
    }

    private static async Task<IResult> Anlegen(PartnerAnlage e, PartnerDbContext db, INummernkreise nummern, IBenutzerverzeichnis verzeichnis, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var rechte = dienste.GetRequiredService<IBerechtigungen>();
        var kontakte = await rechte.HatAsync(PartnerBerechtigungen.AnsprechpartnerSehen, ct);
        var konditionen = await rechte.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct);
        var (plz, ort) = Partnerregeln.TrennePlz(e.Plz, e.Ort);
        var land = Partnerregeln.Leer(e.Land)?.ToUpperInvariant() ?? Laender.Inland;
        var person = kontakte ? Partnerregeln.Leer(e.Ansprechpartner) : null;
        List<Partnerrolle> rollen = [.. (e.Rollen is { Count: > 0 } r ? r : [Partnerrolle.Kunde]).Distinct()];
        var werte = new Kopfwerte(Partnerregeln.Leer(e.Name), Partnerregeln.Leer(e.Name2), null, land, null, "EUR", kontakte ? Partnerregeln.Leer(e.Telefon) : null, kontakte ? Partnerregeln.Leer(e.EMail) : null,
            konditionen ? UstIdNr.Normalisieren(e.UstIdNr) : null, null, null, null, null);
        var adresse = new AdresseEingabe(Adressart.Haupt, null, null, Partnerregeln.Leer(e.Strasse), null, plz, ort, land);
        var fehler = Pruefe(werte);
        if (person?.Length > Partnerregeln.NameMaxLaenge)
        {
            fehler["ansprechpartner"] = $"Höchstens {Partnerregeln.NameMaxLaenge} Zeichen.";
        }
        var mitAdresse = (adresse.Strasse ?? plz ?? ort) is not null;
        if (mitAdresse)
        {
            foreach (var (feld, meldung) in TeilEndpunkte.Pruefe(adresse))
            {
                fehler.TryAdd(feld, meldung);
            }
        }
        await PruefeUstIdNrAsync(db, werte.UstIdNr, Partnerregeln.Leer(e.Dublettengrund), null, fehler, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }

        var jetzt = DateTimeOffset.UtcNow;
        var p = new PartnerEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1, Dublettengrund = Partnerregeln.Leer(e.Dublettengrund) };
        if (person is not null)
        {
            // Telefon und E-Mail gehören dann der Person, nicht der Zentrale.
            werte = werte with { Telefon = null, EMail = null };
        }
        Uebernehmen(p, werte, jetzt);
        var vorbelegen = await dienste.GetRequiredService<IAutomatiken>().IstAktivAsync(Partnerautomatiken.Vorbelegen.Kennung, ct);
        if (vorbelegen && benutzer.Id is { } ich && (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(x => x.Id == ich) is { } betreuer)
        {
            (p.BetreuerId, p.Betreuer) = (betreuer.Id, betreuer.Name);
        }
        foreach (var rolle in rollen)
        {
            p.Rollen.Add(await NeueRolleAsync(db, p.Id, rolle, vorbelegen, ct));
        }
        db.Partner.Add(p);
        p.Nummer = await NummerAsync(db, nummern, ct);
        if (mitAdresse)
        {
            p.Adresszaehler = 1;
            var a = new AdresseEintrag { Id = Guid.CreateVersion7(), PartnerId = p.Id, PartnerNummer = p.Nummer, Nummer = 1, Vorgabe = true, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(a, adresse, jetzt);
            db.Adressen.Add(a);
            TeilEndpunkte.OrtMerken(p, a);
        }
        if (person is not null)
        {
            p.Personenzaehler = 1;
            var k = new AnsprechpartnerEintrag { Id = Guid.CreateVersion7(), PartnerId = p.Id, PartnerNummer = p.Nummer, Nummer = 1, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(k, new AnsprechpartnerEingabe(person, null, Partnerregeln.Leer(e.Telefon), null, Partnerregeln.Leer(e.EMail)), land, jetzt);
            db.Ansprechpartner.Add(k);
        }
        return await SichernAsync(db, ct) ?? Results.Created($"/api/partner/{p.Id}", await AusgabeAsync(p.Id, db, dienste, ct));
    }

    /// <summary>Zieht die nächste Nummer; schon belegte (z. B. aus einem Import) überspringt sie.</summary>
    internal static async Task<string> NummerAsync(PartnerDbContext db, INummernkreise nummern, CancellationToken ct)
    {
        while (true)
        {
            var neu = (await nummern.NaechsteAsync(Partnerregeln.Nummernkreis, ct)).Text;
            if (!await db.Partner.AnyAsync(p => p.Nummer == neu, ct))
            {
                return neu;
            }
        }
    }

    private static async Task<RolleEintrag> NeueRolleAsync(PartnerDbContext db, Guid partner, Partnerrolle rolle, bool vorbelegen, CancellationToken ct)
    {
        var r = new RolleEintrag { PartnerId = partner, Rolle = rolle.ToString(), Status = Partnerregeln.Anfangsstatus(rolle).ToString() };
        // Verkaufsbedingungen gelten nur für Kunden; Einkaufsbedingungen handelt jeder Lieferant selbst aus.
        if (vorbelegen && rolle == Partnerrolle.Kunde)
        {
            var vorgaben = await db.Bedingungen.AsNoTracking().Where(b => b.Vorgabe && !b.Gesperrt).ToListAsync(ct);
            r.Zahlungsbedingung = vorgaben.Find(b => b.Art == BedingungEintrag.Zahlung)?.Schluessel;
            r.Lieferbedingung = vorgaben.Find(b => b.Art == BedingungEintrag.Lieferung)?.Schluessel;
        }
        return r;
    }

    internal sealed record Kopfwerte(string? Name, string? Name2, string? Kurzname, string Land, string? Sprache, string Waehrung, string? Telefon, string? EMail, string? UstIdNr,
        string? Steuernummer, Steuerfall? Steuerfall, string? Debitorennummer, string? Kreditorennummer);

    internal static Dictionary<string, string> Pruefe(Kopfwerte w)
    {
        var fehler = new Dictionary<string, string>();
        void Laenge(string feld, string? wert, int max)
        {
            if (wert?.Length > max)
            {
                fehler[feld] = $"Höchstens {max} Zeichen.";
            }
        }
        if (w.Name is null)
        {
            fehler["name"] = "Der Name fehlt.";
        }
        else if (Namensform.Schluessel(w.Name).Length == 0)
        {
            fehler["name"] = "Der Name braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        Laenge("name", w.Name, Partnerregeln.NameMaxLaenge);
        Laenge("name2", w.Name2, Partnerregeln.NameMaxLaenge);
        Laenge("kurzname", w.Kurzname, Partnerregeln.KurznameMaxLaenge);
        Laenge("telefon", w.Telefon, Partnerregeln.TelefonMaxLaenge);
        Laenge("eMail", w.EMail, Partnerregeln.KontaktMaxLaenge);
        Laenge("steuernummer", w.Steuernummer, Partnerregeln.SteuernummerMaxLaenge);
        Laenge("debitorennummer", w.Debitorennummer, Partnerregeln.BuchungsnummerMaxLaenge);
        Laenge("kreditorennummer", w.Kreditorennummer, Partnerregeln.BuchungsnummerMaxLaenge);
        if (Laender.Finde(w.Land) is null)
        {
            fehler["land"] = "Bitte ein Land aus der Liste wählen.";
        }
        if (w.Sprache is not null && Laender.Sprachen.All(s => s.Kennung != w.Sprache))
        {
            fehler["sprache"] = "Bitte eine Sprache aus der Liste wählen.";
        }
        if (!Laender.Waehrungen.Contains(w.Waehrung))
        {
            fehler["waehrung"] = "Bitte eine Währung aus der Liste wählen.";
        }
        if (w.Telefon is not null && !Kontaktform.IstTelefon(w.Telefon))
        {
            fehler.TryAdd("telefon", TelefonFehler);
        }
        if (w.EMail is not null && !Kontaktform.IstEMail(w.EMail))
        {
            fehler.TryAdd("eMail", EMailFehler);
        }
        if (w.UstIdNr is not null && UstIdNr.Pruefe(w.UstIdNr, w.Land) is { } ust)
        {
            fehler["ustIdNr"] = ust;
        }
        else if (w is { Steuerfall: Steuerfall.EuMitUstIdNr, UstIdNr: null })
        {
            fehler["steuerfall"] = "Für „EU mit USt-IdNr.“ fehlt die USt-IdNr.";
        }
        return fehler;
    }

    public const string TelefonFehler = "Telefonnummer aus Ziffern, Leerzeichen und + ( ) / - . angeben, z. B. +49 30 12345-67.";
    public const string EMailFehler = "E-Mail-Adresse in der Form name@firma.example angeben.";

    /// <summary>Gleiche USt-IdNr. ist die einzige Dublette, die einen Grund verlangt (z. B. ein Werk derselben Firma).</summary>
    private static async Task PruefeUstIdNrAsync(PartnerDbContext db, string? ustIdNr, string? grund, Guid? eigene, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (grund?.Length > Partnerregeln.GrundMaxLaenge)
        {
            fehler["dublettengrund"] = $"Höchstens {Partnerregeln.GrundMaxLaenge} Zeichen.";
        }
        if (ustIdNr is null || grund is not null || fehler.ContainsKey("ustIdNr"))
        {
            return;
        }
        if (await db.Partner.AsNoTracking().Where(p => p.UstIdNr == ustIdNr && p.Id != eigene).OrderBy(p => p.Nummer).Select(p => new { p.Nummer, p.Name }).FirstOrDefaultAsync(ct) is { } vorhanden)
        {
            fehler["dublettengrund"] = $"Diese USt-IdNr. hat schon {vorhanden.Nummer} {vorhanden.Name}. Dort die Rolle ergänzen oder hier den Grund für einen zweiten Satz angeben.";
        }
    }

    internal static void Uebernehmen(PartnerEintrag p, Kopfwerte w, DateTimeOffset jetzt)
    {
        p.Name = w.Name!;
        p.Name2 = w.Name2;
        p.Kurzname = w.Kurzname ?? Partnerregeln.Kurznamevorschlag(w.Name!);
        p.Land = w.Land;
        p.Sprache = w.Sprache;
        p.Waehrung = w.Waehrung;
        p.Telefon = w.Telefon;
        p.EMail = w.EMail;
        p.UstIdNr = w.UstIdNr;
        p.Steuernummer = w.Steuernummer;
        p.Steuerfall = w.Steuerfall?.ToString();
        p.Debitorennummer = w.Debitorennummer;
        p.Kreditorennummer = w.Kreditorennummer;
        p.GeaendertAm = jetzt;
        Schluessel(p);
    }

    /// <summary>Vergleichsformen aus den Angaben des Kopfes.</summary>
    internal static void Schluessel(PartnerEintrag p)
    {
        p.Namensschluessel = Namensform.Schluessel(p.Name);
        p.Suchbegriffe = string.Join('\n', new[] { Namensform.Falten(p.Name), Namensform.Falten(p.Name2), Namensform.Falten(p.Kurzname), p.Namensschluessel }.Where(t => t.Length > 0).Distinct());
        p.Telefonschluessel = Kontaktform.Telefonschluessel(p.Telefon, p.Land);
        p.EMailDomaene = Kontaktform.Domaene(p.EMail);
    }

    private static async Task<IResult> Aendern(Guid id, PartnerEingabe e, PartnerDbContext db, IBerechtigungen rechte, IBenutzerverzeichnis verzeichnis, IServiceProvider dienste, CancellationToken ct)
    {
        var p = await db.Partner.Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (p.Version != e.Version)
        {
            return Antworten.Konflikt(Was, p.Version);
        }
        // Was der Benutzer nicht sieht, kann er nicht ändern: solche Felder bleiben stehen.
        var kontakte = await rechte.HatAsync(PartnerBerechtigungen.AnsprechpartnerSehen, ct);
        var konditionen = await rechte.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct);
        var w = new Kopfwerte(Partnerregeln.Leer(e.Name), Partnerregeln.Leer(e.Name2), Partnerregeln.Leer(e.Kurzname), Partnerregeln.Leer(e.Land) ?? "", Partnerregeln.Leer(e.Sprache), Partnerregeln.Leer(e.Waehrung) ?? "EUR",
            kontakte ? Partnerregeln.Leer(e.Telefon) : p.Telefon, kontakte ? Partnerregeln.Leer(e.EMail) : p.EMail,
            konditionen ? UstIdNr.Normalisieren(e.UstIdNr) : p.UstIdNr, konditionen ? Partnerregeln.Leer(e.Steuernummer) : p.Steuernummer,
            konditionen ? e.Steuerfall : p.Steuerfall is { } s ? Enum.Parse<Steuerfall>(s) : null,
            konditionen ? Partnerregeln.Leer(e.Debitorennummer) : p.Debitorennummer, konditionen ? Partnerregeln.Leer(e.Kreditorennummer) : p.Kreditorennummer);
        var fehler = Pruefe(w);
        var bemerkung = Partnerregeln.Leer(e.Bemerkung);
        if (bemerkung?.Length > Partnerregeln.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {Partnerregeln.BemerkungMaxLaenge} Zeichen.";
        }
        // Unveränderte Nummer: der Hinweis kam schon beim Eintragen.
        await PruefeUstIdNrAsync(db, w.UstIdNr == p.UstIdNr ? null : w.UstIdNr, Partnerregeln.Leer(e.Dublettengrund), p.Id, fehler, ct);
        Personeninfo? betreuer = null;
        if (e.BetreuerId is { } b && b != p.BetreuerId)
        {
            betreuer = (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(x => x.Id == b);
            if (betreuer is null)
            {
                fehler["betreuerId"] = "Diesen Benutzer gibt es im Mandanten nicht.";
            }
        }
        var rollen = e.Rollen ?? [];
        await PruefeRollenAsync(db, p, rollen, konditionen, fehler, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }

        Uebernehmen(p, w, DateTimeOffset.UtcNow);
        p.Bemerkung = bemerkung;
        p.Dublettengrund = w.UstIdNr is null ? null : Partnerregeln.Leer(e.Dublettengrund);
        if (e.BetreuerId is null)
        {
            (p.BetreuerId, p.Betreuer) = (null, null);
        }
        else if (betreuer is not null)
        {
            (p.BetreuerId, p.Betreuer) = (betreuer.Id, betreuer.Name);
        }
        foreach (var weg in p.Rollen.Where(r => rollen.All(x => x.Rolle.ToString() != r.Rolle)).ToList())
        {
            p.Rollen.Remove(weg);
        }
        var vorbelegen = await dienste.GetRequiredService<IAutomatiken>().IstAktivAsync(Partnerautomatiken.Vorbelegen.Kennung, ct);
        foreach (var neu in rollen)
        {
            var r = p.Rollen.FirstOrDefault(x => x.Rolle == neu.Rolle.ToString());
            var frisch = r is null;
            if (r is null)
            {
                r = await NeueRolleAsync(db, p.Id, neu.Rolle, vorbelegen, ct);
                p.Rollen.Add(r);
            }
            if (konditionen)
            {
                // Neue Rolle: leere Bedingungen heißen „nicht angegeben“, dann gilt die Vorgabe des Mandanten.
                r.Zahlungsbedingung = Partnerregeln.Leer(neu.Zahlungsbedingung) ?? (frisch ? r.Zahlungsbedingung : null);
                r.Lieferbedingung = Partnerregeln.Leer(neu.Lieferbedingung) ?? (frisch ? r.Lieferbedingung : null);
                r.UnsereKundennummer = Partnerregeln.Leer(neu.UnsereKundennummer);
                r.MindestbestellwertEuro = neu.MindestbestellwertEuro;
                r.MindestauftragswertEuro = neu.Rolle == Partnerrolle.Kunde ? neu.MindestauftragswertEuro : null;
            }
            r.Versandart = Partnerregeln.Leer(neu.Versandart);
            r.Regelspediteur = Partnerregeln.Leer(neu.Regelspediteur);
            r.RegelLieferzeitTage = neu.RegelLieferzeitTage;
            r.Verfahren = neu.Verfahren is { Count: > 0 } v ? string.Join(',', Partnerregeln.Verfahren.Where(x => v.Contains(x.Wert)).Select(x => x.Wert)) : null;
        }
        Antworten.NaechsteVersion(db, p, e.Version);
        return await SichernAsync(db, ct) ?? await LesenAsync(id, db, dienste, ct);
    }

    private static async Task PruefeRollenAsync(PartnerDbContext db, PartnerEintrag p, IReadOnlyList<RolleEingabe> rollen, bool konditionen, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (rollen.Count == 0)
        {
            fehler["rollen"] = "Mindestens eine Rolle wählen.";
        }
        if (rollen.Select(r => r.Rolle).Distinct().Count() != rollen.Count)
        {
            fehler["rollen"] = "Jede Rolle nur einmal angeben.";
        }
        foreach (var weg in p.Rollen.Where(r => rollen.All(x => x.Rolle.ToString() != r.Rolle)))
        {
            if (weg.Status == nameof(Rollenstatus.Aktiv))
            {
                fehler["rollen"] = $"Die Rolle {weg.Rolle} ist aktiv und lässt sich nicht entfernen. Stattdessen sperren.";
            }
            else if (weg.Rolle == nameof(Partnerrolle.Kunde) && await db.Vorgaben.AnyAsync(v => v.PartnerId == p.Id, ct))
            {
                fehler["rollen"] = "Es gibt Kundenvorgaben; die Rolle Kunde bleibt, bis sie entfernt sind.";
            }
        }
        var bedingungen = await db.Bedingungen.AsNoTracking().ToListAsync(ct);
        for (var i = 0; i < rollen.Count; i++)
        {
            var (neu, alt) = (rollen[i], p.Rollen.FirstOrDefault(r => r.Rolle == rollen[i].Rolle.ToString()));
            void Bedingung(string feld, string art, string? wert, string? bisher)
            {
                if (konditionen && Partnerregeln.Leer(wert) is { } w && w != bisher && !bedingungen.Exists(b => b.Art == art && b.Schluessel == w && !b.Gesperrt))
                {
                    fehler[$"rollen[{i}].{feld}"] = "Bitte aus der Liste wählen (OBB8).";
                }
            }
            Bedingung("zahlungsbedingung", BedingungEintrag.Zahlung, neu.Zahlungsbedingung, alt?.Zahlungsbedingung);
            Bedingung("lieferbedingung", BedingungEintrag.Lieferung, neu.Lieferbedingung, alt?.Lieferbedingung);
            if (Partnerregeln.Leer(neu.Versandart) is { } versand && Partnerregeln.Versandarten.All(v => v.Wert != versand))
            {
                fehler[$"rollen[{i}].versandart"] = "Bitte aus der Liste wählen.";
            }
            if (Partnerregeln.Leer(neu.Regelspediteur) is { } spediteur && spediteur != alt?.Regelspediteur
                && !await db.Partner.AnyAsync(x => x.Nummer == spediteur && x.Rollen.Any(r => r.Rolle == nameof(Partnerrolle.Spediteur)), ct))
            {
                fehler[$"rollen[{i}].regelspediteur"] = $"Einen Partner {spediteur} mit der Rolle Spediteur gibt es nicht.";
            }
            if (neu.UnsereKundennummer?.Trim().Length > 30)
            {
                fehler[$"rollen[{i}].unsereKundennummer"] = "Höchstens 30 Zeichen.";
            }
            if (neu.MindestbestellwertEuro is < 0m or > 9_999_999m)
            {
                fehler[$"rollen[{i}].mindestbestellwertEuro"] = "Ein Betrag von 0 bis 9.999.999 €.";
            }
            if (neu is { Rolle: Partnerrolle.Kunde, MindestauftragswertEuro: { } mindestens } && !Mindestwert.Gueltig(mindestens))
            {
                fehler[$"rollen[{i}].mindestauftragswertEuro"] = Mindestwert.Fehlertext;
            }
            if (neu.RegelLieferzeitTage is < 0 or > 365)
            {
                fehler[$"rollen[{i}].regelLieferzeitTage"] = "0 bis 365 Arbeitstage.";
            }
            if (neu.Verfahren?.Any(v => Partnerregeln.Verfahren.All(x => x.Wert != v)) == true)
            {
                fehler[$"rollen[{i}].verfahren"] = "Bitte aus der Liste wählen.";
            }
        }
    }

    /// <summary>Interessent → aktiv (bzw. angefragt → aktiv): nichts wird neu erfasst, nur geprüft, was der erste Beleg braucht.</summary>
    private static async Task<IResult> Aktivieren(Guid id, Partnerrolle rolle, Versionseingabe e, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var p = await db.Partner.Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p?.Rollen.FirstOrDefault(r => r.Rolle == rolle.ToString()) is not { } r)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (p.Version != e.Version)
        {
            return Antworten.Konflikt(Was, p.Version);
        }
        var fehlt = Fehlt(p, r, await db.Adressen.AsNoTracking().Where(a => a.PartnerId == id).ToListAsync(ct));
        if (fehlt.Count > 0)
        {
            return Antworten.Ungueltig(Was, "rollen", $"Für den Status „aktiv“ fehlt noch: {string.Join("; ", fehlt)}.");
        }
        r.Status = nameof(Rollenstatus.Aktiv);
        p.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, p, e.Version);
        return await SichernAsync(db, ct) ?? await LesenAsync(id, db, dienste, ct);
    }

    /// <summary>
    /// Löschen nur, solange der Satz nirgends gebraucht wird: keine aktive Rolle, kein Beleg (<see cref="IPartnerbezug"/>), kein Verweis
    /// anderer Partner. Sonst 409 mit dem Weg über die Sperre (Leitplanke F13).
    /// </summary>
    private static async Task<IResult> Loeschen(Guid id, int? version, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var p = await db.Partner.Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != p.Version)
        {
            return Antworten.Konflikt(Was, p.Version);
        }
        const string stattdessen = "Den Stammsatz stattdessen sperren.";
        if (p.Rollen.Any(r => r.Status == nameof(Rollenstatus.Aktiv)))
        {
            return Antworten.InVerwendung(Was, $"Partner {p.Nummer} ist aktiv. {stattdessen}", "wird nicht gelöscht");
        }
        var verwendet = new List<string>();
        foreach (var bezug in dienste.GetServices<IPartnerbezug>())
        {
            verwendet.AddRange((await bezug.VerwendungAsync([p.Nummer], ct)).GetValueOrDefault(p.Nummer) ?? []);
        }
        if (await db.Zuordnungslaeufe.AnyAsync(l => l.Status == nameof(Laufstatus.Laeuft) && l.Zeilen.Any(z => z.Partner == p.Nummer), ct))
        {
            verwendet.Add("einer gerade laufenden Zuordnung (BP09)");
        }
        verwendet.AddRange((await db.Partner.Where(x => x.Rollen.Any(r => r.Regelspediteur == p.Nummer) || x.ErsetztDurch == p.Nummer).OrderBy(x => x.Nummer).Select(x => x.Nummer).Take(5).ToListAsync(ct)).Select(n => $"Partner {n}"));
        if (verwendet.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Partner {p.Nummer} wird verwendet: {string.Join(", ", verwendet)}. {stattdessen}");
        }
        db.Partner.Remove(p);
        if (await SichernAsync(db, ct) is { } problem)
        {
            return problem;
        }
        if (dienste.GetService<IDokumentablage>() is { } ablage)
        {
            await ablage.ObjektGeloeschtAsync(PartnerDokumente.Bezug(p.Nummer), $"Partner {p.Nummer} gelöscht", ct);
        }
        return Results.NoContent();
    }

    /// <summary>Protokoll des Partners samt Adressen, Ansprechpartnern, Sperren und Vorgaben (Schlüssel <c>100001</c> bzw. <c>100001/…</c>).</summary>
    private static async Task<IResult> Aenderungen(Guid id, PartnerDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var p = await db.Partner.Where(x => x.Id == id).Select(x => new { x.Nummer, x.ErstelltAm }).FirstOrDefaultAsync(ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var mandant = db.MandantFuerFilter;
        var teil = p.Nummer + "/";
        var schluessel = await db.Aenderungen.Where(a => a.MandantNummer == mandant && a.Zeit >= p.ErstelltAm && (a.Objektschluessel == p.Nummer || a.Objektschluessel.StartsWith(teil)))
            .Select(a => new { a.Objektart, a.Objektschluessel }).Distinct().ToListAsync(ct);
        var alle = new List<AenderungAusgabe>();
        foreach (var s in schluessel)
        {
            alle.AddRange(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(s.Objektart, s.Objektschluessel, Von: p.ErstelltAm), rechte, ct));
        }
        return Results.Ok(alle.OrderByDescending(a => a.Zeit).ThenByDescending(a => a.Id).Take(200));
    }

    /// <summary>Sichert; doppelte Buchungsnummern als Meldung am Feld.</summary>
    private static async Task<IResult?> SichernAsync(PartnerDbContext db, CancellationToken ct)
    {
        try
        {
            return await Antworten.SichernAsync(db, Was, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is { } index)
        {
            return index switch
            {
                PartnerDbContext.IndexDebitor => Antworten.Ungueltig(Was, "debitorennummer", "Diese Debitorennummer hat schon ein anderer Partner."),
                PartnerDbContext.IndexKreditor => Antworten.Ungueltig(Was, "kreditorennummer", "Diese Kreditorennummer hat schon ein anderer Partner."),
                _ => Antworten.Konflikt(Was, null),
            };
        }
    }
}

/// <summary>Startwert des Kreises: höchste vorhandene Nummer im Bereich.</summary>
internal sealed class PartnerNummernbestand(PartnerDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Partnerregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        // Alle Nummern haben sechs Stellen, Text und Zahl ordnen also gleich.
        var hoechste = await db.Partner.AsNoTracking().Where(p => p.Nummer.Length == 6).MaxAsync(p => p.Nummer, ct);
        return long.TryParse(hoechste, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}

/// <summary>
/// Dokumente am Partner (Rahmenvertrag, Lieferbedingungen, Nachweise), Schlüssel = Partnernummer. Verträge nennen Konditionen: sehen nur mit
/// <c>partner.konditionen.sehen</c>, ablegen zusätzlich mit dem Recht, Partner zu ändern.
/// </summary>
internal sealed class PartnerDokumente(PartnerDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = "Partner";

    public string Modul => PartnerModule.Kennung;

    public string Objektart => Art;

    public static Objektbezug Bezug(string nummer) => new(PartnerModule.Kennung, Art, nummer);

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default)
    {
        if (!await db.Partner.AnyAsync(p => p.Nummer == schluessel, ct))
        {
            return null;
        }
        var sehen = await rechte.HatAsync(PartnerBerechtigungen.StammSehen, ct) && await rechte.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct);
        return new(schluessel, $"Partner {schluessel}", sehen, sehen && await rechte.HatAsync(PartnerBerechtigungen.StammAendern, ct));
    }
}

/// <summary>Partner für Aufgabenliste und Dokumente auflösen.</summary>
internal sealed class Objektaufloeser(PartnerDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => PartnerModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != PartnerDokumente.Art || !await rechte.HatAsync(PartnerBerechtigungen.StammSehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var code = await rechte.HatAsync(PartnerBerechtigungen.StammAendern, ct) ? "BP02" : "BP03";
        var partner = await db.Partner.AsNoTracking().Where(p => schluessel.Contains(p.Nummer)).Select(p => new { p.Nummer, p.Kurzname }).ToListAsync(ct);
        return partner.ToDictionary(p => p.Nummer, p => new Objektanzeige($"{p.Nummer} {p.Kurzname}", $"{code} {p.Nummer}"));
    }
}
