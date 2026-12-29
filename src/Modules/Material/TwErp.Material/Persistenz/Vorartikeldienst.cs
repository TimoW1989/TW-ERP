using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Kommando <see cref="IVorartikel"/>: je Kunde und Zeichnung genau ein Artikel. Gleichzeitige Aufrufe mit demselben Schlüssel
/// laufen über eine Sperre nacheinander (eine Nummer, kein zweiter Artikel); der eindeutige Index in der Datenbank ist das
/// zweite Netz, falls jemand denselben Schlüssel gerade in MM02 einträgt.
/// </summary>
internal sealed partial class Vorartikeldienst(MaterialDbContext db, IZaehleinheiten zaehleinheiten, Artikelnummern nummern, IAktuellerBenutzer benutzer, Verbindungsvorrat vorrat, IBerechtigungen rechte, IServiceProvider dienste) : IVorartikel
{
    private static readonly TimeSpan Geduld = TimeSpan.FromSeconds(30);

    public async Task<Vorartikelergebnis> AnlegenOderFindenAsync(Vorartikelauftrag auftrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        return (await AlleAnlegenOderFindenAsync([auftrag], ct))[0];
    }

    public async Task<IReadOnlyList<Vorartikelergebnis>> AlleAnlegenOderFindenAsync(IReadOnlyList<Vorartikelauftrag> auftraege, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftraege);
        // Vor der Transaktion: Der Partnerstamm braucht eine eigene Verbindung.
        (auftraege, var kundenfehler) = await MitPartnernAsync(auftraege, ct);
        var fehler = auftraege.Select(a => Pflichtfelder(a, kundenfehler)).ToList();
        if (auftraege.Count == 0 || fehler.Any(f => f.Count > 0))
        {
            return [.. fehler.Select(Abgelehnt)];
        }
        // Vor der Transaktion: Die Rechte brauchen eine eigene Verbindung.
        _mitKunden = await rechte.HatAsync(Dublettensuche.KundenRecht, ct);
        var ende = DateTime.UtcNow + Geduld;
        while (true)
        {
            // Nummernkreis und Einheiten brauchen in der Transaktion eine zweite Verbindung. Beim Warten auf die Sperre ist der Platz frei.
            using (await vorrat.BelegenAsync(ct))
            await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
            {
                // Nur versuchen, nicht warten: Wartende halten sonst alle Verbindungen, und dem Ersten fehlt die für den Nummernkreis.
                if (await SperreAsync(auftraege, ct) && await VersuchenAsync(auftraege, ct) is { } ergebnisse)
                {
                    if (ergebnisse.All(e => e.Befund != Vorartikelbefund.Abgelehnt))
                    {
                        await transaktion.CommitAsync(ct);
                    }
                    else
                    {
                        await transaktion.RollbackAsync(ct);
                        ergebnisse = [.. ergebnisse.Select(e => e.Befund == Vorartikelbefund.Abgelehnt ? e : Abgelehnt(new Dictionary<string, string>()))];
                        _nachgereicht.Clear();
                    }
                    await transaktion.DisposeAsync();
                    await DokumenteUmziehenAsync(ct);
                    return ergebnisse;
                }
            }
            if (DateTime.UtcNow > ende)
            {
                throw new TimeoutException($"Vorartikel {auftraege[0].Zeichnungsnummer}: die Zeichnung wird gerade an anderer Stelle bearbeitet.");
            }
            await Task.Delay(Random.Shared.Next(5, 40), ct);
        }
    }

    /// <summary>Alle Aufträge in der offenen Transaktion; null, wenn jemand gleichzeitig dieselben Artikel ändert (von vorn beginnen).</summary>
    private async Task<IReadOnlyList<Vorartikelergebnis>?> VersuchenAsync(IReadOnlyList<Vorartikelauftrag> auftraege, CancellationToken ct)
    {
        _nachgereicht.Clear();
        try
        {
            var ergebnisse = new List<Vorartikelergebnis>(auftraege.Count);
            foreach (var auftrag in auftraege)
            {
                ergebnisse.Add(await AusfuehrenAsync(auftrag, ct));
                // Viele Teile auf einmal: nicht bei jedem Sichern alle bisherigen erneut vergleichen.
                db.ChangeTracker.Clear();
            }
            return ergebnisse;
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException)
        {
            // Gleichzeitig in MM02 geändert bzw. Nummer importiert: von vorn mit dem neuen Stand.
            db.ChangeTracker.Clear();
            return null;
        }
    }

    public async Task<IReadOnlyList<Zeichnungstreffer>> BekannteAsync(string kunde, string? partner, IReadOnlyList<string> zeichnungsnummern, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(zeichnungsnummern);
        var schluessel = zeichnungsnummern.Select(Vorartikelregeln.Zeichnungsschluessel).ToList();
        var gesucht = schluessel.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        // Dieselbe Auflösung wie beim Anlegen, sonst nennt die Vorschau einen anderen Artikel.
        var (text, nummer) = partner is null
            ? (kunde, (await Partnerherkunft.ZumTextAsync(db, dienste.GetService<IAutomatiken>(), kunde, ct))?.Nummer)
            : await Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(kunde, partner), null, Partnerbezugsart.Kunde, ct) is var (angabe, _) ? (angabe.Text, angabe.Partner) : default;
        List<Guid> ids = [.. (await Partnerbezug.FindeAsync(db, nummer, text, gesucht, null, ct)).Values.Select(a => a.Id)];
        var artikel = ids.Count == 0 ? [] : await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => ids.Contains(a.Id)).AsSplitQuery().ToListAsync(ct);
        var infos = (await ArtikelAuskunft.InfosAsync(db, artikel, ct)).ToDictionary(i => i.Nummer, StringComparer.Ordinal);
        var treffer = artikel.ToDictionary(a => a.ZeichnungSchluessel!, a => infos[a.Nummer], StringComparer.Ordinal);
        return [.. zeichnungsnummern.Zip(schluessel, (z, s) => new Zeichnungstreffer(z, s ?? "", s is null ? null : treffer.GetValueOrDefault(s)))];
    }

    public async Task<IReadOnlyList<Teileaehnlichkeit>> AehnlicheAsync(string kunde, string? partner, IReadOnlyList<Teileangabe> teile, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(teile);
        var nummer = partner is null ? (await Partnerherkunft.ZumTextAsync(db, dienste.GetService<IAutomatiken>(), kunde, ct))?.Nummer : WerkstoffEndpunkte.Leer(partner);
        var merkmale = teile.Select(t => new Artikelmerkmale(Artikelvorlagen.Finde(t.Vorlage)?.Art ?? Artikelart.Fertigteil, t.Vorlage, t.Bezeichnung, Halbzeugform.Teil, new Masse(),
            Zeichnungsnummer: WerkstoffEndpunkte.Leer(t.Zeichnungsnummer), Partner: nummer, Kunde: Vorartikelregeln.Kundenschluessel(kunde), Indizes: string.IsNullOrWhiteSpace(t.Index) || Zeichnungsindex.IstOhne(t.Index) ? null : [t.Index.Trim()])).ToList();
        var mitKunden = await rechte.HatAsync(Dublettensuche.KundenRecht, ct);
        var treffer = await Dublettensuche.FindeAlleAsync(db, merkmale, null, mitKunden, ct);
        // Innerhalb der Liste genügt ein gemeinsamer Schlüssel zum Vergleich; bei 200 Zeilen ist jeder gegen jeden zu viel.
        var nachSchluessel = merkmale.SelectMany((m, i) => Artikeldubletten.Speicherschluessel(m).Select(k => (k, i))).ToLookup(x => x.k, x => x.i, StringComparer.Ordinal);
        return
        [
            .. merkmale.Select((m, i) => new Teileaehnlichkeit(
                [.. treffer[i].Where(d => !d.Sicher).Take(3).Select(d => Aehnlich(d, teile[i]))],
                [.. Artikeldubletten.Suchschluessel(m).SelectMany(k => nachSchluessel[k]).Where(j => j != i).Distinct().Order()
                    .Select(j => (Zeile: j, Urteil: Artikeldubletten.Vergleiche(m, merkmale[j]))).Where(x => x.Urteil is { Stufe: Dublettenstufe.Wahrscheinlich }).Take(3)
                    .Select(x => new AehnlicheZeile(x.Zeile, x.Urteil!.Grund))])),
        ];

        // Übernehmen lässt sich nur dieselbe Zeichnung beim selben Kunden: Dann wird die Zeile zum neuen Index des Artikels.
        AehnlicherArtikel Aehnlich(Dublette d, Teileangabe t)
        {
            var teil = d.NeuerIndex ? Zeichnungsteile.Aus(t.Zeichnungsnummer) : null;
            return new(d.Nachfolger?.Nummer ?? d.Nummer, d.Nachfolger?.Bezeichnung ?? d.Bezeichnung, d is { Kunde: { } k, GleicherKunde: false } ? $"{d.Grund} ({k})" : d.Grund,
                d.GleicherKunde ? d.Zeichnungsnummer : null, teil?.Index ?? teil?.Zahlindex);
        }
    }

    public async Task<string?> IndexNachreichenAsync(string artikel, string index, CancellationToken ct = default)
    {
        var neu = index?.Trim() ?? "";
        if (neu.Length is 0 or > Indexregeln.IndexMaxLaenge || Zeichnungsindex.IstOffen(neu) || Zeichnungsindex.IstOhne(neu))
        {
            return neu.Length > Indexregeln.IndexMaxLaenge ? $"Der Index darf höchstens {Indexregeln.IndexMaxLaenge} Zeichen haben." : "Den nachgereichten Index eintragen (z. B. B oder 02).";
        }
        for (var versuch = 1; ; versuch++)
        {
            var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Nummer == artikel, ct);
            if (a is null)
            {
                return $"Den Artikel {artikel} gibt es nicht.";
            }
            if (a.Indizes.All(i => !Zeichnungsindex.IstOffen(i.Index)))
            {
                if (a.Indizes.FirstOrDefault(i => string.Equals(i.Index, neu, StringComparison.OrdinalIgnoreCase)) is not { } vorhanden)
                {
                    return $"Am Artikel {artikel} ist kein Index offen; einen neuen Index legt die Arbeitsvorbereitung an.";
                }
                neu = vorhanden.Index;
                break;
            }
            neu = IndexErsetzen(db, a, neu, "Index nachgereicht");
            Antworten.NaechsteVersion(db, a, a.Version);
            a.GeaendertAm = DateTimeOffset.UtcNow;
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException ex) when (versuch < 5 && (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException))
            {
                db.ChangeTracker.Clear();
            }
        }
        // Auch beim zweiten Aufruf: War der erste zwischen Index und Dokumenten abgebrochen, holt er das nach.
        await ArtikelindexDokumente.NachgereichtAsync(dienste, artikel, neu, ct);
        return null;
    }

    public async Task<bool> FreigabeVorbereitenAsync(Freigabevorschlag vorschlag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vorschlag);
        for (var versuch = 1; ; versuch++)
        {
            var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Nummer == vorschlag.Artikel, ct);
            if (a is null || !(IndexErgaenzen(a, vorschlag) | await LueckenFuellenAsync(a, vorschlag, ct)))
            {
                db.ChangeTracker.Clear();
                return false;
            }
            Antworten.NaechsteVersion(db, a, a.Version);
            a.GeaendertAm = DateTimeOffset.UtcNow;
            try
            {
                await db.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException ex) when (versuch < 5 && (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException))
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    private static bool IndexErgaenzen(ArtikelEintrag a, Freigabevorschlag v)
    {
        if (!a.Zeichnungsteil || a.Status == nameof(Artikelstatus.Archiviert) || WerkstoffEndpunkte.Leer(v.NeuerIndex) is not { Length: <= Indexregeln.IndexMaxLaenge } index || Zeichnungsindex.IstOffen(index)
            || a.Indizes.Any(i => Zeichnungsindex.IstOffen(i.Index) || string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        a.Indizes.Add(new ArtikelIndexEintrag { Index = index, Status = Indexstatus.InArbeit, Aenderungsgrund = v.Anlass, ErstelltAm = DateTimeOffset.UtcNow });
        return true;
    }

    /// <summary>Was die Prüfungen nicht zulassen (zu lang, Gewicht 0), bleibt weg: Es war nur ein Vorschlag.</summary>
    private async Task<bool> LueckenFuellenAsync(ArtikelEintrag a, Freigabevorschlag v, CancellationToken ct)
    {
        if (a.Status != nameof(Artikelstatus.Vorartikel) || a.Gesperrt)
        {
            return false;
        }
        static string? Wenn(bool leer, string? neu, int max) => leer && WerkstoffEndpunkte.Leer(neu) is { } n && n.Length <= max ? n : null;
        var werkstoff = Wenn(a.WerkstoffId is null && a.WerkstoffText is null, v.Werkstoff, Werkstofftext.MaxLaenge);
        var oberflaeche = Wenn(a.OberflaecheText is null, v.Oberflaeche, Vorartikelregeln.OberflaecheMaxLaenge);
        var sachnummer = Wenn(a.KundenSachnummer is null, v.KundenSachnummer, Vorartikelregeln.SachnummerMaxLaenge);
        var gewicht = a.GewichtZeichnungKg is null && Vorartikelregeln.Gewichtsfehler(v.GewichtKg) is null ? v.GewichtKg : null;
        if (werkstoff is null && oberflaeche is null && sachnummer is null && gewicht is null)
        {
            return false;
        }
        var angabe = await Werkstoffangabe.ErkennenAsync(db, werkstoff, ct);
        a.WerkstoffId ??= angabe.Werkstoff?.Id;
        a.WerkstoffText ??= angabe.Text;
        a.OberflaecheText ??= oberflaeche;
        a.KundenSachnummer ??= sachnummer;
        a.GewichtZeichnungKg ??= gewicht;
        return true;
    }

    /// <summary>
    /// Kennzeichen „Index offen“ durch den Index ersetzen (nicht gesichert); gibt es ihn am Artikel schon, entfällt nur das Kennzeichen. Das Ereignis
    /// geht mit derselben Transaktion ins Ausgangsbuch.
    /// </summary>
    /// <returns>Schreibweise des Index am Artikel.</returns>
    internal static string IndexErsetzen(MaterialDbContext db, ArtikelEintrag a, string index, string grund, string? notiz = null, DateOnly? gueltigAb = null)
    {
        index = IndexErsetzen(a, a.Indizes.Single(i => Zeichnungsindex.IstOffen(i.Index)), index, grund, notiz, gueltigAb);
        db.Veroeffentlichen(new ArtikelindexNachgereicht(a.Nummer, index));
        return index;
    }

    private static string IndexErsetzen(ArtikelEintrag a, ArtikelIndexEintrag offen, string index, string grund, string? notiz, DateOnly? gueltigAb)
    {
        if (a.Indizes.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase)) is { } vorhanden)
        {
            a.Indizes.Remove(offen);
            index = vorhanden.Index;
        }
        else
        {
            (offen.Index, offen.Aenderungsgrund, offen.Aenderungsnotiz, offen.GueltigAb) = (index, grund, notiz ?? offen.Aenderungsnotiz, gueltigAb ?? offen.GueltigAb);
        }
        return index;
    }

    /// <summary>Artikel, deren „Index offen“ dieser Aufruf ersetzt hat: Ihre Dokumente ziehen nach der Transaktion um.</summary>
    private readonly List<(string Artikel, string Index)> _nachgereicht = [];

    private bool _mitKunden;

    private async Task DokumenteUmziehenAsync(CancellationToken ct)
    {
        foreach (var (artikel, index) in _nachgereicht)
        {
            await ArtikelindexDokumente.NachgereichtAsync(dienste, artikel, index, ct);
        }
        _nachgereicht.Clear();
    }

    /// <summary>Partnernummer prüfen bzw. aus einem bekannten Namen eintragen, je Kunde einmal; Meldung je unzulässiger Nummer.</summary>
    private async Task<(IReadOnlyList<Vorartikelauftrag> Auftraege, IReadOnlyDictionary<string, string> Fehler)> MitPartnernAsync(IReadOnlyList<Vorartikelauftrag> auftraege, CancellationToken ct)
    {
        var angaben = new Dictionary<(string? Text, string? Partner), Partnerangabe>();
        var fehler = new Dictionary<string, string>(StringComparer.Ordinal);
        _abgeleitet.Clear();
        foreach (var a in auftraege)
        {
            var frage = ((string?)a.Kunde, a.Partner);
            if (angaben.ContainsKey(frage))
            {
                continue;
            }
            if (a.Partner is null && await Partnerherkunft.ZumTextAsync(db, dienste.GetService<IAutomatiken>(), a.Kunde, ct) is { } bekannt)
            {
                // Gesucht wird auch nach der genannten Schreibweise; ein neuer Artikel trägt den Kurznamen des Partners.
                angaben[frage] = new(a.Kunde, bekannt.Nummer);
                _abgeleitet[bekannt.Nummer] = bekannt.Name;
                continue;
            }
            var (angabe, meldung) = await Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(a.Kunde, a.Partner), null, Partnerbezugsart.Kunde, ct);
            angaben[frage] = angabe with { Partner = angabe.Partner ?? "" };
            if (meldung is not null)
            {
                fehler[a.Kunde ?? ""] = meldung;
            }
        }
        return ([.. auftraege.Select(a => a with { Kunde = angaben[(a.Kunde, a.Partner)].Text ?? "", Partner = angaben[(a.Kunde, a.Partner)].Partner })], fehler);
    }

    /// <summary>Partner, die aus dem Namen erkannt sind: Nummer → Kurzname, für den Hinweis am Ergebnis.</summary>
    private readonly Dictionary<string, string> _abgeleitet = new(StringComparer.Ordinal);

    private static Dictionary<string, string> Pflichtfelder(Vorartikelauftrag a, IReadOnlyDictionary<string, string> kundenfehler)
    {
        var fehler = new Dictionary<string, string>();
        if (kundenfehler.TryGetValue(a.Kunde, out var meldung))
        {
            fehler["kunde"] = meldung;
        }
        Werkstoffregeln.Text(fehler, "kunde", "Der Kunde", a.Kunde, Vorartikelregeln.KundeMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "zeichnungsnummer", "Die Zeichnungsnummer", a.Zeichnungsnummer, Artikelregeln.TextMaxLaenge, pflicht: true);
        if (!fehler.ContainsKey("zeichnungsnummer") && Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer) is null)
        {
            fehler["zeichnungsnummer"] = "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        Werkstoffregeln.Text(fehler, "index", "Der Zeichnungsindex", a.Index, Indexregeln.IndexMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "bezeichnung", "Die Bezeichnung", a.Bezeichnung, Artikelregeln.BezeichnungMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "kundenSachnummer", "Die Kunden-Sachnummer", a.KundenSachnummer, Vorartikelregeln.SachnummerMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "werkstoff", "Der Werkstoff", a.Werkstoff, Werkstofftext.MaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "oberflaeche", "Die Oberfläche", a.Oberflaeche, Vorartikelregeln.OberflaecheMaxLaenge, pflicht: false);
        if (Vorartikelregeln.Gewichtsfehler(a.GewichtKg) is { } gewicht)
        {
            fehler["gewichtKg"] = gewicht;
        }
        if (Artikelvorlagen.Finde(a.Vorlage) is not { } vorlage)
        {
            fehler["vorlage"] = string.IsNullOrWhiteSpace(a.Vorlage) ? "Das Verfahren fehlt (z. B. Drehteil)." : $"Die Vorlage „{a.Vorlage}“ gibt es nicht.";
        }
        else if (!Artikelvorlagen.Vorartikelfaehig(vorlage))
        {
            fehler["vorlage"] = $"{vorlage.Bezeichnung} ist kein Zeichnungsteil; einen Vorartikel gibt es für Fertigteile und Baugruppen.";
        }
        return fehler;
    }

    private static Vorartikelergebnis Abgelehnt(IReadOnlyDictionary<string, string> fehler) => new(Vorartikelbefund.Abgelehnt, null, null, null, [], fehler);

    /// <summary>Alle Zeichnungen sperren (ohne Kunde: ein Name und eine Partnernummer können denselben meinen) oder keine: Fehlt eine, gibt das Ende der Transaktion die übrigen wieder frei.</summary>
    private Task<bool> SperreAsync(IReadOnlyList<Vorartikelauftrag> auftraege, CancellationToken ct) => SperreAsync(auftraege.Select(a => Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer)), ct);

    private async Task<bool> SperreAsync(IEnumerable<string?> zeichnungen, CancellationToken ct)
    {
        var schluessel = zeichnungen.Select(z => string.Join('|', db.Schema, "vorartikel", db.MandantFuerFilter, z))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return await db.Database.SqlQuery<bool>($"SELECT bool_and(pg_try_advisory_xact_lock(hashtextextended(k, 0))) AS \"Value\" FROM unnest({schluessel}) AS k").SingleAsync(ct);
    }

    private async Task<Vorartikelergebnis> AusfuehrenAsync(Vorartikelauftrag auftrag, CancellationToken ct)
    {
        var partner = WerkstoffEndpunkte.Leer(auftrag.Partner);
        var zeichnung = Vorartikelregeln.Zeichnungsschluessel(auftrag.Zeichnungsnummer)!;
        var treffer = (await Partnerbezug.FindeAsync(db, partner, auftrag.Kunde, [zeichnung], null, ct)).GetValueOrDefault(zeichnung);
        var hinweise = await FremdeAsync(db, Vorartikelregeln.Kundenschluessel(auftrag.Kunde), partner, zeichnung, treffer?.Id, _mitKunden, ct);
        if (treffer is null)
        {
            if (partner is not null && _abgeleitet.TryGetValue(partner, out var name))
            {
                hinweise.Add($"Kunde zugeordnet: Partner {partner} {name}.");
            }
            return await AnlegenAsync(auftrag, hinweise, ct);
        }
        if (partner is not null && treffer.Partner is null)
        {
            hinweise.Add($"Artikel {treffer.Nummer} nennt den Kunden noch als Text; zuordnen lässt er sich in BP09.");
        }
        return await FindenAsync(await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).SingleAsync(a => a.Id == treffer.Id, ct), auftrag, hinweise, ct);
    }

    private async Task<Vorartikelergebnis> AnlegenAsync(Vorartikelauftrag auftrag, List<string> hinweise, CancellationToken ct)
    {
        var vorlage = Artikelvorlagen.Finde(auftrag.Vorlage)!;
        var werkstoff = await Werkstoffangabe.ErkennenAsync(db, auftrag.Werkstoff, ct);
        var eingabe = new ArtikelEingabe(null, auftrag.Bezeichnung, vorlage.Art, werkstoff.Werkstoff?.Nummer, null, Basiseinheit: vorlage.Basiseinheit, Zeichnungsteil: true,
            Zeichnungsnummer: auftrag.Zeichnungsnummer, Zeichnungsindex: Index(auftrag), Vorlage: vorlage.Kennung, Kunde: auftrag.Kunde, KundenSachnummer: auftrag.KundenSachnummer, Partner: auftrag.Partner ?? "");
        var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct), eingabe, null, ct, vorartikel: true);
        if (fehler.Count > 0)
        {
            return Abgelehnt(fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var a = new ArtikelEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = await nummern.NaechsteAsync(plan!.Art, ct),
            Status = nameof(Artikelstatus.Vorartikel),
            AngefragtAm = jetzt,
            ErstelltAm = jetzt,
            ErfasstVon = benutzer.Id,
            WerkstoffText = werkstoff.Text,
            OberflaecheText = WerkstoffEndpunkte.Leer(auftrag.Oberflaeche),
            GewichtZeichnungKg = auftrag.GewichtKg,
            Version = 1,
        };
        ArtikelEndpunkte.Uebernehmen(a, plan, jetzt, indexFreigeben: false);
        db.Artikel.Add(a);
        await db.SaveChangesAsync(ct);
        if (werkstoff.Hinweis is { } hinweis)
        {
            hinweise.Add(hinweis);
        }
        return new(Vorartikelbefund.Angelegt, a.Nummer, a.Indizes.Single().Index, a.Status, hinweise, new Dictionary<string, string>())
        {
            Werkstoffvorschlaege = Werkstoffangabe.Ausgabe(werkstoff.Vorschlaege),
        };
    }

    /// <summary>„Offen“ in jeder Schreibweise ist das Kennzeichen.</summary>
    private static string Index(Vorartikelauftrag a) => Zeichnungsindex.IstOffen(a.Index) ? Zeichnungsindex.Offen : Zeichnungsindex.IstOhne(a.Index) ? Zeichnungsindex.Ohne : a.Index.Trim();

    private async Task<Vorartikelergebnis> FindenAsync(ArtikelEintrag a, Vorartikelauftrag auftrag, List<string> hinweise, CancellationToken ct)
    {
        var befund = Vorartikelbefund.Gefunden;
        var jetzt = DateTimeOffset.UtcNow;
        var index = Index(auftrag);
        var zeile = a.Indizes.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase));
        if (!Zeichnungsindex.IstOffen(index) && a.Indizes.FirstOrDefault(i => Zeichnungsindex.IstOffen(i.Index)) is not null)
        {
            index = IndexErsetzen(db, a, index, "Anfrage");
            _nachgereicht.Add((a.Nummer, index));
            hinweise.Add($"Bisher war der Index offen; er ist jetzt {index}.");
            befund = Vorartikelbefund.IndexErgaenzt;
            zeile = a.Indizes.First(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase));
        }
        if (zeile is null)
        {
            zeile = new ArtikelIndexEintrag { Index = index, Status = Indexstatus.InArbeit, Aenderungsgrund = "Anfrage", ErstelltAm = jetzt };
            a.Indizes.Add(zeile);
            befund = Vorartikelbefund.IndexErgaenzt;
        }
        else if (zeile.Status == Indexstatus.Gesperrt)
        {
            hinweise.Add($"Index {zeile.Index} ist gesperrt: {zeile.Sperrgrund}");
        }
        if (a.Status == nameof(Artikelstatus.Archiviert))
        {
            a.Status = nameof(Artikelstatus.Vorartikel);
            befund = Vorartikelbefund.Reaktiviert;
        }
        var angabe = await Werkstoffangabe.ErkennenAsync(db, auftrag.Werkstoff, ct);
        var zugeordnet = a.WerkstoffId is { } w ? await db.Werkstoffe.AsNoTracking().FirstOrDefaultAsync(x => x.Id == w, ct) : null;
        if (befund != Vorartikelbefund.Gefunden)
        {
            a.GeaendertAm = jetzt;
            Antworten.NaechsteVersion(db, a, a.Version);
            await db.SaveChangesAsync(ct);
        }
        // Wiederholanfrage: zählt für den Archivvorschlag, ist aber keine Änderung am Artikel (keine neue Version, kein Protokoll).
        if (await db.Artikel.Where(x => x.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AngefragtAm, jetzt), ct) == 0)
        {
            // Gerade gelöscht: von vorn, dann entsteht er neu.
            throw new DbUpdateConcurrencyException();
        }
        return new(befund, a.Nummer, zeile.Index, a.Status, hinweise, new Dictionary<string, string>())
        {
            Gesperrt = a.Gesperrt,
            Sperrgrund = a.Sperrgrund,
            Abweichungen = Abweichungen(a, zugeordnet, auftrag, angabe),
            Werkstoffvorschlaege = zugeordnet is null ? Werkstoffangabe.Ausgabe(await Werkstoffangabe.VorschlaegeAsync(db, a.WerkstoffText, ct)) : [],
        };
    }

    /// <summary>
    /// Was die Anfrage anders angibt als der Artikel. Leere Angaben zählen nicht: wer nichts einträgt, sagt nichts über das Teil.
    /// Übernehmen lässt sich ein Wert nur am offenen, nicht gesperrten Vorartikel, das Verfahren nur innerhalb der Artikelart.
    /// </summary>
    private static List<Vorartikelabweichung> Abweichungen(ArtikelEintrag a, WerkstoffEintrag? zugeordnet, Vorartikelauftrag auftrag, Werkstoffangabe angabe)
    {
        var offen = a.Status == nameof(Artikelstatus.Vorartikel) && !a.Gesperrt;
        var abweichungen = new List<Vorartikelabweichung>();
        if ((angabe.Text ?? angabe.Werkstoff?.Nummer) is { } wert && !angabe.Entspricht(zugeordnet, a.WerkstoffText))
        {
            var vorhanden = zugeordnet is null ? a.WerkstoffText
                : Werkstoffangabe.Klartext(zugeordnet) + (Werkstofftext.Zustand(a.WerkstoffText, Werkstoffangabe.Namen(zugeordnet)) is { Length: > 0 } zustand ? $", {zustand}" : "");
            abweichungen.Add(new("werkstoff", vorhanden, angabe.Text ?? Werkstoffangabe.Klartext(angabe.Werkstoff!), wert, offen));
        }
        var vorlage = Artikelvorlagen.Finde(auftrag.Vorlage)!;
        if (vorlage.Kennung != a.Vorlage)
        {
            abweichungen.Add(new("vorlage", Artikelvorlagen.Finde(a.Vorlage)?.Bezeichnung, vorlage.Bezeichnung, vorlage.Kennung, offen && vorlage.Art.ToString() == a.Art));
        }
        void Text(string feld, string? vorhanden, string? neu)
        {
            if (WerkstoffEndpunkte.Leer(neu) is { } n && !string.Equals(vorhanden, n, StringComparison.OrdinalIgnoreCase))
            {
                abweichungen.Add(new(feld, vorhanden, n, n, offen));
            }
        }
        Text("kundenSachnummer", a.KundenSachnummer, auftrag.KundenSachnummer);
        Text("bezeichnung", a.Bezeichnung, auftrag.Bezeichnung);
        Text("oberflaeche", a.OberflaecheText, auftrag.Oberflaeche);
        if (auftrag.GewichtKg is { } kg && kg != a.GewichtZeichnungKg)
        {
            abweichungen.Add(new("gewicht", a.GewichtZeichnungKg is { } bisher ? Gewicht(bisher) : null, Gewicht(kg), kg.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture), offen));
        }
        return abweichungen;
    }

    private static string Gewicht(decimal kg) => kg.ToString("#,##0.######", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " kg";

    /// <summary>
    /// Vorartikel berichtigen: nur genannte Angaben ändern sich. Es gelten dieselben Prüfungen wie beim Ändern in MM02, auch die
    /// Dublettenprüfung auf Kunde und Zeichnung. Rechte und Status prüft der Aufrufer.
    /// </summary>
    internal async Task<(Dictionary<string, string> Fehler, List<string> Hinweise)> BerichtigenAsync(ArtikelEintrag a, VorartikelBerichtigung b, CancellationToken ct)
    {
        var bisher = a.WerkstoffId is { } id ? await db.Werkstoffe.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct) : null;
        var werkstoff = bisher?.Nummer;
        var text = a.WerkstoffText;
        var fehler = new Dictionary<string, string>();
        var hinweise = new List<string>();
        if (b.Werkstoff is not null)
        {
            Werkstoffregeln.Text(fehler, "werkstoff", "Der Werkstoff", b.Werkstoff, Werkstofftext.MaxLaenge, pflicht: false);
            var angabe = await Werkstoffangabe.ErkennenAsync(db, b.Werkstoff, ct);
            // Nennt der neue Text den schon zugeordneten Werkstoff (nur der Zustand ist anders), bleibt die Zuordnung.
            werkstoff = angabe.Werkstoff?.Nummer ?? (bisher is not null && Werkstofftext.Zustand(angabe.Text, Werkstoffangabe.Namen(bisher)) is not null ? bisher.Nummer : null);
            text = angabe.Text;
            if (angabe.Hinweis is { } hinweis)
            {
                hinweise.Add(hinweis);
            }
        }
        if (WerkstoffEndpunkte.Leer(b.WerkstoffNummer) is { } nummer)
        {
            werkstoff = nummer;
        }
        if (b.Kunde is not null && string.IsNullOrWhiteSpace(b.Kunde))
        {
            fehler["kunde"] = "Der Kunde fehlt.";
        }
        if (b.Zeichnungsnummer is not null && Vorartikelregeln.Zeichnungsschluessel(b.Zeichnungsnummer) is null)
        {
            fehler["zeichnungsnummer"] = string.IsNullOrWhiteSpace(b.Zeichnungsnummer) ? "Die Zeichnungsnummer fehlt." : "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        Werkstoffregeln.Text(fehler, "oberflaeche", "Die Oberfläche", b.Oberflaeche, Vorartikelregeln.OberflaecheMaxLaenge, pflicht: false);
        if (Vorartikelregeln.Gewichtsfehler(b.GewichtKg) is { } gewicht)
        {
            fehler["gewichtKg"] = gewicht;
        }
        var e = Artikelpruefung.EingabeAus(a, werkstoff);
        e = e with
        {
            Kunde = b.Kunde ?? e.Kunde,
            Partner = b.Partner,
            Zeichnungsnummer = b.Zeichnungsnummer ?? e.Zeichnungsnummer,
            Bezeichnung = b.Bezeichnung ?? e.Bezeichnung,
            Vorlage = b.Vorlage ?? e.Vorlage,
            KundenSachnummer = b.KundenSachnummer ?? e.KundenSachnummer,
        };
        if (werkstoff != bisher?.Nummer)
        {
            // Sorte, Farbe und die Vorschläge daraus gehören zum alten Werkstoff.
            e = e with { Sorte = null, Farbe = null, Rezyklat = null, Chargenpflichtig = null };
        }
        var (weitere, plan) = await Artikelpruefung.PruefeAsync(db, await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct), e, a, ct);
        foreach (var (feld, meldung) in weitere)
        {
            fehler.TryAdd(feld, meldung);
        }
        if (fehler.Count > 0)
        {
            return (fehler, hinweise);
        }
        ArtikelEndpunkte.Uebernehmen(a, plan!, DateTimeOffset.UtcNow, indexFreigeben: false);
        a.WerkstoffText = text;
        a.OberflaecheText = b.Oberflaeche is null ? a.OberflaecheText : WerkstoffEndpunkte.Leer(b.Oberflaeche);
        a.GewichtZeichnungKg = b.GewichtKg ?? a.GewichtZeichnungKg;
        hinweise.AddRange(await FremdeAsync(db, a.KundeSchluessel, a.Partner, a.ZeichnungSchluessel, a.Id, await rechte.HatAsync(Dublettensuche.KundenRecht, ct), ct));
        return (fehler, hinweise);
    }

    /// <summary>Hinweise auf dieselbe Zeichnungsnummer bei anderen Kunden oder ohne Kunden (kein Treffer der Dublettenprüfung).</summary>
    /// <param name="mitKunden">Darf der Aufrufer Kundennamen sehen (<see cref="Dublettensuche.KundenRecht"/>)?</param>
    internal static async Task<List<string>> FremdeAsync(MaterialDbContext db, string? kunde, string? partner, string? zeichnung, Guid? eigener, bool mitKunden, CancellationToken ct)
    {
        var id = eigener ?? Guid.Empty;
        var fremde = zeichnung is null
            ? []
            : await db.Artikel.AsNoTracking().Where(a => a.ZeichnungSchluessel == zeichnung && a.Id != id && (a.KundeSchluessel == null || a.KundeSchluessel != kunde) && (partner == null || a.Partner == null || a.Partner != partner))
                .OrderBy(a => a.Nummer).Take(5).Select(a => new { a.Nummer, a.Bezeichnung, a.Kunde }).ToListAsync(ct);
        return [.. fremde.Select(f => $"Gleiche Zeichnungsnummer {(f.Kunde is null ? "ohne Kunden" : mitKunden ? $"bei {f.Kunde}" : "bei einem anderen Kunden")}: Artikel {f.Nummer} {f.Bezeichnung}.")];
    }
}
