using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Verträge <see cref="IKundenAuskunft"/>, <see cref="ILieferantenAuskunft"/> und <see cref="IPartnerverzeichnis"/>; ersetzte Sätze löst sie auf.</summary>
internal sealed class PartnerAuskunft(PartnerDbContext db) : IKundenAuskunft, ILieferantenAuskunft, IPartnerverzeichnis
{
    /// <summary>So viele Ersetzungen hintereinander folgt die Auskunft; mehr ist ein Pflegefehler.</summary>
    private const int MaxErsetzungen = 10;

    public async Task<Partnerstammsatz?> LesenAsync(string nummer, Partnerbezugsart bezug, CancellationToken ct = default) =>
        await FindeAsync(nummer, ct) is { } p && p.Rollen.Any(r => ZuordnungEndpunkte.Passt(r.Rolle, bezug))
            ? new(p.Nummer, p.Kurzname, (await SperrenAsync(p.Id, ct)).Contains(Sperrart.Stammsatzsperre))
            : null;

    public async Task<Partnerstammsatz?> MitNamenAsync(string text, Partnerbezugsart bezug, CancellationToken ct = default)
    {
        var gesucht = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        var schluessel = Namensform.Schluessel(text);
        if (schluessel.Length == 0)
        {
            return null;
        }
        // Der Namensschlüssel grenzt über den Index ein; Kurzname und Name können sich unterscheiden, dann hilft die Suchspalte.
        var falten = Namensform.Falten(text).Trim();
        var kandidaten = await PartnerEndpunkte.OhneGesperrte(db, db.Partner.AsNoTracking()).Where(p => p.Namensschluessel == schluessel || p.Suche.Contains(falten))
            .Select(p => new { p.Nummer, p.Kurzname, Rollen = p.Rollen.Select(r => r.Rolle).ToList() }).ToListAsync(ct);
        var treffer = kandidaten.Where(p => string.Equals(p.Kurzname.ToUpperInvariant(), gesucht, StringComparison.Ordinal) && p.Rollen.Exists(r => ZuordnungEndpunkte.Passt(r, bezug))).Take(2).ToList();
        return treffer.Count == 1 ? new(treffer[0].Nummer, treffer[0].Kurzname, false) : null;
    }

    public static DateOnly Heute() => Betriebsuhr.Heute();

    /// <summary>Heute wirksame Sperren.</summary>
    public static IQueryable<SperreEintrag> WirksameSperren(PartnerDbContext db)
    {
        var heute = Heute();
        return db.Sperren.AsNoTracking().Where(s => s.AufgehobenAm == null && (s.Bis == null || s.Bis >= heute));
    }

    async Task<KundeInfo?> IKundenAuskunft.LesenAsync(string nummer, CancellationToken ct)
    {
        if (await FindeAsync(nummer, ct) is not { } p || p.Rollen.FirstOrDefault(r => r.Rolle == nameof(Partnerrolle.Kunde)) is not { } rolle)
        {
            return null;
        }
        var adressen = await db.Adressen.AsNoTracking().Where(a => a.PartnerId == p.Id && !a.NichtMehrVerwenden).OrderBy(a => a.Nummer).ToListAsync(ct);
        return new(p.Nummer, p.Nummer == nummer ? null : nummer, p.Name, p.Name2, p.Kurzname, Enum.Parse<Rollenstatus>(rolle.Status), await SperrenAsync(p.Id, ct),
            p.Land, Laender.Sprache(p.Sprache, p.Land), p.Waehrung, Info(Vorbelegt(adressen, Adressart.Rechnung)), Info(Vorbelegt(adressen, Adressart.Liefer)),
            await ZahlungAsync(rolle.Zahlungsbedingung, ct), await LieferungAsync(rolle.Lieferbedingung, ct), WirksamerSteuerfall(p)?.ToString(), p.UstIdNr,
            new(Mindestwert.Wirksam(rolle.MindestauftragswertEuro, await EinstellungEndpunkte.StandardAsync(db, ct)), rolle.MindestauftragswertEuro is null ? Mindestwertherkunft.Standard : Mindestwertherkunft.Kunde),
            await FruehereNummernAsync(p.Nummer, ct))
        {
            Ansprechpartner = await AnsprechpartnerAsync(p.Id, ct),
            BetreuerId = p.BetreuerId,
            Betreuer = p.Betreuer,
        };
    }

    async Task<LieferantInfo?> ILieferantenAuskunft.LesenAsync(string nummer, CancellationToken ct)
    {
        if (await FindeAsync(nummer, ct) is not { } p)
        {
            return null;
        }
        var rollen = p.Rollen.Where(r => r.Rolle != nameof(Partnerrolle.Kunde)).OrderBy(r => Enum.Parse<Partnerrolle>(r.Rolle)).ToList();
        if (rollen.Count == 0)
        {
            return null;
        }
        return new(p.Nummer, p.Nummer == nummer ? null : nummer, p.Name, p.Kurzname, rollen.ToDictionary(r => Enum.Parse<Partnerrolle>(r.Rolle), r => Enum.Parse<Rollenstatus>(r.Status)),
            await SperrenAsync(p.Id, ct), p.Land, Laender.Sprache(p.Sprache, p.Land), p.Waehrung, [.. rollen.SelectMany(r => PartnerEndpunkte.Liste(r.Verfahren)).Distinct()],
            rollen.Select(r => r.RegelLieferzeitTage).FirstOrDefault(t => t is not null),
            await ZahlungAsync(rollen.Select(r => r.Zahlungsbedingung).FirstOrDefault(z => z is not null), ct),
            await LieferungAsync(rollen.Select(r => r.Lieferbedingung).FirstOrDefault(l => l is not null), ct),
            rollen.Select(r => r.MindestbestellwertEuro).FirstOrDefault(m => m is not null));
    }

    Task<IReadOnlyList<Partnertreffer>> IKundenAuskunft.SucheAsync(string text, int max, CancellationToken ct) => SucheAsync(text, [Partnerrolle.Kunde], max, ct);

    Task<IReadOnlyList<Partnertreffer>> ILieferantenAuskunft.SucheAsync(string text, Partnerrolle? rolle, int max, CancellationToken ct) =>
        SucheAsync(text, rolle is { } r ? [r] : [Partnerrolle.Lieferant, Partnerrolle.Fremdbearbeiter, Partnerrolle.Spediteur], max, ct);

    /// <summary>Mehr zeigt die Auskunft nicht; ab hier sagt die Übereinstimmung nichts mehr.</summary>
    private const int MaxAbsender = 3;

    public async Task<IReadOnlyList<AbsenderKunde>> ZumAbsenderAsync(string? adresse, IReadOnlyList<string> firmen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(firmen);
        var kunden = PartnerEndpunkte.OhneGesperrte(db, db.Partner.AsNoTracking()).Where(p => p.Rollen.Any(r => r.Rolle == nameof(Partnerrolle.Kunde)));
        async Task<List<AbsenderKunde>> Treffer(IQueryable<PartnerEintrag> abfrage, bool genau, string grund)
        {
            var liste = await abfrage.OrderBy(p => p.Nummer).Take(MaxAbsender).Select(p => new { p.Nummer, p.Kurzname }).ToListAsync(ct);
            return liste.ConvertAll(p => new AbsenderKunde(p.Nummer, p.Kurzname, genau && liste.Count == 1, grund));
        }
        var mail = adresse?.Trim();
        if (Kontaktform.IstEMail(mail))
        {
            var muster = Suchtext.Muster(mail!)[1..^1];
            var genau = await Treffer(kunden.Where(p => (p.EMail != null && EF.Functions.ILike(p.EMail, muster, "\\"))
                || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && k.AnonymisiertAm == null && k.EMail != null && EF.Functions.ILike(k.EMail, muster, "\\"))), true, "Die Mailadresse steht im Kundenstamm.");
            if (genau.Count > 0)
            {
                return genau;
            }
        }
        if (Kontaktform.Domaene(mail) is { } domaene)
        {
            var gleiche = await Treffer(kunden.Where(p => p.EMailDomaene == domaene || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && k.EMailDomaene == domaene)), false, "Die Firmendomäne der Mailadresse passt.");
            if (gleiche.Count > 0)
            {
                return gleiche;
            }
        }
        var schluessel = firmen.Take(MaxAbsender).Select(Namensform.Schluessel).Where(s => s.Length >= 3).Distinct().ToList();
        return schluessel.Count == 0 ? [] : await Treffer(kunden.Where(p => schluessel.Contains(p.Namensschluessel)), false, "Der Firmenname passt.");
    }

    async Task<Vorhabenbefund> IKundenAuskunft.PruefeAsync(string nummer, Vorhaben vorhaben, CancellationToken ct) =>
        await FindeAsync(nummer, ct) is { } p && p.Rollen.Any(r => r.Rolle == nameof(Partnerrolle.Kunde))
            ? Sperrregel.Pruefe(vorhaben, await SperrenAsync(p.Id, ct))
            : new(vorhaben, Zulaessigkeit.Gesperrt, $"Den Kunden {nummer} gibt es für diesen Mandanten nicht.");

    async Task<Vorhabenbefund> ILieferantenAuskunft.PruefeAsync(string nummer, Vorhaben vorhaben, CancellationToken ct) =>
        await FindeAsync(nummer, ct) is { } p && p.Rollen.Any(r => r.Rolle != nameof(Partnerrolle.Kunde))
            ? Sperrregel.Pruefe(vorhaben, await SperrenAsync(p.Id, ct))
            : new(vorhaben, Zulaessigkeit.Gesperrt, $"Den Lieferanten {nummer} gibt es für diesen Mandanten nicht.");

    public async Task<IReadOnlyList<WirksameVorgabe>> VorgabenAsync(Kundenbezug bezug, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(bezug);
        return await FindeAsync(bezug.Kunde, ct) is { } p ? (await VorgabenAsync(p.Id, bezug, ct)).Wirksam : [];
    }

    /// <summary>Wirksame Vorgaben und Adressen mit strengerer Rezyklatvorgabe, wenn der Bezug keine Adresse nennt.</summary>
    internal async Task<(IReadOnlyList<WirksameVorgabe> Wirksam, IReadOnlyList<string> Strenger)> VorgabenAsync(Guid partner, Kundenbezug bezug, CancellationToken ct)
    {
        var zeilen = (await db.Vorgaben.AsNoTracking().Where(v => v.PartnerId == partner).ToListAsync(ct)).ConvertAll(Zeile);
        var adressen = await AdressnamenAsync(db, partner, ct);
        var tag = bezug.Stichtag ?? Heute();
        return ([.. Vorgaben.Wirksam(zeilen, bezug.Lieferadresse, bezug.Artikel, tag).Select(z => new WirksameVorgabe(z.Art, z.Wert, Vorgaben.Werttext(z.Art, z.Wert), z.Zusatz,
                Vorgaben.Geltung(z), Herkunft(z.Lieferadresse, z.Artikel, adressen), z.GueltigAb, z.Quelle))],
            bezug.Lieferadresse is null ? [.. Vorgaben.StrengereAdressen(zeilen, bezug.Artikel, tag).Select(a => Herkunft(a, null, adressen))] : []);
    }

    public static Vorgabezeile Zeile(VorgabeEintrag v) => new(Enum.Parse<Vorgabeart>(v.Art), v.Wert, v.Zusatz, v.Lieferadresse, v.Artikel, v.GueltigAb, v.Quelle);

    public static async Task<Dictionary<int, string>> AdressnamenAsync(PartnerDbContext db, Guid partner, CancellationToken ct) =>
        (await db.Adressen.AsNoTracking().Where(a => a.PartnerId == partner).ToListAsync(ct)).ToDictionary(a => a.Nummer, a => a.Bezeichnung ?? a.Ort ?? "");

    public static string Herkunft(int? lieferadresse, string? artikel, Dictionary<int, string> adressen) =>
        artikel is not null ? $"für Artikel {artikel}"
        : lieferadresse is { } a ? $"für Lieferadresse {a} {adressen.GetValueOrDefault(a)}".TrimEnd()
        : "vom Kunden";

    /// <summary>Partner zur Nummer, Ersetzungen aufgelöst; null, wenn es ihn nicht gibt.</summary>
    internal async Task<PartnerEintrag?> FindeAsync(string? nummer, CancellationToken ct)
    {
        var gesehen = new HashSet<string>(StringComparer.Ordinal);
        while (nummer is not null && gesehen.Add(nummer) && gesehen.Count <= MaxErsetzungen)
        {
            var gesucht = nummer;
            var p = await db.Partner.AsNoTracking().Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Nummer == gesucht, ct);
            if (p?.ErsetztDurch is null)
            {
                return p;
            }
            nummer = p.ErsetztDurch;
        }
        return null;
    }

    /// <summary>Alle Nummern, deren Satz (auch über andere) durch diesen ersetzt ist.</summary>
    private async Task<IReadOnlyList<string>> FruehereNummernAsync(string nummer, CancellationToken ct)
    {
        List<string> gefunden = [];
        List<string> offen = [nummer];
        for (var stufe = 0; offen.Count > 0 && stufe < MaxErsetzungen; stufe++)
        {
            var ziele = offen;
            offen = [.. (await db.Partner.AsNoTracking().Where(p => p.ErsetztDurch != null && ziele.Contains(p.ErsetztDurch)).OrderBy(p => p.Nummer).Select(p => p.Nummer).ToListAsync(ct))
                .Where(n => n != nummer && !gefunden.Contains(n))];
            gefunden.AddRange(offen);
        }
        return gefunden;
    }

    public static Steuerfall? WirksamerSteuerfall(PartnerEintrag p) =>
        p.Steuerfall is { } s ? Enum.Parse<Steuerfall>(s) : UstIdNr.Steuerfallvorschlag(p.Land, p.UstIdNr);

    /// <summary>Adresse der Art, sonst die Hauptadresse.</summary>
    public static AdresseEintrag? Vorbelegt(IReadOnlyList<AdresseEintrag> adressen, Adressart art)
    {
        AdresseEintrag? Zu(Adressart a) => adressen.Where(x => x.Art == a.ToString() && !x.NichtMehrVerwenden).OrderByDescending(x => x.Vorgabe).ThenBy(x => x.Nummer).FirstOrDefault();
        return Zu(art) ?? Zu(Adressart.Haupt);
    }

    private async Task<IReadOnlyList<Sperrart>> SperrenAsync(Guid partner, CancellationToken ct) =>
        [.. (await WirksameSperren(db).Where(s => s.PartnerId == partner).Select(s => s.Art).ToListAsync(ct)).Select(Enum.Parse<Sperrart>).Order()];

    private async Task<IReadOnlyList<Partnertreffer>> SucheAsync(string text, IReadOnlyList<Partnerrolle> rollen, int max, CancellationToken ct)
    {
        var namen = rollen.Select(r => r.ToString()).ToList();
        var gefunden = Partnersuche.Filtern(db, PartnerEndpunkte.OhneGesperrte(db, db.Partner.AsNoTracking()), text, kontakte: false, konditionen: false)
            .Where(p => p.Rollen.Any(r => namen.Contains(r.Rolle)));
        var treffer = await (Partnersuche.NachTreffer(db, text) is { } ordne ? ordne(gefunden) : gefunden.OrderBy(p => p.Name).ThenBy(p => p.Nummer)).Take(Math.Clamp(max, 1, 100)).Include(p => p.Rollen).ToListAsync(ct);
        return [.. treffer.Select(p => new Partnertreffer(p.Nummer, p.Name, p.Plz, p.Ort, p.Rollen.ToDictionary(r => Enum.Parse<Partnerrolle>(r.Rolle), r => Enum.Parse<Rollenstatus>(r.Status))))];
    }

    private async Task<IReadOnlyList<AnsprechpartnerInfo>> AnsprechpartnerAsync(Guid partner, CancellationToken ct) =>
        [.. (await db.Ansprechpartner.AsNoTracking().Where(a => a.PartnerId == partner && !a.Inaktiv && a.AnonymisiertAm == null).ToListAsync(ct))
            .Select(a => new AnsprechpartnerInfo(a.Nummer, a.Name, a.Telefon ?? a.Mobil, a.EMail, a.Sprache, PartnerEndpunkte.Liste(a.VorgabeFuer).Contains(nameof(Empfangsbeleg.Angebot))))
            .OrderByDescending(a => a.VorgabeAngebot).ThenBy(a => a.Nummer)];

    private async Task<ZahlungsbedingungInfo?> ZahlungAsync(string? schluessel, CancellationToken ct) =>
        schluessel is not null && await db.Bedingungen.AsNoTracking().FirstOrDefaultAsync(b => b.Art == BedingungEintrag.Zahlung && b.Schluessel == schluessel, ct) is { } b
            ? new(b.Schluessel, b.Bezeichnung, b.TageNetto ?? 0, b.SkontoProzent, b.SkontoTage) { Belegtext = b.Belegtext, BelegtextEn = b.BelegtextEn }
            : null;

    private async Task<LieferbedingungInfo?> LieferungAsync(string? schluessel, CancellationToken ct) =>
        schluessel is not null && await db.Bedingungen.AsNoTracking().FirstOrDefaultAsync(b => b.Art == BedingungEintrag.Lieferung && b.Schluessel == schluessel, ct) is { } b
            ? new(b.Schluessel, b.Bezeichnung, b.Ort) { Belegtext = b.Belegtext, BelegtextEn = b.BelegtextEn }
            : null;

    private static AdresseInfo? Info(AdresseEintrag? a) =>
        a is null ? null : new(a.Nummer, a.Bezeichnung, a.Empfaenger, a.Strasse, a.Zusatz, a.Plz, a.Ort, a.Land, a.Anlieferzeiten, a.Fahrerhinweis);
}

/// <summary>Vertrag <see cref="IKundenRezyklatpruefung"/>: wählt die wirksame Vorgabe und fragt damit die Rezyklatprüfung des Materials.</summary>
internal sealed class KundenRezyklatpruefung(PartnerAuskunft auskunft, IRezyklatPruefung? material = null, IChargenAuskunft? chargen = null) : IKundenRezyklatpruefung
{
    public async Task<Kundenrezyklatbefund> PruefeChargeAsync(Kundenbezug bezug, string charge, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(bezug);
        if (bezug.Artikel is null && chargen is not null)
        {
            bezug = bezug with { Artikel = (await chargen.LesenAsync([charge], ct)).SingleOrDefault()?.Artikel };
        }
        return await PruefeAsync(bezug, (m, a) => m.PruefeChargeAsync(charge, a, ct), ct);
    }

    public Task<Kundenrezyklatbefund> PruefeArtikelAsync(Kundenbezug bezug, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(bezug);
        ArgumentException.ThrowIfNullOrEmpty(bezug.Artikel);
        return PruefeAsync(bezug, (m, a) => m.PruefeArtikelAsync(bezug.Artikel, a, ct), ct);
    }

    private async Task<Kundenrezyklatbefund> PruefeAsync(Kundenbezug bezug, Func<IRezyklatPruefung, Abnehmer, Task<Rezyklatbefund>> pruefe, CancellationToken ct)
    {
        Kundenrezyklatbefund Nein(string grund) => new(bezug.Kunde, false, 0m, grund, [], null, null);
        // Unbekannt heißt nie „zulässig“.
        if (await auskunft.FindeAsync(bezug.Kunde, ct) is not { } p || p.Rollen.All(r => r.Rolle != nameof(Partnerrolle.Kunde)))
        {
            return Nein($"Den Kunden {bezug.Kunde} gibt es für diesen Mandanten nicht.");
        }
        if (material is null)
        {
            return Nein("Das Modul Material ist nicht installiert; der Regeneratanteil lässt sich nicht prüfen.");
        }
        var (wirksam, strenger) = await auskunft.VorgabenAsync(p.Id, bezug, ct);
        var vorgabe = wirksam.FirstOrDefault(v => v.Art == Vorgabeart.Rezyklat);
        var gesperrt = vorgabe?.Wert == Vorgaben.RezyklatGesperrt;
        var befund = await pruefe(material, new Abnehmer(p.Nummer, $"{p.Nummer} {p.Kurzname}", gesperrt ? Rezyklatvorgabe.KeinRezyklat : Rezyklatvorgabe.Keine));
        return new(p.Nummer, befund.Zulaessig, befund.AnteilProzent, befund.Begruendung, befund.Ursachen, vorgabe,
            strenger.Count == 0 ? null : $"Kein Regenerat gilt {string.Join(", ", strenger)}. Vor der Lieferung mit der Lieferadresse prüfen.");
    }
}
