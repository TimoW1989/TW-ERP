using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>Angaben zur Einrichtung auf einem Server; unter Windows nicht gebraucht.</summary>
/// <param name="Adresse">Name im Netz, z. B. <c>erp.example</c>; null = die bisherige, sonst der Rechnername.</param>
/// <param name="Partner">Adresse der anderen Umgebung auf einer anderen Maschine, z. B. <c>erp-dev.example</c>.</param>
/// <param name="Version">Diese veröffentlichte Version einrichten statt der, in der das Werkzeug liegt.</param>
public sealed record Serverangaben(string? Adresse = null, string? Partner = null, string? Version = null);

/// <summary>Was nur auf einem Linux-Server dazukommt: Benutzer, Units, HTTPS, Leseschutz, Dev auf einer anderen Maschine.</summary>
public sealed partial class Betriebsablauf
{
    /// <summary>Exit-Code, wenn TW-ERP läuft, das Leseprogramm für Zeichnungen aber nicht abgeschottet werden kann.</summary>
    public const int ExitOhneLeseschutz = 11;

    /// <summary>Entwicklungsumgebung auf einer anderen Maschine.</summary>
    private sealed record Devmaschine(string Adresse);

    private bool _ohneLeseschutz;

    [GeneratedRegex(@"^(?=.{1,253}$)[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*$")]
    private static partial Regex Namensmuster();

    /// <summary>Rechnername aus dem, was jemand eintippt: <c>https://ERP.example/</c> → <c>erp.example</c>.</summary>
    internal static string NameAus(string eingabe)
    {
        var name = eingabe.Trim().ToLowerInvariant();
        name = (name.StartsWith("https://", StringComparison.Ordinal) ? name[8..] : name).TrimEnd('/');
        return Namensmuster().IsMatch(name) && !name.Split('.')[^1].All(char.IsAsciiDigit)
            ? name
            : throw new BetriebsException($"„{eingabe}“ ist kein Name, unter dem ein Browser TW-ERP aufrufen kann. Beispiel: erp.example (nur Buchstaben, Ziffern, Bindestrich und Punkt, keine IP-Adresse).", 2);
    }

    /// <summary>Adresse der Umgebung im Browser: auf dem Server der Name mit HTTPS, sonst die feste lokale Adresse.</summary>
    private Uri AdresseVon(string kennung) =>
        File.Exists(layout.Konfig(kennung)) && KonfigLesen(kennung)["Umgebung"]?["Adresse"]?.GetValue<string>() is { } adresse ? new Uri(adresse) : Umgebungsprofil.Fuer(kennung).Adresse;

    private JsonObject KonfigLesen(string kennung)
    {
        var datei = layout.Konfig(kennung);
        return JsonNode.Parse(File.ReadAllText(datei)) as JsonObject ?? throw new BetriebsException($"Konfiguration {datei} ist kein JSON-Objekt.");
    }

    /// <summary>Welcher Name gilt: der angegebene, sonst der bisherige, sonst der des Rechners. Zwei Umgebungen teilen sich keinen.</summary>
    private string ServernameWaehlen(IServer server, string kennung, Serverangaben angaben)
    {
        var bisher = AdresseVon(kennung);
        var name = angaben.Adresse is { } neu ? NameAus(neu) : bisher.Scheme == Uri.UriSchemeHttps ? bisher.Host : NameAus(server.Rechnername);
        var andere = kennung == "prod" ? "dev" : "prod";
        return AdresseVon(andere).Host != name
            ? name
            : throw new BetriebsException($"Unter {name} läuft auf dieser Maschine schon {andere.ToUpperInvariant()}. Bitte einen eigenen Namen angeben, z. B. --adresse {kennung}.{name}", 2);
    }

    /// <summary>
    /// Trägt Name, HTTPS und auf Wunsch die andere Umgebung in die Konfiguration ein. Alles andere darin bleibt, auch von Hand Eingetragenes.
    /// </summary>
    /// <returns>True, wenn sich etwas geändert hat; der Host liest es beim nächsten Start.</returns>
    private bool ServerkonfigAbgleichen(string kennung, string name, string? partner)
    {
        var konfig = KonfigLesen(kennung);
        var vorher = konfig.ToJsonString();
        var alteAdresse = AdresseVon(kennung);
        var adresse = new Uri("https://" + name);
        var umgebung = konfig["Umgebung"] as JsonObject ?? throw new BetriebsException($"Abschnitt Umgebung fehlt in {layout.Konfig(kennung)}.");
        umgebung["Adresse"] = adresse.AbsoluteUri;
        var namen = (konfig["AllowedHosts"]?.GetValue<string>() ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(n => n != alteAdresse.Host || alteAdresse.Scheme != Uri.UriSchemeHttps);
        konfig["AllowedHosts"] = string.Join(';', namen.Append(name).Distinct(StringComparer.OrdinalIgnoreCase));
        var betrieb = konfig["Betrieb"] as JsonObject ?? [];
        betrieb["ForwardedHeaders"] = true;
        if (betrieb.Parent is null)
        {
            konfig["Betrieb"] = betrieb;
        }
        var andere = kennung == "prod" ? "dev" : "prod";
        if (partner is not null)
        {
            umgebung["Partner"] = new JsonObject { ["Name"] = andere.ToUpperInvariant(), ["Adresse"] = new Uri("https://" + partner).AbsoluteUri };
        }
        if (konfig.ToJsonString() == vorher)
        {
            return false;
        }
        Ersetzen(layout.Konfig(kennung), System.Text.Encoding.UTF8.GetBytes(konfig.ToJsonString(Json)));
        if (File.Exists(layout.Konfig(andere)) && KonfigLesen(andere) is var gegenueber && gegenueber["Umgebung"]?["Partner"] is JsonObject eintrag
            && eintrag["Adresse"]?.GetValue<string>() == alteAdresse.AbsoluteUri && alteAdresse != adresse)
        {
            eintrag["Adresse"] = adresse.AbsoluteUri;
            Ersetzen(layout.Konfig(andere), System.Text.Encoding.UTF8.GetBytes(gegenueber.ToJsonString(Json)));
            Melde($"  Hinweis: {andere.ToUpperInvariant()} zeigt die neue Adresse in der Umgebungswahl nach dem nächsten Neustart.");
        }
        return true;
    }

    private DienstDefinition PgDienst(Umgebungsprofil p) => new(
        p.PgDienst, $"TW-ERP ({p.Kennung}): Datenbank", w.PgProgramm("postgres"), "-D " + layout.PgDaten(p.Kennung), p.PgBenutzer, Abhaengig: null,
        Art: Dienstart.Datenbank, Schreibt: [layout.PgDaten(p.Kennung)]);

    /// <summary>Legt einen Dienst an oder bringt ihn auf den Stand dieser Version.</summary>
    /// <returns>Was geschah, für die Anzeige, oder null.</returns>
    private async Task<string?> DienstAbgleichenAsync(DienstDefinition dienst, CancellationToken ct)
    {
        if (!await w.Dienste.ExistiertAsync(dienst.Name, ct))
        {
            await w.Dienste.AnlegenAsync(dienst, ct);
            return "Dienst " + dienst.Name;
        }
        return await w.Dienste.AbgleichenAsync(dienst, ct) ? $"Dienst {dienst.Name} (Beschreibung erneuert)" : null;
    }

    /// <summary>HTTPS, nächtliche Sicherung und Gegenprobe des Leseschutzes, sobald der Host läuft.</summary>
    private async Task ServerAbschliessenAsync(IServer server, Umgebungsprofil p, string name, string aktiv, Action<string> neu, CancellationToken ct)
    {
        var oeffentlich = WahlLesen(p.Kennung) is not null;
        if (oeffentlich && Zertifikatlaufzeit(p.Kennung) is null)
        {
            // Ohne die Datei startete der Proxy gar nicht, auch nicht für die andere Umgebung.
            throw new BetriebsException($"Das öffentliche Zertifikat {layout.Zertifikat(p.Kennung)} fehlt oder ist unlesbar. Neu holen: twerp-betrieb zertifikat --umgebung {p.Kennung}");
        }
        if (await server.ProxyAsync(p, name, layout.Stammzertifikat, oeffentlich ? layout.Zertifikat(p.Kennung) : null, ct: ct))
        {
            neu($"HTTPS-Zugang https://{name} ({(oeffentlich ? "öffentliches Zertifikat" : "eigene Zertifizierungsstelle")})");
        }
        if (!await UeberProxyGesundAsync(server, p, name, aktiv, oeffentlich, ct))
        {
            throw new BetriebsException($"TW-ERP {p.Kennung} läuft, ist aber über https://{name} nicht erreichbar. Grund nachlesen: journalctl -u caddy -n 50"
                + (oeffentlich ? $"; Zertifikat prüfen und verlängern: twerp-betrieb zertifikat --umgebung {p.Kennung}" : ""));
        }
        if (oeffentlich && await server.VerlaengerungAsync(p, layout, an: true, ct))
        {
            neu("Tägliche Verlängerung des Zertifikats");
        }
        if (await server.ZeitplanAsync(p, layout, ct))
        {
            neu($"Nächtliche Sicherung nach {layout.Sicherungen(p.Kennung)}");
        }
        await LeseschutzPruefenAsync(p, ct);
    }

    /// <summary>
    /// Zeichnungen, Angebote und E-Mails kommen von außen; gelesen werden sie in einem eingesperrten Programm. Lässt das System die Sperre nicht
    /// zu, liest TW-ERP nichts aus, statt es ungeschützt zu tun.
    /// </summary>
    private async Task LeseschutzPruefenAsync(Umgebungsprofil p, CancellationToken ct)
    {
        if (w.Server is not { } server)
        {
            return;
        }
        Leseschutz schutz;
        try
        {
            schutz = await server.LeseschutzAsync(p, ct);
        }
        catch (Exception e) when (e is BetriebsException or IOException or UnauthorizedAccessException)
        {
            // Ein Fehler der Prüfung macht ein gelungenes Update nicht ungeschehen, gilt aber nie als bestanden.
            schutz = new Leseschutz(false, "Prüfung gescheitert: " + e.Message);
        }
        if (schutz.Wirksam)
        {
            Melde("  Leseschutz für Zeichnungen und E-Mails: wirksam.");
            return;
        }
        _ohneLeseschutz = true;
        Melde("  WARNUNG: Der Leseschutz greift auf diesem Rechner nicht. TW-ERP läuft, liest aber keine Zeichnungen, Angebote und E-Mails aus;");
        Melde("  ablegen und öffnen lassen sie sich. Nötig sind ein Kern ab 5.13 mit Landlock und seccomp; ein Container bekommt beides vom Rechner darunter.");
        Melde("  Selbsttest: " + (schutz.Einzelheiten.Length == 0 ? "keine Ausgabe" : schutz.Einzelheiten));
    }

    /// <summary>Merkt die Adresse der Entwicklungsumgebung auf einer anderen Maschine und fragt sie gleich einmal.</summary>
    private async Task PartnerMerkenAsync(IServer server, string partner, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(layout.DevMaschine)!);
        var adresse = new Uri("https://" + partner);
        if (DevmaschineLesen() != adresse)
        {
            // Neue Maschine, neues Stammzertifikat.
            File.Delete(layout.DevStammzertifikat);
            Ersetzen(layout.DevMaschine, JsonSerializer.SerializeToUtf8Bytes(new Devmaschine(adresse.AbsoluteUri), Json));
        }
        Melde(await DevUebernehmenAsync(server, adresse, ct) is { } version
            ? $"  DEV auf {partner} läuft mit {version}; diese Version darf auch nach PROD."
            : $"  WARNUNG: DEV auf {partner} antwortet nicht. PROD nimmt Updates erst an, wenn sie dort laufen.");
    }

    private Uri? DevmaschineLesen()
    {
        try
        {
            return File.Exists(layout.DevMaschine) ? new Uri(JsonSerializer.Deserialize<Devmaschine>(File.ReadAllText(layout.DevMaschine))!.Adresse) : null;
        }
        catch (Exception e) when (e is JsonException or UriFormatException or ArgumentNullException or NullReferenceException)
        {
            throw new BetriebsException($"{layout.DevMaschine} ist unlesbar. Neu setzen: twerp-betrieb einrichten --umgebung prod --partner <Name der DEV-Maschine>");
        }
    }

    /// <summary>Was auf der anderen Maschine in Dev gesund läuft, gilt hier als in Dev gelaufen (Freigaberegel für Prod).</summary>
    private async Task<string?> DevUebernehmenAsync(IServer server, Uri adresse, CancellationToken ct)
    {
        var version = await DevAbfragenAsync(server, adresse, ct);
        if (version is not null && DevUnbekannt(version))
        {
            DevErfolgreich(version);
        }
        return version;
    }

    private async Task<string?> DevAbfragenAsync(IServer server, Uri adresse, CancellationToken ct) =>
        await server.AndereMaschineAsync(adresse, layout.DevStammzertifikat, ct) is { Version: { } version } antwort
            && Versionsnummer.IstGueltig(version) && antwort.Gesund(version, "dev") ? version : null;

    private bool DevUnbekannt(string version) => Freigaben.Laden(layout.Freigaben).Versionen.GetValueOrDefault(version)?.DevErfolgreich is null;

    /// <summary>Fragt die Entwicklungsumgebung auf der anderen Maschine, falls es eine gibt; still, wenn sie nicht antwortet.</summary>
    public async Task DevAbgleichenAsync(CancellationToken ct = default)
    {
        if (w.Server is not { } server || DevmaschineLesen() is not { } adresse)
        {
            return;
        }
        // Die Abfrage kann dauern; gesperrt wird nur zum Eintragen.
        if (await DevAbfragenAsync(server, adresse, ct) is { } version && DevUnbekannt(version))
        {
            await using var sperre = await SperrenAsync(ct);
            DevErfolgreich(version);
        }
    }

    private async Task<bool> WiederholenAsync(Func<Task<bool>> versuch, CancellationToken ct)
    {
        for (var i = 0; i < Math.Max(1, (int)w.HealthZeit.TotalSeconds); i++)
        {
            if (await versuch())
            {
                return true;
            }
            await w.Warten.WartenAsync(TimeSpan.FromSeconds(1), ct);
        }
        return false;
    }
}
