using System.Globalization;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Gemeinsame Schnittstelle aller Elementtypen (Plug-ins). Ein Typ beschreibt seine Eingaben
/// (<see cref="Parameter"/>) und rechnet daraus Hauptzeit, Schnitte und Rüstanteil; den Rechenweg
/// und Meldungen schreibt er in die <see cref="Elementrechnung"/>. Welche Elemente eine
/// Technologie anbietet, legt ihr Baustein fest (<see cref="IDetailtechnologie.Elemente"/>).
/// </summary>
public interface IBearbeitungselement
{
    /// <summary>Eindeutiger Schlüssel, z. B. "laengsdrehen"; wird gespeichert.</summary>
    string Typ { get; }

    /// <summary>Kürzel für die Schnellsuche, z. B. "LD".</summary>
    string Kuerzel { get; }

    string Bezeichnung { get; }

    /// <summary>Überschrift in der Elementauswahl, z. B. "Drehen", "Bohren/Gewinde", "Planzeit".</summary>
    string Gruppe { get; }

    IReadOnlyList<Parameterdefinition> Parameter { get; }

    /// <summary>Werkzeug, wenn der Kalkulator keins einträgt; null = ohne Werkzeug (z. B. Handarbeit).</summary>
    string? Werkzeugvorschlag(Elementrechnung r);

    Elementzeiten Berechne(Elementrechnung r);

    /// <summary>Maße gegen das Rohteil im Kopf prüfen; läuft nach einer fehlerfreien Rechnung und ändert sie nicht.</summary>
    void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
    }
}

/// <summary>Schnittwerte, wie ein Element sie verwendet, mit Herkunft je Wert.</summary>
public sealed record Schnittdaten(decimal Vc, decimal? F, decimal? Ap, string Herkunft);

/// <summary>
/// Arbeitskontext eines Elements: Eingaben lesen, Schnittwerte holen, Drehzahl begrenzen,
/// Rechenweg und Meldungen sammeln. Alle Zahlen im Rechenweg deutsch formatiert.
/// </summary>
public sealed partial class Elementrechnung
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private readonly List<string> _rechenweg = [];
    private readonly List<Meldung> _meldungen = [];
    private readonly Dictionary<string, Parameterdefinition> _parameter;

    internal Elementrechnung(int position, IBearbeitungselement typ, IReadOnlyList<Parameterdefinition> parameter, Elementeingabe eingabe, Detailkopf kopf, Maschinendaten maschine, IRichtwertquelle werte, string technologie = "")
    {
        Position = position;
        Typ = typ;
        Parameter = parameter;
        Eingabe = eingabe;
        Kopf = kopf;
        Maschine = maschine;
        Quelle = werte;
        Technologie = technologie;
        _parameter = parameter.ToDictionary(p => p.Name, StringComparer.Ordinal);
    }

    public int Position { get; }

    /// <summary>Eingabefelder des Typs einschließlich der allgemeinen Anzahl (<see cref="Elementkatalog.ParameterVon"/>).</summary>
    public IReadOnlyList<Parameterdefinition> Parameter { get; }

    public IBearbeitungselement Typ { get; }

    public Elementeingabe Eingabe { get; }

    public Detailkopf Kopf { get; }

    public Maschinendaten Maschine { get; }

    private IRichtwertquelle Quelle { get; }

    /// <summary>Kennung der Technologie, für die gerechnet wird (Schlüssel ihrer Richtwerttabellen).</summary>
    private string Technologie { get; }

    /// <summary>Ausgangs-Ø aus dem Kopf (Zerspanung) oder null.</summary>
    public decimal? AusgangsdurchmesserMm => Kopf.Wert(Zerspanungskopf.Ausgangsdurchmesser);

    private string Werkstoffgruppe => Kopf.Gewaehlt(Zerspanungskopf.Werkstoffgruppe);

    private string Schneidstoff => Kopf.Gewaehlt(Zerspanungskopf.Schneidstoff);

    public IReadOnlyList<string> Rechenweg => _rechenweg;

    public IReadOnlyList<Meldung> Meldungen => _meldungen;

    public bool HatFehler => _meldungen.Any(m => m.Schwere == Schwere.Fehler);

    /// <summary>Eingegebener Wert oder null (leer).</summary>
    public decimal? Optional(string name) => Eingabe.Werte?.TryGetValue(name, out var w) == true ? w : null;

    /// <summary>Eingabe, sonst Standard; fehlt beides, meldet es einen Fehler und liefert 0.</summary>
    public decimal Wert(string name)
    {
        if (Optional(name) is { } w)
        {
            return w;
        }
        if (_parameter.TryGetValue(name, out var p) && p.Standard is { } s)
        {
            return s;
        }
        Fehler($"{(_parameter.TryGetValue(name, out var d) ? d.Bezeichnung : name)} fehlt.", name);
        return 0m;
    }

    /// <summary>Durchmesser aus der Eingabe, sonst Ausgangs-Ø aus dem Kopf; fehlt beides, Fehler.</summary>
    public decimal DurchmesserOderRohteil(string name)
    {
        if (Optional(name) is { } d)
        {
            return d;
        }
        if (AusgangsdurchmesserMm is { } roh)
        {
            Schritt($"{Bez(name)} = Ausgangs-Ø {Z(roh)} mm");
            return roh;
        }
        Fehler($"{Bez(name)} fehlt (oder Ausgangs-Ø im Kopf eintragen).", name);
        return 0m;
    }

    public void Schritt(string text) => _rechenweg.Add(text);

    public void Warnung(string text, string? parameter = null) => _meldungen.Add(new Meldung(Schwere.Warnung, text, Position, parameter));

    /// <summary>Fehler am Feld; derselbe Fehler steht nur einmal da, auch wenn Rechnung und Werkzeugvorschlag das Feld lesen.</summary>
    public void Fehler(string text, string? parameter = null)
    {
        var meldung = new Meldung(Schwere.Fehler, text, Position, parameter);
        if (!_meldungen.Contains(meldung))
        {
            _meldungen.Add(meldung);
        }
    }

    /// <summary>
    /// Schnittwerte aus der Tabelle (Werkstoffgruppe und Schneidstoff aus dem Kopf); mit
    /// <paramref name="eingabeVorrang"/> überschreiben die Felder „vc“, „f“, „ap“ des Elements die Tabelle.
    /// </summary>
    public Schnittdaten Schnittwerte(string bearbeitung, bool eingabeVorrang = true)
    {
        var tab = Quelle.Finde(Werkstoffgruppe, bearbeitung, Schneidstoff);
        var vcEin = eingabeVorrang ? Optional("vc") : null;
        var fEin = eingabeVorrang ? Optional("f") : null;
        var apEin = eingabeVorrang ? Optional("ap") : null;
        var name = Detail.Schnittwerte.FindeBearbeitung(bearbeitung)?.Bezeichnung ?? bearbeitung;
        if (vcEin is null && (Werkstoffgruppe.Length == 0 || Schneidstoff.Length == 0))
        {
            Fehler($"{name}: erst Werkstoffgruppe und Schneidstoff im Kopf wählen.", KopfFehlt);
            return new Schnittdaten(1m, fEin ?? 0.1m, apEin ?? 1m, "fehlt");
        }
        if (tab is null && vcEin is null)
        {
            Fehler($"Keine Schnittwerte für {Werkstoffgruppe}/{Schneidstoff} {name}: Tabelle pflegen oder vc eingeben.");
            return new Schnittdaten(1m, fEin ?? 0.1m, apEin ?? 1m, "fehlt");
        }
        var herkunft = tab is null
            ? "Eingabe"
            : $"Tabelle {Werkstoffgruppe}/{Schneidstoff} {name} ({tab.Herkunft})";
        if (vcEin is not null || fEin is not null || apEin is not null)
        {
            herkunft = tab is null ? "Eingabe" : $"{herkunft}, Eingabe: {string.Join(", ", new[] { vcEin is null ? null : "vc", fEin is null ? null : "f", apEin is null ? null : "ap" }.Where(x => x is not null))}";
        }
        var daten = new Schnittdaten(vcEin ?? tab!.VcMMin, fEin ?? tab?.FMmU, apEin ?? tab?.ApMm, herkunft);
        Schritt($"{name}: vc = {Z(daten.Vc)} m/min{(daten.F is { } f ? $", f = {Z(f)} mm" : "")}{(daten.Ap is { } ap ? $", ap = {Z(ap)} mm" : "")} ({herkunft})");
        return daten;
    }

    /// <summary>
    /// Wert aus einer Richtwerttabelle der Technologie, mit Herkunft im Rechenweg; fehlt die Zeile oder der Wert, Fehler und 0.
    /// </summary>
    public decimal Richtwert(Richtwerttabelle tabelle, string spalte, params string[] schluessel)
    {
        ArgumentNullException.ThrowIfNull(tabelle);
        var s = tabelle.Spalten.First(x => x.Name == spalte);
        if (Quelle.Finde(Technologie, tabelle.Kennung, schluessel) is { } zeile && zeile.Werte.TryGetValue(spalte, out var wert))
        {
            Schritt($"{s.Bezeichnung} = {Z(wert, s.Stellen)}{(s.Einheit is null ? "" : " " + s.Einheit)} ({tabelle.Bezeichnung} {string.Join(" / ", schluessel)}, {zeile.Herkunft})");
            return wert;
        }
        Fehler($"Kein Richtwert „{s.Bezeichnung}“ für {string.Join(" / ", schluessel)} in „{tabelle.Bezeichnung}“: Tabelle pflegen (KA11).");
        return 0m;
    }

    /// <summary>n = vc · 1000 / (π · d), begrenzt auf n max der Maschine (Warnung, vc sinkt).</summary>
    public decimal Drehzahl(decimal vc, decimal d)
    {
        if (d <= 0m || vc <= 0m)
        {
            Fehler("Drehzahl nicht rechenbar: Ø und vc müssen größer 0 sein.");
            return 1m;
        }
        var n = vc * 1000m / (Detailrechner.Pi * d);
        Schritt($"n = vc · 1000 / (π · d) = {Z(vc)} · 1000 / (π · {Z(d)}) = {N(n)} 1/min");
        if (Maschine.DrehzahlMax is { } max && n > max)
        {
            var vcEff = max * Detailrechner.Pi * d / 1000m;
            Schritt($"n begrenzt auf n max = {N(max)} 1/min ({Maschine.Herkunft}), wirksames vc = {Z(vcEff, 0)} m/min");
            Warnung($"Drehzahl {N(n)} 1/min über n max {N(max)} 1/min: gerechnet mit n max (vc {Z(vcEff, 0)} statt {Z(vc, 0)} m/min).", NMax);
            return max;
        }
        return n;
    }

    /// <summary>
    /// Schnittleistung Pc = vc · f · ap · kc / 60 000 in kW; Warnung über der Antriebsleistung. <paramref name="stattVorschub"/>: Die
    /// Eingriffsbreite liegt durch das Werkzeug fest (Bohrer, Stechmeißel), dann hilft nur weniger Vorschub, weniger vc oder dieser Rat.
    /// </summary>
    public void Leistung(decimal vc, decimal f, decimal ap, string formel = "vc · f · ap · kc / 60 000", decimal teiler = 60_000m, string? stattVorschub = null)
    {
        if (Detail.Schnittwerte.Gruppe(Werkstoffgruppe) is not { } g)
        {
            return;
        }
        var pc = vc * f * ap * g.KcNmm2 / teiler;
        Schritt($"Pc = {formel} = {Z(vc)} · {Z(f)} · {Z(ap)} · {N(g.KcNmm2)} / {N(teiler)} = {Z(pc, 1)} kW");
        if (Maschine.LeistungKw is { } p && pc > p)
        {
            if (stattVorschub is not null)
            {
                Warnung($"Schnittleistung {Z(pc, 1)} kW über der Antriebsleistung {Z(p, 1)} kW: kleineren Vorschub f wählen (etwa {Z(Math.Floor(f * p / pc * 1000m) / 1000m)} mm), vc senken oder {stattVorschub}.", "f");
                return;
            }
            var apMax = ap * p / pc;
            Warnung($"Schnittleistung {Z(pc, 1)} kW über der Antriebsleistung {Z(p, 1)} kW: kleineres ap wählen (etwa {Z(apMax, 1)} mm) oder vc senken.", "ap");
        }
    }

    /// <summary>Anzahl Schnitte ⌈Aufmaß / ap⌉, mindestens 1.</summary>
    public int Schnittzahl(decimal aufmass, decimal ap, string wofuer)
    {
        if (ap <= 0m)
        {
            Fehler("ap muss größer 0 sein.", "ap");
            return 1;
        }
        var i = (int)Math.Max(1m, Math.Ceiling(aufmass / ap));
        Schritt($"i ({wofuer}) = ⌈{Z(aufmass)} / {Z(ap)}⌉ = {i}");
        return i;
    }

    /// <summary>Kennung der Drehzahlwarnungen; der Rechner fasst sie für die Summe zu einer Meldung zusammen.</summary>
    public const string NMax = "nmax";

    /// <summary>Kennung für „Kopfangabe fehlt“ am Element; in der Summe steht dafür nur die Meldung am Kopffeld.</summary>
    public const string KopfFehlt = "kopf";

    /// <summary>
    /// Hauptzeit quer zur Achse (Plandrehen, Abstechen) bei konstanter Schnittgeschwindigkeit: Die Drehzahl steigt nach innen.
    /// Ohne Begrenzung ist th = (Ø außen − Ø innen) / 2 / (n(dm) · f) exakt (Integral über den Radius).
    /// Mit n max läuft die Spindel unterhalb des Grenz-Ø dg = vc · 1000 / (π · n max) an n max: abschnittsweise rechnen.
    /// Der Anlauf lz liegt am Ø außen. Ergebnis je Schnitt mal <paramref name="i"/>.
    /// </summary>
    public decimal PlanHauptzeit(decimal vc, decimal f, int i, decimal da, decimal di, decimal lz)
    {
        if (f <= 0m)
        {
            Fehler("f muss größer 0 sein.", "f");
            return 0m;
        }
        if (vc <= 0m || da <= 0m || di < 0m || di >= da)
        {
            Fehler("Drehzahl nicht rechenbar: Ø und vc müssen größer 0 sein.");
            return 0m;
        }
        decimal NBei(decimal d) => vc * 1000m / (Detailrechner.Pi * d);
        var max = Maschine.DrehzahlMax;
        var dg = max is { } m ? vc * 1000m / (Detailrechner.Pi * m) : 0m;
        decimal plan;
        if (max is null || dg <= di)
        {
            var dm = (da + di) / 2m;
            var n = NBei(dm);
            plan = (da - di) / 2m / (n * f);
            Schritt($"n(dm) = vc · 1000 / (π · dm) = {Z(vc)} · 1000 / (π · {Z(dm)}) = {N(n)} 1/min (konstantes vc, mittlerer Ø exakt)");
            Schritt($"t Plan = (Ø außen − Ø innen) / 2 / (n · f) = {Z((da - di) / 2m)} / ({N(n)} · {Z(f)}) = {Z(plan, 4)} min");
        }
        else if (dg >= da)
        {
            plan = (da - di) / 2m / (max.Value * f);
            Schritt($"Grenz-Ø dg = vc · 1000 / (π · n max) = {Z(dg, 1)} mm ≥ Ø außen: ganzer Weg mit n max = {N(max.Value)} 1/min ({Maschine.Herkunft})");
            Schritt($"t Plan = {Z((da - di) / 2m)} / ({N(max.Value)} · {Z(f)}) = {Z(plan, 4)} min");
            Warnung($"Drehzahl über n max {N(max.Value)} 1/min auf dem ganzen Planweg: gerechnet mit n max (vc außen {Z(max.Value * Detailrechner.Pi * da / 1000m, 0)} statt {Z(vc, 0)} m/min).", NMax);
        }
        else
        {
            var dm1 = (da + dg) / 2m;
            var n1 = NBei(dm1);
            var t1 = (da - dg) / 2m / (n1 * f);
            var t2 = (dg - di) / 2m / (max.Value * f);
            plan = t1 + t2;
            Schritt($"Grenz-Ø dg = vc · 1000 / (π · n max) = {Z(vc)} · 1000 / (π · {N(max.Value)}) = {Z(dg, 2)} mm ({Maschine.Herkunft})");
            Schritt($"außen Ø {Z(da)} → {Z(dg, 2)} mit konstantem vc: {Z((da - dg) / 2m, 3)} / ({N(n1)} · {Z(f)}) = {Z(t1, 4)} min");
            Schritt($"innen Ø {Z(dg, 2)} → {Z(di)} mit n max: {Z((dg - di) / 2m, 3)} / ({N(max.Value)} · {Z(f)}) = {Z(t2, 4)} min");
            Warnung($"Ab Ø {Z(dg, 1)} mm läuft die Spindel an n max {N(max.Value)} 1/min: innerer Teil mit n max gerechnet.", NMax);
        }
        var na = max is { } mx ? Math.Min(NBei(da), mx) : NBei(da);
        var anlauf = lz / (na * f);
        var th = (plan + anlauf) * i;
        Schritt($"th = (t Plan + lz / (n außen · f)) · i = ({Z(plan, 4)} + {Z(lz)} / ({N(na)} · {Z(f)})) · {i} = {Z(th, 4)} min");
        return th;
    }

    /// <summary>th = Weg · i / (n · f) mit Rechenweg.</summary>
    public decimal Hauptzeit(decimal weg, int i, decimal n, decimal f, string wegtext)
    {
        if (f <= 0m)
        {
            Fehler("f muss größer 0 sein.", "f");
            return 0m;
        }
        if (Maschine.VorschubMaxMmMin is { } vfMax && n * f > vfMax)
        {
            Warnung($"Vorschub {N(n * f)} mm/min über dem größten Vorschub {N(vfMax)} mm/min: gerechnet mit {N(vfMax)} mm/min.", "f");
            Schritt($"vf = n · f = {N(n)} · {Z(f)} = {N(n * f)} mm/min, begrenzt auf {N(vfMax)} mm/min ({Maschine.Herkunft})");
            var begrenzt = weg * i / vfMax;
            Schritt($"th = {wegtext} · i / vf = {Z(weg)} · {i} / {N(vfMax)} = {Z(begrenzt, 3)} min");
            return begrenzt;
        }
        var th = weg * i / (n * f);
        Schritt($"th = {wegtext} · i / (n · f) = {Z(weg)} · {i} / ({N(n)} · {Z(f)}) = {Z(th, 3)} min");
        return th;
    }

    /// <summary>Bezeichnung eines Eingabefelds.</summary>
    public string Bez(string name) => _parameter.TryGetValue(name, out var p) ? p.Bezeichnung : name;

    /// <summary>Zahl deutsch, höchstens <paramref name="stellen"/> Nachkommastellen ohne Nullen am Ende.</summary>
    public static string Z(decimal wert, int stellen = 3) =>
        Math.Round(wert, stellen, MidpointRounding.AwayFromZero).ToString(stellen > 0 ? "#,##0." + new string('#', stellen) : "#,##0", De);

    /// <summary>Ganze Zahl mit Tausenderpunkt (Drehzahlen).</summary>
    public static string N(decimal wert) => Math.Round(wert, 0, MidpointRounding.AwayFromZero).ToString("N0", De);
}
