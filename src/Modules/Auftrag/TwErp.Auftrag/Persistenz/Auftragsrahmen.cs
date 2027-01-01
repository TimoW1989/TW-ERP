using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Was einen Abruf von anderen Abrufen desselben Rahmens unterscheidet.</summary>
/// <param name="Tag">Wunschtermin, ohne ihn der Eingang.</param>
internal sealed record Abrufbezug(string Rahmen, int Position, string? Abrufnummer, decimal Menge, DateOnly Tag)
{
    public static Abrufbezug? Aus(AuftragEintrag a) => a is { Art: Auftragsart.Abruf, Rahmen: { } rahmen, Rahmenposition: { } position } && a.Ware() is { } ware
        ? new(rahmen, position, a.Abrufnummer, ware.Menge, a.Zu(ware).Select(t => t.Wunschtermin).FirstOrDefault() ?? a.Eingang) : null;
}

/// <summary>Rahmen und Abruf beim Erfassen (Konzept Auftrag, Wege D und E).</summary>
internal sealed partial class Auftragsdienst
{
    /// <summary>Die Ware eines Abrufs: Artikel, Preis und Angaben stehen im Rahmen fest.</summary>
    private static bool AusRahmen(AuftragEintrag a, PositionEintrag p) => a.Art == Auftragsart.Abruf && Auftragsregeln.Liefert(p.Art);

    /// <summary>Kopf und Ware aus dem Rahmen; die Menge fehlt noch.</summary>
    public static void AusRahmen(AuftragEintrag a, AuftragEintrag r, PositionEintrag q, KundeInfo k)
    {
        Kundendaten(a, k);
        (a.Art, a.Rahmen, a.Rahmenposition, a.MindermengeJeAbruf) = (Auftragsart.Abruf, r.Nummer, q.Nummer, r.MindermengeJeAbruf);
        // Was im Rahmen vereinbart ist, geht dem heutigen Stamm vor.
        (a.Sprache, a.Waehrung, a.Steuerfall, a.Zuschlagstag) = (r.Sprache, r.Waehrung, r.Steuerfall, r.Zuschlagstag);
        (a.Rechnungsanschrift, a.Lieferanschrift) = (r.Rechnungsanschrift, r.Lieferanschrift);
        (a.Ansprechpartner, a.AnsprechpartnerEMail) = (r.Ansprechpartner, r.AnsprechpartnerEMail);
        a.Zahlungsbedingung = a.Zahlungsvorgabe = r.Zahlungsbedingung;
        a.Lieferbedingung = a.Lieferungsvorgabe = r.Lieferbedingung;
        (a.Bestellnummer, a.Bestellschluessel) = (r.Bestellnummer, r.Bestellschluessel);
        var p = new PositionEintrag
        {
            Id = Guid.CreateVersion7(),
            AuftragId = a.Id,
            Nummer = Auftragsregeln.NaechsteNummer([]),
            Art = q.Art,
            Artikel = q.Artikel,
            ArtikelIndex = q.ArtikelIndex,
            Artikelgrund = q.Artikelgrund,
            Zeichnungsnummer = q.Zeichnungsnummer,
            KundenSachnummer = q.KundenSachnummer,
            Bestellposition = q.Bestellposition,
            Bezeichnung = q.Bezeichnung,
            BezeichnungEn = q.BezeichnungEn,
            Text = q.Text,
            Einheit = q.Einheit,
            Werkstoff = q.Werkstoff,
            Oberflaeche = q.Oberflaeche,
            GewichtKg = q.GewichtKg,
            Zuschnitt = q.Zuschnitt,
            LieferzeitAt = q.LieferzeitAt,
            Beistellung = q.Beistellung,
            EigentumKunde = q.EigentumKunde,
            Zeugnis = q.Zeugnis,
            Kalkulation = q.Kalkulation,
            Kalkulationsversion = q.Kalkulationsversion,
        };
        Rahmenpreis(p, r, q);
        a.Positionen.Add(p);
        // Dass der Kunde diesen Artikel trotz Regenerat nimmt, ist im Rahmen geklärt.
        if (r.Klaerung(q, Klaerungsart.Regenerat) is { Erledigt: true } klar)
        {
            a.Klaerungspunkte.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Art = klar.Art, Erledigt = true, Vermerk = klar.Vermerk, Von = klar.Von, Am = klar.Am });
        }
    }

    /// <summary>Der Preis des Rahmens, gleich wie viel abgerufen wird; das Gewicht für die Zuschläge richtet sich nach der Menge des Abrufs.</summary>
    private static void Rahmenpreis(PositionEintrag p, AuftragEintrag r, PositionEintrag q)
    {
        var (stand, bisher) = (Preisstand.Aus(q.Preisstand), Preisstand.Aus(p.Preisstand));
        var anteil = q.Menge > 0 ? p.Menge / q.Menge : 0m;
        (p.Fundpreis, p.Preis, p.Preiseinheit, p.Preisquelle, p.Preisgrund) = (q.Preis, q.Preis, q.Preiseinheit, Auftragspreisquelle.Rahmen, null);
        p.Preisstand = new Preisstand(Auftragspreise.AusRahmen, r.Eingang, $"Rahmen {r.Nummer}, Position {q.Nummer}", null,
            stand?.Ware is { } w ? w with { GewichtKg = w.GewichtKg * anteil, Zuschnitte = decimal.Ceiling(w.Zuschnitte * anteil), Groessere = [] } : null, [], stand?.Sperre, stand?.Rezyklat, Artikelwerkstoff: bisher?.Artikelwerkstoff).AlsJson();
        p.Rechnen();
    }

    private async Task RahmenpreisAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct)
    {
        if (await rahmen.LesenAsync(a, ct) is var (r, q))
        {
            // Ein neuer Index im Rahmen gilt für erfasste Abrufe; was bestätigt ist, bleibt.
            if (a.Status == Auftragsstatus.Erfasst && Rahmendienst.NeuerIndex(q, p))
            {
                (p.ArtikelIndex, p.Zeichnungsnummer) = (q.ArtikelIndex, q.Zeichnungsnummer);
            }
            Rahmenpreis(p, r, q);
        }
    }

    /// <summary>Laufzeit des Rahmens, Nummer und Grund des Abrufs.</summary>
    public static void Rahmenangaben(AuftragEintrag a, AuftragEingabe e, bool neu, Dictionary<string, string> fehler)
    {
        if (a.Art == Auftragsart.Rahmen)
        {
            (a.LaufzeitVon, a.LaufzeitBis) = (e.LaufzeitVon ?? (neu ? a.Eingang : null), e.LaufzeitBis);
            if (neu && a.LaufzeitBis is null)
            {
                a.LaufzeitBis = Rahmenregel.Vorschlag(a.LaufzeitVon!.Value);
            }
            a.MindermengeJeAbruf = e.MindermengeJeAbruf;
            if (Rahmenregel.Laufzeitfehler(a.LaufzeitVon, a.LaufzeitBis) is { } meldung)
            {
                fehler[a.LaufzeitVon is null ? "laufzeitVon" : "laufzeitBis"] = meldung;
            }
        }
        if (a.Art == Auftragsart.Abruf)
        {
            a.Abrufnummer = Text(fehler, "abrufnummer", e.Abrufnummer, Auftragsregeln.ReferenzMaxLaenge);
            a.Abrufgrund = Text(fehler, "abrufgrund", e.Abrufgrund, Auftragsregeln.GrundMaxLaenge);
        }
    }

    private static void Mindestabruf(AuftragEintrag a, PositionEintrag p, PositionEingabe e, string feld, Dictionary<string, string> fehler)
    {
        p.Mindestabruf = a.Art == Auftragsart.Rahmen && Auftragsregeln.Liefert(p.Art) ? e.Mindestabruf : null;
        if (p.Mindestabruf is { } menge && (Auftragsregeln.Mengenfehler(menge, p.Einheit) ?? (menge > p.Menge ? "Höchstens die Menge des Rahmens." : null)) is { } meldung)
        {
            fehler[$"{feld}.mindestabruf"] = meldung;
        }
    }

    /// <summary>Die Ware aus dem Rahmen, wenn die Eingabe sie meint, ohne ihre Kennung zu kennen.</summary>
    private static PositionEintrag? Abrufware(AuftragEintrag a, PositionEingabe e, Dictionary<Guid, PositionEintrag> alt) =>
        a.Art == Auftragsart.Abruf && (e.Art is null || Auftragsregeln.Liefert(e.Art.Value)) && a.Ware() is { } p && alt.Remove(p.Id) ? p : null;

    /// <summary>Was der Abruf selbst bestimmt. Beim Anlegen heißt null „wie im Rahmen“ und ein leerer Text „leer“, danach beides „leer“.</summary>
    private static void Abrufangaben(PositionEintrag p, PositionEingabe e, bool nurRechnen, string feld, Dictionary<string, string> fehler)
    {
        string? T(string name, string? wert, string? bisher, int max) => wert is null && e.Id is null ? bisher : Text(fehler, $"{feld}.{name}", wert, max);
        if (nurRechnen && e.Menge is null)
        {
            p.Menge = 0m;
        }
        else if (Auftragsregeln.Mengenfehler(e.Menge, p.Einheit) is { } meldung)
        {
            fehler[$"{feld}.menge"] = e.Menge is null ? "Die Menge fehlt." : meldung;
        }
        else
        {
            p.Menge = e.Menge!.Value;
        }
        p.Bestellposition = T("bestellposition", e.Bestellposition, p.Bestellposition, Auftragsregeln.BestellpositionMaxLaenge);
        p.Zeugnis = T("zeugnis", e.Zeugnis, p.Zeugnis, Auftragsregeln.AngabeMaxLaenge);
        p.Text = T("text", e.Text, p.Text, Auftragsregeln.PositionstextMaxLaenge);
        if (p.Text?.Split('\n').Length > Auftragsregeln.PositionstextMaxZeilen)
        {
            fehler[$"{feld}.text"] = $"Höchstens {Auftragsregeln.PositionstextMaxZeilen} Zeilen.";
        }
        if (e.LieferzeitAt is < 0 or > Auftragsregeln.LieferzeitMaxAt)
        {
            fehler[$"{feld}.lieferzeitAt"] = $"Zwischen 0 und {Auftragsregeln.LieferzeitMaxAt} Arbeitstagen.";
        }
        p.LieferzeitAt = e.LieferzeitAt ?? (e.Id is null ? p.LieferzeitAt : null);
    }

    /// <summary>Bei einem Abruf zählen fremde Aufträge wie sonst, der eigene Rahmen gar nicht und seine anderen Abrufe nach Abrufnummer, ohne sie nach Menge und Termin.</summary>
    private async Task<IReadOnlyList<Bestellnummertreffer>> DoppelteAbrufeAsync(string partner, string? schluessel, string? ausser, Abrufbezug abruf, int hoechstens, CancellationToken ct)
    {
        List<Bestellnummertreffer> l = [];
        foreach (var x in await db.Auftraege.AsNoTracking().Include(a => a.Positionen).Include(a => a.Einteilungen).AsSplitQuery()
            .Where(a => a.Rahmen == abruf.Rahmen && a.Rahmenposition == abruf.Position && a.Nummer != ausser && a.Status != Auftragsstatus.Storniert).OrderByDescending(a => a.Nummer).ToListAsync(ct))
        {
            // Zwei verschiedene Bestellnummern sind zwei Bestellungen.
            if ((schluessel is null || x.Bestellschluessel is null || x.Bestellschluessel == schluessel) && Abrufbezug.Aus(x) is { } y
                && Rahmenregel.Doppelt(abruf.Position, abruf.Abrufnummer, abruf.Menge, abruf.Tag, y.Position, y.Abrufnummer, y.Menge, y.Tag))
            {
                l.Add(new(x.Nummer, x.Bestelldatum, x.Status, x.Abrufnummer is null ? Abrufgleich.MengeUndTermin : Abrufgleich.Abrufnummer));
            }
        }
        if (schluessel is not null && l.Count < hoechstens)
        {
            var nummern = await preise.NummernAsync(partner, ct);
            l.AddRange(await db.Auftraege.AsNoTracking().Where(a => nummern.Contains(a.Partner) && a.Bestellschluessel == schluessel && a.Status != Auftragsstatus.Storniert && a.Nummer != ausser && a.Nummer != abruf.Rahmen
                && (a.Rahmen == null || a.Rahmen != abruf.Rahmen)).OrderByDescending(a => a.Nummer).Take(hoechstens - l.Count).Select(a => new Bestellnummertreffer(a.Nummer, a.Bestelldatum, a.Status, null)).ToListAsync(ct));
        }
        return [.. l.Take(hoechstens)];
    }

    // ---- Änderung nach der Bestätigung ----

    /// <summary>Was am Rahmen und an der Ware eines Abrufs nicht zu ändern ist.</summary>
    private async Task RahmengrenzenAsync(AuftragEintrag neu, PositionEintrag vorher, PositionEintrag p, AenderungPositionEingabe x, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (neu.Art == Auftragsart.Rahmen && await rahmen.GrenzeAsync(neu, vorher, p, ct) is var (was, text))
        {
            fehler[$"{feld}.{was}"] = text;
        }
        if (AusRahmen(neu, p) && (p.Artikel != vorher.Artikel || p.ArtikelIndex != vorher.ArtikelIndex))
        {
            fehler[$"{feld}.{(p.Artikel != vorher.Artikel ? "artikel" : "index")}"] = "Artikel und Index kommen aus dem Rahmen. Bitte dort ändern.";
        }
        if (AusRahmen(neu, p) && x.VonHand && x.Preis != vorher.Preis)
        {
            fehler[$"{feld}.preis"] = PreisAusRahmen;
        }
    }

    private const string PreisAusRahmen = "Der Preis kommt aus dem Rahmen. Soll ein anderer gelten, bitte den Rahmen ändern.";

    /// <summary>Neues Ende der Laufzeit.</summary>
    private static void Laufzeit(AuftragEintrag alt, AuftragEintrag neu, AenderungEingabe e, Dictionary<string, string> fehler)
    {
        if (e.LaufzeitBis is not { } bis || bis == alt.LaufzeitBis)
        {
            return;
        }
        if (alt.Art != Auftragsart.Rahmen)
        {
            fehler["laufzeitBis"] = "Eine Laufzeit hat nur ein Rahmen.";
        }
        else if (Rahmenregel.Laufzeitfehler(alt.LaufzeitVon, bis) is { } meldung)
        {
            fehler["laufzeitBis"] = meldung;
        }
        neu.LaufzeitBis = bis;
    }

    /// <summary>Braucht die geänderte Menge eines Abrufs eine Entscheidung? Der Grund der Änderung ist zugleich der dafür.</summary>
    /// <returns>Rückfragen und die Menge, um die der Rahmen danach überzogen ist.</returns>
    private async Task<(IReadOnlyList<string> Fragen, decimal Ueber)> AbrufmengeAsync(AuftragEintrag neu, AenderungEingabe e, bool nurRechnen, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (neu.Art != Auftragsart.Abruf || await rahmen.LageAsync(neu, ct) is not { } lage)
        {
            return ([], 0m);
        }
        if (lage.Anlaesse.Count > 0 && !nurRechnen && Auftragsregeln.Leer(e.Grund) is null)
        {
            fehler["grund"] = $"{string.Join(" ", lage.Fragen)} {Rahmendienst.Grundbitte}";
        }
        Rahmendienst.Ueberziehen(neu, lage, Benutzername);
        return (lage.Fragen, Rahmenregel.Ueber(lage.Menge, lage.Abruf));
    }
}
