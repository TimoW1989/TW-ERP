using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Demo;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;

namespace TwErp.Angebot.Persistenz;

/// <summary>Demodaten des Moduls Angebot (<see cref="Demostamm"/>). Der Kunde steht als Abbild drin; das Modul Partner muss nicht installiert sein.</summary>
internal sealed class AngebotDemodaten(AngebotDbContext db, INummernkreise nummern) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <summary>Idempotent: fehlende Angebote werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var (jetzt, heute) = (DateTimeOffset.UtcNow, Angebotsdienst.Heute());
        var vorhanden = await db.Angebote.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Nummer).Distinct().ToListAsync(ct);
        foreach (var d in Demostamm.Angebote.Where(d => !vorhanden.Contains(d.Nummer)))
        {
            var a = new AngebotEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = d.Nummer,
                Versionsnummer = 1,
                Status = Angebotsstatus.Entwurf,
                Partner = Demostamm.Kunde,
                Kunde = Demostamm.Kundenname,
                Kundenreferenz = d.Referenz,
                Anfragedatum = heute.AddDays(-3),
                Betreuer = "Demo Vertrieb",
                BetreuerTelefon = "000 000000-12",
                BetreuerEMail = "vertrieb@demofirma.example",
                Angebotsdatum = heute,
                GueltigBis = Demostamm.GueltigBis(heute),
                Anschrift = Demostamm.Anschrift,
                Ansprechpartner = "Erika Beispiel",
                AnsprechpartnerEMail = "einkauf@kunde1.example.com",
                Zahlungsbedingung = "Zahlbar innerhalb von 14 Tagen mit 2 % Skonto oder 30 Tagen netto.",
                Lieferbedingung = "Frei Haus einschließlich Verpackung.",
                Steuerfall = "Inland",
                Kopftext = $"Vielen Dank für Ihre Anfrage {d.Referenz}.\nWir bieten Ihnen an:",
                KopftextEigen = true,
                ErstelltVon = Quelle,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            };
            foreach (var (p, i) in d.Positionen.Select((p, i) => (p, i)))
            {
                var position = new PositionEintrag
                {
                    Id = Guid.CreateVersion7(),
                    AngebotId = a.Id,
                    Nummer = (i + 1) * Angebotsregeln.Schritt,
                    Art = p.Zu is null ? Angebotspositionsart.Frei : Angebotspositionsart.Einmalkosten,
                    BezugId = a.Positionen.FirstOrDefault(x => x.Nummer == p.Zu)?.Id,
                    Eigentum = p.Zu is null ? null : Werkzeugeigentum.Kunde,
                    Zeichnungsnummer = p.Zeichnung,
                    ArtikelIndex = p.Index,
                    KundenSachnummer = p.Sachnummer,
                    Bezeichnung = p.Bezeichnung,
                    Werkstoff = p.Werkstoff,
                    Oberflaeche = p.Oberflaeche,
                    GewichtKg = p.GewichtKg,
                    Text = p.Text,
                    LieferzeitAt = p.LieferzeitAt,
                    Preisgrund = Demostamm.Preisgrund,
                };
                a.Positionen.Add(position);
                foreach (var m in p.Mengen)
                {
                    var zeile = new MengenzeileEintrag { Id = Guid.CreateVersion7(), AngebotId = a.Id, PositionId = position.Id, Positionsnummer = position.Nummer, Menge = m.Menge, Preiseinheit = m.Preiseinheit };
                    zeile.Rechnen(m.Preis);
                    a.Mengenzeilen.Add(zeile);
                }
            }
            a.Summieren();
            db.Angebote.Add(a);
        }
        // Hinter den Demoangeboten steht keine Kalkulation; mit der Grenze für freie Preise bräuchte jedes sofort eine Freigabe.
        if (vorhanden.Count == 0 && !await db.Einstellungen.IgnoreQueryFilters().AnyAsync(e => e.MandantNummer == mandant, ct))
        {
            db.Einstellungen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, FreigabeAbFreiemPreis = null, GeaendertAm = jetzt, Version = 1 });
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Angebotsregeln.Nummernkreis, Demostamm.Angebote[^1].Nummer, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Positionen und Mengenzeilen fallen per CASCADE.
        await db.Angebote.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
