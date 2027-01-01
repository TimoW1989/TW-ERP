using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Gemeinsames der Aufgaben zum Auftrag. Kein Text nennt einen Preis: Lesen kann ihn jeder, der den Auftrag sieht.</summary>
internal static class Auftragsaufgaben
{
    public const int TextMax = 500;

    /// <summary>Frühester Wunschtermin, der noch nicht zugesagt ist, sonst der früheste überhaupt.</summary>
    /// <remarks>Bei einer offenen Änderung zählt zuerst, was sie wünscht.</remarks>
    public static DateOnly? Bedarf(AuftragEintrag a) => (a.Antrag is { } x ? Bedarf(Antragswerte.Aus(x.Werte).Positionen.Where(w => w.Storno is null).SelectMany(w => w.Einteilungen)) : null) ?? Bedarf(a.Einteilungen);

    private static DateOnly? Bedarf(IEnumerable<EinteilungEintrag> alle)
    {
        var offen = alle.Where(t => !t.Erledigt).ToList();
        return offen.Where(t => t.BestaetigterTermin is null).Min(t => t.Wunschtermin) ?? offen.Min(t => t.Wunschtermin);
    }

    public static string Kurz(string text) => text.Length <= TextMax ? text : text[..(TextMax - 2)] + " …";
}

/// <summary>Automatik „Aufträge zur Klärung melden“: genau eine Aufgabe je Auftrag an die Arbeitsvorbereitung, mit allem, was dort offen ist (Konzept Auftrag, 7).</summary>
internal sealed class Klaerungsaufgabe(Auftragsdienst dienst, Klaerungsdienst klaerung) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.klaerung.melden", "Aufträge zur Klärung melden",
        "Legt der Arbeitsvorbereitung je Auftrag eine Aufgabe an, solange dort etwas offen ist: Termin, Artikelfreigabe, Zeichnungsindex, Pflichtangaben oder Erstmuster. Ist alles geklärt, erledigt sie sich selbst.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; in VA05 zeigt der Filter „wartet auf Arbeitsvorbereitung“ die Aufträge weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.klaerung.offen", "Auftrag klären", AuftragEintrag.Objektart, AuftragBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "bei der Arbeitsvorbereitung nichts mehr offen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var auftraege = await dienst.ErfassteAsync(schluessel, ct);
        var lagen = await klaerung.LagenAsync(auftraege, ct);
        var geaendert = (await dienst.MitAntragAsync(schluessel, ct)).Where(a => a.Antrag!.WartetAuf == Wartestelle.Arbeitsvorbereitung)
            .Select(a => new Aufgabensoll(a.Nummer, $"aenderung:{a.Antrag!.Nummer}:{a.Antrag.Warenstand[..12]}", Auftragsaufgaben.Kurz($"{a.Kunde} {(a.Antrag.Storno ? "storniert" : "ändert")} einen bestätigten Auftrag. Bitte den Stand der Fertigung nennen; die Änderung steht am Auftrag."),
                Titel: a.Antrag.Storno ? "Storno: Stand nennen" : "Stand der Fertigung nennen", Bedarf: Auftragsaufgaben.Bedarf(a)));
        return [.. geaendert, .. auftraege.Where(a => lagen[a.Id].AvOffen).Select(a => new Aufgabensoll(a.Nummer, "klaeren", Auftragsaufgaben.Kurz($"{a.Kunde}, {(a.Positionen.Count == 1 ? "1 Position" : $"{a.Positionen.Count} Positionen")}. {string.Join(" ", lagen[a.Id].Av.Select(o => o.Text))}"),
            Titel: lagen[a.Id].Av.All(o => o.Feld == "termin") ? "Termin zusagen" : null, Bedarf: Auftragsaufgaben.Bedarf(a)))];
    }
}

/// <summary>Automatik „An unbestätigte Aufträge erinnern“: Der Betreuer erfährt, dass die Arbeitsvorbereitung fertig ist, etwas fragt, ein Auftrag liegen bleibt oder der Kunde eine geänderte Bestätigung noch nicht hat.</summary>
internal sealed class Bestaetigungsaufgabe(Auftragsdienst dienst, Klaerungsdienst klaerung, IServiceProvider dienste) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.bestaetigung.erinnern", "An unbestätigte Aufträge erinnern",
        "Legt dem Betreuer eine Aufgabe an, wenn die Arbeitsvorbereitung mit einem Auftrag fertig ist, etwas fragt, eine Freigabe zurückkommt, ein Auftrag nach einem Arbeitstag noch nicht bestätigt ist oder die Auftragsbestätigung nach einer Änderung oder einem Storno noch nicht versendet ist. Bestätigt und versendet wird immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; die Aufträge stehen weiter in VA05.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.bestaetigung.offen", "Auftrag bestätigen", AuftragEintrag.Objektart, AuftragBerechtigungen.Bestaetigen, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "der Auftrag bestätigt, die Auftragsbestätigung versendet ist oder der Auftrag woanders liegt",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var auftraege = await dienst.ErfassteAsync(schluessel, ct);
        var lagen = await klaerung.LagenAsync(auftraege, ct);
        List<Aufgabensoll> soll = [];
        foreach (var a in auftraege)
        {
            var lage = lagen[a.Id];
            // Eine Rückfrage wartet auf den Vertrieb, auch wenn an anderen Positionen noch die Arbeitsvorbereitung dran ist.
            var (anlass, text) = lage.Fragen.Count > 0 ? ("rueckfrage", $"Die Arbeitsvorbereitung hat eine Rückfrage zu Position {string.Join(", ", lage.Fragen.Order())}. Sie steht am Auftrag.")
                : lage.Wartet(a.WartetAufFreigabe) != Wartestelle.Vertrieb ? (null, "")
                : a.Zurueckgegeben ? ("rueckgabe", $"{a.RueckgabeVon} hat die Freigabe zurückgegeben. Der Grund steht am Auftrag.")
                : AvWarDran(a) ? ("bestaetigen", "Die Arbeitsvorbereitung ist fertig. Der Auftrag lässt sich prüfen und bestätigen.")
                : await LiegtAsync(a, ct) ? ("bestaetigen", $"Erfasst am {Auftragsregeln.Tag(Tag(a.ErstelltAm))} und noch nicht bestätigt.") : (null, "");
            if (anlass is not null)
            {
                soll.Add(new(a.Nummer, anlass, Auftragsaufgaben.Kurz($"{a.Kunde}. {text}"), Person: a.BetreuerId,
                    Titel: anlass switch { "rueckfrage" => "Rückfrage beantworten", "rueckgabe" => "Freigabe zurückgegeben", _ => null }, Bedarf: Auftragsaufgaben.Bedarf(a)));
            }
        }
        // Was der Vertrieb gerade erst eingetragen hat, muss ihm niemand melden; erst eine Antwort bringt den Antrag zurück.
        soll.AddRange((await dienst.MitAntragAsync(schluessel, ct)).Where(a => a.Antrag is { WartetAuf: Wartestelle.Vertrieb } x && (x.StandVon ?? x.FreigabeVon) is not null)
            .Select(a => new Aufgabensoll(a.Nummer, $"aenderung:{a.Antrag!.Nummer}", Auftragsaufgaben.Kurz($"{a.Kunde}. Die Rückmeldung zur Änderung ist da. Sie lässt sich prüfen und bestätigen."), Person: a.BetreuerId, Titel: "Änderung bestätigen", Bedarf: Auftragsaufgaben.Bedarf(a))));
        // Je Version ein Anlass: Eine neue Fassung ist auch dann zu versenden, wenn jemand die Aufgabe zur alten von Hand erledigt hat.
        soll.AddRange((await dienst.UnversendetGeaenderteAsync(schluessel, ct)).Select(a => (Auftrag: a, Version: a.Bestaetigungen.Max(b => b.Nummer)))
            .Select(x => new Aufgabensoll(x.Auftrag.Nummer, $"versenden:{x.Version}", Auftragsaufgaben.Kurz($"{x.Auftrag.Kunde}. Version {x.Version} der Auftragsbestätigung ist ausgegeben, aber noch nicht versendet. Bitte dem Kunden schicken und am Auftrag „Versendet“ melden."),
                Person: x.Auftrag.BetreuerId, Titel: "Auftragsbestätigung versenden", Bedarf: Auftragsaufgaben.Bedarf(x.Auftrag))));
        return soll;
    }

    private static bool AvWarDran(AuftragEintrag a) => a.Einteilungen.Any(t => t.ZugesagtVon is not null) || a.Klaerungspunkte.Any(k => k is { Erledigt: true, Art: Klaerungsart.Erstmuster or Klaerungsart.Fremdleistung });

    private static DateOnly Tag(DateTimeOffset zeit) => DateOnly.FromDateTime(zeit.LocalDateTime);

    private async Task<bool> LiegtAsync(AuftragEintrag a, CancellationToken ct)
    {
        var faellig = dienste.GetService<IBetriebskalender>() is { } k ? await k.ArbeitstagAsync(Tag(a.ErstelltAm), 1, ct) : Terminregel.MontagBisFreitag(Tag(a.ErstelltAm), 1);
        return faellig <= Auftragsdienst.Heute();
    }
}

/// <summary>Automatik „Aufträge zur Freigabe vorlegen“: Preise über den Grenzen gehen an die, die freigeben dürfen und nicht selbst daran gearbeitet haben. Freigegeben wird nie selbsttätig.</summary>
internal sealed class Preisfreigabeaufgabe(Auftragsdienst dienst, Klaerungsdienst klaerung, IServiceProvider dienste) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.freigabe.melden", "Aufträge zur Freigabe vorlegen",
        "Legt den Freigebern eine Aufgabe an, wenn die Preise oder Bedingungen eines Auftrags eine zweite Person brauchen. Entschieden wird immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; in VA05 zeigt der Filter „wartet auf Freigabe“ die Aufträge weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.freigabe.offen", "Auftrag freigeben", AuftragEintrag.Objektart, AuftragBerechtigungen.Freigeben, Systemrollen.Administrator)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "jemand entschieden hat oder keine Freigabe mehr nötig ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var offene = (await dienst.ErfassteAsync(schluessel, ct)).Where(a => a.WartetAufFreigabe).ToList();
        var antraege = (await dienst.MitAntragAsync(schluessel, ct)).Where(a => a.Antrag!.WartetAuf == Wartestelle.Freigabe).ToList();
        if (offene.Count > 0)
        {
            // Solange die Arbeitsvorbereitung oder der Vertrieb dran ist, steht das auch am Auftrag; wer freigibt, bekommt ihn fertig.
            var lagen = await klaerung.LagenAsync(offene, ct);
            offene = [.. offene.Where(a => lagen[a.Id].Wartet(a.WartetAufFreigabe) == Wartestelle.Freigabe)];
        }
        if (offene.Count + antraege.Count == 0)
        {
            return [];
        }
        IReadOnlyList<Personeninfo> freigeber = [], stornierer = [];
        if (dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis)
        {
            var rollen = await verzeichnis.RollenAsync(ct);
            var personen = await verzeichnis.PersonenAsync(ct);
            List<Personeninfo> Mit(string recht)
            {
                var namen = rollen.Where(r => r.Schluessel.Contains(recht)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
                return [.. personen.Where(p => p.Rollen.Any(namen.Contains))];
            }
            (freigeber, stornierer) = (Mit(AuftragBerechtigungen.Freigeben), Mit(AuftragBerechtigungen.Stornieren));
        }
        // Bei der Rolle nur, wenn alle, die dürfen, Administratoren sind; sonst sähe sie die Vertriebsleitung nicht.
        static IEnumerable<Aufgabensoll> Verteilt(Aufgabensoll s, IReadOnlyList<Personeninfo> alle, List<Personeninfo> frei) =>
            frei.Count == alle.Count && frei.TrueForAll(p => p.Rollen.Contains(Systemrollen.Administrator)) ? [s] : frei.Select(p => s with { Anlass = $"{s.Anlass}:{p.Id:N}", Person = p.Id });
        List<Aufgabensoll> soll = [];
        foreach (var a in antraege)
        {
            var x = a.Antrag!;
            var preise = x is { Freigabepflichtig: true, FreigabeVon: null };
            var s = new Aufgabensoll(a.Nummer, $"aenderung:{x.Nummer}:{x.Warenstand[..12]}:{(preise ? "preis" : "storno")}", Auftragsaufgaben.Kurz($"{a.Kunde}. {(preise ? "Die Änderung eines bestätigten Auftrags braucht eine zweite Person." : "Ein Storno wartet auf die Bestätigung.")} Einzelheiten stehen am Auftrag."),
                Titel: preise ? "Änderung freigeben" : "Storno bestätigen", Bedarf: Auftragsaufgaben.Bedarf(a));
            var alle = preise ? freigeber : stornierer;
            var frei = alle.Where(p => !preise || (!x.Bearbeiter.Contains(p.Anmeldename, StringComparer.OrdinalIgnoreCase) && !a.Preisbearbeiter.Contains(p.Anmeldename, StringComparer.OrdinalIgnoreCase))).ToList();
            soll.AddRange(Verteilt(s, alle, frei));
        }
        foreach (var a in offene)
        {
            // Ein geänderter Preis ist ein neuer Fall, auch wenn jemand die Aufgabe zum alten von Hand erledigt hat.
            var s = new Aufgabensoll(a.Nummer, $"freigabe:{a.Freigabepruefsumme[..12]}", Auftragsaufgaben.Kurz($"Der Auftrag für {a.Kunde} braucht eine zweite Person. Die Gründe stehen am Auftrag."), Bedarf: Auftragsaufgaben.Bedarf(a));
            var frei = freigeber.Where(p => !a.Preisbearbeiter.Contains(p.Anmeldename, StringComparer.OrdinalIgnoreCase)).ToList();
            soll.AddRange(Verteilt(s, freigeber, frei));
        }
        return soll;
    }
}

/// <summary>
/// Artikel, deren Freigabe schon in einer Aufgabe „Auftrag klären“ steht: Dafür meldet das Modul Material keine eigene. Wartet die Position auf eine Antwort des Vertriebs, nennt die Auftragsaufgabe sie nicht; dann bleibt die von Material.
/// </summary>
internal sealed class Freigabeuebernahme(AuftragDbContext db, IServiceProvider dienste) : IFreigabeuebernahme
{
    public async Task<IReadOnlyList<Uebernommenefreigabe>> UebernommenAsync(CancellationToken ct = default)
    {
        if (dienste.GetService<IAufgaben>() is null || dienste.GetService<IAutomatiken>() is not { } automatiken || !await automatiken.IstAktivAsync(Klaerungsaufgabe.Definition.Kennung, ct))
        {
            return [];
        }
        // Ein Rahmen wartet nicht auf den Artikel; erst sein Abruf tut es.
        return [.. (await db.Auftraege.AsNoTracking().Where(a => a.Status == Auftragsstatus.Erfasst && a.Art != Auftragsart.Rahmen)
            .SelectMany(a => a.Positionen.Where(p => p.Artikel != null && p.Art == Auftragspositionsart.Fertigteil && !a.Klaerungspunkte.Any(k => k.PositionId == p.Id && k.Art == Klaerungsart.Rueckfrage && !k.Erledigt)), (a, p) => new { p.Artikel, p.ArtikelIndex })
            .Distinct().ToListAsync(ct)).Select(p => new Uebernommenefreigabe(p.Artikel!, p.ArtikelIndex))];
    }
}

/// <summary>Ein Artikel ist freigegeben: Die Aufgaben der wartenden Aufträge rechnen sich neu, die Position ist damit frei. Gespeichert ist der Punkt nie, deshalb wirkt eine zweite Zustellung nicht.</summary>
internal sealed class ArtikelFreigegebenBehandler(AuftragDbContext db, IServiceProvider dienste) : Ereignisbehandler<ArtikelFreigegeben, AuftragDbContext>(db)
{
    protected override async Task VerarbeitenAsync(ArtikelFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        await Pruefliste.EntsperrtAsync(Db, ereignis.Artikel, ct);
        await Wartende.MeldenAsync(Db, dienste, ereignis.Artikel, kontext.Mandant, ct);
    }
}

/// <summary>Ein Zeichnungsindex ist freigegeben; wie beim Artikel.</summary>
internal sealed class IndexFreigegebenBehandler(AuftragDbContext db, IServiceProvider dienste) : Ereignisbehandler<ArtikelindexFreigegeben, AuftragDbContext>(db)
{
    protected override async Task VerarbeitenAsync(ArtikelindexFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        await Pruefliste.EntsperrtAsync(Db, ereignis.Artikel, ct);
        await Wartende.MeldenAsync(Db, dienste, ereignis.Artikel, kontext.Mandant, ct);
    }
}

/// <summary>Der offene Index kam nach: Unbestätigte Aufträge nennen ihn jetzt auch.</summary>
internal sealed class IndexNachgereichtBehandler(AuftragDbContext db) : Ereignisbehandler<ArtikelindexNachgereicht, AuftragDbContext>(db)
{
    protected override async Task VerarbeitenAsync(ArtikelindexNachgereicht ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        foreach (var a in await Db.Auftraege.Include(a => a.Positionen).Where(a => a.Status == Auftragsstatus.Erfasst && a.Positionen.Any(p => p.Artikel == ereignis.Artikel)).ToListAsync(ct))
        {
            var offen = a.Positionen.Where(p => p.Artikel == ereignis.Artikel && (Zeichnungsindex.IstOhne(p.ArtikelIndex) || Zeichnungsindex.IstOffen(p.ArtikelIndex))).ToList();
            foreach (var p in offen)
            {
                p.ArtikelIndex = ereignis.Index;
                p.Zeichnungsnummer = ereignis.Zeichnungsnummer ?? p.Zeichnungsnummer;
            }
            if (offen.Count > 0)
            {
                Antworten.NaechsteVersion(Db, a, a.Version);
            }
        }
    }
}

internal static class Wartende
{
    public static async Task MeldenAsync(AuftragDbContext db, IServiceProvider dienste, string artikel, string mandant, CancellationToken ct)
    {
        if (dienste.GetService<IAufgabenanstoss>() is not { } anstoss)
        {
            return;
        }
        var nummern = await db.Auftraege.AsNoTracking().Where(a => a.Status == Auftragsstatus.Erfasst && a.Positionen.Any(p => p.Artikel == artikel)).Select(a => a.Nummer).ToListAsync(ct);
        if (nummern.Count > 0)
        {
            anstoss.Anstossen(mandant, Klaerungsaufgabe.Definition.Kennung, nummern);
            anstoss.Anstossen(mandant, Bestaetigungsaufgabe.Definition.Kennung, nummern);
        }
    }
}
