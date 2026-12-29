using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Überträgt die Eingabe aus CO02 auf den Auftrag. Was schon gemeldet ist, bleibt, wie es war.</summary>
internal static class Auftragsaenderung
{
    private const decimal BedienanteilMax = 10m;

    public static Dictionary<string, string> Anwenden(FertigungsauftragEintrag a, Aenderungseingabe e, IReadOnlyDictionary<string, ArbeitsplatzInfo> plaetze, DateTimeOffset jetzt)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Menge is not (>= 1 and <= Fertigungsregeln.MengeMax))
        {
            fehler["menge"] = $"Eine ganze Zahl von 1 bis {Fertigungsregeln.MengeMax}.";
        }
        if (e.Einstellteile is not (>= 0 and <= Fertigungsregeln.MengeMax))
        {
            fehler["einstellteile"] = "Eine ganze Zahl ab 0.";
        }
        if (e.AusschussProzent is not (>= 0m and <= 100m))
        {
            fehler["ausschussProzent"] = "Zwischen 0 und 100 %.";
        }
        if (e.Bemerkung?.Length > Fertigungsregeln.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {Fertigungsregeln.BemerkungMaxLaenge} Zeichen.";
        }
        if (e.Arbeitsgaenge is { } gaenge)
        {
            Gaenge(a, gaenge, plaetze, fehler);
        }
        if (e.Material is { } material)
        {
            Material(a, material, fehler);
        }
        if (fehler.Count > 0)
        {
            return fehler;
        }
        if (a.Menge != e.Menge)
        {
            a.KartenUngueltig(jetzt);
        }
        a.Mengen(e.Menge!.Value, e.Einstellteile!.Value, e.AusschussProzent!.Value);
        (a.Endtermin, a.Bemerkung) = (e.Endtermin, Fertigungsregeln.Leer(e.Bemerkung));
        return fehler;
    }

    private static void Gaenge(FertigungsauftragEintrag a, IReadOnlyList<Gangeingabe> eingaben, IReadOnlyDictionary<string, ArbeitsplatzInfo> plaetze, Dictionary<string, string> fehler)
    {
        var folge = a.Folge;
        var genannt = eingaben.Select(g => g.Id).OfType<Guid>().ToList();
        if (eingaben.Count > Fertigungsregeln.GaengeMax || genannt.Distinct().Count() != genannt.Count || genannt.Exists(id => !a.Arbeitsgaenge.Exists(g => g.Id == id)))
        {
            fehler["arbeitsgaenge"] = $"Höchstens {Fertigungsregeln.GaengeMax} Arbeitsgänge, jeder nur einmal.";
            return;
        }
        // Umsortieren nähme den Nummern ihren Sinn: Einfügen und Entfallen genügen.
        if (!folge.Where(g => genannt.Contains(g.Id)).Select(g => g.Id).SequenceEqual(genannt))
        {
            fehler["arbeitsgaenge"] = "Vorhandene Arbeitsgänge behalten ihre Reihenfolge. Bitte einen neuen einfügen und den alten entfallen lassen.";
            return;
        }
        foreach (var weg in folge.Where(g => !genannt.Contains(g.Id)))
        {
            if (a.Status != Fertigungsstatus.Angelegt)
            {
                fehler["arbeitsgaenge"] = $"Arbeitsgang {weg.Nummer} steht schon in der Halle. Er kann nur entfallen.";
                return;
            }
            a.Arbeitsgaenge.Remove(weg);
        }
        string? vorige = null;
        for (var i = 0; i < eingaben.Count; i++)
        {
            var e = eingaben[i];
            var feld = $"arbeitsgaenge[{i}].";
            var da = e.Id is { } id ? a.Arbeitsgaenge.Find(g => g.Id == id) : null;
            if (da is null)
            {
                var danach = eingaben.Skip(i + 1).Select(x => x.Id).OfType<Guid>().Select(n => a.Arbeitsgaenge.Find(g => g.Id == n)!).ToList();
                if (danach.Exists(g => g.Status is not (Gangstatus.Offen or Gangstatus.Entfallen)))
                {
                    fehler[feld + "bezeichnung"] = "Danach ist schon gearbeitet worden. Davor lässt sich nichts mehr einfügen.";
                    continue;
                }
                if (Fertigungsregeln.Gangnummer(vorige, danach.FirstOrDefault()?.Nummer) is not { } nummer)
                {
                    fehler[feld + "bezeichnung"] = "Zwischen diesen Arbeitsgängen ist keine Nummer mehr frei.";
                    continue;
                }
                da = new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Nummer = nummer };
                a.Arbeitsgaenge.Add(da);
            }
            vorige = da.Nummer;
            da.Folge = i + 1;
            Gang(da, e, feld, plaetze, fehler);
        }
    }

    private static void Gang(ArbeitsgangEintrag g, Gangeingabe e, string feld, IReadOnlyDictionary<string, ArbeitsplatzInfo> plaetze, Dictionary<string, string> fehler)
    {
        void Pruefe(bool gut, string name, string text)
        {
            if (!gut)
            {
                fehler[feld + name] = text;
            }
        }
        var platz = e.Fremd ? null : Fertigungsregeln.Leer(e.Arbeitsplatz);
        var (ruesten, stueck, je, anteil) = (e.RuestzeitMin ?? g.RuestzeitMin, e.StueckzeitMin ?? g.StueckzeitMin, e.TeileJeEinheit ?? 1, e.Bedienanteil ?? 1m);
        Pruefe(Fertigungsregeln.Leer(e.Bezeichnung) is { Length: <= Fertigungsregeln.NameMaxLaenge }, "bezeichnung", "Bitte den Arbeitsgang benennen.");
        Pruefe(platz is null || platz == g.Arbeitsplatz || plaetze.TryGetValue(platz, out var info) && !info.Gesperrt, "arbeitsplatz", $"Arbeitsplatz {platz} gibt es nicht, oder er ist gesperrt.");
        Pruefe(ruesten is >= 0m and <= Fertigungsregeln.ZeitMaxMin, "ruestzeitMin", "Minuten ab 0.");
        Pruefe(stueck is >= 0m and <= Fertigungsregeln.ZeitMaxMin, "stueckzeitMin", "Minuten ab 0.");
        Pruefe(je is >= 1 and <= Fertigungsregeln.MengeMax, "teileJeEinheit", "Eine ganze Zahl ab 1.");
        Pruefe(anteil is >= 0m and <= BedienanteilMax, "bedienanteil", "Zwischen 0 und 10.");
        Pruefe(e.LieferzeitAt is null or (>= 0 and <= 999), "lieferzeitAt", "Zwischen 0 und 999 Arbeitstagen.");
        Pruefe(!(e.Programm?.Length > Fertigungsregeln.ReferenzMaxLaenge), "programm", $"Höchstens {Fertigungsregeln.ReferenzMaxLaenge} Zeichen.");
        Pruefe(!(e.Werkzeugliste?.Length > Fertigungsregeln.SchluesselMaxLaenge), "werkzeugliste", $"Höchstens {Fertigungsregeln.SchluesselMaxLaenge} Zeichen.");
        Pruefe(!(e.Pruefmitteltyp?.Length > Fertigungsregeln.SchluesselMaxLaenge), "pruefmitteltyp", $"Höchstens {Fertigungsregeln.SchluesselMaxLaenge} Zeichen.");
        var begonnen = g.Status is not (Gangstatus.Offen or Gangstatus.Entfallen);
        Pruefe(!begonnen || (g.RuestzeitMin == ruesten && g.StueckzeitMin == stueck && g.TeileJeEinheit == je && g.Fremd == e.Fremd), "ruestzeitMin", "Der Arbeitsgang hat begonnen. Seine Vorgabezeiten stehen fest.");
        Pruefe(!begonnen || !e.Entfaellt, "bezeichnung", "Der Arbeitsgang hat begonnen und kann nicht mehr entfallen.");
        if (fehler.Keys.Any(k => k.StartsWith(feld, StringComparison.Ordinal)))
        {
            return;
        }
        if (g.Arbeitsplatz != platz)
        {
            (g.Arbeitsplatz, g.Gruppe) = (platz, platz is null ? null : plaetze[platz].Gruppe);
        }
        (g.Bezeichnung, g.RuestzeitMin, g.StueckzeitMin, g.TeileJeEinheit, g.Bedienanteil) = (e.Bezeichnung!.Trim(), ruesten, stueck, je, anteil);
        (g.Fremd, g.LieferzeitAt, g.Programm) = (e.Fremd, e.Fremd ? e.LieferzeitAt : null, Fertigungsregeln.Leer(e.Programm));
        (g.Werkzeugliste, g.Werkzeuglistenversion) = (Fertigungsregeln.Leer(e.Werkzeugliste), Fertigungsregeln.Leer(e.Werkzeugliste) is null ? null : e.Werkzeuglistenversion);
        (g.Pruefmitteltyp, g.PersonErfassen) = (Fertigungsregeln.Leer(e.Pruefmitteltyp), e.PersonErfassen);
        if (!begonnen)
        {
            g.Status = e.Entfaellt ? Gangstatus.Entfallen : Gangstatus.Offen;
        }
        // Ein Gerät, das den alten Stand zeigt, soll ihn nicht mehr melden.
        g.Version++;
    }

    private static void Material(FertigungsauftragEintrag a, IReadOnlyList<Materialeingabe> eingaben, Dictionary<string, string> fehler)
    {
        var genannt = eingaben.Select(m => m.Id).OfType<Guid>().ToHashSet();
        if (eingaben.Count > Fertigungsregeln.MaterialMax || genannt.Any(id => !a.Material.Exists(m => m.Id == id)))
        {
            fehler["material"] = $"Höchstens {Fertigungsregeln.MaterialMax} Zeilen.";
            return;
        }
        // Was einer Charge zugeordnet ist, gehört zur Rückverfolgung: Erst die Zuordnung zurücknehmen, dann die Zeile.
        var zugeordnet = a.Gebucht.Select(x => x.MaterialId).OfType<Guid>().ToHashSet();
        if (a.Material.Find(m => zugeordnet.Contains(m.Id) && !genannt.Contains(m.Id)) is { } weg)
        {
            fehler["material"] = $"Zu „{weg.Bezeichnung}“ ist schon Material zugeordnet. Bitte zuerst die Zuordnung zurücknehmen.";
            return;
        }
        a.Material.RemoveAll(m => !genannt.Contains(m.Id));
        var zeile = a.Material.Count == 0 ? 0 : a.Material.Max(m => m.Zeile);
        for (var i = 0; i < eingaben.Count; i++)
        {
            var e = eingaben[i];
            var feld = $"material[{i}].";
            if (Fertigungsregeln.Leer(e.Bezeichnung) is not { Length: <= Fertigungsregeln.NameMaxLaenge } bezeichnung)
            {
                fehler[feld + "bezeichnung"] = "Bitte das Material benennen.";
                continue;
            }
            if (e.TeileJeZuschnitt is < 1)
            {
                fehler[feld + "teileJeZuschnitt"] = "Teile je Zuschnitt ab 1.";
                continue;
            }
            if (e.MengeJeTeil is < 0m or > Fertigungsregeln.MengeMax || e.VerschnittProzent is < 0m or > 100m || e.KgJeZuschnitt is < 0m
                || e.Artikel?.Length > Fertigungsregeln.SchluesselMaxLaenge || e.Werkstoff?.Length > Fertigungsregeln.ReferenzMaxLaenge || e.Masse?.Length > Fertigungsregeln.ReferenzMaxLaenge || e.Einheit?.Length > 10)
            {
                fehler[feld + "mengeJeTeil"] = "Menge ab 0, Verschnitt zwischen 0 und 100 %.";
                continue;
            }
            var m = e.Id is { } id ? a.Material.Find(x => x.Id == id)! : new MaterialEintrag { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Zeile = ++zeile };
            if (e.Id is null)
            {
                a.Material.Add(m);
            }
            else if (zugeordnet.Contains(m.Id) && (m.Artikel != Fertigungsregeln.Leer(e.Artikel) || m.TeileJeZuschnitt is null != e.TeileJeZuschnitt is null || m.Einheit != (Fertigungsregeln.Leer(e.Einheit) ?? "STK")))
            {
                fehler[feld + "artikel"] = "Es ist schon Material zugeordnet. Bitte zuerst die Zuordnung zurücknehmen.";
                continue;
            }
            (m.Bezeichnung, m.Artikel, m.Werkstoff, m.Masse) = (bezeichnung, Fertigungsregeln.Leer(e.Artikel), Fertigungsregeln.Leer(e.Werkstoff), Fertigungsregeln.Leer(e.Masse));
            (m.TeileJeZuschnitt, m.KgJeZuschnitt, m.MengeJeTeil) = (e.TeileJeZuschnitt, e.KgJeZuschnitt, e.MengeJeTeil ?? 0m);
            (m.Einheit, m.VerschnittProzent, m.Beigestellt) = (Fertigungsregeln.Leer(e.Einheit) ?? "STK", e.VerschnittProzent ?? 0m, e.Beigestellt);
        }
    }
}
