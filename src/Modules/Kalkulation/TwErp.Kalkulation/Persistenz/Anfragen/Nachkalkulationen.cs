using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Kalender;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Was der Vergleich „angefragt gegen kalkuliert“ von einer Version braucht.</summary>
public sealed record Vergleichsversion(Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string? Index, int Hauptmenge, IReadOnlyList<int> Mengen);

/// <summary>Nachkalkulation einer Position in der Mappe, ohne Kosten.</summary>
/// <param name="Stand">Null = niemand hat sie verlangt.</param>
/// <param name="Aenderungen">Alt gegen neu; bei einer freigegebenen Fassung leer.</param>
/// <param name="Anfragbar">Der Vertrieb kann nachkalkulieren lassen.</param>
/// <param name="Ruecknehmbar">Der Kalkulator hat noch nicht begonnen.</param>
/// <param name="Vorschlag">Bearbeiter und Frist, nur solange <paramref name="Anfragbar"/>.</param>
/// <param name="Version">Neue Fassung, sobald sie frei ist.</param>
/// <param name="Bisher">Freigegebener Preis, der bis zur neuen Fassung gilt.</param>
public sealed record Nachkalkulationsausgabe(Nachkalkulationsstand? Stand, IReadOnlyList<Angabenaenderung> Aenderungen, bool Anfragbar, bool Ruecknehmbar, Nachkalkulationsvorschlag? Vorschlag,
    string? Von, DateTimeOffset? Am, DateOnly? Bis, int? Version, Positionspreis? Bisher);

public sealed record Nachkalkulationsvorschlag(Guid? BearbeiterId, string? Bearbeiter, DateOnly Bis);

/// <summary>
/// Vertrieb ändert Mengen, Kalkulator rechnet nach: der Weg an der Position. Die freigegebene Version bleibt dabei unverändert; bis zur neuen Fassung gilt sie weiter und ist
/// über den Vertrag lesbar. Alle Schritte laufen über die Zeilenversion der Position, damit sich Vertrieb und Kalkulator nie still überschreiben.
/// </summary>
internal static class Nachkalkulationen
{
    public static Vergleichsversion Vergleich(KalkulationEintrag k) =>
        new(k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Zeichnungsindex, k.Losgroesse, Staffelregeln.Mengen(k.Losgroesse, AnfrageEintrag.Mengen(k.Staffelmengen)));

    /// <summary>Versionen in Arbeit und freigegebene zu diesen Kalkulationsnummern.</summary>
    public static async Task<ILookup<int, Vergleichsversion>> VersionenAsync(KalkulationDbContext db, IEnumerable<AnfragepositionEintrag> positionen, CancellationToken ct)
    {
        var nummern = positionen.Select(p => p.Kalkulation).OfType<int>().Distinct().ToList();
        var zeilen = nummern.Count == 0 ? [] : await db.Kalkulationen.AsNoTracking().Where(k => nummern.Contains(k.Nummer) && (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben))
            .Select(k => new { k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Zeichnungsindex, k.Losgroesse, k.Staffelmengen }).ToListAsync(ct);
        return zeilen.ToLookup(k => k.Nummer, k => new Vergleichsversion(k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Zeichnungsindex, k.Losgroesse, Staffelregeln.Mengen(k.Losgroesse, AnfrageEintrag.Mengen(k.Staffelmengen))));
    }

    /// <summary>Verglichen wird mit der Version in Arbeit, sonst mit der freigegebenen.</summary>
    public static Vergleichsversion? Massgebend(IEnumerable<Vergleichsversion> versionen) => versionen.OrderBy(v => v.Status == Versionsstatus.InArbeit ? 0 : 1).FirstOrDefault();

    /// <summary>Was die Version noch nicht enthält.</summary>
    public static IReadOnlyList<Angabenaenderung> Offen(AnfragepositionEintrag p, AnfrageEintrag kopf, Vergleichsversion? version) =>
        version is null ? [] : Nachkalkulationsregeln.Abweichungen(p.Grundlage, version.Index, version.Mengen, p.Angefragt(kopf));

    /// <summary>Alt gegen neu für den Vertrieb: während der Nachkalkulation gegen den Stand davor, sonst gegen die geltende Version.</summary>
    public static IReadOnlyList<Angabenaenderung> Aenderungen(AnfragepositionEintrag p, AnfrageEintrag kopf, Vergleichsversion? version) =>
        p.NachkalkulationOffen && p.Vorher is { } v ? Nachkalkulationsregeln.Abweichungen(v.Grundlage, v.Index, v.Mengen, p.Angefragt(kopf)) : Offen(p, kopf, version);

    public static async Task<DateOnly> FristAsync(DateOnly? angebotsfrist, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = Materialstamm.Heute();
        var tag = dienste.GetService<IBetriebskalender>() is { } kalender ? await kalender.ArbeitstagAsync(heute, Nachkalkulationsregeln.FristTage, ct) : heute.AddDays(Nachkalkulationsregeln.FristTage);
        return Nachkalkulationsregeln.Frist(heute, tag, angebotsfrist);
    }

    /// <summary>Bisheriger Bearbeiter, sonst der Kalkulator der Anfrage.</summary>
    public static (Guid? Id, string? Name) Bearbeiter(AnfragepositionEintrag p, AnfrageEintrag kopf) => p.BearbeiterId is null ? (kopf.KalkulatorId, kopf.Kalkulator) : (p.BearbeiterId, p.Bearbeiter);

    // ---------- Schritte (nicht gesichert) ----------

    private static Nachkalkulationsvorher Stand(AnfragepositionEintrag p, Vergleichsversion v) => new(p.Stand, p.Grundlage, v.Versionsnummer, v.Index, v.Mengen, v.Hauptmenge);

    public static void Anfragen(AnfragepositionEintrag p, Vergleichsversion version, DateOnly bis, (Guid? Id, string Name) wer)
    {
        p.Vorher = Stand(p, version);
        // Eine schon laufende Version ist angefangene Arbeit, eine freigegebene noch nicht.
        p.Stand = version.Status == Versionsstatus.InArbeit ? Positionsstand.InArbeit : Positionsstand.Offen;
        (p.Nachkalkulation, p.NachkalkulationAm, p.NachkalkulationVon, p.NachkalkulationVonId, p.NachkalkulationBis, p.NachkalkulationVersion) =
            (Nachkalkulationsstand.Angefragt, DateTimeOffset.UtcNow, wer.Name, wer.Id, bis, null);
    }

    /// <summary>Der Kalkulator übernimmt die neuen Angaben, auch ohne dass der Vertrieb es verlangt hat; die neue Fassung beruht danach auf ihnen.</summary>
    public static void Uebernehmen(AnfragepositionEintrag p, AnfrageEintrag kopf, Vergleichsversion bisher)
    {
        if (!p.NachkalkulationOffen)
        {
            p.Vorher = Stand(p, bisher);
            (p.NachkalkulationAm, p.NachkalkulationVon, p.NachkalkulationVonId, p.NachkalkulationBis, p.NachkalkulationVersion) = (DateTimeOffset.UtcNow, null, null, null, null);
        }
        p.Nachkalkulation = Nachkalkulationsstand.Begonnen;
        p.Grundlage = p.Angefragt(kopf);
    }

    public static void Vergessen(AnfragepositionEintrag p) =>
        (p.Nachkalkulation, p.NachkalkulationAm, p.NachkalkulationVon, p.NachkalkulationVonId, p.NachkalkulationBis, p.NachkalkulationVersion, p.NachkalkulationVorher, p.Kalkulationsgrundlage) =
            (null, null, null, null, null, null, null, p.Kalkulation is null ? null : p.Kalkulationsgrundlage);

    /// <summary>Zurücknehmen: Angaben und Stand wie vor der Änderung, die bisherige Kalkulation gilt unverändert.</summary>
    public static void Zuruecknehmen(AnfragepositionEintrag p, AnfrageEintrag kopf)
    {
        var v = p.Vorher!;
        if (v.Grundlage is { } g)
        {
            (p.Zeichnungsindex, p.Werkstoff, p.Oberflaeche, p.Beigestellt) = (g.Index, g.Werkstoff, g.Oberflaeche, g.Beigestellt);
        }
        var (mengen, haupt) = v.Grundlage is { } alt ? (alt.Mengen, alt.Hauptmenge) : (v.Mengen, v.Hauptmenge);
        // Was der Anfrage gleicht, ist keine Abweichung.
        (p.Staffelmengen, p.Hauptmenge) = (null, null);
        var geerbt = p.Vorgabe(kopf);
        if (geerbt.Hauptmenge != haupt || !geerbt.Staffelmengen.SequenceEqual(mengen))
        {
            (p.Staffelmengen, p.Hauptmenge) = (AnfrageEintrag.MengenText(mengen), haupt);
        }
        p.Stand = v.Stand;
        Vergessen(p);
    }

    /// <summary>Hat der Vertrieb seine Änderung selbst rückgängig gemacht, bevor jemand begonnen hat, ist nichts mehr zu tun.</summary>
    public static bool Erledigt(AnfragepositionEintrag p, AnfrageEintrag kopf)
    {
        if (p.Nachkalkulation != Nachkalkulationsstand.Angefragt || p.Vorher is not { } v || Nachkalkulationsregeln.Abweichungen(v.Grundlage, v.Index, v.Mengen, p.Angefragt(kopf)).Count > 0)
        {
            return false;
        }
        p.Stand = v.Stand;
        Vergessen(p);
        return true;
    }

    /// <summary>Kalkulationen von früher haben keine Grundlage: vor der ersten Änderung festhalten, worauf sie beruhen.</summary>
    public static async Task GrundlageSichernAsync(KalkulationDbContext db, AnfragepositionEintrag p, CancellationToken ct)
    {
        if (p is { Kalkulation: { } nummer, Kalkulationsgrundlage: null } && Massgebend((await VersionenAsync(db, [p], ct))[nummer]) is { } v)
        {
            p.Grundlage = new(p.Zeichnungsindex, p.Werkstoff, p.Oberflaeche, p.Beigestellt, v.Mengen, v.Hauptmenge);
        }
    }

    /// <summary>Folgen einer Freigabe, neuen, verworfenen oder gelöschten Version; Ergebnis ist der Stand der Position.</summary>
    public static Positionsstand Nachziehen(AnfragepositionEintrag p, Positionsstand stand, IReadOnlyCollection<Versionsstatus> versionen, int? freigegeben)
    {
        if (versionen.Count == 0)
        {
            p.Kalkulationsgrundlage = null;
            Vergessen(p);
            return stand;
        }
        if (freigegeben is { } version)
        {
            // Mit der Freigabe sind die Texte geprüft; eine Menge ohne Preis bleibt offen und steht weiter an der Position.
            p.Grundlage = p.Grundlage is { } g ? g with { Index = p.Zeichnungsindex, Werkstoff = p.Werkstoff, Oberflaeche = p.Oberflaeche, Beigestellt = p.Beigestellt } : null;
            if (p.NachkalkulationOffen)
            {
                (p.Nachkalkulation, p.NachkalkulationAm, p.NachkalkulationVersion, p.NachkalkulationVorher) = (Nachkalkulationsstand.Freigegeben, DateTimeOffset.UtcNow, version, null);
            }
            return stand;
        }
        if (!p.NachkalkulationOffen || p.Vorher is not { } vorher || p.Stand == Positionsstand.NichtMachbar)
        {
            return stand;
        }
        if (versionen.Contains(Versionsstatus.InArbeit))
        {
            p.Nachkalkulation = Nachkalkulationsstand.Begonnen;
            return stand;
        }
        if (!versionen.Contains(Versionsstatus.Freigegeben))
        {
            Vergessen(p);
            return stand;
        }
        // Die angefangene Fassung ist weg: wieder offen, verglichen wird mit der freigegebenen.
        (p.Nachkalkulation, p.Grundlage) = (Nachkalkulationsstand.Angefragt, vorher.Grundlage);
        return Positionsstand.Offen;
    }

    // ---------- Lesen ----------

    public static Nachkalkulationsausgabe? Ausgabe(AnfragepositionEintrag p, AnfrageEintrag kopf, IEnumerable<Vergleichsversion> versionen, DateOnly frist, Positionspreis? bisher)
    {
        var version = Massgebend(versionen);
        var aenderungen = Aenderungen(p, kopf, version);
        if (p.NachkalkulationOffen)
        {
            return new(p.Nachkalkulation, aenderungen, false, p.Nachkalkulation == Nachkalkulationsstand.Angefragt, null, p.NachkalkulationVon, p.NachkalkulationAm, p.NachkalkulationBis, null, bisher);
        }
        if (aenderungen.Count > 0)
        {
            var anfragbar = p.Stand is Positionsstand.Kalkuliert or Positionsstand.Freigegeben;
            var (id, name) = Bearbeiter(p, kopf);
            return new(null, aenderungen, anfragbar, false, anfragbar ? new(id, name, frist) : null, null, null, null, null, null);
        }
        return p.Nachkalkulation is null ? null : new(p.Nachkalkulation, [], false, false, null, p.NachkalkulationVon, p.NachkalkulationAm, null, p.NachkalkulationVersion, null);
    }

    /// <summary>Der Vertrieb hat die Angaben geändert, während die Version entstand: Freigeben geht nur bewusst.</summary>
    public static async Task<IReadOnlyList<string>> WarnungenAsync(KalkulationEintrag k, KalkulationDbContext db, CancellationToken ct)
    {
        var positionen = await db.Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation == k.Nummer).Join(db.Anfragen.AsNoTracking().Where(a => a.Status == Anfragestatus.Offen), p => p.AnfrageId, a => a.Id,
            (p, a) => new { Position = p, Kopf = a }).OrderBy(x => x.Kopf.Nummer).ThenBy(x => x.Position.Position).ToListAsync(ct);
        var version = Vergleich(k);
        return [.. positionen.Select(x => (x.Position.Kennung, Offen: Offen(x.Position, x.Kopf, version))).Where(x => x.Offen.Count > 0)
            .Select(x => $"Anfrage {x.Kennung} ist nach dieser Kalkulation geändert: {string.Join("; ", x.Offen.Select(o => o.Text))}.")];
    }
}
