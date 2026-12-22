using System.Text.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Zeilen einer Listenantwort: seitenweise (<c>zeilen</c>) bei großen Beständen, sonst das Array selbst.</summary>
internal static class Listenzeilen
{
    public static JsonElement.ArrayEnumerator Zeilen(this JsonElement antwort) =>
        (antwort.ValueKind == JsonValueKind.Object ? antwort.GetProperty("zeilen") : antwort).EnumerateArray();

    public static JsonArray Zeilen(this JsonNode antwort) => (antwort as JsonArray) ?? antwort["zeilen"]!.AsArray();
}
