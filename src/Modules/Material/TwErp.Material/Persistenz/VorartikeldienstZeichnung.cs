using Microsoft.EntityFrameworkCore;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Teil ohne Zeichnung: Die Zeichnung kommt nach und ersetzt die Ersatzkennung.</summary>
internal sealed partial class Vorartikeldienst
{
    /// <summary>In MM05 kam statt der Ersatzkennung eine Zeichnungsnummer: Jetzt gibt es eine Zeichnung, und ihr Index ist offen (nicht gesichert).</summary>
    internal bool ErsatzkennungErsetzt(ArtikelEintrag a)
    {
        if (a.Indizes.FirstOrDefault(x => Zeichnungsindex.IstOhne(x.Index)) is not { Status: Indexstatus.InArbeit } ohne || a.Zeichnungsnummer is not { } nummer)
        {
            return false;
        }
        db.Veroeffentlichen(new ArtikelindexNachgereicht(a.Nummer, IndexErsetzen(a, ohne, Zeichnungsindex.Offen, "Zeichnung nachgereicht", null, null), nummer));
        return true;
    }

    internal Task DokumenteDerErsatzkennungAsync(string artikel, CancellationToken ct) =>
        ArtikelindexDokumente.NachgereichtAsync(dienste, artikel, Zeichnungsindex.Offen, ct, Zeichnungsindex.Ohne);

    public async Task<IReadOnlyDictionary<string, string>> ZeichnungNachreichenAsync(string artikel, string zeichnungsnummer, string? index, CancellationToken ct = default)
    {
        static Dictionary<string, string> Schlecht(string feld, string meldung) => new() { [feld] = meldung };
        var nummer = zeichnungsnummer?.Trim() ?? "";
        var neu = WerkstoffEndpunkte.Leer(index) is { } i && !Zeichnungsindex.IstOhne(i) && !Zeichnungsindex.IstOffen(i) ? i : Zeichnungsindex.Offen;
        if (neu.Length > Indexregeln.IndexMaxLaenge)
        {
            return Schlecht("index", $"Der Index darf höchstens {Indexregeln.IndexMaxLaenge} Zeichen haben.");
        }
        if (Vorartikelregeln.Zeichnungsschluessel(nummer) is not { } schluessel)
        {
            return Schlecht("zeichnungsnummer", nummer.Length == 0 ? "Die Zeichnungsnummer fehlt." : "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.");
        }
        for (var versuch = 1; ; versuch++)
        {
            db.ChangeTracker.Clear();
            var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Nummer == artikel, ct);
            if (a is null)
            {
                return Schlecht("zeichnungsnummer", $"Den Artikel {artikel} gibt es nicht.");
            }
            if (a.Indizes.FirstOrDefault(x => Zeichnungsindex.IstOhne(x.Index)) is not { } ohne)
            {
                if (a.ZeichnungSchluessel == schluessel && a.Indizes.FirstOrDefault(x => string.Equals(x.Index, neu, StringComparison.OrdinalIgnoreCase)) is { } vorhanden)
                {
                    // Zweiter Aufruf: War der erste vor den Dokumenten abgebrochen, holt er das nach.
                    neu = vorhanden.Index;
                    break;
                }
                return Schlecht("zeichnungsnummer", $"Artikel {artikel} hat schon die Zeichnung {a.Zeichnungsnummer}.");
            }
            if (a.Status != nameof(Artikelstatus.Vorartikel) || a.Gesperrt || ohne.Status != Indexstatus.InArbeit)
            {
                return Schlecht("zeichnungsnummer", $"Artikel {artikel} ist {(a.Gesperrt ? "gesperrt" : a.Status == nameof(Artikelstatus.Archiviert) ? "archiviert" : "freigegeben")}; die Zeichnung trägt die Arbeitsvorbereitung ein (MM02).");
            }
            var (fehler, _) = await BerichtigenAsync(a, new VorartikelBerichtigung(a.Version, Zeichnungsnummer: nummer, Partner: a.Partner), ct);
            if (fehler.Count > 0)
            {
                return Schlecht("zeichnungsnummer", string.Join(" ", fehler.Values.Distinct()));
            }
            neu = IndexErsetzen(a, ohne, neu, "Zeichnung nachgereicht", null, null);
            db.Veroeffentlichen(new ArtikelindexNachgereicht(a.Nummer, neu, a.Zeichnungsnummer));
            Antworten.NaechsteVersion(db, a, a.Version);
            a.GeaendertAm = DateTimeOffset.UtcNow;
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException ex) when (versuch < 5 && (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException))
            {
                // Gleichzeitig geändert oder die Nummer gerade vergeben: Die Prüfung sagt beim nächsten Mal, was gilt.
            }
        }
        await ArtikelindexDokumente.NachgereichtAsync(dienste, artikel, neu, ct, Zeichnungsindex.Ohne);
        return new Dictionary<string, string>();
    }
}
