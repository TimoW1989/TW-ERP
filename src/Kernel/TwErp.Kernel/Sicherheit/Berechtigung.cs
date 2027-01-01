using System.Text.RegularExpressions;
using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Sicherheit;

/// <summary>
/// Eine Berechtigung, die ein Modul im Manifest anmeldet. Schlüssel <c>&lt;modul&gt;.&lt;objekt&gt;.&lt;aktion&gt;</c>
/// (klein, ASCII). Nur Erlaubnisse, keine Verbote; wirksam ist die Summe über alle Rollen.
/// </summary>
/// <param name="Schluessel">z. B. <c>kalkulation.kalkulation.sehen</c>.</param>
/// <param name="Bezeichnung">Klartext für Oberfläche und 403-Meldung.</param>
/// <param name="Gruppe">Gruppe im Berechtigungsbaum (PFCG), z. B. „Kalkulationen“.</param>
/// <param name="IstFeld">Feldberechtigung: schaltet sensible Felder frei (Aktion <c>sehen</c> auf einem Feldbündel).</param>
/// <param name="AmTerminal">Wirkt auch in der Werker-Sitzung am Terminal (Paket B).</param>
/// <param name="Voraussetzt">Schlüssel, die mit dieser Berechtigung immer zusammen vergeben werden müssen.</param>
/// <param name="Felder">JSON-Feldnamen, die nur mit dieser Feldberechtigung ausgegeben werden (Paket B).</param>
/// <param name="NurGezielt">In keiner mitgelieferten Rolle, auch nicht beim Administrator: nur über eine eigene Rolle zuweisbar (PFCG).</param>
public sealed record Berechtigung(
    string Schluessel,
    string Bezeichnung,
    string Gruppe,
    bool IstFeld = false,
    bool AmTerminal = false,
    IReadOnlyList<string>? Voraussetzt = null,
    IReadOnlyList<string>? Felder = null,
    bool NurGezielt = false)
{
    /// <summary>Modulkennung (erster Teil des Schlüssels), beim Kern <c>system</c>.</summary>
    public string Modul => Schluessel.Split('.')[0];
}

/// <summary>Namen der mitgelieferten Rollen.</summary>
public static class Systemrollen
{
    public const string Administrator = "Administrator";
    public const string Kalkulator = "Kalkulator";
    public const string Arbeitsvorbereitung = "Arbeitsvorbereitung";
    public const string Vertrieb = "Vertrieb";
    public const string Vertriebsleitung = "Vertriebsleitung";
    public const string Meister = "Meister";
    public const string Werker = "Werker";
    public const string Pruefmittelbeauftragter = "Prüfmittelbeauftragter";
    public const string Werkzeugverwalter = "Werkzeugverwalter";
    public const string Qualitaet = "Qualität";
    public const string NurLesen = "Nur lesen";

    /// <summary>Alle mitgelieferten Rollen in Anzeigereihenfolge.</summary>
    public static IReadOnlyList<string> Alle { get; } = [Administrator, Kalkulator, Arbeitsvorbereitung, Vertrieb, Vertriebsleitung, Meister, Werker, NurLesen, Pruefmittelbeauftragter, Werkzeugverwalter, Qualitaet];

    public static string Beschreibung(string rolle) => rolle switch
    {
        Administrator => "Alle Berechtigungen im Mandanten, auch künftiger Module (ohne gezielt zu vergebende wie den Nummernimport)",
        Kalkulator => "Kalkulationen anlegen und ändern, Material und Einheiten pflegen, Vorartikel anlegen, Arbeitsplätze und Sätze lesen",
        Arbeitsvorbereitung => "Termine zusagen, Fertigungsaufträge planen und freigeben; Arbeitsplätze, Kalender und Material pflegen, Vorartikel freigeben; Kalkulationen anlegen und ändern ohne Zuschläge und Gewinn",
        Vertrieb => "Anfragen, Angebote, Aufträge, Rahmen und Partner bearbeiten; Vorartikel aus Anfragen anlegen; Kalkulationen lesen ohne Sätze, Zuschläge und Gewinn",
        Vertriebsleitung => "Alles, was der Vertrieb darf, dazu Angebote, Aufträge und vereinbarte Preise anderer freigeben; keine Sätze, Zuschläge und Gewinn",
        Meister => "Fertigungsaufträge freigeben und anhalten, Rückmeldungen korrigieren, Arbeitsplätze, Material und Zeichnungen sehen; keine Sätze und Preise",
        Werker => "Fertigungsaufträge rückmelden; Arbeitsplätze, Kalender und Material am Terminal sehen",
        Pruefmittelbeauftragter => "Prüfmittel pflegen, Kalibrierungen bewerten, Gesperrtes freigeben; wird meist zusätzlich zu einer anderen Rolle vergeben",
        Werkzeugverwalter => "Werkzeuge, Werkzeuglisten und Bestand pflegen, zählen, Bestellvorschläge bearbeiten; wird meist zusätzlich zu einer anderen Rolle vergeben",
        Qualitaet => "Befunde entscheiden, Sonderfreigaben erteilen, Reklamationen und Maßnahmen führen, Fehlerkatalog pflegen; wird meist zusätzlich zu einer anderen Rolle vergeben",
        NurLesen => "Alles lesen außer sensiblen Feldern und Systemverwaltung",
        _ => "",
    };
}

/// <summary>Berechtigungen des Kerns (Präfix <c>system</c>). Terminal kommt mit dem Modul Werker-Terminal.</summary>
public static class Kernberechtigungen
{
    public const string Kennung = "system";

    public const string BenutzerSehen = "system.benutzer.sehen";
    public const string BenutzerAnlegen = "system.benutzer.anlegen";
    public const string BenutzerAendern = "system.benutzer.aendern";
    public const string BenutzerLoeschen = "system.benutzer.loeschen";
    public const string RollenSehen = "system.rollen.sehen";
    public const string RollenAendern = "system.rollen.aendern";
    public const string DemoZuruecksetzen = "system.demo.zuruecksetzen";
    public const string ProtokollSehen = "system.protokoll.sehen";
    public const string MengeneinheitSehen = "system.mengeneinheit.sehen";
    public const string MengeneinheitAendern = "system.mengeneinheit.aendern";
    public const string NummernkreisSehen = "system.nummernkreis.sehen";
    public const string NummernkreisAendern = "system.nummernkreis.aendern";

    public const string AutomatikSehen = "system.automatik.sehen";
    public const string AutomatikAendern = "system.automatik.aendern";

    /// <summary>Wirkt nur zusammen mit dem Kennzeichen Systemverwalter, weil ein Update alle Mandanten betrifft.</summary>
    public const string UpdateAusfuehren = "system.update.ausfuehren";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(BenutzerSehen, "Benutzer anzeigen", "Benutzer"),
        new(BenutzerAnlegen, "Benutzer anlegen", "Benutzer", Voraussetzt: [BenutzerSehen]),
        new(BenutzerAendern, "Benutzer ändern, Passwort setzen, entsperren", "Benutzer", Voraussetzt: [BenutzerSehen]),
        new(BenutzerLoeschen, "Benutzer löschen", "Benutzer", Voraussetzt: [BenutzerSehen]),
        new(RollenSehen, "Rollen anzeigen", "Rollen"),
        new(RollenAendern, "Rollen anlegen, ändern und löschen", "Rollen", Voraussetzt: [RollenSehen]),
        new(DemoZuruecksetzen, "Demomandant zurücksetzen", "Demo"),
        new(ProtokollSehen, "Änderungs- und Anmeldeprotokoll anzeigen", "Protokoll"),
        new(MengeneinheitSehen, "Mengeneinheiten anzeigen (CUNI)", "Mengeneinheiten"),
        new(MengeneinheitAendern, "Eigene Zähleinheiten pflegen", "Mengeneinheiten", Voraussetzt: [MengeneinheitSehen]),
        new(NummernkreisSehen, "Nummernkreise anzeigen (SNRO)", "Nummernkreise"),
        new(NummernkreisAendern, "Bereich und Warnschwelle der Nummernkreise pflegen", "Nummernkreise", Voraussetzt: [NummernkreisSehen]),
        new(AutomatikSehen, "Automatiken und ihre Vorschläge anzeigen (SM36)", "Automatiken"),
        new(AutomatikAendern, "Automatiken ein- und ausschalten", "Automatiken", Voraussetzt: [AutomatikSehen]),
        new(UpdateAusfuehren, "Updates einspielen (SPAM, nur als Systemverwalter wirksam)", "Update"),
    ];

    /// <summary>Transaktionscodes der Kernseiten (SCC4 nur für Systemverwalter, ohne Schlüssel).</summary>
    public static IReadOnlyList<Transaktionscode> Transaktionscodes { get; } =
    [
        new("SU01", "Benutzer", BenutzerSehen),
        new("SU3", "Eigenes Profil", null),
        new("PFCG", "Rollen", RollenSehen),
        new("SCC4", "Mandanten", null),
        new("SM01", "Module", null),
        new("CUNI", "Mengeneinheiten", MengeneinheitSehen),
        new("SNRO", "Nummernkreise", NummernkreisSehen),
        new("SM36", "Automatiken", AutomatikSehen),
        new("SPAM", "Update", UpdateAusfuehren),
        new("EX", "Abmelden", null),
    ];

    /// <summary>Nur der Administrator hat Kernberechtigungen; er bekommt ohnehin alle Schlüssel.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [MengeneinheitSehen, MengeneinheitAendern],
        [Systemrollen.Arbeitsvorbereitung] = [MengeneinheitSehen, MengeneinheitAendern],
        [Systemrollen.Vertrieb] = [MengeneinheitSehen],
        [Systemrollen.Vertriebsleitung] = [MengeneinheitSehen],
        [Systemrollen.NurLesen] = [MengeneinheitSehen],
    };
}

/// <summary>
/// Alle Berechtigungen der Installation: Kern und alle Module. Lebt nur im Code (Singleton), nicht in der Datenbank.
/// Prüft beim Start Schreibweise, Präfix, Eindeutigkeit, Voraussetzungen und die mitgelieferten Rollen.
/// </summary>
public sealed partial class Berechtigungskatalog
{
    private readonly Dictionary<string, Berechtigung> _nachSchluessel;
    private readonly Dictionary<string, HashSet<string>> _rollen;

    public Berechtigungskatalog(IEnumerable<ModuleManifest> manifeste)
    {
        ArgumentNullException.ThrowIfNull(manifeste);
        var quellen = new List<(string Kennung, IReadOnlyList<Berechtigung> Berechtigungen, IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen)>
        {
            (Kernberechtigungen.Kennung, Kernberechtigungen.Alle, Kernberechtigungen.Rollen),
        };
        quellen.AddRange(manifeste.Select(m => (m.Id, m.Berechtigungen ?? [], m.Rollen ?? new Dictionary<string, IReadOnlyList<string>>())));

        _nachSchluessel = new Dictionary<string, Berechtigung>(StringComparer.Ordinal);
        foreach (var (kennung, berechtigungen, _) in quellen)
        {
            foreach (var b in berechtigungen)
            {
                if (!Schreibweise().IsMatch(b.Schluessel))
                {
                    throw new InvalidOperationException($"Berechtigung '{b.Schluessel}' ({kennung}): Schreibweise <modul>.<objekt>.<aktion>, klein, a-z.");
                }
                if (b.Modul != kennung)
                {
                    throw new InvalidOperationException($"Berechtigung '{b.Schluessel}' gehört nicht zum Modul '{kennung}' (Präfix muss die Modulkennung sein).");
                }
                if (b.IstFeld && !b.Schluessel.EndsWith(".sehen", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Feldberechtigung '{b.Schluessel}' muss die Aktion 'sehen' haben.");
                }
                if (!_nachSchluessel.TryAdd(b.Schluessel, b))
                {
                    throw new InvalidOperationException($"Berechtigung '{b.Schluessel}' ist mehrfach angemeldet.");
                }
            }
        }

        foreach (var b in _nachSchluessel.Values)
        {
            foreach (var v in b.Voraussetzt ?? [])
            {
                if (!_nachSchluessel.ContainsKey(v))
                {
                    throw new InvalidOperationException($"Berechtigung '{b.Schluessel}' setzt die unbekannte Berechtigung '{v}' voraus.");
                }
            }
        }

        _rollen = Systemrollen.Alle.ToDictionary(r => r, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var (kennung, _, rollen) in quellen)
        {
            foreach (var (rolle, schluessel) in rollen)
            {
                if (!_rollen.TryGetValue(rolle, out var menge) || rolle == Systemrollen.Administrator)
                {
                    throw new InvalidOperationException($"Modul '{kennung}': '{rolle}' ist keine mitgelieferte Rolle mit Liste (Administrator hat immer alles).");
                }
                foreach (var s in schluessel)
                {
                    if (!_nachSchluessel.TryGetValue(s, out var b) || b.Modul != kennung)
                    {
                        throw new InvalidOperationException($"Modul '{kennung}', Rolle '{rolle}': Berechtigung '{s}' ist in diesem Modul nicht angemeldet.");
                    }
                    if (b.NurGezielt)
                    {
                        throw new InvalidOperationException($"Modul '{kennung}', Rolle '{rolle}': '{s}' wird nur gezielt über eine eigene Rolle vergeben.");
                    }
                    menge.Add(s);
                }
            }
        }
        _rollen[Systemrollen.Administrator].UnionWith(_nachSchluessel.Values.Where(b => !b.NurGezielt).Select(b => b.Schluessel));

        foreach (var (rolle, menge) in _rollen)
        {
            var fehlt = menge.SelectMany(s => (_nachSchluessel[s].Voraussetzt ?? []).Where(v => !menge.Contains(v)).Select(v => $"{s} → {v}")).ToList();
            if (fehlt.Count > 0)
            {
                throw new InvalidOperationException($"Rolle '{rolle}' erfüllt ihre Voraussetzungen nicht: {string.Join(", ", fehlt)}.");
            }
        }

        Alle = [.. _nachSchluessel.Values.OrderBy(b => b.Schluessel, StringComparer.Ordinal)];
    }

    /// <summary>Alle Berechtigungen, nach Schlüssel sortiert.</summary>
    public IReadOnlyList<Berechtigung> Alle { get; }

    public bool Enthaelt(string schluessel) => _nachSchluessel.ContainsKey(schluessel);

    public Berechtigung? Finde(string schluessel) => _nachSchluessel.GetValueOrDefault(schluessel);

    /// <summary>Schlüssel einer mitgelieferten Rolle (Administrator: alle außer <see cref="Berechtigung.NurGezielt"/>).</summary>
    public IReadOnlySet<string> Rolle(string rolle) =>
        _rollen.TryGetValue(rolle, out var menge) ? menge : throw new ArgumentException($"'{rolle}' ist keine mitgelieferte Rolle.", nameof(rolle));

    /// <summary>Schlüssel samt aller (auch mittelbaren) Voraussetzungen; unbekannte bleiben unverändert erhalten.</summary>
    public IReadOnlySet<string> MitVoraussetzungen(IEnumerable<string> schluessel)
    {
        ArgumentNullException.ThrowIfNull(schluessel);
        var ergebnis = new HashSet<string>(StringComparer.Ordinal);
        var offen = new Stack<string>(schluessel);
        while (offen.Count > 0)
        {
            var s = offen.Pop();
            if (ergebnis.Add(s) && _nachSchluessel.TryGetValue(s, out var b))
            {
                foreach (var v in b.Voraussetzt ?? [])
                {
                    offen.Push(v);
                }
            }
        }
        return ergebnis;
    }

    [GeneratedRegex("^[a-z]+(\\.[a-z]+){2}$")]
    private static partial Regex Schreibweise();
}
