using Microsoft.AspNetCore.Http;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Einheitliche Fehlerantworten (ProblemDetails, deutsch).</summary>
internal static class Antworten
{
    public static IResult NichtGefunden() =>
        Results.Problem(title: "Aufgabe nicht gefunden", detail: "Die Aufgabe gibt es nicht oder Sie dürfen das Objekt dazu nicht sehen.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Gleich, ob es sie nicht gibt oder der Benutzer nicht dazugehört.</summary>
    public static IResult RueckfrageNichtGefunden() =>
        Results.Problem(title: "Rückfrage nicht gefunden", detail: "Die Rückfrage gibt es nicht, oder Sie sind nicht daran beteiligt.", statusCode: StatusCodes.Status404NotFound);

    public static IResult ObjektNichtGefunden() =>
        Results.Problem(title: "Nicht gefunden", detail: "Das gibt es nicht, oder Sie dürfen es nicht sehen.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Die Rückfrage steht inzwischen anders; die Eingabe bleibt auf dem Bildschirm.</summary>
    public static IResult Ueberholt(string grund, int version) => Results.Problem(
        title: grund, detail: $"{grund} Bitte neu laden.", statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = version });

    public static IResult Konflikt(string was, int? aktuelleVersion) => Results.Problem(
        title: $"{was} wurde inzwischen geändert",
        detail: $"{was} wurde inzwischen geändert, von jemand anderem oder vom System. Neu laden und die Änderung erneut vornehmen.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelleVersion });

    public static IResult Ungueltig(string was, IReadOnlyDictionary<string, string> fehler) => Results.ValidationProblem(
        fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), detail: string.Join(" ", fehler.Values), title: $"{was} ungültig");

    public static IResult Ungueltig(string was, string feld, string meldung) => Ungueltig(was, new Dictionary<string, string> { [feld] = meldung });
}
