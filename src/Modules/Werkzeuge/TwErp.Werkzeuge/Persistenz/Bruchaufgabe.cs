using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Automatik „Nach einem Bruch die Ursache prüfen“. Der Halter und die Schnittwerte ändern sich dadurch nicht.</summary>
internal sealed class Bruchaufgabe(WerkzeugeDbContext db, TimeProvider zeit) : IAufgabenquelle
{
    /// <summary>Ältere Meldungen erzeugen keine Aufgabe mehr.</summary>
    private const int Tage = 60;

    public static AutomatikDefinition Definition { get; } = new("werkzeuge.bruch.erinnern", "Nach einem Werkzeugbruch die Ursache prüfen",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, wenn ein Werkzeug im Halter als gebrochen gemeldet wird. Schnittwerte und Werkzeuglisten bleiben, wie sie sind.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; die Meldung bleibt im Verlauf des Halters.");

    public static Vorgangstyp Vorgangstyp { get; } = new("werkzeuge.bruch.pruefen", "Werkzeugbruch prüfen", ExemplarEintrag.Objektart, WerkzeugeBerechtigungen.StammAendern, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 24,
        EskalationStunden = 24,
        ErledigtSichSobald = "die Meldung zurückgenommen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var ab = Betriebsuhr.Heute(zeit).AddDays(-Tage);
        var brueche = await db.Exemplarbewegungen.AsNoTracking().Where(b => b.Art == Exemplarbewegungsart.Bruch && b.Tag >= ab && !db.Exemplarbewegungen.Any(s => s.StornoZuId == b.Id))
            .Join(db.Exemplare, b => b.ExemplarId, h => h.Id, (b, h) => new { b.Id, h.Kennzeichen, b.Komplettwerkzeug, b.Arbeitsplatz, b.Platz, b.Tag, b.BezugObjektart, b.BezugSchluessel }).Where(b => schluessel == null || schluessel.Contains(b.Kennzeichen)).ToListAsync(ct);
        return [.. brueche.Select(b => new Aufgabensoll(b.Kennzeichen, $"bruch:{b.Id:N}",
            $"{b.Komplettwerkzeug} ist am {b.Tag:dd.MM.yyyy} gebrochen{(b.Platz is { } p ? $" ({Halterdienst.Platztext(b.Arbeitsplatz!, p)})" : "")}{(b.BezugSchluessel is { } s ? $", {b.BezugObjektart} {s}" : "")}. Passen Schnittwerte, Auskraglänge und Schneidstoff?"))];
    }
}
