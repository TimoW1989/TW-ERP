using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Abgleich der Bestellung mit dem Auftrag (Konzept Auftrag, 4.1): Der Vertrieb trägt nur ein, was abweicht, und entscheidet je Zeile. „Übernommen“ ändert den Auftrag, „unser Wert bleibt“ steht in der Auftragsbestätigung.
/// </summary>
internal sealed partial class Auftragsdienst
{
    /// <summary>Preisgrund einer Position, deren Preis aus der Bestellung stammt.</summary>
    public const string LautBestellung = "Laut Bestellung";

    /// <summary>Wer freigibt, liest hier, warum der Preis der Bestellung gelten soll, nicht nur, dass er dort steht.</summary>
    private static string Bestellgrund(AbweichungEintrag x)
    {
        var text = x.Grund is { } g ? $"{LautBestellung}: {g}" : LautBestellung;
        return text.Length <= Auftragsregeln.GrundMaxLaenge ? text : text[..(Auftragsregeln.GrundMaxLaenge - 2)] + " …";
    }

    /// <summary>Merkt eine Abweichung vor oder ändert ihre Entscheidung.</summary>
    /// <returns>Feldfehler, und ob das Recht für Preise von Hand fehlt.</returns>
    public async Task<(Dictionary<string, string> Fehler, bool PreisOhneRecht)> AbweichungAsync(AuftragEintrag a, AbweichungEingabe e, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        var (merkmal, entscheidung) = (e.Merkmal ?? Abweichungsmerkmal.Sonstiges, e.Entscheidung ?? Abweichungsentscheidung.Offen);
        if (e.Merkmal is null || !Enum.IsDefined(merkmal) || merkmal == Abweichungsmerkmal.Termin)
        {
            fehler["merkmal"] = merkmal == Abweichungsmerkmal.Termin ? "Wunschtermin und Zusage vergleicht das System selbst." : "Bitte wählen, was abweicht.";
            return (fehler, false);
        }
        if (!Abgleichregel.Erlaubt(merkmal, entscheidung))
        {
            fehler["entscheidung"] = Abgleichregel.AnderesTeil(merkmal) && entscheidung == Abweichungsentscheidung.Uebernommen
                ? "Andere Zeichnung oder anderes Material ist ein anderes Teil. Bitte beim Kunden nachfragen oder ein neues Angebot machen." : "Diese Entscheidung gibt es hier nicht.";
            return (fehler, false);
        }
        var p = e.Position is { } nummer ? a.Positionen.FirstOrDefault(x => x.Nummer == nummer) : null;
        if ((e.Position is not null && p is null) || (merkmal != Abweichungsmerkmal.Sonstiges && Abgleichregel.AmKopf(merkmal) == e.Position is not null) || (p is not null && !Passt(merkmal, p)))
        {
            fehler["position"] = "Dieses Merkmal gibt es hier nicht.";
            return (fehler, false);
        }
        if (entscheidung == Abweichungsentscheidung.Uebernommen && merkmal is Abweichungsmerkmal.Preis or Abweichungsmerkmal.Index && p is not null && AusRahmen(a, p))
        {
            fehler["entscheidung"] = merkmal == Abweichungsmerkmal.Preis ? PreisAusRahmen : "Artikel und Index kommen aus dem Rahmen. Bitte dort ändern.";
            return (fehler, false);
        }
        var zeile = a.Abweichungen.FirstOrDefault(x => x.Merkmal == merkmal && x.PositionId == p?.Id);
        var (vorher, eigen) = (zeile?.Entscheidung, await EigenAsync(a, p, merkmal, ct));
        var grund = Text(fehler, "abweichungsgrund", e.Grund, Auftragsregeln.GrundMaxLaenge);
        // Ohne neue Angabe bleibt, was schon in der Zeile steht: So genügt für die Entscheidung ein Klick.
        var (laut, zahl, je) = (Text(fehler, "lautBestellung", e.Laut, Auftragsregeln.BedingungMaxLaenge) ?? zeile?.LautBestellung, e.Zahl ?? zeile?.LautZahl, e.Je ?? zeile?.LautJe ?? eigen.Je);
        if (Abgleichregel.AlsZahl(merkmal))
        {
            laut = null;
            if (merkmal == Abweichungsmerkmal.Menge && Auftragsregeln.Mengenfehler(zahl, p!.Einheit) is { } meldung)
            {
                fehler["lautZahl"] = meldung;
            }
            else if (merkmal == Abweichungsmerkmal.Preis && (zahl is not (> 0m and <= Auftragsregeln.PreisMax) || decimal.Round(zahl.Value, 2) != zahl))
            {
                fehler["lautZahl"] = "Größer als 0, höchstens zwei Nachkommastellen.";
            }
            if (je is not (1 or 10 or 100 or 1000))
            {
                fehler["lautJe"] = "Preise gelten je 1, 10, 100 oder 1.000.";
            }
        }
        else
        {
            (zahl, je) = (null, 1);
            if (laut is null)
            {
                fehler["lautBestellung"] = "Bitte eintragen, was in der Bestellung steht.";
            }
            else if (merkmal == Abweichungsmerkmal.Index && laut.Length > Auftragsregeln.SchluesselMaxLaenge)
            {
                fehler["lautBestellung"] = $"Höchstens {Auftragsregeln.SchluesselMaxLaenge} Zeichen.";
            }
        }
        if (zeile is not null && VomArtikel(p, zeile) && !Abgleichregel.Gleich(laut, zeile.LautBestellung))
        {
            fehler["lautBestellung"] = ArtikelBleibt(p!);
        }
        if (fehler.Count > 0)
        {
            return (fehler, false);
        }
        if (vorher != Abweichungsentscheidung.Uebernommen && Gleich(merkmal, laut, zahl, je, eigen))
        {
            if (zeile is null)
            {
                fehler[Abgleichregel.AlsZahl(merkmal) ? "lautZahl" : "lautBestellung"] = "Das steht auch bei uns; hier weicht nichts ab.";
                return (fehler, false);
            }
            a.Abweichungen.Remove(zeile);
            await FertigrechnenAsync(a, ct);
            return (fehler, false);
        }
        var preisgeaendert = false;
        if (vorher == Abweichungsentscheidung.Uebernommen && (entscheidung != Abweichungsentscheidung.Uebernommen || laut != zeile!.LautBestellung || zahl != zeile.LautZahl || je != zeile.LautJe))
        {
            preisgeaendert = await ZuruecknehmenAsync(a, p, zeile!, ct);
            vorher = null;
            eigen = await EigenAsync(a, p, merkmal, ct);
        }
        if (zeile is null)
        {
            zeile = new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p?.Id, Positionsnummer = p?.Nummer, Merkmal = merkmal };
            a.Abweichungen.Add(zeile);
        }
        (zeile.LautBestellung, zeile.LautZahl, zeile.LautJe, zeile.Grund) = (laut, zahl, je, grund ?? (e.Grund is null ? zeile.Grund : null));
        if (vorher != Abweichungsentscheidung.Uebernommen)
        {
            (zeile.UnserWert, zeile.UnserZahl, zeile.UnserJe) = eigen;
        }
        (zeile.Entscheidung, zeile.Von, zeile.Am) = (entscheidung, Benutzername, DateTimeOffset.UtcNow);
        if (entscheidung == Abweichungsentscheidung.Uebernommen && vorher != Abweichungsentscheidung.Uebernommen)
        {
            preisgeaendert |= await EinsetzenAsync(a, p, zeile, fehler, ct);
        }
        else if (entscheidung == Abweichungsentscheidung.Uebernommen && merkmal == Abweichungsmerkmal.Preis && e.Grund is not null)
        {
            p!.Preisgrund = Bestellgrund(zeile);
        }
        if (fehler.Count > 0)
        {
            return (fehler, false);
        }
        Preisbearbeitung(a, preisgeaendert);
        await FertigrechnenAsync(a, ct);
        return (fehler, preisgeaendert && !await rechte.HatAsync(AuftragBerechtigungen.PreisAendern, ct));
    }

    /// <summary>Die Zeile stammt vom Zuordnen eines anderen Artikels (<see cref="Zuordnen"/>). Sie bleibt, solange er zugeordnet ist, sonst ginge ein anderes Teil als bestellt hinaus, ohne dass der Kunde es erfährt.</summary>
    public static bool VomArtikel(PositionEintrag? p, AbweichungEintrag zeile) => p?.Artikelgrund is not null && zeile.Merkmal switch
    {
        Abweichungsmerkmal.Zeichnung => Abgleichregel.Gleich(zeile.LautBestellung, p.Zeichnungsnummer),
        Abweichungsmerkmal.Werkstoff => Abgleichregel.Gleich(zeile.LautBestellung, p.Werkstoff),
        _ => false,
    };

    public static string ArtikelBleibt(PositionEintrag p) => $"Position {p.Nummer} ist mit Grund der Artikel {p.Artikel} zugeordnet, ein anderes Teil als bestellt. Das bleibt in der Auftragsbestätigung stehen, bis der passende Artikel zugeordnet ist.";

    /// <summary>Entfernt die Zeile; war der Wert der Bestellung übernommen, gilt wieder unserer.</summary>
    /// <returns>true, wenn dafür das Recht für Preise von Hand fehlt.</returns>
    public async Task<bool> OhneAbweichungAsync(AuftragEintrag a, AbweichungEintrag zeile, CancellationToken ct)
    {
        var p = a.Positionen.FirstOrDefault(x => x.Id == zeile.PositionId);
        var preisgeaendert = zeile.Entscheidung == Abweichungsentscheidung.Uebernommen && await ZuruecknehmenAsync(a, p, zeile, ct);
        a.Abweichungen.Remove(zeile);
        Preisbearbeitung(a, preisgeaendert);
        await FertigrechnenAsync(a, ct);
        return preisgeaendert && !await rechte.HatAsync(AuftragBerechtigungen.PreisAendern, ct);
    }

    private void Preisbearbeitung(AuftragEintrag a, bool geaendert)
    {
        if (geaendert && !a.Preisbearbeiter.Contains(Benutzername))
        {
            a.Preisbearbeiter = [.. a.Preisbearbeiter, Benutzername];
        }
    }

    private static bool Passt(Abweichungsmerkmal merkmal, PositionEintrag p) => merkmal switch
    {
        Abweichungsmerkmal.Preis => p.Art != Auftragspositionsart.Text,
        Abweichungsmerkmal.Index or Abweichungsmerkmal.Zeichnung => p.Art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Frei,
        Abweichungsmerkmal.Menge or Abweichungsmerkmal.Werkstoff or Abweichungsmerkmal.Oberflaeche => Auftragsregeln.Liefert(p.Art),
        _ => true,
    };

    private static bool Gleich(Abweichungsmerkmal merkmal, string? laut, decimal? zahl, int je, (string? Text, decimal? Zahl, int Je) eigen) => merkmal switch
    {
        Abweichungsmerkmal.Sonstiges => false,
        Abweichungsmerkmal.Preis => zahl * eigen.Je == eigen.Zahl * je,
        Abweichungsmerkmal.Menge => zahl == eigen.Zahl,
        _ => Abgleichregel.Gleich(laut, eigen.Text),
    };

    /// <summary>Was wir liefern und berechnen. Bei einem Teil mit Artikel zählt der Artikel, denn nach ihm wird gefertigt.</summary>
    private async Task<(string? Text, decimal? Zahl, int Je)> EigenAsync(AuftragEintrag a, PositionEintrag? p, Abweichungsmerkmal merkmal, CancellationToken ct)
    {
        async Task<ArtikelInfo?> StammAsync() => p is { Artikel: { } nummer, Art: not Auftragspositionsart.Zuschnitt } ? (await ArtikelAsync([nummer], ct)).GetValueOrDefault(nummer) : null;
        var z = p?.Art == Auftragspositionsart.Zuschnitt ? Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) : null;
        return merkmal switch
        {
            Abweichungsmerkmal.Preis => (null, p!.Preis, p.Preiseinheit),
            Abweichungsmerkmal.Menge => (null, p!.Menge, 1),
            Abweichungsmerkmal.Index => (p!.ArtikelIndex, null, 1),
            Abweichungsmerkmal.Zeichnung => ((await StammAsync())?.Zeichnungsnummer ?? p!.Zeichnungsnummer, null, 1),
            Abweichungsmerkmal.Werkstoff => (z?.Werkstoff ?? (await StammAsync() is { } w && Angaben(w) is var g && (g.Werkstoffe is [var erster, ..] ? erster : g.LautZeichnung) is { } name ? name : p!.Werkstoff), null, 1),
            Abweichungsmerkmal.Oberflaeche => (z?.Oberflaeche ?? (await StammAsync())?.Oberflaeche ?? p!.Oberflaeche, null, 1),
            Abweichungsmerkmal.Zahlungsbedingung => (a.Zahlungsbedingung, null, 1),
            Abweichungsmerkmal.Lieferbedingung => (a.Lieferbedingung, null, 1),
            _ => (null, null, 1),
        };
    }

    // ---- Übernehmen und zurück ----

    /// <returns>true, wenn sich dadurch ein Preis oder eine Bedingung geändert hat, die eine zweite Person ansehen kann.</returns>
    private async Task<bool> EinsetzenAsync(AuftragEintrag a, PositionEintrag? p, AbweichungEintrag x, Dictionary<string, string> fehler, CancellationToken ct)
    {
        switch (x.Merkmal)
        {
            case Abweichungsmerkmal.Zahlungsbedingung:
                a.Zahlungsbedingung = x.LautBestellung;
                return true;
            case Abweichungsmerkmal.Lieferbedingung:
                a.Lieferbedingung = x.LautBestellung;
                return true;
            case Abweichungsmerkmal.Preis:
                // Die Preiseinheit des gefundenen Preises bleibt, damit sich beide vergleichen lassen.
                var preis = p!.Fundpreis is null ? x.LautZahl!.Value : x.LautZahl!.Value * p.Preiseinheit / x.LautJe;
                if (decimal.Round(preis, 2) != preis)
                {
                    fehler["lautJe"] = $"Je {p.Preiseinheit} umgerechnet ergibt das keinen Preis auf den Cent. Bitte den Preis je {p.Preiseinheit} eintragen.";
                    return false;
                }
                (p.Preis, p.Preiseinheit) = (preis, p.Fundpreis is null ? x.LautJe : p.Preiseinheit);
                (p.Preisquelle, p.Preisgrund) = (Auftragspreisquelle.Hand, Bestellgrund(x));
                p.Rechnen();
                return true;
            case Abweichungsmerkmal.Menge or Abweichungsmerkmal.Index:
                if (p!.Angebotsposition is not null && Auftragspreise.TeilOhneArtikel(p) && p.Artikel is null)
                {
                    fehler["entscheidung"] = "Der Preis hängt an Menge und Index des Angebots. Zuerst den Artikel zuordnen, dann übernehmen.";
                    return false;
                }
                if (x.Merkmal == Abweichungsmerkmal.Menge)
                {
                    p.Menge = x.LautZahl!.Value;
                }
                else
                {
                    var stamm = p.Artikel is { } nummer ? (await ArtikelAsync([nummer], ct)).GetValueOrDefault(nummer) : null;
                    p.ArtikelIndex = stamm?.Indizes?.FirstOrDefault(i => string.Equals(i.Index, x.LautBestellung, StringComparison.OrdinalIgnoreCase))?.Index ?? x.LautBestellung;
                }
                await NeuBewertenAsync(a, p, ct);
                return false;
            default:
                return false;
        }
    }

    private async Task<bool> ZuruecknehmenAsync(AuftragEintrag a, PositionEintrag? p, AbweichungEintrag x, CancellationToken ct)
    {
        switch (x.Merkmal)
        {
            case Abweichungsmerkmal.Zahlungsbedingung:
                a.Zahlungsbedingung = x.UnserWert;
                return true;
            case Abweichungsmerkmal.Lieferbedingung:
                a.Lieferbedingung = x.UnserWert;
                return true;
            case Abweichungsmerkmal.Preis:
                if (p!.Fundpreis is null)
                {
                    (p.Preis, p.Preiseinheit) = (x.UnserZahl, x.UnserJe);
                    (p.Preisquelle, p.Preisgrund) = (x.UnserZahl is null ? Auftragspreisquelle.Keine : Auftragspreisquelle.Hand, null);
                }
                else
                {
                    (p.Preis, p.Preisquelle, p.Preisgrund) = (p.Fundpreis, Fundquelle(p), null);
                }
                p.Rechnen();
                return true;
            case Abweichungsmerkmal.Menge or Abweichungsmerkmal.Index:
                if (x.Merkmal == Abweichungsmerkmal.Menge)
                {
                    p!.Menge = x.UnserZahl!.Value;
                }
                else
                {
                    p!.ArtikelIndex = x.UnserWert;
                }
                await NeuBewertenAsync(a, p, ct);
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Andere Menge oder anderer Index: Der angenommene Preis gilt dafür nicht mehr. Es zählt der Preis der erreichten Staffel; gibt es keinen, fehlt der Preis, und niemand übernimmt still den alten.
    /// </summary>
    private async Task NeuBewertenAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct)
    {
        await NeuBepreisenAsync(a, p, ct);
        Einteilen(a, p, a.Zu(p) is [var t, ..] ? t.Wunschtermin : null);
        Klaerungverwerfen(a, p);
    }

    /// <summary>Gefundener Preis zu Menge und Index von jetzt; ein Preis von Hand bleibt.</summary>
    private async Task NeuBepreisenAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct)
    {
        if (AusRahmen(a, p))
        {
            await RahmenpreisAsync(a, p, ct);
            return;
        }
        var vonHand = p.Preisquelle == Auftragspreisquelle.Hand && (p.Fundpreis is null || a.Abweichungen.Any(x => x.PositionId == p.Id && x is { Merkmal: Abweichungsmerkmal.Preis, Entscheidung: Abweichungsentscheidung.Uebernommen }));
        if (p.Angebotsposition is { } nr && await AnnahmeAsync(a, nr, ct) is var (q, angenommen) && angenommen.Annahme.Menge == p.Menge && Abgleichregel.Gleich(angenommen.Annahme.Index, p.ArtikelIndex))
        {
            Annahmepreis(p, q, angenommen);
        }
        else if (Auftragspreise.HatFundpreis(p) && p.Artikel is not null)
        {
            p.Preisstand = null;
            await preise.HolenAsync(a, p, ct);
        }
        else if (p.Angebotsposition is not null)
        {
            (p.Fundpreis, p.Kalkulation, p.Kalkulationsversion) = (null, null, null);
            p.Preisstand = new Preisstand("", a.Eingang, null, "Für diese Menge nennt das Angebot keinen Preis.", null, []).AlsJson();
        }
        if (!vonHand)
        {
            (p.Preis, p.Preisgrund) = (p.Fundpreis, null);
        }
        p.Preisquelle = vonHand && p.Preis is not null ? Auftragspreisquelle.Hand : Fundquelle(p);
        p.Rechnen();
    }

    private static Auftragspreisquelle Fundquelle(PositionEintrag p) => p.Fundpreis is null ? Auftragspreisquelle.Keine
        : Preisstand.Aus(p.Preisstand)?.Frage == Auftragspreise.AusRahmen ? Auftragspreisquelle.Rahmen
        : Preisstand.Aus(p.Preisstand)?.Herkunft?.StartsWith("Angebot ", StringComparison.Ordinal) == true ? Auftragspreisquelle.Angebot : Auftragspreisquelle.Preisliste;

    private async Task<(Angebotsauskunft Angebot, Angebotsposition Position)?> AnnahmeAsync(AuftragEintrag a, int position, CancellationToken ct) =>
        a.Angebot is { } nummer && dienste.GetService<IAngebotAuskunft>() is { } angebote && await angebote.LesenAsync(nummer, a.Angebotsbestellung, ct) is { Angenommen: true } q
            && q.Positionen.FirstOrDefault(x => x.Annahme.Position == position) is { } gefunden ? (q, gefunden) : null;

    // ---- Nach jeder Änderung ----

    /// <summary>
    /// Hält die Zeilen am Auftrag nach: „unser Wert“ folgt der Position, was inzwischen gleich ist, fällt weg, und eine Übernahme, die jemand wieder geändert hat, ist erneut zu entscheiden.
    /// </summary>
    private async Task AuffrischenAsync(AuftragEintrag a, CancellationToken ct)
    {
        foreach (var x in a.Abweichungen.ToList())
        {
            var p = a.Positionen.FirstOrDefault(p => p.Id == x.PositionId);
            if (x.PositionId is not null && (p is null || !Passt(x.Merkmal, p)))
            {
                a.Abweichungen.Remove(x);
                continue;
            }
            if (x.Merkmal == Abweichungsmerkmal.Sonstiges)
            {
                continue;
            }
            var eigen = await EigenAsync(a, p, x.Merkmal, ct);
            var gleich = Gleich(x.Merkmal, x.LautBestellung, x.LautZahl, x.LautJe, eigen);
            if (x.Entscheidung == Abweichungsentscheidung.Uebernommen && gleich)
            {
                // Eine andere Menge kann einen anderen Listenpreis bringen: Verglichen wird mit dem von heute.
                if (x.Merkmal == Abweichungsmerkmal.Preis && p!.Fundpreis is { } fund)
                {
                    (x.UnserZahl, x.UnserJe) = (fund, p.Preiseinheit);
                    if (p.Preis == fund)
                    {
                        (p.Preisquelle, p.Preisgrund) = (Fundquelle(p), null);
                        a.Abweichungen.Remove(x);
                    }
                }
                continue;
            }
            if (gleich && x.Merkmal == Abweichungsmerkmal.Lieferbedingung)
            {
                // Im Kopf abgetippt statt „übernommen“: dieselbe Übernahme; die Zeile sagt weiter, woher die Bedingung kommt.
                (x.Entscheidung, x.Von, x.Am) = (Abweichungsentscheidung.Uebernommen, Benutzername, DateTimeOffset.UtcNow);
                Preisbearbeitung(a, true);
                continue;
            }
            if (gleich)
            {
                a.Abweichungen.Remove(x);
                continue;
            }
            if (x.Entscheidung == Abweichungsentscheidung.Uebernommen)
            {
                x.Entscheidung = Abweichungsentscheidung.Offen;
            }
            (x.UnserWert, x.UnserZahl, x.UnserJe) = eigen;
        }
        foreach (var k in a.Klaerungspunkte.Where(k => a.Positionen.All(p => p.Id != k.PositionId)).ToList())
        {
            a.Klaerungspunkte.Remove(k);
        }
    }

    /// <summary>Was für das alte Teil geklärt war, gilt für ein anderes nicht.</summary>
    private void Klaerungverwerfen(AuftragEintrag a, PositionEintrag p)
    {
        if (!AnderesTeil(p))
        {
            return;
        }
        foreach (var k in a.Klaerungspunkte.Where(k => k.PositionId == p.Id && k.Art is Klaerungsart.Erstmuster or Klaerungsart.Fremdleistung or Klaerungsart.Regenerat).ToList())
        {
            a.Klaerungspunkte.Remove(k);
        }
    }

    /// <summary>Artikel oder Index sind andere als zuletzt gesichert. Ein Artikel zu einem Teil, das bisher keinen hatte, ist dasselbe Teil, außer jemand hat ihn trotz anderer Zeichnung oder anderem Werkstoff gewählt.</summary>
    private bool AnderesTeil(PositionEintrag p)
    {
        if (db.Entry(p) is not { State: not EntityState.Detached } satz)
        {
            return false;
        }
        var (artikel, index) = ((string?)satz.Property(nameof(p.Artikel)).OriginalValue, (string?)satz.Property(nameof(p.ArtikelIndex)).OriginalValue);
        return (artikel is null ? p is { Artikel: not null, Artikelgrund: not null } : artikel != p.Artikel) || (index is not null && index != p.ArtikelIndex);
    }

    /// <summary>Der Kunde verlangt Erstmuster vor der Serie, und kein bestätigter Auftrag nennt Artikel und Index.</summary>
    private async Task ErstmusterAsync(AuftragEintrag a, CancellationToken ct)
    {
        foreach (var p in a.Positionen)
        {
            var index = p.ArtikelIndex;
            // Ein Rahmen liefert nichts; das Erstmuster gehört zu seinem ersten Abruf.
            p.Erstmuster = a.Art != Auftragsart.Rahmen && p is { Art: Auftragspositionsart.Fertigteil, Artikel: { } artikel } && Kunden is { } kunden
                && (await kunden.VorgabenAsync(new(a.Partner, Artikel: artikel), ct)).Any(v => v.Art == Vorgabeart.Erstmuster && v.Wert == ErstmusterVerlangt)
                && !await db.Auftraege.AsNoTracking().AnyAsync(x => x.Id != a.Id && x.Art != Auftragsart.Rahmen && x.Status != Auftragsstatus.Erfasst && x.Status != Auftragsstatus.Storniert && x.Positionen.Any(y => y.Artikel == artikel && y.ArtikelIndex == index), ct);
        }
    }

    /// <summary>Schlüssel der Vorgabe „Erstmuster vor Serie“ im Modul Partner.</summary>
    private const string ErstmusterVerlangt = "Verlangt";

    // ---- Übergabe an die Artikelfreigabe ----

    /// <summary>
    /// Gibt dem Modul Material weiter, was aus Angebot und Kalkulation schon bekannt ist, als Vorschlag für die Freigabe: Werkstoff, Oberfläche, Stückgewicht, Sachnummer und ein übernommener neuer Index. Gefülltes bleibt dort unberührt.
    /// Läuft nach dem Sichern des Auftrags.
    /// </summary>
    public async Task FreigabeVorbereitenAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (dienste.GetService<IVorartikel>() is not { } vorartikel || !await rechte.HatAsync(IVorartikel.Recht, ct))
        {
            return;
        }
        var stamm = await ArtikelAsync(a.Positionen.Where(p => p.Art == Auftragspositionsart.Fertigteil && p.Artikelgrund is null).Select(p => p.Artikel), ct);
        foreach (var p in a.Geordnet.Where(p => p is { Art: Auftragspositionsart.Fertigteil, Artikel: not null, Artikelgrund: null } && stamm.ContainsKey(p.Artikel)).ToList())
        {
            var info = stamm[p.Artikel!];
            var neu = a.Abweichungen.Any(x => x.PositionId == p.Id && x is { Merkmal: Abweichungsmerkmal.Index, Entscheidung: Abweichungsentscheidung.Uebernommen })
                && info.Indizes?.Any(i => string.Equals(i.Index, p.ArtikelIndex, StringComparison.OrdinalIgnoreCase)) != true ? p.ArtikelIndex : null;
            if (neu is not null || info.Status == "Vorartikel")
            {
                await vorartikel.FreigabeVorbereitenAsync(new(p.Artikel!, $"Auftrag {a.Nummer}", neu, p.Werkstoff, p.Oberflaeche, p.GewichtKg, p.KundenSachnummer), ct);
            }
        }
    }

    // ---- Artikel zuordnen oder ersetzen ----

    /// <summary>Unter welchen Namen ein Werkstoff bekannt ist, der lesbarste zuerst; gefüllt beim Lesen der Artikel.</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> werkstoffnamen = new(StringComparer.Ordinal);

    /// <summary>Der Artikelstamm nennt nur die Nummer, die Bestellung oft den Namen: „C45“ und „1.0503“ sind derselbe Werkstoff.</summary>
    private async Task WerkstoffnamenAsync(IEnumerable<ArtikelInfo> artikel, CancellationToken ct)
    {
        var neu = artikel.Select(x => x.Werkstoff).OfType<string>().Where(w => !werkstoffnamen.ContainsKey(w)).Distinct().ToList();
        if (neu.Count == 0 || dienste.GetService<IWerkstoffAuskunft>() is not { } werkstoffe)
        {
            return;
        }
        foreach (var w in await werkstoffe.LesenAsync(neu, ct))
        {
            var klar = w.Bezeichnung.Contains(w.Nummer, StringComparison.OrdinalIgnoreCase) ? w.Bezeichnung : $"{w.Bezeichnung} ({w.Nummer})";
            werkstoffnamen[w.Nummer] = [.. new[] { klar, w.Bezeichnung, w.Nummer, w.Kurzname, w.Werkstoffnummer }.OfType<string>().Distinct()];
        }
    }

    /// <summary>Hält je Artikel den Werkstoff fest, mit dem er in den Auftrag kam. Ein Vorartikel hat noch keinen; der erste zugeordnete zählt dann nicht als Änderung.</summary>
    private async Task WerkstoffMerkenAsync(AuftragEintrag a, CancellationToken ct)
    {
        var stamm = await ArtikelAsync(a.Positionen.Where(p => p.Art == Auftragspositionsart.Fertigteil).Select(p => p.Artikel), ct);
        foreach (var p in a.Positionen.Where(p => p is { Art: Auftragspositionsart.Fertigteil, Artikel: not null, Preisstand: not null }))
        {
            var stand = Preisstand.Aus(p.Preisstand)!;
            if (stamm.GetValueOrDefault(p.Artikel!)?.Werkstoff is { } werkstoff && stand.Artikelwerkstoff?.StartsWith(p.Artikel + "|", StringComparison.Ordinal) != true)
            {
                p.Preisstand = (stand with { Artikelwerkstoff = $"{p.Artikel}|{werkstoff}" }).AlsJson();
            }
        }
    }

    /// <summary>Der Artikel ist heute aus einem anderen Werkstoff als bestellt oder als beim Erfassen; null = nichts zu sagen. Ein mit Grund zugeordneter Artikel hat seinen eigenen Hinweis.</summary>
    public string? Werkstoffhinweis(AuftragEintrag a, PositionEintrag p, ArtikelInfo artikel)
    {
        if (p.Artikelgrund is not null)
        {
            return null;
        }
        if (Unterschiede(a, p, artikel).FirstOrDefault(u => u.Merkmal == Abweichungsmerkmal.Werkstoff) is { } u)
        {
            return $"Position {p.Nummer}: Bestellt ist {u.Bestellt}, am Artikel {artikel.Nummer} steht {u.Artikel ?? "kein Werkstoff"}. Bitte vor dem Bestätigen prüfen.";
        }
        return Preisstand.Aus(p.Preisstand)?.Artikelwerkstoff is { } erfasst && erfasst.StartsWith(artikel.Nummer + "|", StringComparison.Ordinal) && erfasst[(artikel.Nummer.Length + 1)..] is var alt && alt != artikel.Werkstoff
            ? $"Position {p.Nummer}: Der Werkstoff am Artikel {artikel.Nummer} ist seit dem Erfassen geändert, von {alt} auf {artikel.Werkstoff ?? "keinen"}. Bitte vor dem Bestätigen prüfen." : null;
    }

    /// <summary>Werkstoff an geänderten Positionen: Ein anderer Artikel kann aus einem anderen sein (PA6 statt PA66), und auch derselbe kann sich seit dem Erfassen geändert haben.</summary>
    public async Task<IReadOnlyList<string>> WerkstoffhinweiseAsync(AuftragEintrag alt, AuftragEintrag neu, IEnumerable<PositionEintrag> geaendert, CancellationToken ct)
    {
        var paare = geaendert.Where(p => p is { Artikel: not null, Status: not Positionsstatus.Storniert, Art: Auftragspositionsart.Fertigteil or Auftragspositionsart.Artikel })
            .Select(p => (Neu: p, Alt: alt.Positionen.FirstOrDefault(x => x.Id == p.Id))).ToList();
        var stamm = await ArtikelAsync(paare.SelectMany(x => new[] { x.Neu.Artikel, x.Alt?.Artikel }), ct);
        List<string> l = [];
        foreach (var (p, vorher) in paare)
        {
            if (stamm.GetValueOrDefault(p.Artikel!) is not { } artikel)
            {
                continue;
            }
            if (vorher?.Artikel is not { } bisher || bisher == p.Artikel)
            {
                l.AddRange(new[] { Werkstoffhinweis(neu, p, artikel) }.OfType<string>());
            }
            else if (stamm.GetValueOrDefault(bisher) is { } damals && Artikelvergleich.Werkstoffbild(Angaben(damals)) is var war && Artikelvergleich.Werkstoffbild(Angaben(artikel)) is var ist && war != ist)
            {
                l.Add($"Position {p.Nummer}: Bestätigt ist {war ?? "kein Werkstoff"}, Artikel {artikel.Nummer} ist aus {ist ?? "unbekanntem Werkstoff"}. Bitte vor dem Bestätigen prüfen.");
            }
        }
        return l;
    }

    public IReadOnlyList<Artikelunterschied> Unterschiede(AuftragEintrag a, PositionEintrag p, ArtikelInfo artikel) => Artikelvergleich.Unterschiede(Teil(a, p), Angaben(artikel));

    public static Teilangaben Teil(AuftragEintrag a, PositionEintrag p) => new(p.Zeichnungsnummer, p.ArtikelIndex, p.Werkstoff, a.Partner);

    private Artikelangaben Angaben(ArtikelInfo x) => new(x.Zeichnungsnummer, [.. (x.Indizes ?? []).Select(i => i.Index)],
        x.Werkstoff is { } w ? werkstoffnamen.GetValueOrDefault(w, [w]) : [], x.Partner)
    {
        LautZeichnung = x.LautZeichnung?.Werkstoff,
        Zustand = x.Zustand,
        Zusaetze = [.. new[] { x.Sorte, x.Farbe }.OfType<string>()],
        Regenerat = x.Rezyklat != "Neuware",
    };

    /// <summary>
    /// Ein Teil nach Zeichnung kann ohne Artikel angeboten oder frei erfasst sein; vor der Bestätigung braucht es einen. Preis und Menge bleiben. Nennt der Artikel eine andere Zeichnung oder einen anderen Werkstoff, geht es nur mit Grund,
    /// und die Auftragsbestätigung sagt es dem Kunden als Abweichung.
    /// </summary>
    /// <returns>Feld und Meldung, oder null.</returns>
    private (string Feld, string Text)? Zuordnen(AuftragEintrag a, PositionEintrag p, ArtikelInfo info, string? grund, bool nurRechnen)
    {
        var unterschiede = Unterschiede(a, p, info);
        if (unterschiede.Count > 0 && grund is null && !nurRechnen)
        {
            return ("artikelgrund", $"Artikel {info.Nummer} ({info.Bezeichnung}) ist ein anderes Teil: {string.Join("; ", unterschiede.Select(u => $"{(u.Merkmal == Abweichungsmerkmal.Zeichnung ? "Zeichnung" : "Werkstoff")} {u.Bestellt} im Auftrag, {u.Artikel ?? "keine"} am Artikel"))}. Trotzdem zuordnen geht nur mit Grund.");
        }
        (p.Artikel, p.Art) = (info.Nummer, Auftragspositionsart.Fertigteil);
        // Der Index gehört zur Zeichnung: Eine andere bringt ihren eigenen mit.
        p.ArtikelIndex = unterschiede.Any(u => u.Merkmal == Abweichungsmerkmal.Zeichnung) ? info.AktuellerIndex : p.ArtikelIndex ?? info.AktuellerIndex;
        p.Artikelgrund = unterschiede.Count > 0 ? grund : null;
        foreach (var merkmal in new[] { Abweichungsmerkmal.Zeichnung, Abweichungsmerkmal.Werkstoff })
        {
            var zeile = a.Abweichungen.FirstOrDefault(x => x.PositionId == p.Id && x.Merkmal == merkmal);
            if (unterschiede.FirstOrDefault(u => u.Merkmal == merkmal) is not { } u)
            {
                continue;
            }
            if (zeile is null)
            {
                zeile = new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Merkmal = merkmal };
                a.Abweichungen.Add(zeile);
            }
            (zeile.LautBestellung, zeile.UnserWert, zeile.Entscheidung, zeile.Grund, zeile.Von, zeile.Am) = (u.Bestellt, u.Artikel, Abweichungsentscheidung.UnserWertBleibt, grund, Benutzername, DateTimeOffset.UtcNow);
        }
        return null;
    }

    /// <summary>Artikel aus Sicht des ganzen Auftrags zuordnen oder auf den Nachfolger umstellen, auch durch die Arbeitsvorbereitung.</summary>
    public async Task<(string Feld, string Text)?> ArtikelSetzenAsync(AuftragEintrag a, PositionEintrag p, string nummer, string? grund, CancellationToken ct)
    {
        var stamm = await ArtikelAsync([nummer, p.Artikel], ct);
        if (stamm.GetValueOrDefault(nummer) is not { Zeichnungsteil: true } neu)
        {
            return ("artikel", $"{nummer} ist kein Artikel mit Zeichnung.");
        }
        var nachfolger = p.Artikel is { } alt && stamm.GetValueOrDefault(alt)?.ErsetztDurch == neu.Nummer;
        if (!Auftragspreise.TeilOhneArtikel(p) && !nachfolger)
        {
            return ("artikel", p.Artikel is null ? "Zu dieser Position gehört kein Artikel." : $"Artikel {p.Artikel} ist nicht durch {neu.Nummer} ersetzt.");
        }
        if (Zuordnen(a, p, neu, grund, nurRechnen: false) is { } fehler)
        {
            return fehler;
        }
        Einteilen(a, p, a.Zu(p) is [var t, ..] ? t.Wunschtermin : null, gleichesTeil: nachfolger && p.Artikelgrund is null);
        if (!nachfolger)
        {
            Klaerungverwerfen(a, p);
        }
        await ErstmusterAsync(a, ct);
        await WerkstoffMerkenAsync(a, ct);
        await AuffrischenAsync(a, ct);
        a.Summieren();
        return null;
    }

    /// <summary>Artikel, die zu einem Teil ohne Artikel passen könnten, der beste zuerst.</summary>
    public async Task<IReadOnlyList<Artikelvorschlag>> VorschlaegeAsync(AuftragEintrag a, PositionEintrag p, string? nur, CancellationToken ct)
    {
        const int Je = 20;
        const int Hoechstens = 8;
        if (dienste.GetService<IArtikelAuskunft>() is not { } stamm)
        {
            return [];
        }
        Dictionary<string, ArtikelInfo> treffer = [];
        if (nur is not null)
        {
            treffer = await ArtikelAsync([nur], ct);
        }
        foreach (var wort in nur is null ? new[] { p.Zeichnungsnummer, p.KundenSachnummer }.OfType<string>().Distinct() : [])
        {
            foreach (var x in await stamm.SucheAsync(wort, Je, true, ct))
            {
                treffer.TryAdd(x.Nummer, x);
            }
        }
        await WerkstoffnamenAsync(treffer.Values, ct);
        return [.. treffer.Values.Where(x => x is { Zeichnungsteil: true, Gesperrt: false }).Select(x => (Artikel: x, Rang: Artikelvergleich.Rang(Teil(a, p), Angaben(x)))).OrderByDescending(x => x.Rang).ThenBy(x => x.Artikel.Nummer, StringComparer.Ordinal).Take(Hoechstens)
            .Select(x => new Artikelvorschlag(x.Artikel.Nummer, x.Artikel.Bezeichnung, x.Artikel.Zeichnungsnummer, x.Artikel.AktuellerIndex, Angaben(x.Artikel) is var g && g.Werkstoffe is [var w, ..] ? w : g.LautZeichnung, x.Artikel.Status, Unterschiede(a, p, x.Artikel)))];
    }
}
