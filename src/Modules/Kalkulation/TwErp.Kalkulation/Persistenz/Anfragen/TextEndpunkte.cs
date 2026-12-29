using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Entweder eingefügter Text oder eine abgelegte Datei (Mail, Anschreiben).</summary>
/// <param name="Dateiname">Name der Datei für die Angabe der Quelle.</param>
public sealed record Textauftrag(string? Text = null, Dokumentverweis? Dokument = null, string? Dateiname = null);

/// <param name="Partner">Partnernummer; null = nur der Name aus der Nachricht.</param>
/// <param name="Quelle">Warum dieser Kunde vorgeschlagen ist, ohne Mailadresse.</param>
public sealed record Kundenvorschlag(string Name, string? Partner, Verlaesslichkeit Stufe, string Quelle);

/// <summary>Was in der Nachricht steht, als Vorschlag; gespeichert ist nichts.</summary>
/// <param name="Meldung">Klartext, wenn nichts gelesen wurde.</param>
/// <param name="Kunden">Der wahrscheinlichste zuerst.</param>
/// <param name="Anhaenge">Anhänge der Mail; ihr Inhalt kommt vom Modul dms.</param>
public sealed record Textantwort(
    Auslesestand Stand, string? Meldung, IReadOnlyList<Kundenvorschlag> Kunden, IReadOnlyDictionary<string, IReadOnlyList<Textwert>> Kopf, IReadOnlyList<Textposition> Positionen,
    IReadOnlyList<Mailanhang> Anhaenge, IReadOnlyList<string> Hinweise);

/// <summary>Anfrage aus Mail, Anschreiben oder eingefügtem Text lesen: <c>POST /api/kalkulation/anfragen/text</c>.</summary>
internal static class TextEndpunkte
{
    /// <summary>Mehr Text hat keine Anfrage; darüber ist es eine andere Datei.</summary>
    public const int MaxZeichen = 300_000;

    public static AutomatikDefinition Automatik { get; } = new("kalkulation.anfragetext.lesen", "Anfrage aus Mail und Text vorschlagen",
        "Liest Kunde, Ansprechpartner, Kundenreferenz, Fristen und Teile aus einer abgelegten E-Mail, einem Anschreiben oder eingefügtem Text und nimmt die Anhänge einer E-Mail mit auf. Alles steht als „nicht gesichert“ in der Anfrage. Ausgeschaltet wird eine E-Mail nur als Unterlage abgelegt.",
        Automatikstufe.Vorschlagen);

    public static void MapAnfragetext(this RouteGroupBuilder g) => g.MapPost("/text", Lesen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);

    private static async Task<IResult> Lesen(Textauftrag e, IServiceProvider dienste, IAutomatiken automatiken, IBerechtigungen rechte, CancellationToken ct)
    {
        if (e.Dokument is null && string.IsNullOrWhiteSpace(e.Text))
        {
            return AnfrageAntworten.Ungueltig("text", "Der Text fehlt.");
        }
        if (e.Text?.Length > MaxZeichen)
        {
            return AnfrageAntworten.Ungueltig("text", $"Höchstens {MaxZeichen / 1000}.000 Zeichen auf einmal.");
        }
        if (!await automatiken.IstAktivAsync(Automatik.Kennung, ct))
        {
            return Results.Ok(Leer(Auslesestand.NichtVerfuegbar, "Das Lesen von Anfragen ist ausgeschaltet."));
        }
        Anfragelesung lesung;
        Schriftstueck? schrift = null;
        if (e.Dokument is { } dokument)
        {
            // Rechte am Dokument prüft das Modul dms; ein fremder Eingang gilt als nicht gefunden.
            if (dienste.GetService<IMailauslesung>() is not { } auslesung)
            {
                return Results.Ok(Leer(Auslesestand.NichtVerfuegbar, "Das Auslesen steht nicht zur Verfügung."));
            }
            schrift = await auslesung.LesenAsync(dokument, ct);
            if (schrift.Stand != Auslesestand.Gelesen)
            {
                return Results.Ok(Leer(schrift.Stand, schrift.Meldung) with { Hinweise = schrift.Hinweise });
            }
            lesung = Anfragetext.Lesen(schrift.Zeilen, schrift.Kopf, Materialstamm.Heute(), schrift.Kopf is not null ? "Mail" : Titel(e.Dateiname), [.. schrift.Anhaenge.Select(a => a.Dateiname)], schrift.Texterkennung);
        }
        else
        {
            lesung = Anfragetext.Lesen(e.Text, Materialstamm.Heute());
        }
        var kopf = lesung.Kopf;
        if (kopf.ContainsKey("ansprechpartner") && !await rechte.HatAsync(PartnerFeldrechte.AnsprechpartnerSehen, ct))
        {
            kopf = kopf.Where(k => k.Key != "ansprechpartner").ToDictionary(k => k.Key, k => k.Value);
        }
        var kunden = await KundenAsync(lesung, dienste, ct);
        var leer = lesung.Positionen.Count == 0 && kopf.Count == 0 && kunden.Count == 0;
        return Results.Ok(new Textantwort(leer ? Auslesestand.OhneAngaben : Auslesestand.Gelesen, leer ? "In dem Text stehen keine Angaben zu einer Anfrage." : null,
            kunden, kopf, lesung.Positionen, schrift?.Anhaenge ?? [], [.. schrift?.Hinweise ?? [], .. lesung.Hinweise]));
    }

    private static string Titel(string? dateiname) => string.IsNullOrWhiteSpace(dateiname) ? "Anschreiben" : dateiname.Length > 120 ? dateiname[..120] : dateiname;

    /// <summary>Aus dem Kundenstamm, sonst der Firmenname als Angebot: Ein falscher Kunde hinge an jedem Vorartikel.</summary>
    private static async Task<IReadOnlyList<Kundenvorschlag>> KundenAsync(Anfragelesung lesung, IServiceProvider dienste, CancellationToken ct)
    {
        var firmen = lesung.Kopf.GetValueOrDefault("firma") ?? [];
        var bekannte = dienste.GetService<IKundenAuskunft>() is { } stamm ? await stamm.ZumAbsenderAsync(lesung.Absender, [.. firmen.Select(f => f.Wert)], ct) : [];
        return bekannte.Count > 0
            ? [.. bekannte.Select(k => new Kundenvorschlag(k.Kurzname, k.Nummer, k.Genau ? Verlaesslichkeit.Sicher : bekannte.Count == 1 ? Verlaesslichkeit.Wahrscheinlich : Verlaesslichkeit.Unsicher,
                bekannte.Count == 1 ? k.Grund : $"{k.Grund} Das gilt für mehrere Kunden."))]
            : [.. firmen.Where(f => f.Wert.Length <= AnfrageEintrag.KundeMaxLaenge).Select(f => new Kundenvorschlag(f.Wert, null, Verlaesslichkeit.Unsicher, $"Steht in der Nachricht ({f.Quelle}), nicht im Kundenstamm."))];
    }

    private static Textantwort Leer(Auslesestand stand, string? meldung) => new(stand, meldung, [], new Dictionary<string, IReadOnlyList<Textwert>>(), [], [], []);
}
