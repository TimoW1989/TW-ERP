using Microsoft.EntityFrameworkCore;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Persistenz;

namespace TwErp.Druck.Persistenz;

/// <summary>Demodaten: erfundener Briefkopf mit gezeichnetem Logo und Beispieltexte, als Beispiel gekennzeichnet.</summary>
internal sealed class DruckDemodaten(DruckDbContext db) : IDemodaten
{
    private const string Pruefen = "Beispieltext, vor der Verwendung fachkundig prüfen.";
    private const string PruefenEn = "Sample text, to be reviewed by an expert before use.";

    private static readonly (string Kennung, Textplatz Platz, Belegsprache Sprache, string Bezeichnung, string Text, bool Vorgabe)[] Texte =
    [
        ("ANG-KOPF", Textplatz.Kopf, Belegsprache.De, "Einleitung Angebot (Beispiel)", $"Vielen Dank für Ihre Anfrage {{{Platzhalter.Kundenreferenz}}}.\nWir bieten Ihnen an:", true),
        ("ANG-KOPF", Textplatz.Kopf, Belegsprache.En, "Einleitung Angebot englisch (Beispiel)", $"Thank you for your enquiry {{{Platzhalter.Kundenreferenz}}}.\nWe are pleased to offer:", true),
        ("ANG-FUSS", Textplatz.Fuss, Belegsprache.De, "Schluss Angebot (Beispiel)", $"Das Angebot ist gültig bis {{{Platzhalter.GueltigBis}}}.\nIhr Ansprechpartner: {{{Platzhalter.Ansprechpartner}}}\n\n{Pruefen}", true),
        ("ANG-FUSS", Textplatz.Fuss, Belegsprache.En, "Schluss Angebot englisch (Beispiel)", $"This quotation is valid until {{{Platzhalter.GueltigBis}}}.\nYour contact: {{{Platzhalter.Ansprechpartner}}}\n\n{PruefenEn}", true),
        ("ANG-FREIMASS", Textplatz.Position, Belegsprache.De, "Freimaßtoleranz (Beispiel)", "Freimaßtoleranzen nach Zeichnung.", false),
        ("ANG-VERPACKUNG", Textplatz.Verpackung, Belegsprache.De, "Verpackung (Beispiel)", "Einwegverpackung ist im Preis enthalten.", true),
        ("ANG-VERPACKUNG", Textplatz.Verpackung, Belegsprache.En, "Verpackung englisch (Beispiel)", "Disposable packaging is included in the price.", true),
    ];

    /// <summary>„Freibleibend“ widersprach „gültig bis“; unveränderte Demotexte bis v2026.12.21 bekommen den neuen Wortlaut.</summary>
    private static readonly string[] AlteWorte = ["Wir bieten Ihnen freibleibend an:", "We are pleased to offer, subject to confirmation:"];

    /// <summary>Name des Demobriefkopfs bis v2026.12.21.</summary>
    private const string AlterName = "Demofirma (erfunden)";

    /// <summary>Erfunden: Nummern aus Nullen mit passender Prüfziffer, Adressen unter <c>.example</c>.</summary>
    internal static Firmendaten Demofirma { get; } = new()
    {
        Firma = "Demofirma GmbH (erfunden)",
        Rechtsform = Rechtsform.GmbH,
        Strasse = "Beispielstraße 1",
        Plz = "12345",
        Ort = "Musterstadt",
        Sitz = "Musterstadt",
        Telefon = "000 000000",
        EMail = "info@demofirma.example",
        Internet = "www.demofirma.example",
        Registergericht = "Amtsgericht Musterstadt",
        Registernummer = "HRB 0000",
        Vertretung = [new("Alex", "Beispiel", Funktion.Geschaeftsfuehrung), new("Kim", "Muster", Funktion.Geschaeftsfuehrung)],
        UstIdNr = "DE000000003",
        Agb = "Es gelten unsere Allgemeinen Geschäftsbedingungen (Beispiel): www.demofirma.example/agb",
        AgbEn = "Our general terms and conditions apply (sample): www.demofirma.example/agb",
    };

    internal static Bank Demobank { get; } = new("DE09000000000000000001", null, "Musterbank (erfunden)", null, "EUR", Standard: true, ImmerNennen: false, null, null, []);

    /// <summary>Idempotent: Fehlendes wird angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        await FirmaAsync(mandant, jetzt, ct);
        if (!await db.Logos.IgnoreQueryFilters().AnyAsync(l => l.MandantNummer == mandant, ct))
        {
            var logo = new LogoEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
            DruckEndpunkte.LogoSetzen(logo, Demologo(), "Demologo.png", jetzt);
            db.Logos.Add(logo);
        }
        var vorhanden = await db.Textbausteine.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ToListAsync(ct);
        foreach (var alt in vorhanden.Where(v => v is { Kennung: "ANG-KOPF", Version: 1 } && AlteWorte.Any(w => v.Text.EndsWith(w, StringComparison.Ordinal))))
        {
            (alt.Text, alt.GeaendertAm) = (Texte.Single(t => t.Kennung == alt.Kennung && t.Sprache == alt.Sprache).Text, jetzt);
        }
        foreach (var t in Texte.Where(t => !vorhanden.Exists(v => v.Kennung == t.Kennung && v.Sprache == t.Sprache)))
        {
            db.Textbausteine.Add(new TextbausteinEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Kennung = t.Kennung,
                Belegart = Belegart.Angebot,
                Platz = t.Platz,
                Sprache = t.Sprache,
                Bezeichnung = t.Bezeichnung,
                Text = t.Text,
                Vorgabe = t.Vorgabe && !vorhanden.Exists(v => v.Vorgabe && v.Belegart == Belegart.Angebot && v.Platz == t.Platz && v.Sprache == t.Sprache && v.Partner == null),
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Vollständige, erfundene Firmendaten. Ein Demomandant aus v2026.12.21 hat den alten Demobriefkopf übernommen; hat ihn niemand
    /// angefasst (Version 1, alter Name), weicht auch er den neuen Angaben.
    /// </summary>
    private async Task FirmaAsync(string mandant, DateTimeOffset jetzt, CancellationToken ct)
    {
        var firma = await db.Firmen.IgnoreQueryFilters().Include(f => f.Vertretung).FirstOrDefaultAsync(f => f.MandantNummer == mandant, ct);
        var kopf = await db.Briefkoepfe.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.MandantNummer == mandant, ct);
        var alt = firma is { Firma: AlterName, Version: 1, Strasse: null };
        if (firma is null || alt)
        {
            if (firma is null)
            {
                firma = new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
                db.Firmen.Add(firma);
            }
            firma.Setzen(Demofirma);
            firma.GeaendertAm = jetzt;
        }
        if (kopf is null)
        {
            kopf = new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
            db.Briefkoepfe.Add(kopf);
            alt = true;
        }
        if (alt && kopf.Version == 1)
        {
            (kopf.Absenderzeile, kopf.Kopfzeilen, kopf.ZusatzPruefen) = (null, "Alle Angaben auf diesem Briefkopf sind Beispiele.", false);
            kopf.Zusatz = "Beispielangaben. Pflichtangaben vor dem ersten echten Beleg fachkundig prüfen.";
            kopf.ZusatzEn = "Sample details. Have the mandatory details reviewed by an expert before the first real document.";
            kopf.GeaendertAm = jetzt;
        }
        if (!await db.Banken.IgnoreQueryFilters().AnyAsync(b => b.MandantNummer == mandant, ct))
        {
            var bank = new BankEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
            FirmenEndpunkte.BankSetzen(bank, Demobank, jetzt);
            db.Banken.Add(bank);
        }
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.Firmen.IgnoreQueryFilters().Where(f => f.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Banken.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Briefkoepfe.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Logos.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Textbausteine.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }

    /// <summary>Drei Balken und ein Ring, gerechnet statt mitgeliefert.</summary>
    internal static Logo Demologo()
    {
        const int breite = 480;
        const int hoehe = 160;
        var rgb = new byte[breite * hoehe * 3];
        for (var y = 0; y < hoehe; y++)
        {
            for (var x = 0; x < breite; x++)
            {
                var abstand = Math.Sqrt(((x - 80) * (x - 80)) + ((y - 80) * (y - 80)));
                var balken = x >= 190 && x < 460 - (y / 50 * 60) && y % 50 is >= 10 and < 40 && y < 150;
                var (r, g, b) = abstand is > 42 and < 74 ? (10, 110, 209) : balken ? (53, 74, 95) : (255, 255, 255);
                var i = ((y * breite) + x) * 3;
                (rgb[i], rgb[i + 1], rgb[i + 2]) = ((byte)r, (byte)g, (byte)b);
            }
        }
        return new(Logoleser.PngSchreiben(rgb, breite, hoehe), true, breite, hoehe);
    }
}
