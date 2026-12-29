namespace TwErp.Dms.Contracts;

/// <summary>Zeile eines Schriftstücks in Lesereihenfolge.</summary>
/// <param name="Text">Sichtbarer Text; Abstände und Tabulatoren sind erhalten, weil daraus Spalten entstehen.</param>
/// <param name="Nummer">Ab 1, bei PDF je Seite; für die Angabe der Fundstelle.</param>
/// <param name="Zellen">Gefüllt, wenn die Zeile zu einer Tabelle mit Daten gehört.</param>
/// <param name="Tabelle">Laufende Nummer dieser Tabelle ab 1, sonst 0.</param>
/// <param name="Seite">Ab 1; 0 bei E-Mails.</param>
/// <param name="Sicherheit">0 bis 100; unter 100 nur bei Texterkennung, dann die des schwächsten Worts.</param>
/// <param name="Zitat">Als Zitat ausgezeichnet, gehört also zu einer älteren Nachricht.</param>
public sealed record Schriftzeile(string Text, int Nummer, IReadOnlyList<string>? Zellen = null, int Tabelle = 0, int Seite = 0, int Sicherheit = 100, bool Zitat = false);

/// <param name="Datum">Tag des Absendens.</param>
public sealed record Mailkopf(string? Betreff, string? AbsenderName, string? AbsenderAdresse, DateOnly? Datum);

/// <param name="Nummer">Ab 1; Inhalt über <c>/api/dms/dokumente/{id}/versionen/{version}/anhang/{nummer}</c>.</param>
/// <param name="Dateiname">Gesäubert, ohne Pfad.</param>
/// <param name="Eingebettet">Bild im Text (Logo, Signatur); gewöhnlich keine Unterlage.</param>
/// <param name="Hindernis">Klartext, wenn er sich nicht ablegen lässt (Typ, Größe).</param>
public sealed record Mailanhang(int Nummer, string Dateiname, long Groesse, bool Eingebettet, string? Hindernis = null);

/// <param name="Meldung">Klartext, wenn nichts gelesen wurde.</param>
/// <param name="Kopf">Nur bei E-Mails.</param>
/// <param name="Hinweise">Zum ganzen Schriftstück, z. B. „Gelesen sind die ersten 5 von 8 Seiten.“</param>
/// <param name="Texterkennung">Aus einem Bild gelesen: Kein Wert daraus ist sicher.</param>
public sealed record Schriftstueck(
    Auslesestand Stand, string? Meldung, Mailkopf? Kopf, IReadOnlyList<Schriftzeile> Zeilen, IReadOnlyList<Mailanhang> Anhaenge, IReadOnlyList<string> Hinweise, bool Texterkennung = false);

/// <summary>
/// Kommando: eine abgelegte E-Mail (.eml, .msg) oder ein Anschreiben (PDF) als Zeilen und Tabellen lesen. Was sie bedeuten, entscheidet der Aufrufer;
/// gespeichert wird nichts. Rechte wie beim Ansehen des Dokuments. Alle Texte sind fremder Inhalt.
/// </summary>
public interface IMailauslesung
{
    Task<Schriftstueck> LesenAsync(Dokumentverweis dokument, CancellationToken ct = default);
}
