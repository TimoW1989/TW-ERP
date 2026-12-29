using System.Globalization;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Persistenz;

// Vertrag IMailauslesung: derselbe Weg wie bei Zeichnungen (Recht am Dokument, Inhalt aus der Ablage, eingesperrter Leseprozess), anderes Ergebnis.
internal sealed partial class Zeichnungsauslesung
{
    private const string Eml = "eml", Msg = "msg";

    private static string? Mailtyp(string inhaltstyp) => inhaltstyp switch
    {
        Dateitypen.Eml => Eml,
        Dateitypen.Msg => Msg,
        _ => null,
    };

    public async Task<Schriftstueck> LesenAsync(Dokumentverweis dokument, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        if (await VersionAsync(dokument, ct) is not { } version)
        {
            return Leer(Auslesestand.NichtGefunden, "Das Dokument gibt es nicht, oder Sie dürfen es nicht sehen.");
        }
        var typ = Mailtyp(version.Inhaltstyp) ?? (Typ(version.Inhaltstyp) is { } blatt && blatt != Step ? blatt : null);
        if (typ is null)
        {
            return Leer(Auslesestand.NichtUnterstuetzt, "Aus diesem Dateityp lässt sich keine Anfrage lesen.");
        }
        var lesung = await LesenAsync(version, typ, ct);
        return lesung switch
        {
            { Abbruch: Leseabbruch.NichtVerfuegbar } => Leer(Auslesestand.NichtVerfuegbar, "Das Auslesen steht auf diesem Server nicht zur Verfügung. Bitte die Angaben von Hand erfassen."),
            { Abbruch: Leseabbruch.ZuLange } => Leer(Auslesestand.Fehlgeschlagen, "Das Auslesen hat zu lange gedauert. Bitte die Angaben von Hand erfassen."),
            { Dokument: { Befund: Rohbefund.Gelesen, Mail: { } mail } } => Mailregeln.Auswerten(mail, optionen.MaxBytes),
            { Dokument: { Befund: Rohbefund.Gelesen, Step: null } brief } => Tabellenleser.Lesen(brief),
            { Dokument.Befund: Rohbefund.Geschuetzt } => Leer(Auslesestand.Geschuetzt, typ is Eml or Msg ? "Die Mail ist verschlüsselt und lässt sich nicht lesen." : "Die Datei ist mit einem Kennwort geschützt."),
            { Dokument: not null } => Leer(Auslesestand.Beschaedigt, "Die Datei ist beschädigt oder unvollständig."),
            _ => Leer(Auslesestand.Fehlgeschlagen, "Die Datei ließ sich nicht auslesen. Bitte die Angaben von Hand erfassen."),
        };
    }

    /// <summary>Inhalt eines Anhangs mit gesäubertem Namen; null ohne Recht an der Mail oder ohne diesen Anhang. Geprüft wird er erst beim Ablegen.</summary>
    public async Task<byte[]?> AnhangAsync(Dokumentverweis dokument, int nummer, CancellationToken ct) =>
        nummer is >= 1 and <= Rohgrenzen.MaxAnhaenge && await VersionAsync(dokument, ct) is { } version && Mailtyp(version.Inhaltstyp) is { } typ
            ? await prozess.AnhangAsync(await InhaltAsync(version, ct), typ, nummer, optionen.MaxBytes, ct)
            : null;

    private static Schriftstueck Leer(Auslesestand stand, string meldung) => new(stand, meldung, null, [], [], []);
}
