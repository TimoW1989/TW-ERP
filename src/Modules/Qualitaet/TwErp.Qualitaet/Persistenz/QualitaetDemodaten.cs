using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>
/// Vier erfundene Befunde: der Ausschuss aus der Rückmeldung zu 4000001, ein Fund im Lager, der auf einen Entscheid wartet, ein Antrag auf Sonderfreigabe und eine Kundenreklamation mit drei Maßnahmen.
/// Teile und Kunde stehen als Abbild drin; die Nachbarmodule müssen nicht installiert sein. Fristen relativ zum Tag des Anlegens.
/// </summary>
internal sealed class QualitaetDemodaten(QualitaetDbContext db, INummernkreise nummern, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <summary>Idempotent: Was es schon gibt, bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var heute = Betriebsuhr.Tag(jetzt);
        var vorhanden = await db.Befunde.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant && b.Quelle.StartsWith("demo:")).Select(b => b.Quelle).ToListAsync(ct);

        async Task<BefundEintrag?> BefundAsync(int nr, Befundherkunft herkunft, string fehlerart, int menge, string artikel, string index, DateTimeOffset zeit)
        {
            var quelle = $"demo:{nr}";
            if (vorhanden.Contains(quelle))
            {
                return null;
            }
            var b = new BefundEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = (await nummern.NaechsteAsync(Qualitaetsregeln.Befundkreis, ct)).Text,
                Herkunft = herkunft,
                Fehlerart = fehlerart,
                Menge = menge,
                Artikel = artikel,
                ArtikelIndex = index,
                Quelle = quelle,
                GemeldetAm = zeit,
                GemeldetVon = herkunft == Befundherkunft.Rueckmeldung ? null : Quelle,
                Version = 1,
            };
            db.Befunde.Add(b);
            return b;
        }

        void Entscheid(BefundEintrag b, Entscheidart art, Entscheidstand stand, string? grund, string? auflage, DateTimeOffset zeit)
        {
            var antrag = stand == Entscheidstand.Beantragt;
            b.Entscheide.Add(new()
            {
                MandantNummer = mandant,
                BefundId = b.Id,
                Nr = 1,
                Art = art,
                Menge = b.Menge,
                Grund = grund,
                Auflage = auflage,
                Stand = stand,
                Schluessel = Guid.CreateVersion7(),
                OhneBuchung = true,
                BeantragtVon = antrag ? Quelle : null,
                BeantragtAm = antrag ? zeit : null,
                EntschiedenAm = antrag ? null : zeit,
            });
        }

        // Steht so auch in der Rückmeldung zum ersten Arbeitsgang.
        if (await BefundAsync(1, Befundherkunft.Rueckmeldung, "MASS", 1, "DEMO-1001", "B", jetzt.AddDays(-1)) is { } ausschuss)
        {
            (ausschuss.Artikel, ausschuss.ArtikelIndex) = (null, null);
            (ausschuss.Fertigungsauftrag, ausschuss.Arbeitsgangnummer, ausschuss.Arbeitsplatz) = ("4000001", "0010", "2101");
            Entscheid(ausschuss, Entscheidart.Ausschuss, Entscheidstand.Gebucht, "MASS", null, jetzt.AddDays(-1));
            ausschuss.StatusNeu();
        }
        if (await BefundAsync(2, Befundherkunft.Intern, "OBERFLAECHE", 6, "50000001", "A", jetzt.AddHours(-5)) is { } lager)
        {
            lager.Beschreibung = "Kratzer am Außendurchmesser, beim Zählen im Lager aufgefallen.";
            lager.StatusNeu();
        }
        if (await BefundAsync(3, Befundherkunft.Intern, "MASS", 4, "50000002", "A", jetzt.AddHours(-3)) is { } achse)
        {
            achse.Beschreibung = "Länge 120,3 statt 120 ± 0,2.";
            Entscheid(achse, Entscheidart.Sonderfreigabe, Entscheidstand.Beantragt, null, "Länge 120,3: nur für die Serie mit Spannring, dort unkritisch.", jetzt.AddHours(-2));
            achse.StatusNeu();
        }
        if (await BefundAsync(4, Befundherkunft.Kunde, "MASS", 12, "50000001", "A", jetzt.AddDays(-4)) is { } beanstandet)
        {
            beanstandet.Beschreibung = "Bohrung zu eng, Welle lässt sich nicht einschieben.";
            beanstandet.StatusNeu();
            var r = new ReklamationEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = (await nummern.NaechsteAsync(Qualitaetsregeln.Reklamationskreis, ct)).Text,
                Richtung = Reklamationsrichtung.Kunde,
                Partner = "100001",
                Partnername = "Demokunde 10001",
                Fremdreferenz = "Demo-Reklamation 88",
                Eingang = heute.AddDays(-4),
                Frist = heute.AddDays(10),
                Team = "Qualität, Meister Drehen",
                Ursache = "Die Bohrung wurde direkt nach dem Drehen gemessen. Beim Abkühlen zieht sich der Kunststoff zusammen.",
                KostenEuro = 86.40m,
                Schluessel = Guid.CreateVersion7(),
                ErstelltVon = Quelle,
                ErstelltAm = jetzt.AddDays(-4),
                Version = 1,
            };
            void Massnahme(int nr, Massnahmenart art, string text, DateOnly frist, DateOnly? pruefenAm, DateTimeOffset? erledigt) => r.Massnahmen.Add(new()
            {
                MandantNummer = mandant,
                ReklamationId = r.Id,
                Nr = nr,
                Art = art,
                Text = text,
                Person = "Demo Meister",
                Frist = frist,
                PruefenAm = pruefenAm,
                ErledigtAm = erledigt,
                ErledigtVon = erledigt is null ? null : Quelle,
            });
            Massnahme(1, Massnahmenart.Sofort, "Lagerbestand nachmessen, zu enge Teile aussortieren.", heute.AddDays(-2), null, jetzt.AddDays(-3));
            Massnahme(2, Massnahmenart.Abstellen, "Kunststoffteile erst nach zwei Stunden bei Raumtemperatur messen.", heute.AddDays(5), heute.AddDays(35), null);
            Massnahme(3, Massnahmenart.Vorbeugen, "Hinweis in die Arbeitspläne aller Buchsen aus Kunststoff aufnehmen.", heute.AddDays(9), null, null);
            beanstandet.ReklamationId = r.Id;
            db.Reklamationen.Add(r);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Entscheide und Maßnahmen fallen per CASCADE.
        await db.Befunde.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Reklamationen.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Fehlerarten.IgnoreQueryFilters().Where(f => f.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        foreach (var d in Qualitaetsaufgaben.Definitionen)
        {
            aufgaben?.Anstossen(mandant, d.Kennung, null);
        }
    }
}
