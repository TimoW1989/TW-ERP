using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Aufkleber und Sperrkarte einer Charge (Konzept Fertigung 4.2). Beide tragen nur Angaben aus dem System.</summary>
internal static class ChargenDrucke
{
    public static async Task<IResult> Aufkleber(Guid id, MaterialDbContext db, IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } x)
        {
            return Antworten.NichtGefunden("Charge", id);
        }
        if (dienste.GetService<IAufkleberdruck>() is not { } druck)
        {
            return OhneDruck();
        }
        var (c, a) = x;
        var gesperrt = c.Status == nameof(Chargenstatus.Gesperrt) || await VorfahrGesperrtAsync(db, id, ct);
        var datei = await druck.ErzeugenAsync([new(Chargentexte.Stufe(Enum.Parse<Chargenstufe>(c.Stufe)), c.Nummer, Code(c.Nummer), c.ArtikelIndex is { } i ? $"{a.Nummer} · Index {i}" : a.Nummer, a.Bezeichnung, Masse(c),
            $"{Chargentexte.Z(c.Menge, 3)} {Einheiten.Anzeige(c.Einheit)}", c.Schmelze is { } s ? $"Schmelze {s}" : c.LieferantenCharge is { } l ? $"Lieferantencharge {l}" : null,
            c.RezyklatAnteilProzent > 0m ? $"Regenerat {Chargentexte.Z(c.RezyklatAnteilProzent, 1)} %" : a.Rezyklat == nameof(Rezyklatart.Neuware) ? "Neuware" : null,
            c.Fuehrung is { } f ? $"aus {f}" : null, Zeitgrenzen.Zu(zeit.GetUtcNow()).Heute, gesperrt)], ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    public static async Task<IResult> Sperrkarte(Guid id, MaterialDbContext db, IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } x)
        {
            return Antworten.NichtGefunden("Charge", id);
        }
        var (c, a) = x;
        if (c.Status != nameof(Chargenstatus.Gesperrt))
        {
            return Antworten.InVerwendung("Charge", $"Charge {c.Nummer} ist nicht gesperrt.", "ist frei");
        }
        if (dienste.GetService<IAufkleberdruck>() is not { } druck)
        {
            return OhneDruck();
        }
        var datei = await druck.SperrkarteAsync(new($"Charge {c.Nummer}", Code(c.Nummer), a.Nummer, c.ArtikelIndex, a.Bezeichnung, c.Sperrgrund ?? "", c.GesperrtAm is { } seit ? Zeitgrenzen.Zu(seit).Heute : null,
            Zeitgrenzen.Zu(zeit.GetUtcNow()).Heute), ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    /// <summary>Von Hand vergebene Nummern können Zeichen haben, die ein Scanner nicht wiedergibt: dann nur Klartext.</summary>
    internal static string? Code(string nummer) => new Scancode(Scancode.Charge, nummer).Text is var code && Scancode.Lies(code)?.Schluessel == nummer ? code : null;

    private static string? Masse(ChargeEintrag c) => c switch
    {
        { LaengeMm: { } l, BreiteMm: { } b, DickeMm: { } d } => $"{Chargentexte.Z(l, 3)} × {Chargentexte.Z(b, 3)} × {Chargentexte.Z(d, 3)} mm",
        { LaengeMm: { } l, BreiteMm: { } b } => $"{Chargentexte.Z(l, 3)} × {Chargentexte.Z(b, 3)} mm",
        { LaengeMm: { } l } => $"{Chargentexte.Z(l, 3)} mm lang",
        _ => null,
    };

    private static async Task<(ChargeEintrag, ArtikelEintrag)?> LadenAsync(MaterialDbContext db, Guid id, CancellationToken ct) =>
        await db.Chargen.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? (c, await db.Artikel.AsNoTracking().FirstAsync(a => a.Id == c.ArtikelId, ct)) : null;

    private static async Task<bool> VorfahrGesperrtAsync(MaterialDbContext db, Guid id, CancellationToken ct)
    {
        var ids = (await Chargenkette.RueckwaertsAsync(db, id, ct)).Chargen.ToList();
        return ids.Count > 0 && await db.Chargen.AnyAsync(c => ids.Contains(c.Id) && c.Status == nameof(Chargenstatus.Gesperrt), ct);
    }

    private static IResult OhneDruck() => Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
}
