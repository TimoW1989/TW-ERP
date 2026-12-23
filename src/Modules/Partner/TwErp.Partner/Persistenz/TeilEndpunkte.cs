using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>
/// Adressen, Ansprechpartner und Sperren eines Partners. Jede Zeile sichert für sich mit eigener Version; der Kopf bleibt unberührt, damit ein
/// offenes Formular nicht in einen Konflikt läuft. Antwort ist immer der ganze Partner.
/// </summary>
internal static class TeilEndpunkte
{
    public static void MapTeile(this RouteGroupBuilder api)
    {
        api.MapPost("/{id:guid}/adressen", (Guid id, AdresseEingabe e, PartnerDbContext db, IServiceProvider d, CancellationToken ct) => AdresseSichernAsync(id, null, e, db, d, ct)).Berechtigung(PartnerBerechtigungen.StammAendern);
        api.MapPut("/{id:guid}/adressen/{adresse:guid}", (Guid id, Guid adresse, AdresseEingabe e, PartnerDbContext db, IServiceProvider d, CancellationToken ct) => AdresseSichernAsync(id, adresse, e, db, d, ct))
            .Berechtigung(PartnerBerechtigungen.StammAendern);

        // Wer Ansprechpartner nicht sieht, ändert auch keine.
        api.MapPost("/{id:guid}/ansprechpartner", (Guid id, AnsprechpartnerEingabe e, PartnerDbContext db, IServiceProvider d, CancellationToken ct) => PersonSichernAsync(id, null, e, db, d, ct))
            .Berechtigung(PartnerBerechtigungen.StammAendern).Berechtigung(PartnerBerechtigungen.AnsprechpartnerSehen);
        api.MapPut("/{id:guid}/ansprechpartner/{person:guid}", (Guid id, Guid person, AnsprechpartnerEingabe e, PartnerDbContext db, IServiceProvider d, CancellationToken ct) => PersonSichernAsync(id, person, e, db, d, ct))
            .Berechtigung(PartnerBerechtigungen.StammAendern).Berechtigung(PartnerBerechtigungen.AnsprechpartnerSehen);
        api.MapPost("/{id:guid}/ansprechpartner/{person:guid}/anonymisieren", Anonymisieren).Berechtigung(PartnerBerechtigungen.StammLoeschen);

        api.MapPost("/{id:guid}/sperren", Sperren).Berechtigung(PartnerBerechtigungen.SperreSetzen);
        api.MapPost("/{id:guid}/sperren/{sperre:guid}/aufheben", Aufheben).Berechtigung(PartnerBerechtigungen.SperreSetzen);
    }

    /// <summary>
    /// Beginnt eine Transaktion und sperrt die Zeile des Partners: gleichzeitige Änderungen an seinen Teilen laufen nacheinander (laufende
    /// Nummern, genau eine Vorgabe je Adressart). Null, wenn es den Partner im Mandanten nicht gibt.
    /// </summary>
    internal static async Task<(PartnerEintrag? Partner, IDbContextTransaction Transaktion)> SperreZeileAsync(PartnerDbContext db, Guid id, CancellationToken ct)
    {
        var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + db.Schema + "\".partner WHERE id = {0} AND mandant_nummer = {1} FOR UPDATE";
        await db.Database.ExecuteSqlRawAsync(sql, [id, db.MandantFuerFilter], ct);
        return (await db.Partner.Include(p => p.Rollen).FirstOrDefaultAsync(p => p.Id == id, ct), transaktion);
    }

    // ---------- Adressen ----------

    public static AdresseAusgabe Ausgabe(AdresseEintrag a) => new(a.Id, a.Nummer, Enum.Parse<Adressart>(a.Art), a.Bezeichnung, a.Empfaenger, a.Strasse, a.Zusatz, a.Plz, a.Ort, a.Land, a.Anlieferzeiten, a.Fahrerhinweis,
        a.RechnungsEMail, a.ERechnungKennung, a.Vorgabe, a.NichtMehrVerwenden, a.Version);

    public static Dictionary<string, string> Pruefe(AdresseEingabe e)
    {
        var fehler = new Dictionary<string, string>();
        void Laenge(string feld, string? wert, int max)
        {
            if (wert?.Trim().Length > max)
            {
                fehler[feld] = $"Höchstens {max} Zeichen.";
            }
        }
        if (e.Art is null)
        {
            fehler["art"] = "Die Art der Adresse fehlt.";
        }
        if (Laender.Finde(e.Land) is null)
        {
            fehler["land"] = "Bitte ein Land aus der Liste wählen.";
        }
        if (Partnerregeln.Leer(e.Ort) is null)
        {
            fehler["ort"] = "Der Ort fehlt.";
        }
        if (e.Land == Laender.Inland && Partnerregeln.Leer(e.Plz) is { } plz && !(plz.Length == 5 && plz.All(char.IsAsciiDigit)))
        {
            fehler["plz"] = "Eine deutsche PLZ hat fünf Ziffern.";
        }
        if (Partnerregeln.Leer(e.RechnungsEMail) is { } mail && !Kontaktform.IstEMail(mail))
        {
            fehler["rechnungsEMail"] = PartnerEndpunkte.EMailFehler;
        }
        Laenge("bezeichnung", e.Bezeichnung, Partnerregeln.OrtMaxLaenge);
        Laenge("empfaenger", e.Empfaenger, Partnerregeln.NameMaxLaenge);
        Laenge("strasse", e.Strasse, Partnerregeln.StrasseMaxLaenge);
        Laenge("zusatz", e.Zusatz, Partnerregeln.StrasseMaxLaenge);
        Laenge("plz", e.Plz, Partnerregeln.PlzMaxLaenge);
        Laenge("ort", e.Ort, Partnerregeln.OrtMaxLaenge);
        Laenge("anlieferzeiten", e.Anlieferzeiten, Partnerregeln.HinweisMaxLaenge);
        Laenge("fahrerhinweis", e.Fahrerhinweis, Partnerregeln.HinweisMaxLaenge);
        Laenge("rechnungsEMail", e.RechnungsEMail, Partnerregeln.KontaktMaxLaenge);
        Laenge("eRechnungKennung", e.ERechnungKennung, 50);
        return fehler;
    }

    /// <summary>Angaben ohne Vorgabe und laufende Nummer.</summary>
    public static void Uebernehmen(AdresseEintrag a, AdresseEingabe e, DateTimeOffset jetzt)
    {
        a.Art = e.Art!.Value.ToString();
        a.Bezeichnung = Partnerregeln.Leer(e.Bezeichnung);
        a.Empfaenger = Partnerregeln.Leer(e.Empfaenger);
        a.Strasse = Partnerregeln.Leer(e.Strasse);
        a.Zusatz = Partnerregeln.Leer(e.Zusatz);
        a.Plz = Partnerregeln.Leer(e.Plz);
        a.Ort = Partnerregeln.Leer(e.Ort);
        a.Land = e.Land!;
        a.Anlieferzeiten = Partnerregeln.Leer(e.Anlieferzeiten);
        a.Fahrerhinweis = Partnerregeln.Leer(e.Fahrerhinweis);
        a.RechnungsEMail = Partnerregeln.Leer(e.RechnungsEMail);
        a.ERechnungKennung = Partnerregeln.Leer(e.ERechnungKennung);
        a.NichtMehrVerwenden = e.NichtMehrVerwenden;
        a.GeaendertAm = jetzt;
    }

    /// <summary>PLZ und Ort für Liste und Suche am Kopf.</summary>
    public static void OrtMerken(PartnerEintrag p, AdresseEintrag? a)
    {
        p.Plz = a?.Plz;
        p.Ort = a?.Ort;
        p.Ortschluessel = Dublettensuche.Ortschluessel(a?.Ort);
    }

    private static async Task<IResult> AdresseSichernAsync(Guid id, Guid? adresse, AdresseEingabe e, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        const string was = "Adresse";
        var (plz, ort) = Partnerregeln.TrennePlz(e.Plz, e.Ort);
        e = e with { Plz = plz, Ort = ort, Land = Partnerregeln.Leer(e.Land)?.ToUpperInvariant() ?? Laender.Inland };
        var (p, transaktion) = await SperreZeileAsync(db, id, ct);
        await using var _ = transaktion;
        if (p is null)
        {
            return Antworten.NichtGefunden(PartnerEndpunkte.Was, id);
        }
        var alle = await db.Adressen.Where(x => x.PartnerId == id).OrderBy(x => x.Nummer).ToListAsync(ct);
        var a = alle.Find(x => x.Id == adresse);
        if (a is null && adresse is { } gesucht)
        {
            return Antworten.NichtGefunden(was, gesucht);
        }
        if (a is not null && a.Version != e.Version)
        {
            return Antworten.Konflikt(was, a.Version);
        }
        if (a is not null && !await dienste.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct))
        {
            e = e with { RechnungsEMail = a.RechnungsEMail, ERechnungKennung = a.ERechnungKennung };
        }
        var fehler = Pruefe(e);
        if (e is { Art: Adressart.Haupt, NichtMehrVerwenden: false } && alle.Exists(x => x.Id != adresse && x.Art == nameof(Adressart.Haupt) && !x.NichtMehrVerwenden))
        {
            fehler["art"] = "Es gibt schon eine Hauptadresse. Diese ändern oder erst auf „nicht mehr verwenden“ setzen.";
        }
        if (a is not null && a.Art != e.Art?.ToString() && await db.Vorgaben.AnyAsync(v => v.PartnerId == id && v.Lieferadresse == a.Nummer, ct))
        {
            fehler["art"] = "Für diese Lieferadresse gibt es Kundenvorgaben; ihre Art bleibt.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(was, fehler);
        }

        var jetzt = DateTimeOffset.UtcNow;
        var neu = a is null;
        if (a is null)
        {
            a = new AdresseEintrag { Id = Guid.CreateVersion7(), PartnerId = id, PartnerNummer = p.Nummer, Nummer = ++p.Adresszaehler, ErstelltAm = jetzt, Version = 1 };
            alle.Add(a);
        }
        else
        {
            Antworten.NaechsteVersion(db, a, e.Version);
        }
        var alteArt = a.Art;
        Uebernehmen(a, e, jetzt);

        // Je Art genau eine Vorgabe unter den verwendeten Adressen: die gewählte, sonst die bisherige, sonst die erste.
        List<AdresseEintrag?> vorgaben = [.. new[] { alteArt, a.Art }.Where(x => x.Length > 0).Distinct().Select(art =>
        {
            var verwendet = alle.Where(x => x.Art == art && !x.NichtMehrVerwenden).ToList();
            return verwendet.Find(x => x == a && e.Vorgabe) ?? verwendet.Find(x => x.Vorgabe) ?? verwendet.FirstOrDefault();
        })];
        var weg = alle.Where(x => x.Vorgabe && !vorgaben.Contains(x) && (x.Art == alteArt || x.Art == a.Art)).ToList();
        if (weg.Count > 0)
        {
            // Erst wegnehmen und sichern, dann setzen: sonst stünden zwischendurch zwei Vorgaben im eindeutigen Index.
            weg.ForEach(x => x.Vorgabe = false);
            if (await Antworten.SichernAsync(db, was, ct) is { } problem)
            {
                return problem;
            }
        }
        foreach (var x in vorgaben.OfType<AdresseEintrag>())
        {
            x.Vorgabe = true;
        }
        if (neu)
        {
            db.Adressen.Add(a);
        }
        OrtMerken(p, alle.Where(x => !x.NichtMehrVerwenden).OrderByDescending(x => x.Art == nameof(Adressart.Haupt)).ThenBy(x => x.Nummer).FirstOrDefault());
        if (await Antworten.SichernAsync(db, was, ct) is { } fehlgeschlagen)
        {
            return fehlgeschlagen;
        }
        await transaktion.CommitAsync(ct);
        return await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    // ---------- Ansprechpartner ----------

    public static AnsprechpartnerAusgabe Ausgabe(AnsprechpartnerEintrag a) => new(a.Id, a.Nummer, a.Name, [.. PartnerEndpunkte.Liste(a.Aufgaben).Select(Enum.Parse<Kontaktaufgabe>)], a.Telefon, a.Mobil, a.EMail, a.Sprache,
        a.Adresse, [.. PartnerEndpunkte.Liste(a.VorgabeFuer).Select(Enum.Parse<Empfangsbeleg>)], a.Bemerkung, a.Inaktiv, a.AnonymisiertAm, a.Version);

    public static void Uebernehmen(AnsprechpartnerEintrag a, AnsprechpartnerEingabe e, string land, DateTimeOffset jetzt)
    {
        a.Name = Partnerregeln.Leer(e.Name)!;
        a.Aufgaben = PartnerEndpunkte.Verkettet(e.Aufgaben);
        a.Telefon = Partnerregeln.Leer(e.Telefon);
        a.Mobil = Partnerregeln.Leer(e.Mobil);
        a.EMail = Partnerregeln.Leer(e.EMail);
        a.Sprache = Partnerregeln.Leer(e.Sprache);
        a.Adresse = e.Adresse;
        a.VorgabeFuer = e.Inaktiv ? null : PartnerEndpunkte.Verkettet(e.VorgabeFuer);
        a.Bemerkung = Partnerregeln.Leer(e.Bemerkung);
        a.Inaktiv = e.Inaktiv;
        a.Telefonschluessel = Kontaktform.Telefonschluessel(a.Telefon, land);
        a.Mobilschluessel = Kontaktform.Telefonschluessel(a.Mobil, land);
        a.EMailDomaene = Kontaktform.Domaene(a.EMail);
        a.GeaendertAm = jetzt;
    }

    internal static Dictionary<string, string> Pruefe(AnsprechpartnerEingabe e, IReadOnlyCollection<int> adressen)
    {
        var fehler = new Dictionary<string, string>();
        void Laenge(string feld, string? wert, int max)
        {
            if (wert?.Trim().Length > max)
            {
                fehler[feld] = $"Höchstens {max} Zeichen.";
            }
        }
        if (Partnerregeln.Leer(e.Name) is null)
        {
            fehler["name"] = "Der Name fehlt.";
        }
        Laenge("name", e.Name, Partnerregeln.NameMaxLaenge);
        foreach (var (feld, wert) in new[] { ("telefon", e.Telefon), ("mobil", e.Mobil) })
        {
            if (Partnerregeln.Leer(wert) is { } t && !Kontaktform.IstTelefon(t))
            {
                fehler[feld] = PartnerEndpunkte.TelefonFehler;
            }
            Laenge(feld, wert, Partnerregeln.TelefonMaxLaenge);
        }
        if (Partnerregeln.Leer(e.EMail) is { } mail && !Kontaktform.IstEMail(mail))
        {
            fehler["eMail"] = PartnerEndpunkte.EMailFehler;
        }
        Laenge("eMail", e.EMail, Partnerregeln.KontaktMaxLaenge);
        Laenge("bemerkung", e.Bemerkung, Partnerregeln.HinweisMaxLaenge);
        if (Partnerregeln.Leer(e.Sprache) is { } s && Laender.Sprachen.All(x => x.Kennung != s))
        {
            fehler["sprache"] = "Bitte eine Sprache aus der Liste wählen.";
        }
        if (e.Adresse is { } nr && !adressen.Contains(nr))
        {
            fehler["adresse"] = $"Eine Adresse {nr} hat dieser Partner nicht.";
        }
        return fehler;
    }

    private static async Task<IResult> PersonSichernAsync(Guid id, Guid? person, AnsprechpartnerEingabe e, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        const string was = "Ansprechpartner";
        var (p, transaktion) = await SperreZeileAsync(db, id, ct);
        await using var _ = transaktion;
        if (p is null)
        {
            return Antworten.NichtGefunden(PartnerEndpunkte.Was, id);
        }
        var alle = await db.Ansprechpartner.Where(x => x.PartnerId == id).ToListAsync(ct);
        var a = alle.Find(x => x.Id == person);
        if (a is null && person is { } gesucht)
        {
            return Antworten.NichtGefunden(was, gesucht);
        }
        if (a is not null && a.Version != e.Version)
        {
            return Antworten.Konflikt(was, a.Version);
        }
        if (a?.AnonymisiertAm is not null)
        {
            return Antworten.InVerwendung(was, "Der Ansprechpartner ist anonymisiert und lässt sich nicht mehr ändern. Bitte einen neuen anlegen.", "ist anonymisiert");
        }
        var fehler = Pruefe(e, await db.Adressen.Where(x => x.PartnerId == id).Select(x => x.Nummer).ToListAsync(ct));
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (a is null)
        {
            a = new AnsprechpartnerEintrag { Id = Guid.CreateVersion7(), PartnerId = id, PartnerNummer = p.Nummer, Nummer = ++p.Personenzaehler, ErstelltAm = jetzt, Version = 1 };
            db.Ansprechpartner.Add(a);
        }
        else
        {
            Antworten.NaechsteVersion(db, a, e.Version);
        }
        Uebernehmen(a, e, p.Land, jetzt);
        // Je Beleg ein Empfänger: die neue Vorgabe löst die bisherige ab.
        var belege = PartnerEndpunkte.Liste(a.VorgabeFuer);
        foreach (var x in alle.Where(x => x != a && PartnerEndpunkte.Liste(x.VorgabeFuer).Intersect(belege).Any()))
        {
            x.VorgabeFuer = PartnerEndpunkte.Verkettet(PartnerEndpunkte.Liste(x.VorgabeFuer).Except(belege).Select(Enum.Parse<Empfangsbeleg>));
            Antworten.NaechsteVersion(db, x, x.Version);
        }
        if (await Antworten.SichernAsync(db, was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    /// <summary>
    /// Löscht die Angaben zur Person samt ihren Werten im Änderungsprotokoll und lässt die laufende Nummer stehen, damit Verweise alter Belege
    /// nicht ins Leere zeigen. Nicht umkehrbar. Ob eine Aufbewahrungsfrist entgegensteht, entscheidet der Mensch, nicht das System.
    /// </summary>
    private static async Task<IResult> Anonymisieren(Guid id, Guid person, Versionseingabe e, PartnerDbContext db, Protokollschalter protokoll, IServiceProvider dienste, CancellationToken ct)
    {
        const string was = "Ansprechpartner";
        var a = await db.Ansprechpartner.FirstOrDefaultAsync(x => x.Id == person && x.PartnerId == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(was, person);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(was, a.Version);
        }
        var mandant = db.MandantFuerFilter;
        var schluessel = a.Protokollschluessel;
        foreach (var zeile in await db.Aenderungen.Where(x => x.MandantNummer == mandant && x.Objektart == was && x.Objektschluessel == schluessel).ToListAsync(ct))
        {
            var felder = JsonSerializer.Deserialize<List<AenderungFeld>>(zeile.Aenderungen, JsonSerializerOptions.Web) ?? [];
            zeile.Aenderungen = JsonSerializer.Serialize(felder.Select(f => f.Berechtigung == PartnerBerechtigungen.AnsprechpartnerSehen ? f with { Alt = null, Neu = null } : f), JsonSerializerOptions.Web);
        }
        var jetzt = DateTimeOffset.UtcNow;
        Uebernehmen(a, new AnsprechpartnerEingabe("Anonymisiert", null, null, null, null, Inaktiv: true), "", jetzt);
        a.AnonymisiertAm = jetzt;
        Antworten.NaechsteVersion(db, a, e.Version);
        Aenderungsprotokoll.Hinweis(db, was, schluessel, "Angaben zur Person gelöscht (anonymisiert)");
        // Sonst schriebe das Protokoll die gelöschten Werte gerade noch einmal mit.
        var vorher = protokoll.Aus;
        protokoll.Aus = true;
        try
        {
            if (await Antworten.SichernAsync(db, was, ct) is { } problem)
            {
                return problem;
            }
        }
        finally
        {
            protokoll.Aus = vorher;
        }
        return await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    // ---------- Sperren ----------

    private static async Task<IResult> Sperren(Guid id, SperreEingabe e, PartnerDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        const string was = "Sperre";
        var (p, transaktion) = await SperreZeileAsync(db, id, ct);
        await using var _ = transaktion;
        if (p is null)
        {
            return Antworten.NichtGefunden(PartnerEndpunkte.Was, id);
        }
        var heute = PartnerAuskunft.Heute();
        var text = Partnerregeln.Leer(e.Sperrtext);
        var nachfolger = Partnerregeln.Leer(e.ErsetztDurch);
        List<Partnerrolle> rollen = [.. p.Rollen.Select(r => Enum.Parse<Partnerrolle>(r.Rolle))];
        var fehler = new Dictionary<string, string>();
        if (e.Art is not { } art)
        {
            fehler["art"] = "Die Art der Sperre fehlt.";
            art = default;
        }
        else if (!Sperrregel.Passt(art, rollen))
        {
            fehler["art"] = art == Sperrart.Bestellsperre ? "Eine Bestellsperre gibt es nur für Lieferanten, Fremdbearbeiter und Spediteure." : $"Eine {art} gibt es nur für Kunden.";
        }
        if (e.Sperrgrund is null)
        {
            fehler["sperrgrund"] = "Der Sperrgrund fehlt.";
        }
        else if (e.Sperrgrund == Sperrgrundart.Sonstiges && text is null)
        {
            fehler["sperrtext"] = "Zum Grund „Sonstiges“ bitte einen Text angeben.";
        }
        if (text?.Length > Sperrregel.TextMaxLaenge)
        {
            fehler["sperrtext"] = $"Höchstens {Sperrregel.TextMaxLaenge} Zeichen.";
        }
        if (e.Bis < heute)
        {
            fehler["bis"] = "Das Ende der Sperre liegt in der Vergangenheit.";
        }
        if (nachfolger is not null)
        {
            var folge = art == Sperrart.Stammsatzsperre ? await new PartnerAuskunft(db).FindeAsync(nachfolger, ct) : null;
            fehler.TryAdd("ersetztDurch", art != Sperrart.Stammsatzsperre ? "Einen Nachfolger gibt es nur bei gesperrtem Stammsatz."
                : folge is null ? $"Den Partner {nachfolger} gibt es für diesen Mandanten nicht."
                : folge.Id == p.Id ? "Ein Partner kann nicht (auch nicht über andere) durch sich selbst ersetzt werden." : "");
            if (fehler["ersetztDurch"].Length == 0)
            {
                fehler.Remove("ersetztDurch");
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(was, fehler);
        }

        var jetzt = DateTimeOffset.UtcNow;
        var name = art.ToString();
        if (await db.Sperren.FirstOrDefaultAsync(s => s.PartnerId == id && s.Art == name && s.AufgehobenAm == null, ct) is { } bisher)
        {
            if (Sperrregel.Wirksam(bisher.Bis, false, heute))
            {
                return Antworten.InVerwendung(was, $"{Sperrregel.Text(art)}: Diese Sperre ist schon gesetzt. Zum Ändern erst aufheben.", "gibt es schon");
            }
            (bisher.AufgehobenAm, bisher.AufgehobenVon, bisher.Aufhebungsgrund) = (jetzt, benutzer.Name, "abgelaufen");
            Antworten.NaechsteVersion(db, bisher, bisher.Version);
            await db.SaveChangesAsync(ct);
        }
        db.Sperren.Add(new SperreEintrag
        {
            Id = Guid.CreateVersion7(),
            PartnerId = id,
            PartnerNummer = p.Nummer,
            Art = name,
            Sperrgrund = e.Sperrgrund!.Value.ToString(),
            Sperrtext = text,
            Bis = e.Bis,
            GesetztVon = benutzer.Name,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        });
        if (nachfolger is not null)
        {
            p.ErsetztDurch = nachfolger;
        }
        if (rollen.Contains(Partnerrolle.Kunde))
        {
            db.Veroeffentlichen(new KundeGesperrt(p.Nummer, name, e.Bis));
        }
        if (await Antworten.SichernAsync(db, was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    private static async Task<IResult> Aufheben(Guid id, Guid sperre, Grundeingabe e, PartnerDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        const string was = "Sperre";
        var (p, transaktion) = await SperreZeileAsync(db, id, ct);
        await using var _ = transaktion;
        var s = p is null ? null : await db.Sperren.FirstOrDefaultAsync(x => x.Id == sperre && x.PartnerId == id && x.AufgehobenAm == null, ct);
        if (s is null)
        {
            return Antworten.NichtGefunden(was, sperre);
        }
        if (s.Version != e.Version)
        {
            return Antworten.Konflikt(was, s.Version);
        }
        if (Grundfehler(e.Grund) is { } fehler)
        {
            return Antworten.Ungueltig(was, "grund", fehler);
        }
        s.AufgehobenAm = s.GeaendertAm = DateTimeOffset.UtcNow;
        s.AufgehobenVon = benutzer.Name;
        s.Aufhebungsgrund = e.Grund!.Trim();
        Antworten.NaechsteVersion(db, s, e.Version);
        if (s.Art == nameof(Sperrart.Stammsatzsperre))
        {
            p!.ErsetztDurch = null;
        }
        if (p!.Rollen.Any(r => r.Rolle == nameof(Partnerrolle.Kunde)))
        {
            db.Veroeffentlichen(new KundeEntsperrt(p.Nummer, s.Art));
        }
        if (await Antworten.SichernAsync(db, was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    internal static string? Grundfehler(string? grund) =>
        Partnerregeln.Leer(grund) is not { } g ? "Der Grund fehlt." : g.Length > Partnerregeln.GrundMaxLaenge ? $"Höchstens {Partnerregeln.GrundMaxLaenge} Zeichen." : null;

    internal static Task<bool> HatAsync(this IServiceProvider dienste, string schluessel, CancellationToken ct) =>
        ((IBerechtigungen)dienste.GetService(typeof(IBerechtigungen))!).HatAsync(schluessel, ct);
}
