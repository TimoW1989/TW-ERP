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
        ("ANG-KOPF", Textplatz.Kopf, Belegsprache.De, "Einleitung Angebot (Beispiel)", $"Vielen Dank für Ihre Anfrage {{{Platzhalter.Kundenreferenz}}}.\nWir bieten Ihnen freibleibend an:", true),
        ("ANG-KOPF", Textplatz.Kopf, Belegsprache.En, "Einleitung Angebot englisch (Beispiel)", $"Thank you for your enquiry {{{Platzhalter.Kundenreferenz}}}.\nWe are pleased to offer, subject to confirmation:", true),
        ("ANG-FUSS", Textplatz.Fuss, Belegsprache.De, "Schluss Angebot (Beispiel)", $"Das Angebot ist gültig bis {{{Platzhalter.GueltigBis}}}.\nIhr Ansprechpartner: {{{Platzhalter.Ansprechpartner}}}\n\n{Pruefen}", true),
        ("ANG-FUSS", Textplatz.Fuss, Belegsprache.En, "Schluss Angebot englisch (Beispiel)", $"This quotation is valid until {{{Platzhalter.GueltigBis}}}.\nYour contact: {{{Platzhalter.Ansprechpartner}}}\n\n{PruefenEn}", true),
        ("ANG-FREIMASS", Textplatz.Position, Belegsprache.De, "Freimaßtoleranz (Beispiel)", "Freimaßtoleranzen nach Zeichnung.", false),
    ];

    /// <summary>Idempotent: Fehlendes wird angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        if (!await db.Briefkoepfe.IgnoreQueryFilters().AnyAsync(b => b.MandantNummer == mandant, ct))
        {
            db.Briefkoepfe.Add(new BriefkopfEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Firma = "Demofirma (erfunden)",
                Absenderzeile = "Demofirma (erfunden) · Beispielstraße 1 · 12345 Musterstadt",
                Kopfzeilen = "Alle Angaben auf diesem Briefkopf sind Beispiele.",
                Fuss1 = "Demofirma (erfunden)\nBeispielstraße 1\n12345 Musterstadt",
                Fuss2 = "Telefon 000 000000\ninfo@demofirma.example",
                Fuss3 = "Pflichtangaben:\nvor dem ersten echten Beleg\nfachkundig prüfen",
                FussEn1 = "Demofirma (fictitious)\nBeispielstraße 1\n12345 Musterstadt, Germany",
                FussEn2 = "Phone +00 000 000000\ninfo@demofirma.example",
                FussEn3 = "Mandatory details:\nto be reviewed by an expert\nbefore the first real document",
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        if (!await db.Logos.IgnoreQueryFilters().AnyAsync(l => l.MandantNummer == mandant, ct))
        {
            var logo = new LogoEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
            DruckEndpunkte.LogoSetzen(logo, Demologo(), "Demologo.png", jetzt);
            db.Logos.Add(logo);
        }
        var vorhanden = await db.Textbausteine.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ToListAsync(ct);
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

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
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
