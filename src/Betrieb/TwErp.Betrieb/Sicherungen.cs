using System.Globalization;
using System.Text;
using System.Text.Json;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>Welche Sicherungen bleiben. Von Hand angelegte löscht das Werkzeug nie.</summary>
internal static class Aufbewahrung
{
    public const string Taeglich = "taeglich-";
    public const string VorUpdate = "vor-update-";
    public const string VorRuecksichern = "vor-ruecksichern-";

    public const string Zeitformat = "yyyyMMdd-HHmmss";

    /// <summary>Zeitpunkt aus dem Dateinamen; null, wenn er keinen hat.</summary>
    public static DateTime? Zeitpunkt(string datei)
    {
        var name = Path.GetFileNameWithoutExtension(datei);
        return name.Length > Zeitformat.Length && DateTime.TryParseExact(name[^Zeitformat.Length..], Zeitformat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var z) ? z : null;
    }

    /// <summary>
    /// Zu löschende Dateien: Prod behält 14 Nächte und dazu je eine aus acht Wochen, Dev 3 Nächte; dazu je Umgebung die letzten fünf vor einem Update
    /// oder Einspielen, und immer die, die <c>zurueck</c> von der aktiven Version braucht.
    /// </summary>
    public static IReadOnlyList<string> Ueberzaehlige(IEnumerable<string> dateien, string kennung, string? aktiveVersion)
    {
        var alle = dateien.Select(d => (Datei: d, Name: Path.GetFileName(d), Zeit: Zeitpunkt(d))).Where(d => d.Zeit is not null)
            .OrderByDescending(d => d.Zeit).ToList();
        var naechte = alle.Where(d => d.Name.StartsWith(Taeglich, StringComparison.Ordinal)).ToList();
        var behalten = naechte.Take(kennung == "prod" ? 14 : 3).ToHashSet();
        if (kennung == "prod")
        {
            // Je Kalenderwoche die jüngste.
            behalten.UnionWith(naechte.GroupBy(d => (ISOWeek.GetYear(d.Zeit!.Value), ISOWeek.GetWeekOfYear(d.Zeit!.Value))).Take(8).Select(g => g.First()));
        }
        foreach (var art in new[] { VorUpdate, VorRuecksichern })
        {
            behalten.UnionWith(alle.Where(d => d.Name.StartsWith(art, StringComparison.Ordinal)).Take(5));
        }
        if (aktiveVersion is not null)
        {
            behalten.UnionWith(alle.Where(d => d.Name.StartsWith($"{VorUpdate}{aktiveVersion}-", StringComparison.Ordinal)).Take(1));
        }
        return [.. alle.Where(d => (d.Name.StartsWith(Taeglich, StringComparison.Ordinal) || d.Name.StartsWith(VorUpdate, StringComparison.Ordinal)
            || d.Name.StartsWith(VorRuecksichern, StringComparison.Ordinal)) && !behalten.Contains(d)).Select(d => d.Datei)];
    }
}

/// <summary>Sichern mit Aufbewahrung und Einspielen einer Sicherung, auch aus einer anderen Installation (Umzug).</summary>
public sealed partial class Betriebsablauf
{
    /// <summary>Endung einer Sicherung, die noch nicht fertig ist.</summary>
    private const string Vorlaeufig = ".teil";

    /// <param name="naechtlich">Vom Zeitplan: eigener Dateiname, danach gehen überzählige Sicherungen.</param>
    public async Task<string> SichernAsync(string umgebung, bool naechtlich = false, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        try
        {
            var datei = await SichernAsync(p, naechtlich, ct);
            if (naechtlich)
            {
                File.Delete(layout.SicherungGescheitert(p.Kennung));
            }
            return datei;
        }
        catch (Exception e) when (naechtlich && e is not OperationCanceledException && (e as BetriebsException)?.ExitCode != ExitGesperrt)
        {
            // Läuft nur gerade ein Update, ist nichts gescheitert: Der Zeitplan versucht es gleich noch einmal.
            NachtGescheitert(p);
            throw;
        }
    }

    private async Task<string> SichernAsync(Umgebungsprofil p, bool naechtlich, CancellationToken ct)
    {
        await using var sperre = await SperrenAsync(ct);
        Profil(p.Kennung);
        if (naechtlich)
        {
            // Nach einem Stromausfall holt der Zeitplan die Nacht beim Hochfahren nach: erst aufräumen, sonst sicherte er einen halben Stand.
            await AufraeumenAsync(p, ct);
        }
        var datei = NeueSicherung(p, naechtlich ? Aufbewahrung.Taeglich : "manuell-");
        await SicherungSchreibenAsync(p, datei, ct);
        Melde("Sicherung geschrieben und gelesen: " + datei);
        if (naechtlich)
        {
            foreach (var alt in Aufbewahrung.Ueberzaehlige(Directory.GetFiles(layout.Sicherungen(p.Kennung), "*.dump"), p.Kennung, Path.GetFileName(Releaseziel(layout.Aktuell(p.Kennung)))))
            {
                File.Delete(alt);
                Melde("  alte Sicherung gelöscht: " + Path.GetFileName(alt));
            }
        }
        return datei;
    }

    /// <summary>Merkt den Zeitpunkt für die Anzeige. Geht auch das nicht (Platte voll), fällt die fehlende Sicherung über ihr Alter auf.</summary>
    private void NachtGescheitert(Umgebungsprofil p)
    {
        try
        {
            Ersetzen(layout.SicherungGescheitert(p.Kennung), Encoding.UTF8.GetBytes(w.Zeit.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ausgabe($"Zeitpunkt nicht vermerkt ({e.GetType().Name}).");
        }
    }

    /// <summary>
    /// Stand der nächtlichen Sicherung für Anzeige und Warnung; null, wo es keine gibt (Windows) oder der Ordner nicht lesbar ist. Es zählen nur
    /// fertige nächtliche: Eine von Hand oder vor einem Update sagt nichts darüber, ob der Zeitplan noch arbeitet.
    /// </summary>
    internal Nachtsicherung? NaechtlicheSicherung(string kennung, DateTimeOffset? seit)
    {
        if (w.Server is null)
        {
            return null;
        }
        try
        {
            // Ein Name aus der Zukunft (die Uhr ging einmal falsch) verdeckte sonst jeden späteren Ausfall.
            var spaetestens = w.Zeit.GetUtcNow() + TimeSpan.FromHours(1);
            var gut = Dateien(kennung).Where(d => Path.GetFileName(d.Datei).StartsWith(Aufbewahrung.Taeglich, StringComparison.Ordinal))
                .Select(d => (DateTimeOffset?)d.Zeit).Where(z => z <= spaetestens).Max();
            var marke = layout.SicherungGescheitert(kennung);
            return new Nachtsicherung(seit, gut, File.Exists(marke) && DateTimeOffset.TryParseExact(File.ReadAllText(marke), "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var z) ? z : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Fertige Sicherungen mit ihrem Zeitpunkt; die Namen tragen Ortszeit.</summary>
    private IEnumerable<(string Datei, DateTimeOffset Zeit)> Dateien(string kennung) =>
        from datei in Directory.Exists(layout.Sicherungen(kennung)) ? Directory.GetFiles(layout.Sicherungen(kennung), "*.dump") : []
        let zeit = Aufbewahrung.Zeitpunkt(datei)
        where zeit is not null
        select (datei, new DateTimeOffset(zeit.Value, w.Zeit.LocalTimeZone.GetUtcOffset(zeit.Value)).ToUniversalTime());

    /// <summary>Freier Dateiname; gibt es ihn für diese Sekunde schon, gilt die nächste. Eine vorhandene Sicherung wird nie überschrieben oder gelöscht.</summary>
    private string NeueSicherung(Umgebungsprofil p, string art)
    {
        for (var zeit = w.Zeit.GetLocalNow(); ; zeit = zeit.AddSeconds(1))
        {
            var datei = Path.Combine(layout.Sicherungen(p.Kennung), art + zeit.ToString(Aufbewahrung.Zeitformat, CultureInfo.InvariantCulture) + ".dump");
            if (!File.Exists(datei))
            {
                return datei;
            }
        }
    }

    /// <summary>
    /// Sichert unter vorläufigem Namen: Eine halbe Sicherung (Platte voll, Strom weg) sähe sonst aus wie eine gute, füllte die Platte weiter und
    /// verdrängte beim Aufräumen eine ältere.
    /// </summary>
    private async Task SicherungSchreibenAsync(Umgebungsprofil p, string datei, CancellationToken ct)
    {
        var ordner = layout.Sicherungen(p.Kennung);
        Directory.CreateDirectory(ordner);
        foreach (var rest in Directory.GetFiles(ordner, "*" + Vorlaeufig))
        {
            File.Delete(rest);
        }
        try
        {
            await w.Postgres.SichernAsync(ZugangLesen(p.Kennung), datei + Vorlaeufig, ct);
            await w.Postgres.SicherungPruefenAsync(datei + Vorlaeufig, ct);
            File.Move(datei + Vorlaeufig, datei);
        }
        catch
        {
            File.Delete(datei + Vorlaeufig);
            throw;
        }
    }

    /// <summary>
    /// Ersetzt die Daten der Umgebung durch die einer Sicherung und beweist danach, dass alles angekommen ist: Der neue Stand wird gesichert und
    /// Tabelle für Tabelle mit der Vorlage verglichen (Zeilen und Inhalt, auch der abgelegten Dateien). Erst dann folgen Datenbankschritte der
    /// aktiven Version. Geht etwas schief, kommt der vorige Stand zurück. Die Vorlage wird nur gelesen.
    /// </summary>
    public async Task RuecksichernAsync(string umgebung, string datei, bool bestaetigt, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        datei = Path.GetFullPath(datei);
        if (!File.Exists(datei))
        {
            throw new BetriebsException($"{datei} gibt es nicht.", 2);
        }
        await using var sperre = await SperrenAsync(ct);
        Profil(umgebung);
        await AufraeumenAsync(p, ct);
        var aktiv = Releaseziel(layout.Aktuell(p.Kennung))
            ?? throw new BetriebsException($"Umgebung {p.Kennung} ist nicht eingerichtet (zuerst: twerp-betrieb einrichten --umgebung {p.Kennung}).");
        var version = Path.GetFileName(aktiv);
        var zugang = ZugangLesen(p.Kennung);

        Melde($"Sicherung einspielen in {p.Kennung.ToUpperInvariant()}: {datei}");
        await w.Postgres.SicherungPruefenAsync(datei, ct);
        var vorlage = await w.Postgres.InhaltAsync(datei, ct);
        Melde("  Darin: " + vorlage.Kurz());
        if (vorlage.Umgebung != p.Kennung)
        {
            throw new BetriebsException(vorlage.Umgebung is null
                ? "Das ist keine Sicherung einer eingerichteten Umgebung von TW-ERP (die Umgebungsmarke fehlt). Nichts geändert."
                : $"Die Sicherung stammt aus {vorlage.Umgebung.ToUpperInvariant()}, eingespielt werden soll in {p.Kennung.ToUpperInvariant()}. PROD und DEV bleiben getrennt. Nichts geändert.", 5);
        }

        if (vorlage.Migrationen.Count == 0)
        {
            throw new BetriebsException("In der Sicherung fehlt, welche Datenbankschritte sie enthält. Ob sie zu dieser Version passt, lässt sich so nicht sagen. Nichts geändert.", 5);
        }

        var vorher = NeueSicherung(p, Aufbewahrung.VorRuecksichern);
        if (bestaetigt)
        {
            // Erst anhalten, dann sichern: Was sonst währenddessen erfasst würde, fehlte nach einem Rückfall. Bricht es vor der fertigen Sicherung ab,
            // startet der Startwächter den Host nur wieder.
            Ersetzen(layout.UpdateLaeuft(p.Kennung), JsonSerializer.SerializeToUtf8Bytes(new Updatemarke(version, aktiv, Releaseziel(layout.Vorher(p.Kennung)), vorher, w.Zeit.GetUtcNow()), Json));
        }
        try
        {
            if (bestaetigt)
            {
                await w.Dienste.StoppenAsync(p.HostDienst, ct);
            }
            await SicherungSchreibenAsync(p, vorher, ct);
            var bisher = await w.Postgres.InhaltAsync(vorher, ct);
            var unbekannt = vorlage.Migrationen.Except(bisher.Migrationen).Order(StringComparer.Ordinal).ToList();
            if (unbekannt.Count > 0)
            {
                throw new BetriebsException($"Die Sicherung stammt aus einer neueren Version als der hier aktiven {version} ({unbekannt.Count} unbekannte Datenbankschritte, z. B. {unbekannt[^1]}). Erst diese Umgebung aktualisieren. Nichts geändert.", 5);
            }
            if (vorlage.WindowsSchluessel > 0)
            {
                Melde($"  Hinweis: {vorlage.WindowsSchluessel} Anmeldeschlüssel gelten nur auf dem Rechner, von dem die Sicherung stammt. Alle melden sich hier neu an; Passwörter bleiben gültig.");
            }
            Melde("  Ersetzt wird: " + bisher.Kurz());
            if (!bestaetigt)
            {
                throw new BetriebsException("Alle Daten dieser Umgebung werden ersetzt. Zum Ausführen erneut mit --bestaetigt aufrufen.", 7);
            }
        }
        catch (Exception e) when (!bestaetigt || e is not OperationCanceledException)
        {
            File.Delete(vorher);
            if (bestaetigt)
            {
                await w.Dienste.StartenAsync(p.HostDienst, ct);
                File.Delete(layout.UpdateLaeuft(p.Kennung));
            }
            throw;
        }
        Melde("  Sicherung des bisherigen Stands: " + vorher);

        // Endung „.teil“: Bleibt sie nach einem Stromausfall liegen, löscht sie die nächste Sicherung.
        var kontrolle = Path.Combine(layout.Sicherungen(p.Kennung), "kontrolle" + Vorlaeufig);
        try
        {
            await w.Postgres.RuecksichernAsync(zugang, datei, ct);
            Melde("  Eingespielt, vergleiche …");
            await w.Postgres.SichernAsync(zugang, kontrolle, ct);
            var ist = await w.Postgres.InhaltAsync(kontrolle, ct);
            var bericht = await BerichtSchreibenAsync(p, datei, vorlage, ist, ct);
            if (vorlage.Abweichungen(ist) is { Count: > 0 } abweichungen)
            {
                throw new BetriebsException($"Der Abgleich zeigt {abweichungen.Count} Abweichungen, z. B. {abweichungen[0]} (alle in {bericht})");
            }
            Melde($"  Abgleich: alles angekommen – {ist.Kurz()}. Einzelheiten: {bericht}");

            var lauf = await w.Host.MigrierenAsync(aktiv, layout.Konfig(p.Kennung), markeSetzen: false, ct);
            if (lauf.ExitCode != 0)
            {
                throw new BetriebsException($"Migration fehlgeschlagen (Exit {lauf.ExitCode}): {lauf.Meldung}");
            }
            Melde($"  Migrationen angewendet: {lauf.Angewendet}");
            // Der Code gehört zur bisherigen Datenbank; ist noch niemand eingerichtet, schreibt der Host einen neuen.
            File.Delete(layout.Einrichtungscode(p.Kennung));
            await w.Dienste.StartenAsync(p.HostDienst, ct);
            if (!await GesundAsync(p, version, ct))
            {
                throw new BetriebsException($"Health-Check nach {w.HealthZeit.TotalSeconds:0} s nicht grün");
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Melde($"  Fehler: {e.Message}. Stelle den bisherigen Stand wieder her …");
            // Ist die Platte voll, braucht der Rückfall diesen Platz.
            File.Delete(kontrolle);
            await w.Dienste.StoppenAsync(p.HostDienst, ct);
            await w.Postgres.RuecksichernAsync(zugang, vorher, ct);
            await w.Dienste.StartenAsync(p.HostDienst, ct);
            var laeuft = await GesundAsync(p, version, ct);
            File.Delete(layout.UpdateLaeuft(p.Kennung));
            throw new BetriebsException($"Einspielen gescheitert ({e.Message}). Der bisherige Stand ist wieder da" + (laeuft ? ", Dienst läuft." : " – der Dienst antwortet nicht, siehe Log."), ExitRueckfall);
        }
        finally
        {
            File.Delete(kontrolle);
        }
        ErgebnisSchreiben(p, version, Erfolgreich, "Sicherung eingespielt");
        File.Delete(layout.UpdateLaeuft(p.Kennung));
        Melde($"Fertig: {p.Kennung.ToUpperInvariant()} läuft mit den Daten der Sicherung ({AdresseVon(p.Kennung)}).");
    }

    /// <summary>Gegenüberstellung je Tabelle zum Nachlesen; ohne Inhalte.</summary>
    private async Task<string> BerichtSchreibenAsync(Umgebungsprofil p, string datei, Sicherungsinhalt soll, Sicherungsinhalt ist, CancellationToken ct)
    {
        var text = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"Abgleich nach dem Einspielen von {Path.GetFileName(datei)}")
            .AppendLine("Tabelle; Zeilen in der Sicherung; Zeilen in der Datenbank; Inhalt");
        foreach (var name in soll.Tabellen.Keys.Union(ist.Tabellen.Keys).Order(StringComparer.Ordinal))
        {
            var (a, b) = (soll.Tabellen.GetValueOrDefault(name), ist.Tabellen.GetValueOrDefault(name));
            text.AppendLine(CultureInfo.InvariantCulture, $"{name}; {a?.Zeilen.ToString(CultureInfo.InvariantCulture) ?? "fehlt"}; {b?.Zeilen.ToString(CultureInfo.InvariantCulture) ?? "fehlt"}; {(a == b ? "gleich" : "ABWEICHUNG")}");
        }
        foreach (var zeile in soll.Abweichungen(ist))
        {
            text.AppendLine("ABWEICHUNG " + zeile);
        }
        Directory.CreateDirectory(layout.Logs(p.Kennung));
        var bericht = Path.Combine(layout.Logs(p.Kennung), $"abgleich-{Zeitstempel()}.txt");
        await File.WriteAllTextAsync(bericht, text.ToString(), ct);
        return bericht;
    }

    /// <summary>Jüngste Sicherung und Warnung zur nächtlichen für <c>status</c>; null, wenn der Ordner nicht lesbar ist (ohne root).</summary>
    private string? Sicherungsstand(string kennung)
    {
        try
        {
            var letzte = Dateien(kennung).OrderByDescending(d => d.Zeit).FirstOrDefault();
            if (letzte.Datei is null)
            {
                return "keine";
            }
            return Path.GetFileName(letzte.Datei) + NaechtlicheSicherung(kennung, letzte.Zeit)?.Warnung(w.Zeit.GetUtcNow()) switch
            {
                null => "",
                Nachtsicherung.Fehlgeschlagen => "  WARNUNG: die nächtliche Sicherung ist gescheitert",
                _ => "  WARNUNG: die nächtliche Sicherung fehlt",
            };
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
