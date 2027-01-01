using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Data.Suche;

/// <summary>
/// Befehlsfeld: Beleg zur Nummer unter <c>/api/system/nummern?nummer=…</c>. Jeder Angemeldete darf fragen; was er nicht sehen darf, lassen
/// die Module weg, und die Antwort ist dieselbe leere Liste wie bei einer unbekannten Nummer.
/// </summary>
internal static class Nummernauskunft
{
    public static void Map(RouteGroupBuilder system) => system.MapGet("/nummern", Finden).ErfordertDatenbankUndMandant().NurAngemeldet();

    private static async Task<IResult> Finden(string? nummer, IEnumerable<INummernsuche> suchen, CancellationToken ct)
    {
        List<Nummerntreffer> treffer = [];
        // Ein NUL-Zeichen nimmt PostgreSQL nicht an; so heißt auch nichts.
        if (nummer?.Trim() is { Length: > 0 and <= Belegnummer.MaxLaenge } gesucht && !gesucht.Contains('\0', StringComparison.Ordinal))
        {
            // Nacheinander: Eine Anfrage hält höchstens eine Verbindung.
            foreach (var suche in suchen)
            {
                treffer.AddRange(await suche.FindeAsync(gesucht, ct));
            }
            // Unter drei Zeichen hilft kein Index, und die Antwort wäre beliebig.
            if (treffer.Count == 0 && gesucht.Length >= 3)
            {
                foreach (var suche in suchen)
                {
                    treffer.AddRange(await suche.SucheAsync(gesucht, ct));
                }
            }
        }
        return Results.Ok(treffer);
    }
}
