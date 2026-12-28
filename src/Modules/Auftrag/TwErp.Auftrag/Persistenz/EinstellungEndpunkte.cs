using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Einstellungen der Aufträge unter <c>/api/auftrag/einstellung</c>; die Seite dazu ist OVA1.</summary>
internal static class EinstellungEndpunkte
{
    private const string Was = "Einstellung";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", async (Termindienst termine, CancellationToken ct) => Results.Ok(Ausgabe(await termine.EinstellungAsync(ct)))).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(AuftragBerechtigungen.EinstellungAendern);
    }

    private static EinstellungAusgabe Ausgabe(EinstellungEintrag e) => new(e.LieferzeitZuschnitt, e.LieferzeitArtikel, e.LieferzeitFertigteil, e.SelbstZuschnitt, e.SelbstArtikel, e.EndbetragAusweisen, e.Steuersatz, e.FreigabeProzent, e.FreigabeFreiEuro, e.Version);

    /// <summary>Lieferzeiten gelten sofort für offene Vorschläge, die Freigabegrenzen für jeden noch nicht bestätigten Auftrag, der Endbetrag ab dem nächsten Sichern; bestätigte Aufträge ändern sich nicht.</summary>
    private static async Task<IResult> Aendern(EinstellungEingabe e, AuftragDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        foreach (var (feld, tage) in new[] { ("lieferzeitZuschnitt", e.LieferzeitZuschnitt), ("lieferzeitArtikel", e.LieferzeitArtikel), ("lieferzeitFertigteil", e.LieferzeitFertigteil) })
        {
            if (tage is < 0 or > Auftragsregeln.LieferzeitMaxAt)
            {
                fehler[feld] = $"Zwischen 0 und {Auftragsregeln.LieferzeitMaxAt} Arbeitstagen, oder leer für keine Vorgabe.";
            }
        }
        foreach (var (feld, wert) in new[] { ("selbstZuschnitt", e.SelbstZuschnitt), ("selbstArtikel", e.SelbstArtikel), ("endbetragAusweisen", e.EndbetragAusweisen) })
        {
            if (wert is null)
            {
                fehler[feld] = "Bitte wählen.";
            }
        }
        if (e.Steuersatz is not (>= 0m and <= 100m) || decimal.Round(e.Steuersatz.Value, 2) != e.Steuersatz)
        {
            fehler["steuersatz"] = "Zwischen 0 und 100 %, höchstens zwei Nachkommastellen.";
        }
        if (e.FreigabeProzent is < 0m or > 100m || (e.FreigabeProzent is { } prozent && decimal.Round(prozent, 2) != prozent))
        {
            fehler["freigabeProzent"] = "Zwischen 0 und 100 %, höchstens zwei Nachkommastellen.";
        }
        if (e.FreigabeFreiEuro is < 0m or > Auftragsregeln.PreisMax || (e.FreigabeFreiEuro is { } euro && decimal.Round(euro, 2) != euro))
        {
            fehler["freigabeFreiEuro"] = "Ein Betrag ab 0 €, höchstens zwei Nachkommastellen.";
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
        (satz.LieferzeitZuschnitt, satz.LieferzeitArtikel, satz.LieferzeitFertigteil) = (e.LieferzeitZuschnitt, e.LieferzeitArtikel, e.LieferzeitFertigteil);
        (satz.SelbstZuschnitt, satz.SelbstArtikel, satz.EndbetragAusweisen) = (e.SelbstZuschnitt!.Value, e.SelbstArtikel!.Value, e.EndbetragAusweisen!.Value);
        (satz.Steuersatz, satz.GeaendertAm) = (e.Steuersatz!.Value, DateTimeOffset.UtcNow);
        (satz.FreigabeProzent, satz.FreigabeFreiEuro) = (e.FreigabeProzent ?? satz.FreigabeProzent, e.FreigabeFreiEuro ?? satz.FreigabeFreiEuro);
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
