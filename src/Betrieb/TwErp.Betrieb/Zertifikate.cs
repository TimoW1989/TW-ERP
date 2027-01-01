using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>Angaben zum Befehl <c>zertifikat</c>.</summary>
/// <param name="Oeffentlich">Öffentliches Zertifikat oder eigene Zertifizierungsstelle; null = nur verlängern, falls nötig.</param>
/// <param name="Variablen">Namen der Zugangsdaten, wie lego sie nennt; die Werte werden erfragt. Leer = die gemerkten.</param>
/// <param name="Dnsserver">Fragt diesen Namensserver statt den des Netzes, wenn der die Domain anders beantwortet als das Internet.</param>
/// <param name="Probe">Holt ein Zertifikat zur Probe und stellt nichts um.</param>
public sealed record Zertifikatsangaben(
    bool? Oeffentlich = null, string? Adresse = null, string? Anbieter = null, IReadOnlyList<string>? Variablen = null, string? Acmeserver = null,
    string? Dnsserver = null, bool Probe = false);

/// <summary>Womit eine Umgebung ihr öffentliches Zertifikat bekommt; gilt auch für jede Verlängerung.</summary>
public sealed record Zertifikatwahl(string Name, string Acmeserver, string? Dnsserver = null)
{
    public const string Standard = "https://acme-v02.api.letsencrypt.org/directory";

    /// <summary>Übungsdienst desselben Anbieters: eigene, großzügige Grenzen, aber kein Browser vertraut ihm.</summary>
    public const string Uebung = "https://acme-staging-v02.api.letsencrypt.org/directory";
}

/// <summary>Zugang zum DNS der Domain. Absichtlich kein Record: Dessen Textform enthielte die Werte.</summary>
public sealed class Dnszugang
{
    /// <summary>Kennung des Anbieters, wie lego ihn nennt.</summary>
    public required string Anbieter { get; init; }

    public required SortedDictionary<string, string> Werte { get; init; }

    public bool Gleicht(Dnszugang? anderer) => anderer is not null && Anbieter == anderer.Anbieter && Werte.SequenceEqual(anderer.Werte);

    /// <summary>Ersetzt alle Werte, auch in der Form, in der sie in Adressen stehen.</summary>
    public string Schwaerzen(string text) =>
        Werte.Values.Where(v => v.Length > 3).SelectMany(v => new[] { v, Uri.EscapeDataString(v) }).Distinct().OrderByDescending(v => v.Length)
            .Aggregate(text, (t, v) => t.Replace(v, "…", StringComparison.Ordinal));
}

/// <summary>Prüft ein Zertifikat, bevor ein Browser es zu sehen bekommt.</summary>
internal static class Zertifikatpruefung
{
    /// <summary>Laufzeit aus der Datei; null, wenn sie kein Zertifikat enthält.</summary>
    public static Zertifikatstand? Laufzeit(string pem)
    {
        try
        {
            using var zertifikat = X509Certificate2.CreateFromPem(pem);
            return new Zertifikatstand(zertifikat.NotBefore.ToUniversalTime(), zertifikat.NotAfter.ToUniversalTime());
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Name, Laufzeit, Schlüssel und – außer bei einer Probe – die Kette bis zu einer Stelle, der das System vertraut.</summary>
    /// <param name="vertraut">Nur im Test: Stellen statt denen des Systems.</param>
    public static Zertifikatstand Pruefen(string pem, string name, DateTimeOffset jetzt, bool mitKette, X509Certificate2Collection? vertraut)
    {
        var alle = new X509Certificate2Collection();
        try
        {
            alle.ImportFromPem(pem);
            // Wirft, wenn der Schlüssel fehlt oder nicht passt.
            X509Certificate2.CreateFromPem(pem, pem).Dispose();
        }
        catch (CryptographicException)
        {
            throw new BetriebsException("Zertifikat und Schlüssel passen nicht zusammen.");
        }
        try
        {
            var zertifikat = alle[0];
            if (!zertifikat.MatchesHostname(name, allowCommonName: false))
            {
                throw new BetriebsException($"Das Zertifikat gilt nicht für {name}.");
            }
            var stand = new Zertifikatstand(zertifikat.NotBefore.ToUniversalTime(), zertifikat.NotAfter.ToUniversalTime());
            if (stand.Ab > jetzt.AddMinutes(5) || stand.Bis <= jetzt)
            {
                throw new BetriebsException($"Das Zertifikat gilt nicht jetzt, sondern von {stand.Ab:dd.MM.yyyy HH:mm} bis {stand.Bis:dd.MM.yyyy HH:mm} (UTC). Geht die Uhr der Maschine richtig?");
            }
            if (!mitKette)
            {
                return stand;
            }
            using var kette = new X509Chain();
            kette.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            // Was nicht mitgeschickt wird, fehlt auch manchem Browser.
            kette.ChainPolicy.DisableCertificateDownloads = true;
            kette.ChainPolicy.VerificationTime = (jetzt > stand.Ab ? jetzt : stand.Ab).UtcDateTime;
            kette.ChainPolicy.ExtraStore.AddRange(alle);
            if (vertraut is not null)
            {
                kette.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                kette.ChainPolicy.CustomTrustStore.AddRange(vertraut);
            }
            return kette.Build(zertifikat)
                ? stand
                : throw new BetriebsException($"Browser vertrauen dem Zertifikat nicht ({string.Join(", ", kette.ChainStatus.Select(s => s.Status).Distinct())}).");
        }
        finally
        {
            foreach (var z in alle)
            {
                z.Dispose();
            }
        }
    }
}

/// <summary>
/// HTTPS mit einem öffentlichen Zertifikat für die eigene Domain. Nachgewiesen wird sie über einen Eintrag im DNS: Die Maschine bleibt von außen
/// unerreichbar, und Geräte müssen nichts installieren.
/// </summary>
public sealed partial class Betriebsablauf
{
    /// <summary>Benutzer, unter dem der Reverse Proxy der Distribution läuft.</summary>
    private const string Proxykonto = "caddy";

    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]{2,79}\z")]
    private static partial Regex Variablenmuster();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,39}\z")]
    private static partial Regex Anbietermuster();

    /// <summary>
    /// Öffentliches Zertifikat holen und umstellen, zurück zur eigenen Zertifizierungsstelle oder – ohne Angabe – verlängern, wenn es an der Zeit ist.
    /// </summary>
    /// <param name="geheim">Fragt verdeckt nach dem Wert einer Variablen.</param>
    public async Task ZertifikatAsync(string umgebung, Zertifikatsangaben angaben, Func<string, CancellationToken, Task<string?>> geheim, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(angaben);
        ArgumentNullException.ThrowIfNull(geheim);
        var p = Umgebungsprofil.Fuer(umgebung);
        if (w.Server is not { } server || w.Zertifikate is not { } quelle)
        {
            throw new BetriebsException("Zertifikate verwaltet das Werkzeug nur auf einem Linux-Server.", 2);
        }
        AngabenPruefen(angaben);
        var neu = angaben.Variablen is { Count: > 0 } ? await ErfragenAsync(angaben.Anbieter!, angaben.Variablen, geheim, ct) : null;

        await using var sperre = await SperrenAsync(ct);
        Profil(umgebung);
        if (Releaseziel(layout.Aktuell(p.Kennung)) is null || !File.Exists(layout.Konfig(p.Kennung)))
        {
            throw new BetriebsException($"Umgebung {p.Kennung} ist nicht eingerichtet (zuerst: twerp-betrieb einrichten --umgebung {p.Kennung}).");
        }
        switch (angaben.Oeffentlich)
        {
            case null:
                await VerlaengernAsync(server, quelle, p, ct);
                break;
            case false:
                await AufraeumenAsync(p, ct);
                await LaeuftAsync(p, ct);
                await EigenesZertifikatAsync(server, p, angaben, ct);
                break;
            default:
                await AufraeumenAsync(p, ct);
                await OeffentlichesZertifikatAsync(server, quelle, p, angaben, neu, ct);
                break;
        }
    }

    private static void AngabenPruefen(Zertifikatsangaben a)
    {
        if (a.Oeffentlich is null && a != new Zertifikatsangaben(Variablen: a.Variablen))
        {
            throw new BetriebsException("Bitte dazu --art oeffentlich oder --art eigen angeben.", 2);
        }
        if (a.Oeffentlich is not true && (a.Anbieter ?? a.Acmeserver ?? a.Dnsserver) is not null | a.Variablen is { Count: > 0 } | a.Probe)
        {
            throw new BetriebsException("--anbieter, --zugang, --acme-server, --dns-server und --probe gehören zu --art oeffentlich.", 2);
        }
        if (a.Anbieter is { } anbieter && !Anbietermuster().IsMatch(anbieter))
        {
            throw new BetriebsException("--anbieter ist die Kennung des DNS-Anbieters bei lego, z. B. cloudflare. Liste: https://go-acme.github.io/lego/dns/", 2);
        }
        if ((a.Variablen ?? []).Any(v => !Variablenmuster().IsMatch(v)))
        {
            // Ohne die Eingabe zu wiederholen: Womöglich steht das Geheimnis selbst darin.
            throw new BetriebsException("--zugang nennt nur die Namen der Zugangsdaten, mit Komma getrennt, z. B. CF_DNS_API_TOKEN. Die Werte fragt der Befehl danach verdeckt ab.", 2);
        }
        if (a.Variablen is { Count: > 0 } && a.Anbieter is null)
        {
            throw new BetriebsException("Zu --zugang gehört --anbieter.", 2);
        }
        if (a.Acmeserver is { } dienst && !(Uri.TryCreate(dienst, UriKind.Absolute, out var adresse) && adresse.Scheme == Uri.UriSchemeHttps && adresse.UserInfo.Length == 0))
        {
            throw new BetriebsException("--acme-server erwartet die https-Adresse des Verzeichnisses eines Zertifikatsdienstes.", 2);
        }
        if (a.Dnsserver is { } dns && !System.Net.IPEndPoint.TryParse(dns, out _))
        {
            throw new BetriebsException("--dns-server erwartet eine IP-Adresse, z. B. 192.0.2.53.", 2);
        }
    }

    private static async Task<Dnszugang> ErfragenAsync(string anbieter, IReadOnlyList<string> variablen, Func<string, CancellationToken, Task<string?>> geheim, CancellationToken ct)
    {
        var werte = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in variablen)
        {
            werte[name] = (await geheim(name, ct))?.Trim() is { Length: > 0 } wert && !wert.Any(char.IsControl)
                ? wert
                : throw new BetriebsException($"Für {name} kam kein brauchbarer Wert an. Nichts geändert.", 2);
        }
        return new Dnszugang { Anbieter = anbieter, Werte = werte };
    }

    private async Task OeffentlichesZertifikatAsync(IServer server, IZertifikatsquelle quelle, Umgebungsprofil p, Zertifikatsangaben angaben, Dnszugang? neu, CancellationToken ct)
    {
        var name = ServernameWaehlen(server, p.Kennung, new Serverangaben(angaben.Adresse));
        if (!name.Contains('.', StringComparison.Ordinal))
        {
            throw new BetriebsException($"Für {name} gibt es kein öffentliches Zertifikat. Bitte einen Namen Ihrer eigenen Domain angeben, z. B. --adresse erp.firma.example", 2);
        }
        var gemerkt = ZugangZumDnsLesen();
        var zugang = neu ?? gemerkt ?? throw new BetriebsException(
            "Es fehlt der Zugang zum DNS Ihrer Domain. Beispiel: --anbieter cloudflare --zugang CF_DNS_API_TOKEN (Anbieter und Namen: https://go-acme.github.io/lego/dns/)", 2);
        if (neu is null && angaben.Anbieter is { } anbieter && anbieter != zugang.Anbieter)
        {
            throw new BetriebsException($"Gemerkt ist der Zugang zu {zugang.Anbieter}. Für {anbieter} bitte auch --zugang mit den Namen der Zugangsdaten angeben.", 2);
        }
        var bisher = WahlLesen(p.Kennung);
        var vorbild = bisher ?? WahlLesen(p.Kennung == "prod" ? "dev" : "prod");
        var wahl = new Zertifikatwahl(name, angaben.Acmeserver is { } eigener ? new Uri(eigener).AbsoluteUri : (angaben.Probe ? Zertifikatwahl.Uebung : vorbild?.Acmeserver ?? Zertifikatwahl.Standard), angaben.Dnsserver ?? vorbild?.Dnsserver);

        // Der Dienst merkt sich einen gelungenen Nachweis wochenlang je Konto und fragte das DNS dann nicht: Ein falscher Zugang fiele erst beim Verlängern auf.
        if (angaben.Probe || (gemerkt is not null && !zugang.Gleicht(gemerkt)))
        {
            AcmekontoVergessen();
        }
        if (angaben.Probe)
        {
            var probe = Zertifikatpruefung.Pruefen(await AbrufenAsync(quelle, wahl, zugang, ct), name, w.Zeit.GetUtcNow(), mitKette: false, null);
            await ZugangMerkenAsync(zugang, gemerkt, ct);
            Melde($"Probe gelungen: {new Uri(wahl.Acmeserver).Host} stellt ein Zertifikat für {name} aus (gültig bis {Tag(probe.Bis)}). Der Zugang ist gemerkt, umgestellt ist nichts.");
            if (!await server.FuehrtHierherAsync(name, ct))
            {
                Melde($"  WARNUNG: {name} führt im Namensdienst dieses Netzes noch nicht zu dieser Maschine. Bitte vor dem Umstellen den DNS-Eintrag prüfen (docs/BETRIEB.md).");
            }
            Melde("Umstellen: denselben Befehl ohne --probe und ohne --zugang.");
            return;
        }
        await LaeuftAsync(p, ct);

        // Ein neuer Zugang zeigt erst beim Abrufen, dass er gilt. Sonst wird nur geholt, was fehlt: Die Dienste begrenzen die Zahl je Woche.
        var pem = bisher == wahl && zugang.Gleicht(gemerkt) ? BrauchbaresZertifikat(p.Kennung, name) : null;
        if (pem is null)
        {
            pem = await AbrufenAsync(quelle, wahl, zugang, ct);
            Zertifikatpruefung.Pruefen(pem, name, w.Zeit.GetUtcNow(), mitKette: true, w.Vertraut);
            await ZugangMerkenAsync(zugang, gemerkt, ct);
        }
        var alterName = AdresseVon(p.Kennung).Host;
        // Zuerst der Zeitplan: Endet der Befehl danach plötzlich, liefe das Zertifikat sonst Monate später unbemerkt ab.
        var geaendert = await server.VerlaengerungAsync(p, layout, an: true, ct);
        try
        {
            geaendert |= await UmstellenAsync(server, p, name, wahl, pem, ct);
        }
        catch when (bisher is null)
        {
            await server.VerlaengerungAsync(p, layout, an: false, CancellationToken.None);
            throw;
        }
        var stand = Zertifikatpruefung.Laufzeit(pem)!;
        Melde($"{(geaendert ? "Fertig" : "Nichts zu tun")}: https://{name} mit öffentlichem Zertifikat, gültig bis {Tag(stand.Bis)}; verlängert wird es von selbst ab {Tag(stand.VerlaengernAb)}.");
        await NamenshinweiseAsync(server, p, alterName, name, ct);
    }

    private async Task EigenesZertifikatAsync(IServer server, Umgebungsprofil p, Zertifikatsangaben angaben, CancellationToken ct)
    {
        var name = ServernameWaehlen(server, p.Kennung, new Serverangaben(angaben.Adresse));
        var alterName = AdresseVon(p.Kennung).Host;
        var geaendert = await UmstellenAsync(server, p, name, null, null, ct);
        geaendert |= await server.VerlaengerungAsync(p, layout, an: false, ct);
        Melde($"{(geaendert ? "Fertig" : "Nichts zu tun")}: https://{name} mit der eigenen Zertifizierungsstelle. Geräte brauchen dafür http://{name}/stammzertifikat.crt (docs/BETRIEB.md).");
        if (File.Exists(layout.DnszugangDatei) && Layout.Kennungen.All(k => WahlLesen(k) is null))
        {
            File.Delete(layout.DnszugangDatei);
            AcmekontoVergessen();
            Melde("  Der gemerkte Zugang zum DNS ist gelöscht.");
        }
        await NamenshinweiseAsync(server, p, alterName, name, ct);
    }

    /// <summary>Vom Zeitplan täglich gerufen: holt nur, wenn es an der Zeit ist. Scheitert es, bleibt das alte Zertifikat in Betrieb.</summary>
    private async Task VerlaengernAsync(IServer server, IZertifikatsquelle quelle, Umgebungsprofil p, CancellationToken ct)
    {
        if (WahlLesen(p.Kennung) is not { } wahl)
        {
            ausgabe($"{p.Kennung.ToUpperInvariant()} benutzt die eigene Zertifizierungsstelle; der Reverse Proxy erneuert deren Zertifikate selbst.");
            return;
        }
        if (BrauchbaresZertifikat(p.Kennung, wahl.Name) is { } vorhanden)
        {
            var laufzeit = Zertifikatpruefung.Laufzeit(vorhanden)!;
            ausgabe($"Nichts zu tun: Das Zertifikat für {wahl.Name} gilt bis {Tag(laufzeit.Bis)} und wird ab {Tag(laufzeit.VerlaengernAb)} verlängert.");
            return;
        }
        var zugang = ZugangZumDnsLesen() ?? throw new BetriebsException($"Der Zugang zum DNS fehlt. Neu angeben: twerp-betrieb zertifikat --umgebung {p.Kennung} --art oeffentlich --anbieter … --zugang …");
        await LaeuftAsync(p, ct);
        var pem = await AbrufenAsync(quelle, wahl, zugang, ct);
        var stand = Zertifikatpruefung.Pruefen(pem, wahl.Name, w.Zeit.GetUtcNow(), mitKette: true, w.Vertraut);
        await UmstellenAsync(server, p, wahl.Name, wahl, pem, ct);
        Melde($"Zertifikat für {wahl.Name} verlängert, gültig bis {Tag(stand.Bis)}.");
    }

    /// <summary>
    /// Vor dem Abrufen: Geprüft wird das Umstellen an der Antwort von TW-ERP. Antwortet es ohnehin nicht, ginge jedes neue Zertifikat verloren (die Dienste
    /// zählen mit), und der Reverse Proxy startete für beide Umgebungen umsonst neu.
    /// </summary>
    private async Task LaeuftAsync(Umgebungsprofil p, CancellationToken ct)
    {
        if (!await GesundAsync(p, Path.GetFileName(Releaseziel(layout.Aktuell(p.Kennung)))!, ct))
        {
            throw new BetriebsException($"TW-ERP {p.Kennung.ToUpperInvariant()} läuft gerade nicht oder antwortet nicht gesund. Am Zertifikat ist nichts geändert. Zuerst starten: systemctl start {p.HostDienst}, dann den Befehl wiederholen.");
        }
    }

    /// <summary>Das nächste Abrufen legt ein neues an; ausgestellte Zertifikate gelten weiter.</summary>
    private void AcmekontoVergessen()
    {
        if (Directory.Exists(layout.Acme))
        {
            Directory.Delete(layout.Acme, recursive: true);
        }
    }

    private async Task<string> AbrufenAsync(IZertifikatsquelle quelle, Zertifikatwahl wahl, Dnszugang zugang, CancellationToken ct)
    {
        Directory.CreateDirectory(layout.Zertifikatprogramme);
        await w.Rechte.SchuetzenAsync(layout.Zertifikatprogramme, ct);
        var (programm, hinweis) = await quelle.BereitstellenAsync(layout.Zertifikatprogramme, ct);
        if (hinweis is not null)
        {
            Melde("  " + hinweis);
        }
        // Liegt unter dem Ordner der Laufsperre, den nur Administratoren lesen.
        Directory.CreateDirectory(layout.Acme);
        await w.Rechte.SchuetzenAsync(layout.Acme, ct);
        Melde($"Hole ein Zertifikat für {wahl.Name} von {new Uri(wahl.Acmeserver).Host} (Nachweis über {zugang.Anbieter}, dauert bis zu einigen Minuten) …");
        return await quelle.HolenAsync(programm, wahl, zugang, layout.Acme, ct);
    }

    /// <summary>
    /// Stellt Zertifikat, Namen und Reverse Proxy gemeinsam um und prüft das Ergebnis wie ein Browser. Scheitert etwas, läuft danach wieder alles wie vorher.
    /// </summary>
    /// <param name="wahl">Null = eigene Zertifizierungsstelle.</param>
    private async Task<bool> UmstellenAsync(IServer server, Umgebungsprofil p, string name, Zertifikatwahl? wahl, string? pem, CancellationToken ct)
    {
        var (alterName, alteWahl) = (AdresseVon(p.Kennung).Host, WahlLesen(p.Kennung));
        var altesZertifikat = File.Exists(layout.Zertifikat(p.Kennung)) ? await File.ReadAllBytesAsync(layout.Zertifikat(p.Kennung), ct) : null;
        var konfigs = Layout.Kennungen.Select(layout.Konfig).Where(File.Exists).ToDictionary(d => d, File.ReadAllBytes);
        var aktiv = Path.GetFileName(Releaseziel(layout.Aktuell(p.Kennung)))!;
        var (neuesZertifikat, neueKonfig, neueWahl) = (false, false, false);
        try
        {
            if (pem is not null && Encoding.ASCII.GetBytes(pem) is var inhalt && !inhalt.AsSpan().SequenceEqual(altesZertifikat))
            {
                neuesZertifikat = true;
                await ZertifikatSchreibenAsync(p, inhalt, ct);
            }
            neueKonfig = ServerkonfigAbgleichen(p.Kennung, name, partner: null);
            if (neueKonfig)
            {
                await NeustartenAsync(p, aktiv, ct);
            }
            if (wahl is not null && wahl != alteWahl)
            {
                // Vor dem Proxy: Endet der Befehl hier plötzlich, wissen Verlängerung, Warnung und „einrichten“ trotzdem Bescheid.
                neueWahl = true;
                WahlSchreiben(p.Kennung, wahl);
            }
            var proxy = await server.ProxyAsync(p, name, layout.Stammzertifikat, wahl is null ? null : layout.Zertifikat(p.Kennung), neuesZertifikat, ct);
            if (!await UeberProxyGesundAsync(server, p, name, aktiv, wahl is not null, ct))
            {
                throw new BetriebsException($"TW-ERP antwortet über https://{name} nicht wie erwartet");
            }
            if (wahl is null)
            {
                WahlSchreiben(p.Kennung, null);
                File.Delete(layout.Zertifikat(p.Kennung));
            }
            return neuesZertifikat || neueKonfig || proxy || wahl != alteWahl;
        }
        catch (Exception e)
        {
            var grund = e is OperationCanceledException ? "abgebrochen" : e.Message.TrimEnd('.');
            Melde($"  Fehler: {grund}. Stelle den vorigen Stand wieder her …");
            try
            {
                // Auch nach Strg+C zu Ende.
                foreach (var (datei, inhalt) in konfigs)
                {
                    if (!File.ReadAllBytes(datei).AsSpan().SequenceEqual(inhalt))
                    {
                        neueKonfig = true;
                        Ersetzen(datei, inhalt);
                    }
                }
                if (neuesZertifikat && altesZertifikat is not null)
                {
                    await ZertifikatSchreibenAsync(p, altesZertifikat, CancellationToken.None);
                }
                // Erst der Reverse Proxy, denn an ihm hängt auch die andere Umgebung.
                await server.ProxyAsync(p, alterName, layout.Stammzertifikat, alteWahl is null ? null : layout.Zertifikat(p.Kennung), neuesZertifikat, CancellationToken.None);
                if (neueWahl)
                {
                    WahlSchreiben(p.Kennung, alteWahl);
                }
                if (neuesZertifikat && altesZertifikat is null)
                {
                    File.Delete(layout.Zertifikat(p.Kennung));
                }
                if (neueKonfig)
                {
                    await NeustartenAsync(p, aktiv, CancellationToken.None);
                }
            }
            catch (Exception zurueck) when (zurueck is BetriebsException or IOException or UnauthorizedAccessException)
            {
                throw new BetriebsException($"Umstellen gescheitert ({grund}), und der vorige Stand ließ sich nicht wiederherstellen: {zurueck.Message} Bitte ausführen: twerp-betrieb einrichten --umgebung {p.Kennung}");
            }
            if (e is OperationCanceledException)
            {
                throw;
            }
            throw new BetriebsException($"Umstellen gescheitert ({grund}). Es läuft alles wie vorher: https://{alterName}");
        }
    }

    private async Task NeustartenAsync(Umgebungsprofil p, string version, CancellationToken ct)
    {
        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        await w.Dienste.StartenAsync(p.HostDienst, ct);
        if (!await GesundAsync(p, version, ct))
        {
            throw new BetriebsException($"{p.HostDienst} antwortet nach dem Neustart nicht gesund");
        }
    }

    private async Task ZertifikatSchreibenAsync(Umgebungsprofil p, byte[] inhalt, CancellationToken ct)
    {
        var ordner = Path.GetDirectoryName(layout.Zertifikat(p.Kennung))!;
        Directory.CreateDirectory(ordner);
        // Erst der Ordner: Der Schlüssel darf nie für andere lesbar sein.
        await w.Rechte.ErlaubenAsync(ordner, Proxykonto, schreiben: false, ct);
        Ersetzen(layout.Zertifikat(p.Kennung), inhalt);
    }

    private Task<bool> UeberProxyGesundAsync(IServer server, Umgebungsprofil p, string name, string version, bool oeffentlich, CancellationToken ct) =>
        WiederholenAsync(async () => (await server.UeberProxyAsync(name, oeffentlich ? null : layout.Stammzertifikat, ct))?.Gesund(version, p.Kennung) == true, ct);

    /// <summary>Was am Namen hängt und niemand für den Nutzer umstellen kann.</summary>
    private async Task NamenshinweiseAsync(IServer server, Umgebungsprofil p, string alt, string neu, CancellationToken ct)
    {
        if (!await server.FuehrtHierherAsync(neu, ct))
        {
            Melde($"  WARNUNG: {neu} führt im Namensdienst dieses Netzes nicht zu dieser Maschine. Bitte den DNS-Eintrag prüfen, sonst findet kein Browser TW-ERP (docs/BETRIEB.md).");
        }
        if (alt == neu)
        {
            return;
        }
        Melde($"  {alt} gilt nicht mehr: Alle melden sich unter https://{neu} neu an, Lesezeichen ändern, Tablets mit Gerätekopplung neu koppeln.");
        var andere = p.Kennung == "prod" ? "dev" : "prod";
        if (!File.Exists(layout.Konfig(andere)) && KonfigLesen(p.Kennung)["Umgebung"]?["Partner"] is not null)
        {
            Melde($"  Auf der Maschine von {andere.ToUpperInvariant()} den neuen Namen angeben: twerp-betrieb einrichten --umgebung {andere} --partner {neu}");
        }
    }

    // ---------- Gemerktes ----------

    private void WahlSchreiben(string kennung, Zertifikatwahl? wahl)
    {
        var datei = layout.ZertifikatwahlDatei(kennung);
        Directory.CreateDirectory(Path.GetDirectoryName(datei)!);
        if (wahl is null)
        {
            File.Delete(datei);
            return;
        }
        Ersetzen(datei, JsonSerializer.SerializeToUtf8Bytes(wahl, Json));
    }

    private Zertifikatwahl? WahlLesen(string kennung)
    {
        var datei = layout.ZertifikatwahlDatei(kennung);
        try
        {
            return w.Server is null || !File.Exists(datei) ? null
                : JsonSerializer.Deserialize<Zertifikatwahl>(File.ReadAllText(datei)) is { Name: not null, Acmeserver: not null } wahl ? wahl : throw new JsonException();
        }
        catch (JsonException)
        {
            throw new BetriebsException($"{datei} ist unlesbar. Datei löschen und neu angeben: twerp-betrieb zertifikat --umgebung {kennung} --art oeffentlich");
        }
    }

    private Dnszugang? ZugangZumDnsLesen()
    {
        try
        {
            return File.Exists(layout.DnszugangDatei) ? JsonSerializer.Deserialize<Dnszugang>(File.ReadAllText(layout.DnszugangDatei)) : null;
        }
        catch (JsonException)
        {
            // Ohne die Einzelheiten: Sie könnten aus dem Inhalt zitieren.
            throw new BetriebsException($"{layout.DnszugangDatei} ist unlesbar. Datei löschen und den Zugang mit --anbieter und --zugang neu angeben.");
        }
    }

    private async Task ZugangMerkenAsync(Dnszugang zugang, Dnszugang? gemerkt, CancellationToken ct)
    {
        if (zugang.Gleicht(gemerkt))
        {
            return;
        }
        var ordner = Path.GetDirectoryName(layout.DnszugangDatei)!;
        Directory.CreateDirectory(ordner);
        await w.Rechte.SchuetzenAsync(ordner, ct);
        Ersetzen(layout.DnszugangDatei, JsonSerializer.SerializeToUtf8Bytes(zugang, Json), geheim: true);
        Melde($"  Zugang zu {zugang.Anbieter} gemerkt (nur für root lesbar, für beide Umgebungen dieser Maschine).");
    }

    /// <summary>Das vorhandene Zertifikat, solange es zum Namen passt und noch nicht verlängert werden muss.</summary>
    private string? BrauchbaresZertifikat(string kennung, string name)
    {
        try
        {
            var pem = File.ReadAllText(layout.Zertifikat(kennung));
            return w.Zeit.GetUtcNow() < Zertifikatpruefung.Pruefen(pem, name, w.Zeit.GetUtcNow(), mitKette: true, w.Vertraut).VerlaengernAb ? pem : null;
        }
        catch (Exception e) when (e is IOException or BetriebsException)
        {
            return null;
        }
    }

    /// <summary>Laufzeit des öffentlichen Zertifikats für Anzeige und Warnung; null, wo es keins gibt oder die Datei nicht lesbar ist.</summary>
    internal Zertifikatstand? Zertifikatlaufzeit(string kennung)
    {
        try
        {
            return WahlLesen(kennung) is null ? null : Zertifikatpruefung.Laufzeit(File.ReadAllText(layout.Zertifikat(kennung)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BetriebsException)
        {
            return null;
        }
    }

    /// <summary>Zeile für <c>status</c>; null unter Windows und ohne root, das die Angaben nicht lesen darf.</summary>
    private string? Zertifikatanzeige(string kennung)
    {
        try
        {
            if (w.Server is null || !File.Exists(layout.Konfig(kennung)) || WahlLesen(kennung) is not { } wahl)
            {
                return w.Server is null || !File.Exists(layout.Konfig(kennung)) ? null : "eigene Zertifizierungsstelle";
            }
            return Zertifikatlaufzeit(kennung) is not { } stand ? "WARNUNG: Das öffentliche Zertifikat fehlt oder ist unlesbar" : stand.Warnung(w.Zeit.GetUtcNow()) switch
            {
                null => $"öffentlich für {wahl.Name}, gültig bis {Tag(stand.Bis)}, verlängert wird ab {Tag(stand.VerlaengernAb)}",
                Zertifikatstand.Abgelaufen => $"WARNUNG: für {wahl.Name} abgelaufen am {Tag(stand.Bis)}",
                _ => $"WARNUNG: für {wahl.Name} nur noch gültig bis {Tag(stand.Bis)}, die Verlängerung ist überfällig. Grund nachlesen: journalctl -u {Umgebungsprofil.Fuer(kennung).Zertifikatsdienst} -n 50",
            };
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string Tag(DateTimeOffset zeit) => TimeZoneInfo.ConvertTime(zeit, w.Zeit.LocalTimeZone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
}
