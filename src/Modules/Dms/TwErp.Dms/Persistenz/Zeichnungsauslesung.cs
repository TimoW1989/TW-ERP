using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Dms.Domain.Auslesen;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Objekte;

namespace TwErp.Dms.Persistenz;

/// <summary>
/// Merkt sich die letzten Lesungen je Dateiinhalt, damit das Bestätigen und ein zweiter Aufruf die Texterkennung nicht wiederholen. Nur im
/// Arbeitsspeicher; der Zugriff ist vorher am Dokument geprüft.
/// </summary>
internal sealed class Lesespeicher
{
    private const int Plaetze = 300;

    private readonly Lock _sperre = new();
    private readonly LinkedList<(string Sha256, Leseergebnis Lesung)> _liste = new();

    public Leseergebnis? Finde(string sha256)
    {
        lock (_sperre)
        {
            return _liste.FirstOrDefault(e => e.Sha256 == sha256).Lesung;
        }
    }

    public void Merke(string sha256, Leseergebnis lesung)
    {
        lock (_sperre)
        {
            _liste.AddFirst((sha256, lesung));
            if (_liste.Count > Plaetze)
            {
                _liste.RemoveLast();
            }
        }
    }
}

/// <summary>Verbindet Ablage, Leseprozess und Regeln. Während der Leseprozess arbeitet, ist keine Datenbankverbindung belegt.</summary>
internal sealed partial class Zeichnungsauslesung(DmsDbContext db, Dokumentzugriff zugriff, DmsOptionen optionen, IAutomatiken automatiken, ILeseprozess prozess, Lesespeicher speicher, Schriftfeldvorlagen vorlagen) : IZeichnungsauslesung, IMailauslesung
{
    public async Task<Ausleseergebnis> AuslesenAsync(Dokumentverweis dokument, string? kunde = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        if (!await automatiken.IstAktivAsync(DmsAutomatiken.Auslesen.Kennung, ct))
        {
            return Ohne(Auslesestand.NichtVerfuegbar, "Das Auslesen von Zeichnungen ist ausgeschaltet.");
        }
        if (await VersionAsync(dokument, ct) is not { } version)
        {
            return Ohne(Auslesestand.NichtGefunden, "Das Dokument gibt es nicht, oder Sie dürfen es nicht sehen.");
        }
        if (Typ(version.Inhaltstyp) is not { } typ)
        {
            return Ohne(Auslesestand.NichtUnterstuetzt, "Aus diesem Dateityp lassen sich keine Angaben lesen (möglich: PDF, JPG, PNG, STEP).");
        }
        var bekannt = Vorlagenregeln.Kundenschluessel(kunde) is { } schluessel ? await vorlagen.ZuAsync(schluessel, ct) : [];
        var lesung = await LesenAsync(version, typ, ct);
        if (lesung.Dokument is not { } roh)
        {
            return lesung.Abbruch switch
            {
                Leseabbruch.NichtVerfuegbar => Ohne(Auslesestand.NichtVerfuegbar, "Das Auslesen steht auf diesem Server nicht zur Verfügung. Bitte die Angaben von Hand erfassen."),
                Leseabbruch.ZuLange => Ohne(Auslesestand.Fehlgeschlagen, "Das Auslesen hat zu lange gedauert. Bitte die Angaben von Hand erfassen."),
                _ => Ohne(Auslesestand.Fehlgeschlagen, "Die Datei ließ sich nicht auslesen. Bitte die Angaben von Hand erfassen."),
            };
        }
        switch (roh.Befund)
        {
            case Rohbefund.Geschuetzt:
                return Ohne(Auslesestand.Geschuetzt, "Die Datei ist mit einem Kennwort geschützt.");
            case Rohbefund.Beschaedigt:
                return Ohne(Auslesestand.Beschaedigt, "Die Datei ist beschädigt oder unvollständig.");
            case Rohbefund.NichtUnterstuetzt:
                return Ohne(Auslesestand.NichtUnterstuetzt, "Diese Bauart der Datei lässt sich nicht lesen.");
            case Rohbefund.Gelesen when roh.Step is null && Tabellenleser.IstAnschreiben(roh):
                return new(Auslesestand.OhneAngaben, "Das ist ein Anschreiben und keine Zeichnung.", roh.Seitenzahl, [], null, null, [], true);
            default:
                return roh.Step is { } step ? Stepregeln.Auswerten(step, version.Dateiname) : Zeichnung(lesung, roh, version.Dateiname, bekannt);
        }
    }

    public async Task BestaetigtAsync(Dokumentverweis dokument, string kunde, IReadOnlyDictionary<Zeichnungsfeld, string> werte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        ArgumentNullException.ThrowIfNull(werte);
        if (Vorlagenregeln.Kundenschluessel(kunde) is not { } schluessel || !await automatiken.IstAktivAsync(DmsAutomatiken.Auslesen.Kennung, ct)
            || await VersionAsync(dokument, ct) is not { } version || Typ(version.Inhaltstyp) is not { } typ || typ == Step)
        {
            return;
        }
        if ((await LesenAsync(version, typ, ct)).Dokument is { Befund: Rohbefund.Gelesen } roh && !Tabellenleser.IstAnschreiben(roh))
        {
            await vorlagen.LernenAsync(schluessel, dokument, Schriftfeldleser.Lagen(roh, werte), ct);
        }
    }

    public Task VergessenAsync(string kunde, CancellationToken ct = default) =>
        Vorlagenregeln.Kundenschluessel(kunde) is { } schluessel ? vorlagen.VergessenAsync(schluessel, ct) : Task.CompletedTask;

    /// <summary>Seite als PNG zum Ansehen neben den gelesenen Werten; null ohne Recht, ohne diese Seite oder wenn es kein Bild gibt.</summary>
    public async Task<byte[]?> SeiteAsync(Dokumentverweis dokument, int seite, CancellationToken ct) =>
        seite is >= 1 and <= 100 && await VersionAsync(dokument, ct) is { } version && Typ(version.Inhaltstyp) is { } typ && typ != Step
            ? await prozess.SeiteAsync(await InhaltAsync(version, ct), typ, seite, ct)
            : null;

    private const string Step = "step";

    private static string? Typ(string inhaltstyp) => inhaltstyp switch
    {
        Dateitypen.Pdf => "pdf",
        Dateitypen.Png => "png",
        Dateitypen.Jpeg => "jpeg",
        Dateitypen.Step => Step,
        _ => null,
    };

    private static Ausleseergebnis Ohne(Auslesestand stand, string meldung) => new(stand, meldung, 0, [], null, null, []);

    private static Ausleseergebnis Zeichnung(Leseergebnis lesung, Rohdokument roh, string dateiname, IReadOnlyList<Schriftfeldlage> bekannt)
    {
        var (felder, gewicht, hinweise) = Schriftfeldleser.Auswerten(roh, dateiname, bekannt, lesung.Nachlesungen);
        return felder.Any(f => f.Stand != Feldstand.NichtGefunden)
            ? new(Auslesestand.Gelesen, null, roh.Seitenzahl, felder, gewicht, null, hinweise)
            : new(Auslesestand.OhneAngaben, "Auf der Zeichnung wurde kein Schriftfeld erkannt.", roh.Seitenzahl, felder, null, null, hinweise);
    }

    /// <summary>Version samt Name und Typ, wenn der Benutzer das Objekt sehen darf und das Dokument nicht entfernt ist.</summary>
    private async Task<DokumentversionEintrag?> VersionAsync(Dokumentverweis v, CancellationToken ct)
    {
        var bezug = await db.Dokumente.AsNoTracking().Where(d => d.Id == v.Dokument && d.EntferntAm == null).Select(d => new Objektbezug(d.Modul, d.Objektart, d.Schluessel)).FirstOrDefaultAsync(ct);
        return bezug is not null && await zugriff.FindeAsync(bezug, ct) is not null
            ? await db.Dokumente.AsNoTracking().Where(d => d.Id == v.Dokument).SelectMany(d => d.Versionen).FirstOrDefaultAsync(x => x.Nummer == v.Version, ct)
            : null;
    }

    private async Task<Leseergebnis> LesenAsync(DokumentversionEintrag version, string typ, CancellationToken ct)
    {
        if (speicher.Finde(version.Sha256) is { } gemerkt)
        {
            return gemerkt;
        }
        var datei = await InhaltAsync(version, ct);
        var lesung = await prozess.LesenAsync(datei, typ, Erkennungsart.Auto, ct);
        // Manche CAD-Systeme zeichnen die Schrift als Linien; der wenige echte Text ist dann nur ein Stempel. Dann zählt das Bild.
        if (lesung.Dokument is { Befund: Rohbefund.Gelesen, Step: null } roh && roh.Seiten.Any(s => s.Quelle == Textquelle.Text) && !Tabellenleser.IstAnschreiben(roh) && Schriftfeldleser.OhneSchriftfeld(roh)
            && await prozess.LesenAsync(datei, typ, Erkennungsart.Immer, ct) is { Dokument: { Befund: Rohbefund.Gelesen } bild } erkannt && !Schriftfeldleser.OhneSchriftfeld(bild))
        {
            lesung = erkannt;
        }
        // Zeitüberschreitung und fehlender Schutz können beim nächsten Mal anders ausgehen.
        if (lesung.Abbruch == Leseabbruch.Keiner && lesung.Dokument?.Mail is null)
        {
            speicher.Merke(version.Sha256, lesung);
        }
        return lesung;
    }

    private async Task<byte[]> InhaltAsync(DokumentversionEintrag version, CancellationToken ct)
    {
        var datei = GC.AllocateUninitializedArray<byte>(checked((int)version.Groesse));
        var ab = 0;
        await foreach (var block in db.Dateien.Where(d => d.Id == version.DateiId).Join(db.Bloecke, d => d.Id, b => b.DateiId, (d, b) => b).OrderBy(b => b.Nummer).Select(b => b.Daten).AsAsyncEnumerable().WithCancellation(ct))
        {
            block.CopyTo(datei, ab);
            ab += block.Length;
        }
        return datei;
    }
}
