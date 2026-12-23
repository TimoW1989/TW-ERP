using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Dms.Persistenz;

/// <summary>Grenzen aus der Konfiguration (<c>Dokumente:MaxMegabyte</c>, <c>Dokumente:MaxJeObjekt</c>, <c>Dokumente:EingangStunden</c>).</summary>
/// <param name="EingangStunden">So lange bleibt eine nie übernommene Datei im Eingang; Vorgabe drei Tage, damit eine am Freitag begonnene Anfrage bis Montag hält.</param>
internal sealed record DmsOptionen(int MaxMegabyte, int MaxJeObjekt, int EingangStunden)
{
    public long MaxBytes => MaxMegabyte * 1024L * 1024L;

    public static DmsOptionen Lesen(IConfiguration konfiguration) => new(
        Math.Clamp(konfiguration.GetValue("Dokumente:MaxMegabyte", 50), 1, 1000),
        Math.Clamp(konfiguration.GetValue("Dokumente:MaxJeObjekt", 200), 1, 1000),
        Math.Clamp(konfiguration.GetValue("Dokumente:EingangStunden", 72), 1, 8760));
}

/// <summary>
/// Rechte über das Objekt: Das besitzende Modul sagt, ob der Benutzer es sehen und bestücken darf; dazu kommen die Rechte des Moduls
/// Dokumente. Unbekannte Objektarten, fremde Mandanten und fehlende Rechte sehen gleich aus: nicht gefunden.
/// </summary>
internal sealed class Dokumentzugriff(IEnumerable<IDokumentobjekt> objekte, IBerechtigungen rechte, IAktuellerBenutzer benutzer)
{
    public async Task<(Objektbezug Bezug, Objektrechte Rechte)?> FindeAsync(Objektbezug bezug, CancellationToken ct)
    {
        if (!await rechte.HatAsync(DmsBerechtigungen.Sehen, ct))
        {
            return null;
        }
        if (bezug is { Modul: IDokumenteingang.Modul, Objektart: IDokumenteingang.Objektart })
        {
            return Platz(bezug.Schluessel) is { } platz ? (bezug with { Schluessel = platz }, new("Eingang", await rechte.HatAsync(DmsBerechtigungen.Ablegen, ct), Entfernen: false, null, false)) : null;
        }
        if (objekte.FirstOrDefault(o => o.Modul == bezug.Modul && o.Objektart == bezug.Objektart) is not { } art || await art.FindeAsync(bezug.Schluessel, ct) is not { DarfSehen: true } info)
        {
            return null;
        }
        var ablegen = info.DarfAblegen && await rechte.HatAsync(DmsBerechtigungen.Ablegen, ct);
        var entfernen = info.DarfAblegen && await rechte.HatAsync(DmsBerechtigungen.Entfernen, ct);
        return (bezug with { Schluessel = info.Schluessel }, new(info.Bezeichnung, ablegen, entfernen, info.Festgeschrieben, info.DarfFestesAendern));
    }

    /// <summary>
    /// Platz im Eingang: Der Aufrufer nennt die Kennung, gespeichert wird <c>&lt;Benutzer&gt;/&lt;Kennung&gt;</c>. Damit sieht, liest und übernimmt
    /// jeder nur, was er selbst hochgeladen hat; ein fremder Platz ist nicht zu finden, auch nicht für den Administrator.
    /// </summary>
    private string? Platz(string schluessel) =>
        benutzer.Id is { } ich && schluessel.Split('/') is { Length: 1 or 2 } teile && Guid.TryParseExact(teile[^1], "D", out var platz) && (teile.Length == 1 || teile[0] == ich.ToString()) ? $"{ich}/{platz}" : null;
}

internal sealed class Dokumentauskunft(DmsDbContext db) : IDokumente
{
    public async Task<IReadOnlyList<DokumentInfo>> ZuAsync(Objektbezug objekt, CancellationToken ct = default) =>
        [.. (await db.Dokumente.AsNoTracking().Include(d => d.Versionen).AmObjekt(objekt).Where(d => d.EntferntAm == null).OrderBy(d => d.ErstelltAm).ThenBy(d => d.Id).ToListAsync(ct)).Select(Info)];

    public static DokumentInfo Info(DokumentEintrag d) => new(d.Id, d.Art,
        [.. d.Versionen.OrderByDescending(v => v.Nummer).Select(v => new DokumentversionInfo(v.Nummer, v.Dateiname, v.Inhaltstyp, v.Groesse, v.Sha256, v.ErstelltAm, v.ErstelltVon, v.Grund))]);
}

internal static class Dokumentabfragen
{
    public static IQueryable<DokumentEintrag> AmObjekt(this IQueryable<DokumentEintrag> abfrage, Objektbezug o) =>
        abfrage.Where(d => d.Modul == o.Modul && d.Objektart == o.Objektart && d.Schluessel == o.Schluessel);

    public static Bestand Bestand(this DokumentEintrag d) => new(d.Id, d.Dateiname, d.Art, d.Version, d.Versionen.Count, d.Versionen.MaxBy(v => v.Nummer)?.Sha256 ?? "");
}

/// <summary>
/// Nimmt Dateien an: Rechte und Regeln vor dem Empfang, Typ am ersten Block, Größe laufend, alles in einer Transaktion. Bricht der
/// Empfang ab, bleibt nichts zurück. Gespeichert wird blockweise, der Speicherbedarf hängt nicht von der Dateigröße ab.
/// </summary>
internal sealed class Dokumentablage(DmsDbContext db, Dokumentzugriff zugriff, DmsOptionen optionen, IAktuellerBenutzer benutzer, TimeProvider zeit) : IDokumentablage
{
    /// <summary>Blockgröße in der Datenbank.</summary>
    public const int Block = 256 * 1024;

    /// <summary>Ein langsamer Empfang hält eine Datenbankverbindung; mehr als so viele zugleich warten, damit für alle anderen genug bleiben.</summary>
    private static readonly SemaphoreSlim Empfaenge = new(8);

    /// <summary>Danach gilt ein Empfang als hängengeblieben.</summary>
    private static readonly TimeSpan Hoechstdauer = TimeSpan.FromMinutes(15);

    public async Task<Ablageergebnis> AblegenAsync(Ablageauftrag auftrag, Stream inhalt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(inhalt);
        if (Dateiname.Saeubern(auftrag.Dateiname) is not { } name)
        {
            return new(Ablagebefund.Ungueltig, null, "dateiname", "Der Dateiname fehlt oder hat keine Endung.");
        }
        if (!Dateitypen.IstErlaubt(name))
        {
            return new(Ablagebefund.Ungueltig, null, "datei", $"{name}: Dateien mit der Endung {Path.GetExtension(name)} werden nicht angenommen.");
        }
        if (await zugriff.FindeAsync(auftrag.Objekt, ct) is not { } vorab)
        {
            return NichtGefunden();
        }
        // Billig vor teuer: Was schon feststeht, wird nicht erst übertragen.
        if (Ablageregeln.Entscheide(auftrag, name, null, vorab.Rechte, await BestandAsync(vorab.Bezug, ct), optionen.MaxJeObjekt) is { Befund: not (Ablagebefund.Angelegt or Ablagebefund.NeueVersion) } abgelehnt)
        {
            return Ablehnung(abgelehnt);
        }

        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(Hoechstdauer);
        var puffer = new byte[Block];
        var gelesen = await inhalt.ReadAtLeastAsync(puffer, Block, throwOnEndOfStream: false, frist.Token);
        if (gelesen == 0)
        {
            return new(Ablagebefund.Ungueltig, null, "datei", $"{name} ist leer.");
        }
        if (Dateitypen.Erkennen(name, puffer.AsSpan(0, gelesen)) is not { } typ)
        {
            return new(Ablagebefund.Ungueltig, null, "datei", $"{name}: Der Inhalt passt nicht zur Endung {Path.GetExtension(name)}.");
        }

        await Empfaenge.WaitAsync(frist.Token);
        try
        {
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            if (await EmpfangenAsync(inhalt, puffer, gelesen, frist.Token) is not { } datei)
            {
                return new(Ablagebefund.ZuGross, null, "datei", $"{name} ist größer als {optionen.MaxMegabyte} MB.");
            }
            var ergebnis = await EintragenAsync(auftrag with { Objekt = vorab.Bezug }, name, typ.Inhaltstyp, datei, ct);
            // Auch „schon vorhanden“ festschreiben: der doppelte Inhalt ist in dieser Transaktion bereits wieder weg.
            if (ergebnis.Dokument is not null)
            {
                await transaktion.CommitAsync(ct);
            }
            return ergebnis;
        }
        finally
        {
            Empfaenge.Release();
        }
    }

    public async Task ObjektGeloeschtAsync(Objektbezug objekt, string grund, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(objekt);
        ArgumentException.ThrowIfNullOrWhiteSpace(grund);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreObjektAsync(objekt, ct);
        foreach (var d in (await db.Dokumente.AmObjekt(objekt).Where(d => d.EntferntAm == null).ToListAsync(ct)).Where(d => !Ablageregeln.IstBeleg(d.Art)))
        {
            Entfernen(d, grund[..Math.Min(grund.Length, Ablageregeln.GrundMaxLaenge)]);
        }
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
    }

    public async Task UmhaengenAsync(Objektbezug von, Objektbezug nach, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(von);
        ArgumentNullException.ThrowIfNull(nach);
        if (!await db.Dokumente.AmObjekt(von).AnyAsync(ct))
        {
            return;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreObjektAsync(von, ct);
        await SperreObjektAsync(nach, ct);
        var vergeben = (await db.Dokumente.AmObjekt(nach).Where(d => d.EntferntAm == null).Select(d => d.Namensschluessel).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var d in await db.Dokumente.AmObjekt(von).OrderBy(d => d.ErstelltAm).ToListAsync(ct))
        {
            var name = d.Dateiname;
            for (var i = 1; d.EntferntAm is null && !vergeben.Add(Dateiname.Schluessel(d.Dateiname)); i++)
            {
                d.Dateiname = $"{Path.GetFileNameWithoutExtension(name)} ({von.Schluessel.Split('/')[^1]}{(i == 1 ? "" : $" {i}")}){Path.GetExtension(name)}";
            }
            (d.Modul, d.Objektart, d.Schluessel, d.Namensschluessel) = (nach.Modul, nach.Objektart, nach.Schluessel, Dateiname.Schluessel(d.Dateiname));
            d.Version++;
        }
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
    }

    /// <summary>Kennzeichen setzen und Stand weiterzählen (nicht gesichert).</summary>
    public void Entfernen(DokumentEintrag d, string grund)
    {
        d.EntferntAm = zeit.GetUtcNow();
        d.EntferntVon = benutzer.Name;
        d.Grund = grund.Trim();
        d.Version++;
    }

    /// <summary>Änderungen an den Dokumenten eines Objekts laufen nacheinander; damit gelten Regeln und Obergrenzen auch bei gleichzeitigem Ablegen.</summary>
    public Task SperreObjektAsync(Objektbezug o, CancellationToken ct) => SperreAsync(string.Join('|', "objekt", o.Modul, o.Objektart, o.Schluessel), ct);

    public Task<List<DokumentEintrag>> LadenAsync(Objektbezug objekt, CancellationToken ct) =>
        db.Dokumente.Include(d => d.Versionen).AmObjekt(objekt).Where(d => d.EntferntAm == null).ToListAsync(ct);

    private async Task<List<Bestand>> BestandAsync(Objektbezug objekt, CancellationToken ct) =>
        [.. (await db.Dokumente.AsNoTracking().Include(d => d.Versionen).AmObjekt(objekt).Where(d => d.EntferntAm == null).ToListAsync(ct)).Select(d => d.Bestand())];

    /// <summary>Hält einen Dateiinhalt fest: Wer ihn wiederverwendet und wer ihn löscht, kommen nacheinander.</summary>
    public Task<int> SperreDateiAsync(string sha256, CancellationToken ct) => SperreAsync("datei|" + sha256, ct);

    private Task<int> SperreAsync(string schluessel, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, schluessel)}, 0))", ct);

    /// <summary>Inhalt, der schon in der Datenbank steht.</summary>
    public sealed record Empfangen(Guid Id, string Sha256, long Groesse);

    /// <summary>Schreibt den Inhalt blockweise; null, sobald die Größengrenze überschritten ist (der Aufrufer verwirft dann alles).</summary>
    private async Task<Empfangen?> EmpfangenAsync(Stream inhalt, byte[] puffer, int gelesen, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        // Die Prüfsumme steht erst am Ende fest; bis dahin hält die Id den eindeutigen Platz (außerhalb der Transaktion unsichtbar).
        var datei = new DateiEintrag { Id = id, Sha256 = id.ToString("N"), ErstelltAm = zeit.GetUtcNow() };
        db.Dateien.Add(datei);
        await db.SaveChangesAsync(ct);
        db.Entry(datei).State = EntityState.Detached;

        using var pruefsumme = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long groesse = 0;
        for (var nummer = 0; gelesen > 0; nummer++)
        {
            groesse += gelesen;
            if (groesse > optionen.MaxBytes)
            {
                return null;
            }
            pruefsumme.AppendData(puffer, 0, gelesen);
            var block = new DateiblockEintrag { DateiId = id, Nummer = nummer, Daten = gelesen == puffer.Length ? puffer : puffer[..gelesen] };
            db.Bloecke.Add(block);
            await db.SaveChangesAsync(ct);
            db.Entry(block).State = EntityState.Detached;
            gelesen = await inhalt.ReadAtLeastAsync(puffer, puffer.Length, throwOnEndOfStream: false, ct);
        }
        var sha256 = Convert.ToHexStringLower(pruefsumme.GetHashAndReset());

        // Gleicher Inhalt nur einmal je Mandant; die Sperre lässt zwei gleichzeitige Empfänge derselben Datei nacheinander entscheiden.
        await SperreDateiAsync(sha256, ct);
        if (await db.Dateien.AsNoTracking().FirstOrDefaultAsync(d => d.Sha256 == sha256, ct) is { } vorhanden)
        {
            await db.Dateien.Where(d => d.Id == id).ExecuteDeleteAsync(ct);
            return new(vorhanden.Id, sha256, groesse);
        }
        await db.Dateien.Where(d => d.Id == id).ExecuteUpdateAsync(s => s.SetProperty(d => d.Sha256, sha256).SetProperty(d => d.Groesse, groesse), ct);
        return new(id, sha256, groesse);
    }

    /// <summary>Dokument oder Version eintragen. Rechte und Zustand werden neu geprüft: während des Empfangs kann der Index freigegeben worden sein.</summary>
    public async Task<Ablageergebnis> EintragenAsync(Ablageauftrag auftrag, string name, string inhaltstyp, Empfangen datei, CancellationToken ct)
    {
        await SperreObjektAsync(auftrag.Objekt, ct);
        if (await zugriff.FindeAsync(auftrag.Objekt, ct) is not { } objekt)
        {
            return NichtGefunden();
        }
        var dokumente = await LadenAsync(objekt.Bezug, ct);
        var entscheidung = Ablageregeln.Entscheide(auftrag, name, datei.Sha256, objekt.Rechte, [.. dokumente.Select(d => d.Bestand())], optionen.MaxJeObjekt);
        var jetzt = zeit.GetUtcNow();
        DokumentEintrag dokument;
        switch (entscheidung.Befund)
        {
            case Ablagebefund.Vorhanden:
                return new(entscheidung.Befund, Dokumentauskunft.Info(dokumente.First(d => d.Id == entscheidung.Dokument)));
            case Ablagebefund.Angelegt:
                dokument = new DokumentEintrag
                {
                    Id = Guid.CreateVersion7(),
                    Modul = objekt.Bezug.Modul,
                    Objektart = objekt.Bezug.Objektart,
                    Schluessel = objekt.Bezug.Schluessel,
                    Art = entscheidung.Art,
                    ErstelltAm = jetzt,
                };
                db.Dokumente.Add(dokument);
                break;
            case Ablagebefund.NeueVersion:
                dokument = dokumente.First(d => d.Id == entscheidung.Dokument);
                break;
            default:
                return Ablehnung(entscheidung);
        }
        dokument.Dateiname = name;
        dokument.Namensschluessel = Dateiname.Schluessel(name);
        dokument.Version++;
        dokument.Versionen.Add(new DokumentversionEintrag
        {
            Nummer = dokument.Versionen.Count + 1, // unter der Sperre des Objekts; Versionen verschwinden nie
            DateiId = datei.Id,
            Dateiname = name,
            Inhaltstyp = inhaltstyp,
            Groesse = datei.Groesse,
            Sha256 = datei.Sha256,
            ErstelltAm = jetzt,
            ErstelltVon = benutzer.Name,
            Grund = string.IsNullOrWhiteSpace(auftrag.Grund) ? null : auftrag.Grund.Trim(),
        });
        await db.SaveChangesAsync(ct);
        return new(entscheidung.Befund, Dokumentauskunft.Info(dokument));
    }

    public static Ablageergebnis NichtGefunden() => new(Ablagebefund.NichtGefunden, null, Meldung: "Das Objekt gibt es nicht oder Sie dürfen es nicht sehen.");

    private static Ablageergebnis Ablehnung(Entscheidung e) => new(e.Befund, null, e.Feld, e.Meldung);
}
