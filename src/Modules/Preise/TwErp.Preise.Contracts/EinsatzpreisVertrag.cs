using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Preise.Contracts;

/// <summary>
/// Frage nach dem Preis eines Materials, das eingesetzt wird. Gesucht wird erst nach dem Artikel, dann nach Werkstoff mit Sorte, Form und Dicke.
/// </summary>
/// <param name="Einheit">Preis je dieser Einheit (KG, M, M2, STK …); null = in der Einheit, in der er gepflegt ist.</param>
/// <param name="DickeMm">Ausgangsdicke bei Platte und Blech.</param>
/// <param name="Umrechnung">Basiseinheit und Brücken, wenn die gefragte Einheit von der gepflegten abweicht. Beim Zuschnitt ist ein Stück ein Zuschnitt.</param>
/// <param name="Zuschnitt">Das Material wird zugeschnitten: Ein Preis je Stück des Artikels meint dann die ganze Platte oder Stange, bei Platte und Blech einer je Meter die volle Breite.</param>
/// <param name="Artikeleinheiten">Einheiten des Artikels selbst (1 Stk = 38,8926 kg). Damit gilt ein Preis der ganzen Platte auch für den Zuschnitt, über kg oder m²; ohne sie nicht.</param>
public sealed record Einsatzanfrage(string? Artikel, string? Werkstoff, string? Sorte = null, string? Form = null, decimal? DickeMm = null, string? Einheit = null, Artikelumrechnung? Umrechnung = null,
    bool Zuschnitt = false, Artikelumrechnung? Artikeleinheiten = null);

/// <summary>Gefundener Einkaufspreis eines Materials. Kein Verkaufspreis, und nie für Benutzer ohne Kostenrecht.</summary>
/// <param name="Betrag">Je 1 <paramref name="Einheit"/>, größer als 0, höchstens sechs Nachkommastellen; Geld wird erst im Beleg gerundet.</param>
/// <param name="Herkunft">Lesbar und ohne Betrag, z. B. „Materialpreis PE1000 ab 01.12.2026“.</param>
/// <param name="Hinweis">Ein genauerer Preis gilt nicht (abgelaufen, falsche Einheit), deshalb gilt der allgemeinere; ohne Betrag.</param>
public sealed record Einsatzpreis([property: Feldrecht(PreiseRechte.EinsatzSehen)] decimal Betrag, string Einheit, DateOnly GueltigAb, DateOnly? GueltigBis, string Herkunft, string? Hinweis);

/// <summary>Genau ein Preis oder der Grund, warum es keinen gibt. 0 ist nie ein Ergebnis.</summary>
/// <param name="KeinPreis">Grund in Klartext, ohne Betrag; null, wenn <paramref name="Preis"/> gesetzt ist.</param>
/// <param name="Abgelaufen">Es gab einen passenden Preis, er gilt am Stichtag nicht mehr.</param>
public sealed record Einsatzauskunft(DateOnly Stichtag, Einsatzpreis? Preis, string? KeinPreis, bool Abgelaufen = false);

/// <summary>
/// Preise für Einsatzmaterial (EK-seitig, Pflege in VK16), getrennt von <see cref="IPreisAuskunft"/>: Verkaufspreise und Einsatzpreise stehen in verschiedenen Tabellen und kommen nie über dieselbe Methode.
/// Der Aufrufer muss vorher prüfen, dass sein Benutzer Kosten sehen darf, und darf den Betrag nur in Feldern mit Kostenrecht ausgeben.
/// </summary>
public interface IEinsatzpreisAuskunft
{
    /// <summary>Stehen die Materialpreise schon hier? Falsch, solange Altwerte eines <see cref="IEinsatzpreisVorlaeufer"/> nicht übernommen sind; dann gelten jene.</summary>
    Task<bool> FuehrtAsync(CancellationToken ct = default);

    /// <summary>Preise am Stichtag, in der Reihenfolge der Anfragen.</summary>
    Task<IReadOnlyList<Einsatzauskunft>> PreiseAsync(IReadOnlyList<Einsatzanfrage> anfragen, DateOnly stichtag, CancellationToken ct = default);
}

/// <summary>Altwert eines Werkstoffs, wie er bisher galt.</summary>
/// <param name="Stand">Tag, seit dem er gilt; wird „gültig ab“.</param>
public sealed record Einsatzaltwert(string Werkstoff, decimal Preis, string Einheit, DateOnly Stand);

/// <summary>
/// Modul, das Materialpreise bisher selbst geführt hat. Seine Werte gelten, bis sie jemand in VK16 übernimmt; danach bleiben sie dort nur noch lesbar.
/// </summary>
[Erweiterungspunkt]
public interface IEinsatzpreisVorlaeufer
{
    /// <summary>Wo die Altwerte stehen, z. B. „Richtpreise Material (KA13)“.</summary>
    string Name { get; }

    Task<IReadOnlyList<Einsatzaltwert>> LesenAsync(CancellationToken ct = default);
}
