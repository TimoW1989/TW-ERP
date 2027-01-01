using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary>
/// Demobenutzer des Mandanten 900: je mitgelieferte Rolle einer und ein Systemverwalter. Ihre Passwörter sind bekannt. Deshalb zählt das Kennzeichen
/// Systemverwalter bei ihnen nur zum Ansehen: keine anderen Mandanten und deren Benutzer, keine Updates, und die Ersteinrichtung bleibt offen.
/// </summary>
public static class Demobenutzer
{
    public sealed record Eintrag(string Anmeldename, string Name, string Rolle, string Passwort, bool Systemverwalter = false)
    {
        /// <summary>Erfunden, für den Ansprechpartner auf Demobelegen.</summary>
        public string EMail => Anmeldename[(Anmeldename.IndexOf('.', StringComparison.Ordinal) + 1)..] + "@demofirma.example";
    }

    /// <summary>Meldung, wenn ein Demobenutzer etwas für die ganze Installation ändern will.</summary>
    public const string Sperre = "Demobenutzer haben bekannte Passwörter und ändern deshalb nichts, was die ganze Installation betrifft. Bitte mit einem eigenen Systemverwalter anmelden.";

    public const string Telefon = "000 000000-12";

    public static IReadOnlyList<Eintrag> Alle { get; } =
    [
        new("demo.system", "Demo Systemverwalter", Systemrollen.Administrator, "Demo-System-900!", Systemverwalter: true),
        new("demo.admin", "Demo Administrator", Systemrollen.Administrator, "Demo-Admin-900!"),
        new("demo.kalkulator", "Demo Kalkulator", Systemrollen.Kalkulator, "Demo-Kalkulator-900!"),
        new("demo.av", "Demo Arbeitsvorbereitung", Systemrollen.Arbeitsvorbereitung, "Demo-AV-900-Plan!"),
        new("demo.vertrieb", "Demo Vertrieb", Systemrollen.Vertrieb, "Demo-Vertrieb-900!"),
        new("demo.vertriebsleitung", "Demo Vertriebsleitung", Systemrollen.Vertriebsleitung, "Demo-Vertriebsleitung-900!"),
        new("demo.meister", "Demo Meister", Systemrollen.Meister, "Demo-Meister-900!"),
        new("demo.werker", "Demo Werker", Systemrollen.Werker, "Demo-Werker-900!"),
        new("demo.pruefmittel", "Demo Prüfmittelbeauftragter", Systemrollen.Pruefmittelbeauftragter, "Demo-Pruefmittel-900!"),
        new("demo.werkzeug", "Demo Werkzeugverwalter", Systemrollen.Werkzeugverwalter, "Demo-Werkzeug-900!"),
        new("demo.qualitaet", "Demo Qualität", Systemrollen.Qualitaet, "Demo-Qualitaet-900!"),
        new("demo.lesen", "Demo Nur lesen", Systemrollen.NurLesen, "Demo-Lesen-900-ok!"),
    ];
}

/// <summary>Beim Start: mitgelieferte Rollen abgleichen, Entwickler anlegen, Einrichtungscode erzeugen.</summary>
public sealed partial class BenutzerStart(
    BenutzerDbContext db,
    UserManager<BenutzerEintrag> benutzer,
    Berechtigungskatalog katalog,
    ModuleCatalog module,
    IMandantVerzeichnis mandanten,
    AnmeldeOptionen optionen,
    BerechtigungsCache cache,
    ILogger<BenutzerStart> log)
{
    public const string EinrichtungscodeSchluessel = "einrichtungscode";

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Mitgelieferte Rollen anlegen und ihre Schlüssel aus den Manifesten übernehmen (Administrator: alle).</summary>
    public async Task RollenAbgleichenAsync(CancellationToken ct = default)
    {
        var vorhanden = await db.Rollen.Include(r => r.Berechtigungen).ToListAsync(ct);
        // Umbenannte Module (Manifest FruehereKennungen): Rechte mit altem Präfix in allen Rollen auf die neue Kennung
        // umschreiben, z. B. fertigungsplanung.arbeitsplatz.sehen → ressourcen.arbeitsplatz.sehen. Idempotent.
        var umgeschrieben = 0;
        foreach (var rolle in vorhanden)
        {
            foreach (var alt in rolle.Berechtigungen.ToList())
            {
                if (module.Umgeschrieben(alt.Schluessel) is not { } neu)
                {
                    continue;
                }
                rolle.Berechtigungen.Remove(alt);
                if (rolle.Berechtigungen.All(b => b.Schluessel != neu))
                {
                    rolle.Berechtigungen.Add(new RolleBerechtigung { RolleId = rolle.Id, Schluessel = neu });
                }
                umgeschrieben++;
            }
        }
        if (umgeschrieben > 0)
        {
            RechteUmgeschrieben(log, umgeschrieben);
        }
        foreach (var name in Systemrollen.Alle)
        {
            var rolle = vorhanden.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            if (rolle is null)
            {
                rolle = new RolleEintrag { Id = Guid.NewGuid(), Name = name };
                db.Rollen.Add(rolle);
            }
            else if (!rolle.Mitgeliefert && name != Systemrollen.Administrator)
            {
                // Eine eigene Rolle der Installation, die schon so heißt, behält ihre Rechte und Benutzer; die mitgelieferte gibt es dort dann nicht.
                EigeneRolleBleibt(log, name);
                continue;
            }
            rolle.Name = name;
            rolle.Mitgeliefert = true;
            rolle.Beschreibung = Systemrollen.Beschreibung(name);
            var soll = katalog.Rolle(name);
            rolle.Berechtigungen.RemoveAll(b => !soll.Contains(b.Schluessel));
            foreach (var s in soll.Where(s => rolle.Berechtigungen.All(b => b.Schluessel != s)))
            {
                rolle.Berechtigungen.Add(new RolleBerechtigung { RolleId = rolle.Id, Schluessel = s });
            }
        }
        await db.SaveChangesAsync(ct);
        cache.Leeren();
    }

    /// <summary>Nur Development mit User Secret <c>Anmeldung:EntwicklerPasswort</c>: Systemverwalter <c>entwickler</c>.</summary>
    public async Task EntwicklerAsync(CancellationToken ct = default)
    {
        if (optionen.EntwicklerPasswort is not { Length: > 0 } passwort || await benutzer.FindByNameAsync("entwickler") is not null)
        {
            return;
        }
        var eintrag = new BenutzerEintrag { Id = Guid.NewGuid(), UserName = "entwickler", Name = "Entwickler", Systemverwalter = true };
        var ergebnis = await benutzer.CreateAsync(eintrag, passwort);
        if (!ergebnis.Succeeded)
        {
            EntwicklerFehler(log, string.Join(" ", ergebnis.Errors.Select(e => e.Description)));
            return;
        }
        await AdministratorInAllenMandantenAsync(eintrag, ct);
    }

    /// <summary>Kein aktiver Systemverwalter → Einrichtungscode erzeugen (nur Hash speichern), ins Log und in die Datei schreiben.</summary>
    public async Task EinrichtungPruefenAsync(CancellationToken ct = default)
    {
        if (!await EinrichtungNoetigAsync(db, ct))
        {
            return;
        }
        var code = string.Create(8, 0, (z, _) =>
        {
            for (var i = 0; i < z.Length; i++)
            {
                z[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            }
        });
        var einstellung = await db.Einstellungen.FindAsync([EinrichtungscodeSchluessel], ct);
        if (einstellung is null)
        {
            db.Einstellungen.Add(new Einstellung { Schluessel = EinrichtungscodeSchluessel, Wert = Hash(code) });
        }
        else
        {
            einstellung.Wert = Hash(code);
        }
        await db.SaveChangesAsync(ct);
        try
        {
            await File.WriteAllTextAsync(optionen.Einrichtungsdatei,
                $"TW-ERP Ersteinrichtung{Environment.NewLine}Einrichtungscode: {code}{Environment.NewLine}"
                + $"Im Browser TW-ERP öffnen, „Einrichtung“ wählen und den ersten Systemverwalter anlegen. Die Datei wird danach gelöscht.{Environment.NewLine}",
                ct);
        }
        catch (IOException ex)
        {
            DateiFehler(log, optionen.Einrichtungsdatei, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            DateiFehler(log, optionen.Einrichtungsdatei, ex.Message);
        }
        Einrichtungscode(log, code, optionen.Einrichtungsdatei);
    }

    public static async Task<bool> EinrichtungNoetigAsync(BenutzerDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        return !await db.Benutzer.AnyAsync(b => b.Systemverwalter && !b.Demo && b.Aktiv, ct);
    }

    /// <summary>Der neue Systemverwalter wird Administrator in allen vorhandenen Mandanten.</summary>
    public async Task AdministratorInAllenMandantenAsync(BenutzerEintrag eintrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(eintrag);
        var admin = await db.Rollen.SingleAsync(r => r.Mitgeliefert && r.Name == Systemrollen.Administrator, ct);
        var alle = await mandanten.AlleAsync(ct);
        foreach (var m in alle)
        {
            if (!await db.BenutzerMandanten.AnyAsync(x => x.BenutzerId == eintrag.Id && x.MandantNummer == m.Nummer, ct))
            {
                db.BenutzerMandanten.Add(new BenutzerMandant { BenutzerId = eintrag.Id, MandantNummer = m.Nummer });
            }
            if (!await db.BenutzerRollen.AnyAsync(x => x.BenutzerId == eintrag.Id && x.MandantNummer == m.Nummer && x.RolleId == admin.Id, ct))
            {
                db.BenutzerRollen.Add(new BenutzerRolle { BenutzerId = eintrag.Id, MandantNummer = m.Nummer, RolleId = admin.Id });
            }
        }
        var tracked = await db.Benutzer.FindAsync([eintrag.Id], ct);
        if (tracked is not null)
        {
            tracked.StandardMandant ??= alle.FirstOrDefault(m => !m.IstDemo)?.Nummer ?? (alle.Count > 0 ? alle[0].Nummer : null);
        }
        await db.SaveChangesAsync(ct);
        cache.Leeren();
    }

    public static string Hash(string wert)
    {
        ArgumentNullException.ThrowIfNull(wert);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wert.Trim().ToUpperInvariant())));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "TW-ERP ist noch nicht eingerichtet. Einrichtungscode: {Code} (auch in {Datei}). Im Browser „Einrichtung“ wählen.")]
    private static partial void Einrichtungscode(ILogger log, string code, string datei);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Einrichtungsdatei {Datei} nicht geschrieben: {Grund}")]
    private static partial void DateiFehler(ILogger log, string datei, string grund);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Entwickler-Benutzer nicht angelegt: {Grund}")]
    private static partial void EntwicklerFehler(ILogger log, string grund);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Die Rolle {Name} gibt es schon als eigene Rolle; sie bleibt unverändert, die mitgelieferte entfällt.")]
    private static partial void EigeneRolleBleibt(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Anzahl} Rechte in Rollen auf umbenannte Module umgeschrieben.")]
    private static partial void RechteUmgeschrieben(ILogger log, int anzahl);
}

/// <summary>
/// Demobenutzer (nur Mandant 900, Kennzeichen demo, ohne Wechselzwang). Zurücksetzen stellt sie wieder her (gleiche Id, damit
/// laufende Demositzungen bleiben) und löscht Benutzer, die ausschließlich dem Demomandanten zugeordnet sind (keine Systemverwalter).
/// </summary>
internal sealed class BenutzerDemodaten(BenutzerDbContext db, UserManager<BenutzerEintrag> benutzer, BerechtigungsCache cache) : IDemodaten
{
    /// <summary>
    /// Hashes, die zum Demopasswort passen. Einen Hash zu prüfen ist mit Absicht teuer; für alle Demobenutzer war es die Hälfte jeder Rücksetzung.
    /// Derselbe Hash passt auch beim nächsten Mal; ein geändertes Passwort hat einen anderen.
    /// </summary>
    private static readonly ConcurrentDictionary<(string Hash, string Passwort), bool> Passend = new();

    private bool Passt(BenutzerEintrag eintrag, string passwort) =>
        eintrag.PasswordHash is { } hash
        && Passend.GetOrAdd((hash, passwort), _ => benutzer.PasswordHasher.VerifyHashedPassword(eintrag, hash, passwort) != PasswordVerificationResult.Failed);

    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        if (mandant != Mandant.DemoNummer)
        {
            return;
        }
        await HerstellenAsync(zuruecksetzen: false, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        if (mandant != Mandant.DemoNummer)
        {
            return;
        }
        var demonamen = Demobenutzer.Alle.Select(d => d.Anmeldename.ToUpperInvariant()).ToList();
        var nurDemo = await db.Benutzer
            .Where(b => !b.Systemverwalter && !demonamen.Contains(b.NormalizedUserName!)
                && b.Mandanten.Any() && b.Mandanten.All(m => m.MandantNummer == Mandant.DemoNummer))
            .ToListAsync(ct);
        db.Benutzer.RemoveRange(nurDemo);
        await db.SaveChangesAsync(ct);
        await HerstellenAsync(zuruecksetzen: true, ct);
    }

    private async Task HerstellenAsync(bool zuruecksetzen, CancellationToken ct)
    {
        var rollen = await db.Rollen.Where(r => r.Mitgeliefert).ToDictionaryAsync(r => r.Name, r => r.Id, ct);
        // Ohne die mitgelieferte Rolle (die Installation hat eine eigene desselben Namens) gibt es auch ihren Demobenutzer nicht.
        foreach (var d in Demobenutzer.Alle.Where(d => rollen.ContainsKey(d.Rolle)))
        {
            var eintrag = await benutzer.FindByNameAsync(d.Anmeldename);
            if (eintrag is null)
            {
                eintrag = new BenutzerEintrag { Id = Guid.NewGuid(), UserName = d.Anmeldename, Name = d.Name, Telefon = Demobenutzer.Telefon, Email = d.EMail, Demo = true, Systemverwalter = d.Systemverwalter, StandardMandant = Mandant.DemoNummer };
                var ergebnis = await benutzer.CreateAsync(eintrag, d.Passwort);
                if (!ergebnis.Succeeded)
                {
                    throw new InvalidOperationException($"Demobenutzer {d.Anmeldename}: {string.Join(" ", ergebnis.Errors.Select(e => e.Description))}");
                }
            }
            else if (!zuruecksetzen)
            {
                continue;
            }
            else
            {
                eintrag.Aktiv = true;
                eintrag.Demo = true;
                eintrag.Systemverwalter = d.Systemverwalter;
                eintrag.Name = d.Name;
                (eintrag.Telefon, eintrag.Email) = (Demobenutzer.Telefon, d.EMail);
                eintrag.PasswortWechselNoetig = false;
                eintrag.StandardMandant = Mandant.DemoNummer;
                eintrag.LockoutEnd = null;
                eintrag.AccessFailedCount = 0;
                // Neu hashen nur, wenn das Demopasswort nicht mehr passt (sonst bliebe der Stempel und damit die Sitzung erhalten).
                if (!Passt(eintrag, d.Passwort))
                {
                    eintrag.PasswordHash = benutzer.PasswordHasher.HashPassword(eintrag, d.Passwort);
                    eintrag.SecurityStamp = Guid.NewGuid().ToString("N");
                }
                eintrag.Version++;
                await benutzer.UpdateAsync(eintrag);
            }

            var id = eintrag.Id;
            db.BenutzerMandanten.RemoveRange(await db.BenutzerMandanten.Where(m => m.BenutzerId == id).ToListAsync(ct));
            db.BenutzerRollen.RemoveRange(await db.BenutzerRollen.Where(r => r.BenutzerId == id).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            db.BenutzerMandanten.Add(new BenutzerMandant { BenutzerId = id, MandantNummer = Mandant.DemoNummer });
            db.BenutzerRollen.Add(new BenutzerRolle { BenutzerId = id, MandantNummer = Mandant.DemoNummer, RolleId = rollen[d.Rolle] });
            await db.SaveChangesAsync(ct);
        }
        cache.Leeren();
    }
}
