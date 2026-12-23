using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Angebot.Persistenz;

/// <summary>Einstellungen des Angebots unter <c>/api/angebot/einstellung</c>; die Seite dazu ist OVA2.</summary>
internal static class EinstellungEndpunkte
{
    private const string Was = "Einstellung";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", async (Angebotsdienst dienst, CancellationToken ct) => Results.Ok(Ausgabe(await dienst.EinstellungAsync(ct)))).Berechtigung(AngebotBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(AngebotBerechtigungen.EinstellungAendern);
    }

    private static EinstellungAusgabe Ausgabe(EinstellungEintrag e) => new(e.GueltigkeitTage, e.EndbetragAusweisen, e.Steuersatz, e.FreigabeAbWert, e.FreigabeAbNachlass, e.Version, e.FreigabeAbFreiemPreis, e.FreigabeAbTagen, e.VierAugen, e.NachfassenNachVersand,
        e.NachfassenVorAblauf);

    /// <summary>Gilt für Entwürfe ab dem nächsten Sichern; ausgegebene Angebote ändern sich nicht.</summary>
    private static async Task<IResult> Aendern(EinstellungEingabe e, AngebotDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.GueltigkeitTage is not (>= 1 and <= Angebotsregeln.GueltigkeitMaxTage))
        {
            fehler["gueltigkeitTage"] = $"Zwischen 1 und {Angebotsregeln.GueltigkeitMaxTage} Tagen.";
        }
        if (e.EndbetragAusweisen is null)
        {
            fehler["endbetragAusweisen"] = "Bitte wählen.";
        }
        if (e.Steuersatz is not (>= 0m and <= 100m))
        {
            fehler["steuersatz"] = "Zwischen 0 und 100 %.";
        }
        if (e.FreigabeAbWert is not (>= 0m and <= Angebotsregeln.PreisMax))
        {
            fehler["freigabeAbWert"] = "Ein Betrag ab 0 €.";
        }
        if (e.FreigabeAbNachlass is not (>= 0m and <= 100m))
        {
            fehler["freigabeAbNachlass"] = "Zwischen 0 und 100 %.";
        }
        if (e.FreigabeAbFreiemPreis is < 0m or > Angebotsregeln.PreisMax)
        {
            fehler["freigabeAbFreiemPreis"] = "Ein Betrag ab 0 €, oder leer für keine Prüfung.";
        }
        if (e.FreigabeAbTagen is not (>= 1 and <= Angebotsregeln.GueltigkeitMaxTage))
        {
            fehler["freigabeAbTagen"] = $"Zwischen 1 und {Angebotsregeln.GueltigkeitMaxTage} Tagen.";
        }
        if (e.VierAugen is null)
        {
            fehler["vierAugen"] = "Bitte wählen.";
        }
        foreach (var (feld, tage) in new[] { ("nachfassenNachVersand", e.NachfassenNachVersand), ("nachfassenVorAblauf", e.NachfassenVorAblauf) })
        {
            if (tage is not (>= 0 and <= 60))
            {
                fehler[feld] = "Zwischen 0 und 60 Arbeitstagen.";
            }
        }
        foreach (var (feld, wert) in new[] { ("steuersatz", e.Steuersatz), ("freigabeAbWert", e.FreigabeAbWert), ("freigabeAbNachlass", e.FreigabeAbNachlass), ("freigabeAbFreiemPreis", e.FreigabeAbFreiemPreis) })
        {
            if (wert is { } w && decimal.Round(w, 2) != w)
            {
                fehler.TryAdd(feld, "Höchstens zwei Nachkommastellen.");
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (satz is null)
        {
            satz = new EinstellungEintrag { Id = Guid.CreateVersion7(), Version = 1 };
            db.Einstellungen.Add(satz);
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        (satz.GueltigkeitTage, satz.EndbetragAusweisen, satz.Steuersatz) = (e.GueltigkeitTage!.Value, e.EndbetragAusweisen!.Value, e.Steuersatz!.Value);
        (satz.FreigabeAbWert, satz.FreigabeAbNachlass, satz.GeaendertAm) = (e.FreigabeAbWert!.Value, e.FreigabeAbNachlass!.Value, DateTimeOffset.UtcNow);
        (satz.FreigabeAbFreiemPreis, satz.FreigabeAbTagen, satz.VierAugen) = (e.FreigabeAbFreiemPreis, e.FreigabeAbTagen!.Value, e.VierAugen!.Value);
        (satz.NachfassenNachVersand, satz.NachfassenVorAblauf) = (e.NachfassenNachVersand!.Value, e.NachfassenVorAblauf!.Value);
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(Ausgabe(satz));
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.Konflikt(Was, null);
        }
    }
}
