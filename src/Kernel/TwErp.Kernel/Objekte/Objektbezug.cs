namespace TwErp.Kernel.Objekte;

/// <summary>
/// Verweis auf ein Geschäftsobjekt eines beliebigen Moduls über seinen fachlichen Schlüssel (Zielmodell „Objektbezug“), z. B.
/// <c>material</c> / <c>Artikel</c> / <c>50000005</c>. Kein Fremdschlüssel: das Objekt kann inzwischen fehlen.
/// </summary>
public sealed record Objektbezug(string Modul, string Objektart, string Schluessel);
