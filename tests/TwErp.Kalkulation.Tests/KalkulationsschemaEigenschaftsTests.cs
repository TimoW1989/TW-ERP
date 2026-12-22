using System.Globalization;
using System.Text.Json;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Persistenz;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Eigenschaften des Schemas als Daten (Konzept Paket 2): das Standardschema aus der Datenbankform rechnet bitgleich wie
/// Regelwerk 2 aus Paket 1, zufällige gültige Schemata (Generator baut nur Rückwärtsbezüge und zählt jede Kostenart
/// genau einmal) rechnen ohne Ausnahme und deterministisch, Satz 0 ändert nichts, der Schnappschuss ist verlustfrei.
/// Die Aufträge kommen aus <see cref="RechenkernEigenschaftsTests.AuftragGen"/> (innerhalb der Wertgrenzen).
/// </summary>
public class KalkulationsschemaEigenschaftsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Text(object o) => JsonSerializer.Serialize(o, Json);

    /// <summary>Standardschema über die Tabellenform (Zeilen in die Datenbankform und zurück), wie es KS02 speichert.</summary>
    private static Kalkulationsschema UeberDatenbankform(Kalkulationsschema s)
    {
        var eintrag = new SchemaEintrag { Kennung = s.Kennung, SchemaVersion = s.Version };
        eintrag.Uebernehmen(s.Bezeichnung ?? "", s.Zeilen);
        return eintrag.ZuSchema();
    }

    /// <summary>
    /// Unabhängige Nachrechnung des Standardschemas aus den Kosten der Arbeitsgänge (Paket-1-Formeln in Zeilenreihenfolge,
    /// Summen ab 0 wie im Kern); Einmalkosten nur „umlegen“ ohne Los-Faktor, damit Zeile 50 die Summe der Beträge ist.
    /// </summary>
    private static (decimal Hk, decimal Vk) Nachrechnung(Kalkulationsauftrag a, Kalkulationsergebnis e)
    {
        var z = Standardschema.Zuschlaege(a.Saetze);
        decimal Summe(params decimal[] w) => w.Aggregate(0m, (s, x) => s + x);
        var k10 = a.MaterialeinzelkostenJeStueck * e.Mengen.Fertigungsmenge;
        var k20 = k10 * z.MaterialgemeinkostenProzent / 100m;
        var k30 = Summe(k10, k20);
        var k40 = e.Arbeitsgaenge.Aggregate(0m, (s, g) => s + g.Ruestkosten);
        var k41 = e.Arbeitsgaenge.Aggregate(0m, (s, g) => s + g.Laufkosten);
        var k42 = e.Arbeitsgaenge.Aggregate(0m, (s, g) => s + g.Verbrauchskosten);
        var k50 = a.Einmalkosten.Where(x => x.Verrechnung != Verrechnung.Separat).Aggregate(0m, (s, x) => s + x.BetragEuro);
        var k60 = e.Arbeitsgaenge.Aggregate(0m, (s, g) => s + g.Fremdkosten);
        var k70 = k60 * z.FremdleistungszuschlagProzent / 100m;
        var hk = Summe(k30, k40, k41, k42, k50, k60, k70);
        var k90 = hk * z.VerwaltungsgemeinkostenProzent / 100m;
        var k100 = hk * z.VertriebsgemeinkostenProzent / 100m;
        var sk = Summe(hk, k90, k100);
        var k120 = sk * z.GewinnProzent / 100m;
        var bar = Summe(sk, k120);
        var k130 = (bar / (1m - (z.SkontoProzent / 100m))) - bar;
        return (hk, Summe(sk, k120, k130));
    }

    /// <summary>
    /// Der Schalter „Rüsten/Laufen teilen“ (KS02) ersetzt nur die Schreibweise: Maschine + Lohn + Energie = Rüsten bzw. Laufen.
    /// Verglichen wird exakt bis auf die letzte Stelle der Division durch 60 (28 Stellen).
    /// </summary>
    [Property(MaxTest = 300)]
    public Property Ruesten_und_Laufen_geteilt_rechnen_gleich() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), a =>
        {
            var geteilt = Standardschema.Vorlage with { Zeilen = [.. Standardschema.Vorlage.Zeilen.Select(z => z with { Kostenarten = [.. z.Kostenarten.SelectMany(Kostenarten.Teile)] })] };
            var gesamt = Rechenkern.Berechne(a);
            var teile = Rechenkern.Berechne(a, geteilt);
            return Schemapruefung.Pruefe(geteilt).Count == 0
                && gesamt.Schema.Zip(teile.Schema).All(p => Math.Abs(p.First.Exakt - p.Second.Exakt) <= 1e-12m)
                && Math.Abs(gesamt.PreisJePreiseinheit - teile.PreisJePreiseinheit) <= 0.01m;
        });

    [Property(MaxTest = 300)]
    public Property Standardschema_als_Daten_rechnet_bitgleich_wie_Regelwerk_2() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), a =>
        {
            var konstante = Rechenkern.Berechne(a);
            var daten = Rechenkern.Berechne(a, UeberDatenbankform(Standardschema.Vorlage));
            var umgelegt = a with { Einmalkosten = [.. a.Einmalkosten.Select(x => x with { Verrechnung = x.Verrechnung == Verrechnung.Separat ? x.Verrechnung : Verrechnung.Umlegen, JeLos = false })] };
            var e = Rechenkern.Berechne(umgelegt, UeberDatenbankform(Standardschema.Vorlage));
            var (hk, vk) = Nachrechnung(umgelegt, e);
            return Text(konstante) == Text(daten) && e.Herstellkosten == hk && e.VerkaufspreisExakt == vk;
        });

    [Property(MaxTest = 200)]
    public Property Saetze_aus_den_Vorgaben_oder_uebersteuert_rechnen_gleich() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), a =>
        {
            // Ein Schema mit den Sätzen des Auftrags als Vorgabe rechnet wie STANDARD 1 mit diesen Sätzen als Übersteuerung.
            var mitVorgaben = Rechenkern.Berechne(a with { Saetze = [] }, Standardschema.Mit(Standardschema.Zuschlaege(a.Saetze)));
            var uebersteuert = Rechenkern.Berechne(a);
            return mitVorgaben.VerkaufspreisExakt == uebersteuert.VerkaufspreisExakt && mitVorgaben.Herstellkosten == uebersteuert.Herstellkosten;
        });

    /// <summary>
    /// Zufälliges gültiges Schema: Kostenarten zufällig gruppiert (je elementare Kostenart genau einmal), Zuschläge auf
    /// frühere Zeilen, optional Festbetrag; Summen fassen nur noch nicht summierte Zeilen zusammen, Herstellkosten und
    /// Verkaufspreis schließen alles ein – so fließt jede Zeile genau einmal in den Preis.
    /// </summary>
    internal static Gen<Kalkulationsschema> SchemaGen() =>
        from gruppen in Gen.Choose(1, Kostenarten.Elementar.Count)
        from zuordnung in Gen.Choose(0, 9).ArrayOf(Kostenarten.Elementar.Count)
        from zuschlaege in Gen.Choose(0, 3)
        from saetze in Gen.Choose(0, 10_000).ArrayOf(8)
        from basen in Gen.Choose(0, 1000).ArrayOf(8)
        from festbetrag in Gen.Choose(-1, 2)
        from imHundert in Gen.Choose(0, 4_999)
        from separat in Gen.Elements(true, false)
        from nummerSchritt in Gen.Choose(1, 3)
        select Baue(gruppen, zuordnung, zuschlaege, saetze, basen, festbetrag, imHundert, separat, nummerSchritt);

    private static Kalkulationsschema Baue(int gruppen, int[] zuordnung, int zuschlaege, int[] saetze, int[] basen, int festbetrag, int imHundert, bool separat, int schritt)
    {
        var zeilen = new List<Schemazeilenvorgabe>();
        var offen = new List<string>();
        var nr = 0;
        string Neu() => (nr += 10 * schritt).ToString(CultureInfo.InvariantCulture);
        var teile = Kostenarten.Elementar.Select((k, i) => (k, g: zuordnung[i] % gruppen)).GroupBy(x => x.g);
        foreach (var g in teile)
        {
            List<Kostenart> arten = [.. g.Select(x => x.k)];
            // Alle drei Teile von Rüsten bzw. Laufen in einer Zeile: als Gesamtkostenart schreiben (wie STANDARD).
            foreach (var gesamt in new[] { Kostenart.Ruesten, Kostenart.Laufen })
            {
                if (Kostenarten.Teile(gesamt).All(arten.Contains))
                {
                    arten = [.. arten.Except(Kostenarten.Teile(gesamt)), gesamt];
                }
            }
            var n = Neu();
            zeilen.Add(new(n, $"Kosten {n}", Zeilentyp.Kostenart, arten, []));
            offen.Add(n);
        }
        IReadOnlyList<string> Basis(int auswahl)
        {
            var alle = zeilen.Where(z => z.Typ != Zeilentyp.EinmalkostenSeparat).Select(z => z.Nummer).ToList();
            List<string> b = [.. alle.Where((_, i) => ((auswahl >> (i % 10)) & 1) == 1)];
            return b.Count == 0 ? [alle[auswahl % alle.Count]] : b;
        }
        for (var i = 0; i < zuschlaege; i++)
        {
            var n = Neu();
            zeilen.Add(new(n, $"Zuschlag {n}", Zeilentyp.ZuschlagVomHundert, [], Basis(basen[i]), saetze[i] / 100m, Uebersteuerbar: true));
            offen.Add(n);
        }
        if (festbetrag >= 0)
        {
            var n = Neu();
            zeilen.Add(new(n, "Fest", Zeilentyp.Festbetrag, [], [], BetragEuro: saetze[7] / 100m, Bezug: (Festbetragsbezug)festbetrag, Uebersteuerbar: true));
            offen.Add(n);
        }
        var hk = Neu();
        zeilen.Add(new(hk, "Herstellkosten", Zeilentyp.Summe, [], [.. offen], Rolle: Schemarolle.Herstellkosten, Zwischensumme: true));
        offen = [hk];
        var g1 = Neu();
        zeilen.Add(new(g1, "Gewinn", Zeilentyp.ZuschlagVomHundert, [], Basis(basen[5]), saetze[5] / 100m));
        offen.Add(g1);
        var ih = Neu();
        zeilen.Add(new(ih, "Im Hundert", Zeilentyp.ZuschlagImHundert, [], [.. offen], imHundert / 100m, Uebersteuerbar: true));
        offen.Add(ih);
        zeilen.Add(new(Neu(), "Verkaufspreis", Zeilentyp.Summe, [], [.. offen], Rolle: Schemarolle.Verkaufspreis, Zwischensumme: true));
        if (separat)
        {
            zeilen.Add(new(Neu(), "Einmalkosten separat", Zeilentyp.EinmalkostenSeparat, [], [], saetze[6] / 100m));
        }
        return new("ZUFALL", 1, zeilen, "Zufallsschema");
    }

    [Property(MaxTest = 300)]
    public Property Zufaellige_gueltige_Schemata_rechnen_ohne_Ausnahme_und_deterministisch() =>
        Prop.ForAll(SchemaGen().ToArbitrary(), RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), (s, a) =>
        {
            var auftrag = a with { Saetze = [] };
            var fehler = Schemapruefung.Pruefe(s);
            var e1 = Rechenkern.Berechne(auftrag, s);
            var e2 = Rechenkern.Berechne(auftrag, UeberDatenbankform(s));
            return (fehler.Count == 0).Label(string.Join(" | ", fehler.Select(f => f.Meldung)))
                .And((Text(e1) == Text(e2)).Label("deterministisch, auch über die Datenbankform"))
                .And((e1.PreisJePreiseinheit >= 0m).Label("Preis nicht negativ"));
        });

    [Property(MaxTest = 300)]
    public Property Kostenart_Zeilen_ergeben_die_Summe_des_Mengengeruests() =>
        Prop.ForAll(SchemaGen().ToArbitrary(), RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), (s, a) =>
        {
            var auftrag = a with { Saetze = [] };
            var e = Rechenkern.Berechne(auftrag, s);
            var standard = Rechenkern.Berechne(auftrag);
            var kostenzeilen = s.Zeilen.Where(z => z.Typ == Zeilentyp.Kostenart).Sum(z => e.Schema.Single(x => x.Zeile == z.Nummer).Exakt);
            var mengengeruest = standard.Schema.Where(z => z.Zeile is "10" or "40" or "41" or "42" or "50" or "60").Sum(z => z.Exakt);
            // Getrennte Teile (Maschine, Lohn, Energie) addieren sich bis auf die 28. Stelle zur Gesamtkostenart.
            return Math.Abs(kostenzeilen - mengengeruest) <= 0.000_000_01m;
        });

    [Property(MaxTest = 200)]
    public Property Alle_Saetze_null_heisst_Preis_gleich_Kosten_und_Festbetrag() =>
        Prop.ForAll(SchemaGen().ToArbitrary(), RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), (s, a) =>
        {
            var null0 = s with { Zeilen = [.. s.Zeilen.Select(z => z.Typ is Zeilentyp.ZuschlagVomHundert or Zeilentyp.ZuschlagImHundert ? z with { SatzProzent = 0m } : z)] };
            var e = Rechenkern.Berechne(a with { Saetze = [] }, null0);
            var fest = s.Zeilen.Where(z => z.Typ == Zeilentyp.Festbetrag).Sum(z => e.Schema.Single(x => x.Zeile == z.Nummer).Exakt);
            var kosten = s.Zeilen.Where(z => z.Typ == Zeilentyp.Kostenart).Sum(z => e.Schema.Single(x => x.Zeile == z.Nummer).Exakt);
            return e.VerkaufspreisExakt == e.Herstellkosten && Math.Abs(e.Herstellkosten - kosten - fest) <= 0.000_000_01m;
        });

    [Property(MaxTest = 200)]
    public Property Schnappschuss_ist_verlustfrei_und_gleich_der_Neuberechnung() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), a =>
        {
            var schema = Demo.Beispielkalkulation.FgkProvision();
            var auftrag = a with { Saetze = [] };
            var zeit = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
            var schnappschuss = Schnappschuss.Aus(Rechenkern.Berechne(auftrag, schema), schema.Bezug, zeit, "demo.kalkulator");
            var gespeichert = JsonSerializer.Serialize(schnappschuss, DetailJson.Optionen);
            var gelesen = JsonSerializer.Deserialize<Schnappschuss>(gespeichert, DetailJson.Optionen)!;
            var neu = Schnappschuss.Aus(Rechenkern.Berechne(auftrag, schema), schema.Bezug, zeit, "demo.kalkulator");
            return JsonSerializer.Serialize(gelesen, DetailJson.Optionen) == gespeichert
                && JsonSerializer.Serialize(neu, DetailJson.Optionen) == gespeichert
                && gelesen.Ergebnis!.VerkaufspreisExakt == schnappschuss.Ergebnis!.VerkaufspreisExakt;
        });

    [Property(MaxTest = 100)]
    public Property Spaetere_Schemaaenderung_aendert_den_Schnappschuss_nicht() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), Gen.Choose(1, 5_000).ToArbitrary(), (a, satz) =>
        {
            var auftrag = a with { Saetze = [] };
            var schema = Standardschema.Vorlage;
            var gespeichert = JsonSerializer.Serialize(Schnappschuss.Aus(Rechenkern.Berechne(auftrag, schema), schema.Bezug, DateTimeOffset.UnixEpoch, null), DetailJson.Optionen);
            // Neue Schemaversion mit anderem Gewinnsatz: rechnet anders, der gespeicherte Stand bleibt.
            var v2 = schema with { Version = 2, Zeilen = [.. schema.Zeilen.Select(z => z.Nummer == "120" ? z with { SatzProzent = z.SatzProzent + (satz / 100m) } : z)] };
            var neu = Rechenkern.Berechne(auftrag, v2);
            var alt = JsonSerializer.Deserialize<Schnappschuss>(gespeichert, DetailJson.Optionen)!;
            return alt.SchemaBezug == new Schemabezug("STANDARD", 1) && neu.SchemaKennung == "STANDARD 2"
                && (neu.Herstellkosten == 0m || neu.VerkaufspreisExakt > alt.Ergebnis!.VerkaufspreisExakt)
                && JsonSerializer.Serialize(alt, DetailJson.Optionen) == gespeichert;
        });
}
