using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Dms.Contracts;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>Ein aus der Nachricht gelesener Wert.</summary>
/// <param name="Quelle">Wo er steht: „Mail, Zeile 7“, „Betreff“, „Anfrage.pdf, Seite 2, Zeile 4“.</param>
/// <param name="Zitat">Die Stelle im Wortlaut, gekürzt.</param>
/// <param name="Hinweis">Klartext, warum er nicht als sicher gilt.</param>
public sealed record Textwert(string Wert, Verlaesslichkeit Stufe, string Quelle, string Zitat, string? Hinweis = null);

/// <summary>Ein Teil aus der Nachricht: je Feld der <see cref="Positionszeile"/> (Name klein geschrieben) die gelesenen Werte, der beste zuerst.</summary>
public sealed record Textposition(IReadOnlyDictionary<string, IReadOnlyList<Textwert>> Felder);

/// <summary>Was sich aus einer Mail, einem eingefügten Text oder einem Anschreiben lesen lässt. Es sind Vorschläge; gespeichert ist nichts.</summary>
/// <param name="Kopf">Je Kopffeld (kundenreferenz, eingang, angebotsfrist, wunschtermin, mengen, ansprechpartner, firma) die gelesenen Werte, der beste zuerst.</param>
/// <param name="Hinweise">Klartext zu dem, was genannt, aber nicht übernommen ist.</param>
public sealed record Anfragelesung(IReadOnlyDictionary<string, IReadOnlyList<Textwert>> Kopf, IReadOnlyList<Textposition> Positionen, IReadOnlyList<string> Hinweise)
{
    /// <summary>Mailadresse des Absenders; nur zum Finden des Kunden, wird nicht ausgegeben.</summary>
    internal string? Absender { get; init; }
}

/// <summary>
/// Liest Kundenreferenz, Fristen, Mengen, Ansprechperson und Teile aus dem Text einer Anfrage, deutsch und englisch, nach festen Regeln. Jede Eingabe ergibt
/// ein Ergebnis, nichts wirft. Lieber leer als falsch: Eine Zahl zählt nur mit einem Wort, das sie erklärt; Widersprüche bleiben nebeneinander stehen.
/// </summary>
public static partial class Anfragetext
{
    private const int MaxZeilen = 5_000;
    private const int MaxPositionen = 500;

    /// <summary>Darunter ist die Texterkennung zu schwach, um einen Wert vorzubelegen.</summary>
    private const int MindestSicherheit = 70;

    /// <param name="titel">Name der Quelle für die Fundstellen: „Mail“, „Eingefügter Text“ oder der Dateiname.</param>
    /// <param name="anhaenge">Dateinamen der Anhänge; eine Nummer, die auch so heißt, ist eine Zeichnung.</param>
    /// <param name="texterkennung">Aus einem Bild gelesen: höchstens „wahrscheinlich“.</param>
    public static Anfragelesung Lesen(IReadOnlyList<Schriftzeile> zeilen, Mailkopf? kopf, DateOnly heute, string titel = "Mail", IReadOnlyList<string>? anhaenge = null, bool texterkennung = false)
    {
        ArgumentNullException.ThrowIfNull(zeilen);
        var leser = new Leser(titel, heute, anhaenge ?? [], texterkennung);
        return leser.Lesen([.. zeilen.Take(MaxZeilen).Select(z => z.Text.Length <= 2000 ? z : z with { Text = z.Text[..2000] })], kopf);
    }

    /// <summary>Eingefügter Text: Zeilen ohne Tabellenauszeichnung; Spalten verraten sich durch Tabulatoren oder Abstände.</summary>
    public static Anfragelesung Lesen(string? text, DateOnly heute, IReadOnlyList<string>? anhaenge = null) =>
        Lesen([.. (text ?? "").ReplaceLineEndings("\n").Split('\n', MaxZeilen).Select((t, i) => new Schriftzeile(t, i + 1))], null, heute, "Eingefügter Text", anhaenge);

    [GeneratedRegex(@"\b(the|please|quote|quotation|we|you|delivery|parts|drawing|regards|quantity|and|for)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Englisch();

    [GeneratedRegex(@"\b(der|die|das|bitte|wir|sie|und|angebot|liefer\w*|zeichnung|stück|grüße[n]?|für|mit)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Deutsch();

    [GeneratedRegex(@"^\s*(?:(?:Pos(?:ition)?|Item|Teil|Part|Lfd\.?\s?Nr)\.?\s*\d{1,3}\s*[:.)\-–]?(?=\s)|\d{1,3}\s*[.)](?=\s)|[-–—*•·o](?=\s)|\(\d{1,2}\)|\d{1,2}\s*[-–:]\s(?=\D))\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Aufzaehlung();

    [GeneratedRegex(@"^\s*(?<name>[A-Za-zÄÖÜäöüß][A-Za-zÄÖÜäöüß .\-/()]{1,38}?)\s*(?::|=|\t+)\s*(?<wert>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Beschriftung();

    /// <summary>Mehrere Paare in einer Zeile: „Zeichnung: ZB-1, Index: B; Menge: 50“.</summary>
    [GeneratedRegex(@"\s*[,;|/]\s*(?=[A-Za-zÄÖÜäöüß][A-Za-zÄÖÜäöüß .\-]{1,30}\s*[:=]\s*\S)", RegexOptions.CultureInvariant)]
    private static partial Regex Paartrennung();

    [GeneratedRegex(@"(?<=[A-Za-zäöüß)\d“""]{2})[.!?]\s+(?=[A-ZÄÖÜ„])", RegexOptions.CultureInvariant)]
    private static partial Regex Satzende();

    [GeneratedRegex(@"(?:\b(?:Nr|Pos|ca|inkl|zzgl|Rev|Ind|Zng|Stk|Stck|St|Dr|bzw|Mat|No|Zeichn|Abt|Tel|gem|lt|evtl|max|min|usw|approx|incl|qty|dwg|Ing|Fa|Idx)|\b\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Abkuerzung();

    [GeneratedRegex(@"^(Jan|Feb|Mär|Mar|Apr|Mai|May|Jun|Jul|Aug|Sep|Okt|Oct|Nov|Dez|Dec)", RegexOptions.CultureInvariant)]
    private static partial Regex Monatsanfang();

    /// <summary>Zwischen zwei Teilen in einem Satz; „10 und 50 Stück“ bleibt zusammen.</summary>
    [GeneratedRegex(@";|(?<!\d)\s(?:und|and|sowie|as well as)\s|\s(?:und|and)\s(?!je\s|\d)|\s(?:sowie|as well as)\s|\s(?:und|and)\s(?=\d+\s*(?:x\b|Stück|Stk|pcs|pieces)[^,;]*[A-Za-z]{4})|,\s(?=\d+\s*(?:x\s|Stück|Stk\.?|pcs|pieces)\s*[A-Za-zÄÖÜ])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Teiltrennung();

    [GeneratedRegex(@"^\s*(?:Ihr(?:e)?\s+)?(?:Ansprechpartner(?:in)?|Ansprechperson|(?:Sach)?bearbeiter(?:in)?|Einkäufer(?:in)?|Contact(?: person)?|Buyer)\s*:\s*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PersonAngabe();

    [GeneratedRegex(@"^\W*(ohne|keine|kein|folgt|siehe|laut|lt\.|nach|n/a|tbd|none|no|without|see|per|wird)\b[^\d]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeineNummer();

    [GeneratedRegex(@"^(?<name>.{2,}?)[,;]?\s+(?:Werkstoff|Material)\s*:?\s+(?<wert>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex WerkstoffImNamen();

    /// <summary>Menge mit Einheit in einer Zelle.</summary>
    [GeneratedRegex(@"^(\d[\d.]*)\s*(?:Stk|Stck|Stück|St|pcs|pieces|x)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MitStueck();

    [GeneratedRegex(@"\t|\s*\|\s*|\s*;\s*| {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Spaltentrennung();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+|https?://\S+|www\.\S+|(?:Tel(?:efon)?|Phone|Fax|Mobile?|Mobil|Fon|Durchwahl)\.?\s*:?\s*[+\d][\d\s()/.\-]{5,}|\+\d{2}[\d\s()/.\-]{6,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Kontakt();

    [GeneratedRegex(@"\s*\.(pdf|stp|step|dxf|dwg|png|jpe?g|tiff?|xlsx?|csv)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dateiendung();

    /// <summary>Text einer oder mehrerer umgebrochener Zeilen; kennt zu jeder Stelle die Zeile der Quelle.</summary>
    private sealed record Absatz(string Text, IReadOnlyList<(int Ab, Schriftzeile Zeile)> Zeilen)
    {
        public Schriftzeile Zu(int stelle) => Zeilen.Last(z => z.Ab <= Math.Max(0, stelle)).Zeile;

        public Absatz Teil(int ab, int laenge)
        {
            var innen = Zeilen.Where(z => z.Ab > ab && z.Ab < ab + laenge).Select(z => (z.Ab - ab, z.Zeile));
            return new(Text.Substring(ab, laenge), [(0, Zu(ab)), .. innen]);
        }
    }

    /// <summary>Ein Teil im Entstehen.</summary>
    private sealed class Teil
    {
        public Dictionary<string, List<Textwert>> Felder { get; } = new(StringComparer.Ordinal);

        public string? Nummer => Felder.GetValueOrDefault(FeldNummer)?[0].Wert;

        public string? Name => Felder.GetValueOrDefault(FeldBezeichnung)?[0].Wert;

        public int? LetzteZeile { get; set; }

        public bool AusTabelle { get; init; }

        public void Nimm(string feld, Textwert? wert)
        {
            if (wert is null || wert.Wert.Length == 0)
            {
                return;
            }
            if (!Felder.TryGetValue(feld, out var werte))
            {
                Felder[feld] = [wert];
                return;
            }
            var gleich = werte.FindIndex(w => Gleich(feld, w.Wert, wert.Wert));
            if (gleich < 0)
            {
                werte.Add(wert);
            }
            else if (wert.Stufe < werte[gleich].Stufe)
            {
                werte[gleich] = wert;
            }
        }
    }

    private const string FeldNummer = "zeichnungsnummer", FeldIndex = "index", FeldBezeichnung = "bezeichnung", FeldWerkstoff = "werkstoff", FeldOberflaeche = "oberflaeche", FeldGewicht = "gewicht", FeldMenge = "menge",
        FeldTermin = "wunschtermin", FeldSachnummer = "kundenSachnummer", FeldBemerkung = "bemerkung";

    private static bool Gleich(string feld, string a, string b) => feld is FeldNummer or FeldIndex or FeldWerkstoff or FeldSachnummer or "kundenreferenz"
        ? Teileangaben.Vergleich(a) == Teileangaben.Vergleich(b)
        : string.Equals(Positionsleser.Saeubern(a), Positionsleser.Saeubern(b), StringComparison.OrdinalIgnoreCase);

    private static string? Feldname(Anfragespalte s) => s switch
    {
        Anfragespalte.Zeichnungsnummer => FeldNummer,
        Anfragespalte.Index => FeldIndex,
        Anfragespalte.Bezeichnung => FeldBezeichnung,
        Anfragespalte.Werkstoff => FeldWerkstoff,
        Anfragespalte.Oberflaeche => FeldOberflaeche,
        Anfragespalte.Gewicht => FeldGewicht,
        Anfragespalte.Menge => FeldMenge,
        Anfragespalte.Wunschtermin => FeldTermin,
        Anfragespalte.KundenSachnummer => FeldSachnummer,
        Anfragespalte.Bemerkung => FeldBemerkung,
        _ => null,
    };

    private sealed partial class Leser(string titel, DateOnly heute, IReadOnlyList<string> anhaenge, bool texterkennung)
    {
        private readonly List<string> _hinweise = [];
        private readonly List<Teil> _teile = [];
        private readonly Dictionary<string, List<Textwert>> _kopf = new(StringComparer.Ordinal);
        private readonly HashSet<string> _keineNummer = [];
        private readonly HashSet<string> _anhangsnamen = [.. anhaenge.Select(a => Teileangaben.Vergleich(Path.GetFileNameWithoutExtension(a)))];
        private readonly List<(Mengenfund Fund, Absatz Ort)> _mengen = [];
        private bool _englisch, _weitergeleitet;
        private DateOnly? _bezug;

        public Anfragelesung Lesen(IReadOnlyList<Schriftzeile> zeilen, Mailkopf? kopf)
        {
            var schnitt = Nachrichtenschnitt.Schneiden(zeilen, kopf);
            kopf = schnitt.Kopf;
            _weitergeleitet = schnitt.Weitergeleitet;
            var probe = string.Join('\n', schnitt.Text.Take(200).Select(z => z.Text));
            _englisch = Englisch().Count(probe) > Deutsch().Count(probe);
            // Ohne Maildatum (eingefügter Text) zählt heute; dann ist ein Tag ohne Jahr nur wahrscheinlich.
            _bezug = kopf?.Datum ?? heute;
            if (_weitergeleitet)
            {
                _hinweise.Add("Gelesen ist die weitergeleitete Nachricht. Bitte prüfen, ob sie noch gilt.");
            }
            if (schnitt.Aelteres)
            {
                _hinweise.Add("Ältere Nachrichten im Verlauf sind nicht gelesen.");
            }

            var betreff = Nachrichtenschnitt.OhneVorsatz(kopf?.Betreff);
            Referenz(betreff, schnitt.Text);
            Person(kopf, schnitt.Signatur, schnitt.Text);
            if (kopf?.Datum is { } eingang && eingang <= heute && !_weitergeleitet)
            {
                Kopf("eingang", new(Tag(eingang), Verlaesslichkeit.Sicher, "Datum der Mail", Tag(eingang)));
            }

            var frei = Tabellen(schnitt.Text);
            frei = Bloecke(frei);
            foreach (var absatz in Absaetze(frei))
            {
                foreach (var satz in Saetze(absatz))
                {
                    Satz(satz);
                }
            }
            if (betreff.Length > 0)
            {
                Betreff(betreff);
            }
            Mengen();
            return Ergebnis(kopf);
        }

        // ---------- Werte ----------

        private string Quelle(Schriftzeile z) => z.Seite > 0 ? $"{titel}, Seite {z.Seite}, Zeile {z.Nummer}" : $"{titel}, Zeile {z.Nummer}";

        private Textwert Wert(string wert, Verlaesslichkeit stufe, Schriftzeile z, string zitat, string? hinweis = null)
        {
            if (texterkennung)
            {
                var schwach = z.Sicherheit < MindestSicherheit;
                (stufe, hinweis) = (schwach ? Verlaesslichkeit.Unsicher : Hoechstens(stufe, Verlaesslichkeit.Wahrscheinlich), hinweis ?? (schwach ? "Aus einem Scan gelesen, schlecht lesbar." : "Aus einem Scan gelesen."));
            }
            if (_weitergeleitet && stufe == Verlaesslichkeit.Sicher)
            {
                (stufe, hinweis) = (Verlaesslichkeit.Wahrscheinlich, hinweis ?? "Aus einer weitergeleiteten Nachricht.");
            }
            return new(Positionsleser.Saeubern(wert), stufe, Quelle(z), Kurz(zitat), hinweis);
        }

        private static Verlaesslichkeit Hoechstens(Verlaesslichkeit a, Verlaesslichkeit b) => a > b ? a : b;

        private static string Kurz(string t) => Positionsleser.Saeubern(t) is { Length: > 120 } s ? s[..120] + "…" : Positionsleser.Saeubern(t);

        private static string Tag(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

        private void Kopf(string feld, Textwert wert)
        {
            if (!_kopf.TryGetValue(feld, out var werte))
            {
                _kopf[feld] = werte = [];
            }
            var i = werte.FindIndex(w => Gleich(feld, w.Wert, wert.Wert));
            if (i < 0)
            {
                werte.Add(wert);
            }
            else if (wert.Stufe < werte[i].Stufe)
            {
                werte[i] = wert;
            }
        }

        // ---------- Kundenreferenz ----------

        private void Referenz(string betreff, IReadOnlyList<Schriftzeile> zeilen)
        {
            var funde = new List<(string Nummer, bool Klar, string Ort, Schriftzeile? Zeile, string Zitat)>();
            void Suche(string text, string? ort, Schriftzeile? z)
            {
                foreach (Match m in Referenzform().Matches(text))
                {
                    var nr = m.Groups["nr"].Value.TrimEnd('.', '-', '/', '_');
                    if (nr.Count(char.IsAsciiDigit) < 2 || nr.Length < 3 || Datumswert().IsMatch(nr) || Stueckzahl().IsMatch(text[(m.Groups["nr"].Index + m.Groups["nr"].Length)..]) || KeinRef().IsMatch(text[..m.Index]))
                    {
                        continue;
                    }
                    // Eine nackte Jahreszahl („Anfrage 2027“) ist keine Nummer.
                    if (nr.Length == 4 && nr.All(char.IsAsciiDigit) && nr.StartsWith("20", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    funde.Add((nr, m.Groups["klar"].Success || m.Groups["kurz"].Success, ort ?? Quelle(z!), z, text));
                }
            }
            Suche(betreff, "Betreff", null);
            foreach (var z in zeilen.Where(z => z.Zellen is null || z.Zellen.Count(c => c.Length > 0) <= 2))
            {
                Suche(z.Text.Replace('\t', ' '), null, z);
            }
            // Heißt ein Anhang genauso, ist es eine Zeichnungsnummer.
            funde.RemoveAll(f => _anhangsnamen.Contains(Teileangaben.Vergleich(f.Nummer)));
            if (funde.Exists(f => f.Klar))
            {
                funde.RemoveAll(f => !f.Klar && !funde.Exists(g => g.Klar && Gleich("kundenreferenz", f.Nummer, g.Nummer)));
            }
            var verschieden = funde.Select(f => Teileangaben.Vergleich(f.Nummer)).Distinct().Count();
            foreach (var gruppe in funde.GroupBy(f => Teileangaben.Vergleich(f.Nummer)))
            {
                var f = gruppe.First();
                var stufe = verschieden > 1 ? Verlaesslichkeit.Unsicher : gruppe.Any(g => g.Klar) || gruppe.Select(g => g.Ort).Distinct().Count() > 1 ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Wahrscheinlich;
                var hinweis = verschieden > 1 ? "Mehrere Nummern genannt." : stufe == Verlaesslichkeit.Wahrscheinlich ? "Nicht ausdrücklich als Anfragenummer bezeichnet." : null;
                Kopf("kundenreferenz", Wert(f.Nummer, stufe, f.Zeile ?? new("", 0), f.Zitat, hinweis) with { Quelle = f.Ort });
                _keineNummer.Add(gruppe.Key);
            }
        }

        // ---------- Person ----------

        private void Person(Mailkopf? kopf, IReadOnlyList<Schriftzeile> signatur, IReadOnlyList<Schriftzeile> text)
        {
            var absender = Ansprechperson.Name(kopf?.AbsenderName);
            var ausSignatur = signatur.Take(4).Select(z => (Zeile: z, Name: Ansprechperson.Name(z.Text))).FirstOrDefault(x => x.Name is not null);
            static string Form(string n) => string.Concat(n.ToLowerInvariant().Where(char.IsLetter).Order());
            if (absender is not null && ausSignatur.Name is { } n && Form(n) != Form(absender))
            {
                // Vertretung oder Sammelpostfach: Wer gemeint ist, weiß der Mensch.
                Kopf("ansprechpartner", Wert(n, Verlaesslichkeit.Unsicher, ausSignatur.Zeile, ausSignatur.Zeile.Text, "Unterschrift und Absender nennen verschiedene Personen."));
                Kopf("ansprechpartner", Wert(absender, Verlaesslichkeit.Unsicher, ausSignatur.Zeile, kopf!.AbsenderName!, "Unterschrift und Absender nennen verschiedene Personen.") with { Quelle = "Absender der Mail" });
            }
            else if (absender is not null)
            {
                Kopf("ansprechpartner", Wert(absender, ausSignatur.Name is null ? Verlaesslichkeit.Wahrscheinlich : Verlaesslichkeit.Sicher, new("", 0), kopf!.AbsenderName!, ausSignatur.Name is null ? "Nur aus dem Absender; eine Unterschrift fehlt." : null) with { Quelle = "Absender der Mail" });
            }
            else if (ausSignatur.Name is { } name)
            {
                Kopf("ansprechpartner", Wert(name, Verlaesslichkeit.Wahrscheinlich, ausSignatur.Zeile, ausSignatur.Zeile.Text, "Aus der Unterschrift."));
            }
            else if (text.Select(z => (Zeile: z, Name: PersonAngabe().Match(z.Text) is { Success: true } m ? Ansprechperson.Name(m.Groups[1].Value) : null)).FirstOrDefault(x => x.Name is not null) is { Name: { } genannt } im)
            {
                Kopf("ansprechpartner", Wert(genannt, Verlaesslichkeit.Wahrscheinlich, im.Zeile, im.Zeile.Text, "So im Schreiben angegeben; eine Unterschrift fehlt."));
            }
            // Auf einem Anschreiben steht die Firma im Briefkopf, daneben aber auch die eigene als Empfänger: alle nennen, der Kundenstamm entscheidet.
            var brief = text.Any(z => z.Seite > 0);
            foreach (var z in signatur.Concat(brief ? text.Where(z => z.Seite == 1).Take(20) : []).Where(z => z.Zellen is null))
            {
                foreach (var stueck in z.Text.Split(['\t', '|', '·', '•']))
                {
                    if (Ansprechperson.Firma(stueck) is { } firma)
                    {
                        Kopf("firma", Wert(firma, Verlaesslichkeit.Unsicher, z, z.Text, brief ? "Aus dem Briefkopf." : "Aus der Unterschrift."));
                    }
                }
            }
        }

        // ---------- Tabellen ----------

        private List<Schriftzeile> Tabellen(IReadOnlyList<Schriftzeile> zeilen)
        {
            var frei = new List<Schriftzeile>();
            for (var i = 0; i < zeilen.Count;)
            {
                if (zeilen[i].Zellen is not null)
                {
                    var nummer = zeilen[i].Tabelle;
                    var gruppe = zeilen.Skip(i).TakeWhile(z => z.Zellen is not null && z.Tabelle == nummer).ToList();
                    i += gruppe.Count;
                    if (!Tabelle(gruppe, z => z.Zellen!, ausgezeichnet: true))
                    {
                        // Beschriftung und Wert nebeneinander oder reine Gestaltung: als Text weiterlesen.
                        frei.AddRange(gruppe.Select(z => z with { Text = string.Join('\t', z.Zellen!.Where(c => c.Length > 0)), Zellen = null }));
                    }
                    continue;
                }
                if (Kopfspalten(zeilen[i].Text) >= 2)
                {
                    var trenner = zeilen[i].Text.Contains('\t', StringComparison.Ordinal) ? "\t" : zeilen[i].Text.Contains('|', StringComparison.Ordinal) ? "|" : zeilen[i].Text.Contains(';', StringComparison.Ordinal) ? ";" : "  ";
                    var gruppe = new List<Schriftzeile>();
                    var leer = 0;
                    var j = i;
                    for (; j < zeilen.Count && leer <= 1 && gruppe.Count <= Tabelleneinlesen.MaxZeilen; j++)
                    {
                        if (string.IsNullOrWhiteSpace(zeilen[j].Text) || Linie().IsMatch(zeilen[j].Text))
                        {
                            leer += string.IsNullOrWhiteSpace(zeilen[j].Text) ? 1 : 0;
                            continue;
                        }
                        if (zeilen[j].Zellen is not null || (Zerlegt(zeilen[j].Text, trenner).Count < 2 && !Summenzeilen.IstWort(zeilen[j].Text.Trim())))
                        {
                            break;
                        }
                        leer = 0;
                        gruppe.Add(zeilen[j]);
                    }
                    var kopfzeile = zeilen[i].Text;
                    if (gruppe.Count >= 2 && Tabelle(gruppe, z => trenner == "  " ? NachLage(kopfzeile, z.Text) : Zerlegt(z.Text, trenner), ausgezeichnet: false))
                    {
                        i = j;
                        continue;
                    }
                }
                frei.Add(zeilen[i++]);
            }
            return frei;
        }

        private static List<string> Zerlegt(string text, string trenner)
        {
            var t = text.Trim();
            if (trenner == "|")
            {
                t = t.Trim('|');
            }
            return [.. (trenner == "  " ? Spaltentrennung().Split(t) : t.Split(trenner)).Select(c => c.Trim().Trim('*'))];
        }

        /// <summary>Mit Leerzeichen ausgerichtete Tabelle: Fehlt eine Zelle, sagt nur die Lage unter der Überschrift, welche es ist.</summary>
        private static List<string> NachLage(string kopf, string zeile)
        {
            static List<(int Ab, string Text)> Stuecke(string t)
            {
                var stuecke = new List<(int, string)>();
                var ab = 0;
                foreach (Match m in Spaltentrennung().Matches(t.TrimEnd()))
                {
                    if (m.Index > ab)
                    {
                        stuecke.Add((ab, t[ab..m.Index].Trim()));
                    }
                    ab = m.Index + m.Length;
                }
                stuecke.Add((ab, t[ab..].Trim()));
                return stuecke;
            }
            var (spalten, zellen) = (Stuecke(kopf), Stuecke(zeile));
            if (zellen.Count >= spalten.Count)
            {
                return [.. zellen.Select(z => z.Text)];
            }
            var ergebnis = spalten.ConvertAll(_ => "");
            foreach (var (ab, text) in zellen)
            {
                // Zahlen stehen oft rechtsbündig: Es zählt die Überschrift, die der Zelle am nächsten liegt.
                var i = Enumerable.Range(0, spalten.Count).MinBy(s => Math.Min(Math.Abs(spalten[s].Ab - ab), Math.Abs(spalten[s].Ab + spalten[s].Text.Length - ab - text.Length)));
                ergebnis[i] = ergebnis[i].Length == 0 ? text : ergebnis[i] + " " + text;
            }
            return ergebnis;
        }

        private static int Kopfspalten(string text) => text.Length > 400 || text.Contains(':', StringComparison.Ordinal) ? 0 : Spaltentrennung().Split(text.Trim().Trim('|')).Count(c => Tabelleneinlesen.Ueberschrift(c.Trim().Trim('*')) is not null);

        /// <summary>false, wenn die Zellen keine Teiletabelle sind.</summary>
        private bool Tabelle(List<Schriftzeile> zeilen, Func<Schriftzeile, IReadOnlyList<string>> zellen, bool ausgezeichnet)
        {
            // Über dem Kopf stehen manchmal ein Titel oder die Anfragenummer.
            var kopf = zeilen.Take(6).ToList().FindIndex(z => zellen(z).Count(c => Tabelleneinlesen.Ueberschrift(c) is not null) >= 2);
            if (kopf >= 0 && zellen(zeilen[kopf]).Select(c => Tabelleneinlesen.Ueberschrift(c)).ToList() is var bekannt
                && !(bekannt.Contains(Anfragespalte.Zeichnungsnummer) || bekannt.Contains(Anfragespalte.KundenSachnummer) || (bekannt.Contains(Anfragespalte.Bezeichnung) && (bekannt.Contains(Anfragespalte.Menge) || bekannt.Contains(Anfragespalte.Werkstoff)))))
            {
                kopf = -1;
            }
            var paare = zeilen.All(z => zellen(z).Count(c => c.Length > 0) <= 2) && zeilen.Count(z => zellen(z) is [var c, ..] && Tabelleneinlesen.Ueberschrift(c.TrimEnd(':')) is not null) >= 2;
            if (kopf < 0 && (paare || !ausgezeichnet))
            {
                return false;
            }
            var daten = kopf > 0 ? zeilen[kopf..] : zeilen;
            var t = Tabelleneinlesen.Lesen(daten.Select((z, i) => (i, zellen(z))), mitKopf: kopf >= 0);
            var felder = t.Spalten.Select(s => s.Feld).ToList();
            if (kopf < 0 && (!felder.Contains(Anfragespalte.Zeichnungsnummer) || !(felder.Contains(Anfragespalte.Werkstoff) || felder.Contains(Anfragespalte.Menge)) || daten.Any(z => Kontakt().IsMatch(z.Text))))
            {
                return false;
            }
            // Der Jahresbedarf ist keine Losgröße. Steht er neben einer Mengenspalte, zählt nur diese.
            var jahr = Enumerable.Range(0, felder.Count).Where(i => felder[i] == Anfragespalte.Menge && t.Spalten[i].Titel is { } titelzelle && Jahresspalte().IsMatch(titelzelle)).ToHashSet();
            if (jahr.Count > 0)
            {
                t = Tabelleneinlesen.Lesen(daten.Select((z, i) => (i, zellen(z))), [.. felder.Select((f, i) => jahr.Contains(i) ? Anfragespalte.Ignorieren : f)], true);
                _hinweise.Add($"Die Spalte „{t.Spalten[jahr.First()].Titel}“ nennt einen Bedarf über das Jahr; er ist nicht als Menge übernommen.");
            }
            _hinweise.AddRange(t.Hinweise.Where(h => !h.StartsWith("Eine Summen", StringComparison.Ordinal) && !h.Contains("Fußzeilen", StringComparison.Ordinal)));
            var stufe = kopf >= 0 ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Wahrscheinlich;
            var hinweis = kopf >= 0 ? null : "Die Tabelle hat keine Überschriften; die Bedeutung der Spalten ist aus dem Inhalt geschlossen.";
            foreach (var (zeile, stelle) in t.Zeilen.Zip(t.Quellzeilen))
            {
                var quelle = daten[stelle];
                var zitat = string.Join(" · ", zellen(quelle).Where(c => c.Length > 0));
                // Zwischenüberschriften („Drehteile:“) haben nur eine gefüllte Zelle und keine Nummer.
                if (zeile.Zeichnungsnummer is null && (zeile.Bezeichnung is null || (zellen(quelle).Count(c => c.Length > 0) == 1 && felder.Count > 2)))
                {
                    continue;
                }
                if (Summenzeilen.IstWort(zeile.Zeichnungsnummer) || (zeile.Zeichnungsnummer is null && Summenzeilen.IstWort(zeile.Bezeichnung)))
                {
                    continue;
                }
                var teil = new Teil { LetzteZeile = quelle.Nummer, AusTabelle = true };
                void Nimm(string feld, string? wert)
                {
                    if (wert is { Length: > 0 } && wert is not ("-" or "–" or "—"))
                    {
                        teil.Nimm(feld, Wert(wert, stufe, quelle, zitat, hinweis));
                    }
                }
                // „ohne Zeichnung“, „folgt“ in der Nummernspalte ist keine Nummer.
                Nimm(FeldNummer, zeile.Zeichnungsnummer is { } nr && !KeineNummer().IsMatch(nr) ? nr : null);
                Nimm(FeldIndex, zeile.Index);
                // Manche Bestellprogramme drucken den Werkstoff unter die Bezeichnung statt in eine eigene Spalte.
                if (zeile.Werkstoff is null && zeile.Bezeichnung is { } b && WerkstoffImNamen().Match(b) is { Success: true } im)
                {
                    Nimm(FeldBezeichnung, im.Groups["name"].Value);
                    teil.Nimm(FeldWerkstoff, Wert(im.Groups["wert"].Value, Verlaesslichkeit.Wahrscheinlich, quelle, zitat, "Stand in der Spalte mit der Bezeichnung."));
                }
                else
                {
                    Nimm(FeldBezeichnung, zeile.Bezeichnung);
                    Nimm(FeldWerkstoff, zeile.Werkstoff);
                }
                Nimm(FeldOberflaeche, zeile.Oberflaeche);
                Nimm(FeldGewicht, zeile.Gewicht);
                Nimm(FeldMenge, zeile.Menge is { } m && MitStueck().Match(m) is { Success: true } stk ? stk.Groups[1].Value : zeile.Menge);
                Nimm(FeldSachnummer, zeile.KundenSachnummer);
                Nimm(FeldBemerkung, zeile.Bemerkung);
                if (zeile.Wunschtermin is { } termin)
                {
                    Termin(teil, termin, quelle, zitat);
                }
                Dazu(teil);
            }
            return true;
        }

        private void Termin(Teil teil, string text, Schriftzeile z, string zitat)
        {
            if (Textdaten.Finden(text, _bezug) is [{ Tag: { } tag } d])
            {
                teil.Nimm(FeldTermin, Wert(Tag(tag), d.Anderer is not null ? Verlaesslichkeit.Unsicher : d.Grund is null ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Wahrscheinlich, z, zitat, d.Grund));
                if (d.Anderer is { } anderer)
                {
                    teil.Nimm(FeldTermin, Wert(Tag(anderer), Verlaesslichkeit.Unsicher, z, zitat, d.Grund));
                }
            }
        }

        // ---------- Beschriftete Angaben ----------

        /// <summary>„Zeichnung: ZB-1 / Werkstoff: C45 / Menge: 50“: je Teil ein Block; ohne Nummer und Namen gilt die Angabe für alle.</summary>
        private List<Schriftzeile> Bloecke(List<Schriftzeile> zeilen)
        {
            var frei = new List<Schriftzeile>();
            var block = new List<(Anfragespalte Feld, string Wert, Schriftzeile Zeile)>();
            var (luecke, dicht) = (0, false);
            void Zu()
            {
                Block(block);
                block.Clear();
            }
            foreach (var z in zeilen)
            {
                if (string.IsNullOrWhiteSpace(z.Text))
                {
                    luecke++;
                    frei.Add(z);
                    continue;
                }
                var text = Aufzaehlung().Replace(z.Text, "");
                // „Pos. 2“ allein auf einer Zeile beginnt das nächste Teil.
                if (text.Trim(' ', ':', '-').Length == 0 || (text != z.Text && block.Count > 0))
                {
                    Zu();
                }
                var paare = Paare(text.Length == 0 ? z.Text : text);
                if (paare.Count == 0)
                {
                    Zu();
                    frei.Add(z);
                    luecke = 0;
                    continue;
                }
                // Eine Leerzeile trennt den Block, wenn er selbst ohne Leerzeilen geschrieben ist; in HTML steht oft jede Angabe in einem eigenen Absatz.
                if (block.Count >= 2 && luecke > 0 && dicht)
                {
                    Zu();
                }
                dicht = block.Count > 0 && (dicht || luecke == 0);
                foreach (var (feld, wert) in paare)
                {
                    var schonDa = block.Exists(b => b.Feld == feld && feld != Anfragespalte.Menge) || (block.Count > 0 && feld is Anfragespalte.Zeichnungsnummer && block.Exists(b => b.Feld is Anfragespalte.Menge or Anfragespalte.Werkstoff) && luecke > 0);
                    if (schonDa)
                    {
                        Zu();
                    }
                    block.Add((feld, wert, z));
                }
                luecke = 0;
            }
            Zu();
            return frei;
        }

        [GeneratedRegex(@"^\s*(?:artikel|teile?|part|material|ident)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Artikelwort();

        /// <summary>„FZ-3300-1_B.pdf“: Dateiname mit angehängtem Index.</summary>
        [GeneratedRegex(@"^(?<nr>.*\d)_(?<i>[A-Z]|\d{2})$", RegexOptions.CultureInvariant)]
        private static partial Regex Dateistamm();

        private static List<(Anfragespalte Feld, string Wert)> Paare(string text)
        {
            var paare = new List<(Anfragespalte, string)>();
            foreach (var stueck in Paartrennung().Split(text))
            {
                if (Beschriftung().Match(stueck) is not { Success: true } m || Tabelleneinlesen.Ueberschrift(m.Groups["name"].Value) is not { } bedeutung || bedeutung is Anfragespalte.Ignorieren or Anfragespalte.Verfahren
                    || NurKopf().IsMatch(m.Groups["name"].Value))
                {
                    if (paare.Count == 0)
                    {
                        return [];
                    }
                    continue;
                }
                var feld = bedeutung;
                var wert = m.Groups["wert"].Value.Trim();
                // „Artikel-Nr.: 8800-1234 / Zeichnung: FI-9-1234“: Die Artikelnummer ist nur ohne Zeichnung die Nummer des Teils.
                if (feld == Anfragespalte.Zeichnungsnummer && Artikelwort().IsMatch(m.Groups["name"].Value))
                {
                    feld = Anfragespalte.KundenSachnummer;
                }
                // „Teil: ZB-1001“ nennt die Nummer, „Teil: Flansch“ den Namen, „Teil: 2“ keins von beiden.
                if (feld == Anfragespalte.Bezeichnung && !wert.Contains(' ', StringComparison.Ordinal) && wert.Count(char.IsAsciiDigit) >= 3)
                {
                    feld = Anfragespalte.Zeichnungsnummer;
                }
                if (feld != Anfragespalte.Bezeichnung || wert.Count(char.IsLetter) >= 3)
                {
                    paare.Add((feld, wert));
                }
            }
            return paare;
        }

        private void Block(List<(Anfragespalte Feld, string Wert, Schriftzeile Zeile)> block)
        {
            if (block.Count == 0)
            {
                return;
            }
            var hatTeil = block.Exists(b => b.Feld is Anfragespalte.Zeichnungsnummer or Anfragespalte.KundenSachnummer) || (block.Exists(b => b.Feld == Anfragespalte.Bezeichnung) && block.Count >= 2);
            if (!hatTeil)
            {
                foreach (var (feld, wert, z) in block)
                {
                    var absatz = new Absatz(z.Text, [(0, z)]);
                    if (feld == Anfragespalte.Menge)
                    {
                        Mengenangabe(absatz);
                    }
                    else if (feld == Anfragespalte.Wunschtermin)
                    {
                        Fristen(absatz);
                    }
                    else if (feld == Anfragespalte.Werkstoff && _teile is [{ } einziges] && !einziges.Felder.ContainsKey(FeldWerkstoff))
                    {
                        einziges.Nimm(FeldWerkstoff, Wert(wert, Verlaesslichkeit.Wahrscheinlich, z, z.Text));
                    }
                }
                return;
            }
            var teil = new Teil { LetzteZeile = block[^1].Zeile.Nummer };
            foreach (var (feld, wert, z) in block)
            {
                switch (feld)
                {
                    case Anfragespalte.Zeichnungsnummer or Anfragespalte.KundenSachnummer:
                        var name = feld == Anfragespalte.Zeichnungsnummer || !block.Exists(b => b.Feld == Anfragespalte.Zeichnungsnummer) ? FeldNummer : FeldSachnummer;
                        var ohne = Dateiendung().Replace(wert, "");
                        foreach (var (ab, laenge, index) in Teileangaben.Index(ohne).Take(1))
                        {
                            teil.Nimm(FeldIndex, Wert(index, Verlaesslichkeit.Sicher, z, z.Text));
                            ohne = ohne[..ab];
                        }
                        var nummer = ohne.Split([',', ';', '('])[0].Trim(' ', '-', '/');
                        if (nummer.Any(char.IsAsciiDigit) && nummer.Length <= Positionsleser.ZeichnungsnummerMaxLaenge)
                        {
                            // „4711-02 Flansch“: Was nach der Nummer steht, gehört nicht zu ihr.
                            var worte = nummer.Split(' ');
                            var ende = Array.FindIndex(worte, w => w.Length >= 4 && w.All(char.IsLetter));
                            teil.Nimm(name, Wert(ende > 0 ? string.Join(' ', worte.Take(ende)) : nummer, ende > 0 ? Verlaesslichkeit.Wahrscheinlich : Verlaesslichkeit.Sicher, z, z.Text));
                        }
                        break;
                    case Anfragespalte.Menge:
                        foreach (var f in Textmengen.Finden(z.Text, _englisch).DefaultIfEmpty(Textmengen.Finden("Menge: " + wert, _englisch).FirstOrDefault()).OfType<Mengenfund>().Take(2))
                        {
                            Menge(teil, f, z, z.Text, Verlaesslichkeit.Sicher);
                        }
                        break;
                    case Anfragespalte.Wunschtermin:
                        Termin(teil, wert, z, z.Text);
                        break;
                    case Anfragespalte.Index:
                        if (wert.Split([' ', ',', ';', '(']).FirstOrDefault() is { Length: > 0 and <= Positionsleser.IndexMaxLaenge } i)
                        {
                            teil.Nimm(FeldIndex, Wert(i, Verlaesslichkeit.Sicher, z, z.Text));
                        }
                        break;
                    case Anfragespalte.Werkstoff:
                        teil.Nimm(FeldWerkstoff, Wert(wert.Split([',', ';'])[0], Verlaesslichkeit.Sicher, z, z.Text));
                        if (Teileangaben.Oberflaeche(wert) is { } o)
                        {
                            teil.Nimm(FeldOberflaeche, Wert(o.Text, Verlaesslichkeit.Wahrscheinlich, z, z.Text));
                        }
                        break;
                    default:
                        if (Feldname(feld) is { } f2)
                        {
                            teil.Nimm(f2, Wert(wert, Verlaesslichkeit.Sicher, z, z.Text));
                        }
                        break;
                }
            }
            if (teil.Nummer is not null || teil.Name is not null)
            {
                Dazu(teil);
            }
        }

        // ---------- Fließender Text ----------

        /// <summary>Umgebrochene Zeilen zusammenfügen: Mailprogramme brechen bei etwa 75 Zeichen um, mitten in „10, 50 und / 100 Stück“.</summary>
        private static List<Absatz> Absaetze(List<Schriftzeile> zeilen)
        {
            var absaetze = new List<Absatz>();
            var (text, teile) = ("", new List<(int, Schriftzeile)>());
            var vorige = "";
            void Zu()
            {
                if (teile.Count > 0)
                {
                    absaetze.Add(new(text, teile));
                }
                (text, teile) = ("", []);
            }
            foreach (var z in zeilen)
            {
                if (string.IsNullOrWhiteSpace(z.Text))
                {
                    Zu();
                    continue;
                }
                var geht = teile.Count > 0 && vorige.Length >= 50 && text.Length < 1500 && vorige.TrimEnd()[^1] is not (':' or '.' or '!' or '?') && !Aufzaehlung().IsMatch(z.Text) && !z.Text.Contains('\t', StringComparison.Ordinal) && !(EigenesTeil(vorige) && EigenesTeil(z.Text));
                if (!geht)
                {
                    Zu();
                }
                teile.Add((text.Length == 0 ? 0 : text.Length + 1, z));
                text = text.Length == 0 ? z.Text.TrimEnd() : text + " " + z.Text.Trim();
                vorige = z.Text;
            }
            Zu();
            return absaetze;
        }

        /// <summary>Genau eine Teilenummer mit Index oder Stückzahl: Zwei solche Zeilen untereinander sind eine Liste, kein umgebrochener Satz.</summary>
        private static bool EigenesTeil(string zeile) =>
            Teileangaben.Nummern(zeile, new HashSet<string>()).Count == 1 && (Teileangaben.Index(zeile).Count > 0 || Textmengen.Finden(zeile, false).Count > 0);

        private static IEnumerable<Absatz> Saetze(Absatz a)
        {
            var ab = 0;
            foreach (Match m in Satzende().Matches(a.Text))
            {
                var bis = m.Index + 1;
                if (Abkuerzung().IsMatch(a.Text[ab..m.Index]) && !(char.IsAsciiDigit(a.Text[m.Index - 1]) && !Monatsanfang().IsMatch(a.Text[(m.Index + m.Length)..]) && a.Text[ab..m.Index].Trim().Length > 6))
                {
                    continue;
                }
                yield return a.Teil(ab, bis - ab);
                ab = m.Index + m.Length;
            }
            if (ab < a.Text.Length)
            {
                yield return a.Teil(ab, a.Text.Length - ab);
            }
        }

        private void Satz(Absatz satz)
        {
            if (satz.Text.Length < 4 || Nachrichtenschnitt.IstFusstext(satz.Text) || Verweis().IsMatch(satz.Text))
            {
                return;
            }
            var maske = Teileangaben.Maskiert(satz.Text, Kontakt().Matches(satz.Text).Select(m => (m.Index, m.Length)));
            maske = Teileangaben.Maskiert(maske, Dateiendung().Matches(maske).Select(m => (m.Index, m.Length)));
            Fristen(satz with { Text = maske });
            maske = Teileangaben.Maskiert(maske, Textdaten.Finden(maske, _bezug).Select(d => (d.Ab, d.Laenge)));

            var aufzaehlung = Aufzaehlung().Match(satz.Text) is { Success: true } b ? b.Length : 0;
            var nummern = Teileangaben.Nummern(maske, _keineNummer);
            var ort = satz with { Text = maske };
            if (nummern.Count == 0)
            {
                OhneNummer(ort, satz.Text, aufzaehlung);
                return;
            }
            if (nummern.Count == 1)
            {
                MitNummer(ort, satz.Text, aufzaehlung, nummern[0]);
                return;
            }
            // Mehrere Teile in einem Satz: an „und“, Semikolon oder der nächsten Stückzahl trennen.
            var ab = 0;
            var stuecke = new List<(int Ab, int Laenge)>();
            foreach (Match m in Teiltrennung().Matches(maske))
            {
                stuecke.Add((ab, m.Index - ab));
                ab = m.Index + m.Length;
            }
            stuecke.Add((ab, maske.Length - ab));
            var je = Textmengen.Finden(maske, _englisch);
            // „ZB-1 und ZB-2 je 50 Stück“: Die eine Menge hinter allen Nummern gehört nicht nur zur letzten.
            var gemeinsam = je.Count == 1 && je[0].Ab > nummern[^1].Ab ? je[0] : null;
            if (gemeinsam is not null)
            {
                maske = Teileangaben.Maskiert(maske, [(gemeinsam.Ab, gemeinsam.Laenge)]);
                _mengen.Add((gemeinsam, ort));
                (je, ort) = ([], ort with { Text = maske });
            }
            foreach (var (beginn, laenge) in stuecke)
            {
                var innen = nummern.Where(n => n.Ab >= beginn && n.Ab < beginn + laenge).ToList();
                if (innen.Count == 1)
                {
                    MitNummer(ort.Teil(beginn, laenge), satz.Text.Substring(beginn, laenge), 0, innen[0] with { Ab = innen[0].Ab - beginn });
                }
                else
                {
                    // „ZB-1, ZB-2 und ZB-3 je 50 Stück“: Jede Nummer ist ein Teil; alles andere ließe sich keinem sicher zuordnen.
                    foreach (var n in innen)
                    {
                        var z = satz.Zu(n.Ab);
                        var teil = new Teil { LetzteZeile = z.Nummer };
                        teil.Nimm(FeldNummer, Nummer(n, z, satz.Text));
                        if (Teileangaben.Index(maske[(n.Ab + n.Laenge)..Math.Min(maske.Length, n.Ab + n.Laenge + 14)]) is [{ Ab: <= 3 } i, ..])
                        {
                            teil.Nimm(FeldIndex, Wert(i.Index, Verlaesslichkeit.Wahrscheinlich, z, satz.Text));
                        }
                        Dazu(teil);
                    }
                }
            }
            // Eine Menge, die neben genau einer Nummer steht, gehört ihr; nur die übrige gilt für alle.
            foreach (var m in je.Where(m => !stuecke.Exists(s => m.Ab >= s.Ab && m.Ab < s.Ab + s.Laenge && nummern.Count(n => n.Ab >= s.Ab && n.Ab < s.Ab + s.Laenge) == 1)))
            {
                _mengen.Add((m, ort));
            }
        }

        private Textwert Nummer(Teileangaben.Nummernfund n, Schriftzeile z, string zitat)
        {
            var bestaetigt = n.Mit || _anhangsnamen.Any(a => a.StartsWith(Teileangaben.Vergleich(n.Nummer), StringComparison.Ordinal));
            return Wert(n.Nummer, bestaetigt ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Wahrscheinlich, z, zitat, bestaetigt ? null : "Nicht ausdrücklich als Zeichnung bezeichnet.");
        }

        private void MitNummer(Absatz ort, string original, int aufzaehlung, Teileangaben.Nummernfund n)
        {
            var z = ort.Zu(n.Ab);
            var teil = new Teil { LetzteZeile = z.Nummer };
            var alsDatei = n.Ab + n.Laenge < original.Length && Dateiendung().Match(original, n.Ab + n.Laenge) is { Success: true } endung && endung.Index == n.Ab + n.Laenge;
            if (alsDatei && Dateistamm().Match(n.Nummer) is { Success: true } stamm)
            {
                teil.Nimm(FeldNummer, Nummer(n with { Nummer = stamm.Groups["nr"].Value }, z, original));
                teil.Nimm(FeldIndex, Wert(stamm.Groups["i"].Value, Verlaesslichkeit.Wahrscheinlich, z, original, "Steht im Dateinamen."));
            }
            else
            {
                teil.Nimm(FeldNummer, Nummer(n, z, original));
            }
            var maske = Teileangaben.Maskiert(ort.Text, [(n.Ab, n.Laenge), (0, aufzaehlung)]);
            maske = Merkmale(teil, maske, original, z, Verlaesslichkeit.Sicher);
            var mengen = Textmengen.Finden(maske, _englisch);
            foreach (var m in mengen)
            {
                Menge(teil, m, ort.Zu(m.Ab), original, mengen.Count(x => !x.Jahresbedarf) == 1 ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Unsicher);
            }
            if (mengen.Count == 0 && Kurzmenge().Match(maske) is { Success: true } k)
            {
                teil.Nimm(FeldMenge, Wert(string.Join('/', k.Groups[1].Value.Split('/').Select(x => x.Trim())), Verlaesslichkeit.Wahrscheinlich, z, original, "Ohne Einheit genannt."));
            }
            else if (mengen.Count == 0 && Malmenge().Match(maske) is { Success: true } mal)
            {
                teil.Nimm(FeldMenge, Wert(mal.Groups[1].Value, Verlaesslichkeit.Wahrscheinlich, z, original));
            }
            maske = Teileangaben.Maskiert(maske, [.. mengen.Select(m => (m.Ab, m.Laenge)), .. Malmenge().Matches(maske).Select(m => (m.Index, m.Length)), .. Kurzmenge().Matches(maske).Select(m => (m.Index, m.Length))]);
            // In einem Satz ist die Benennung nur neben der Stückzahl oder der Nummer zu erkennen, in einer Aufzählung überall.
            if (Teileangaben.Benennung(aufzaehlung > 0 || n.Ab == 0 ? maske : Umfeld(maske, n)) is { } name)
            {
                teil.Nimm(FeldBezeichnung, Wert(name, Verlaesslichkeit.Wahrscheinlich, z, original, "Aus dem Satz geschlossen."));
            }
            Dazu(teil);
        }

        private static string Umfeld(string maske, Teileangaben.Nummernfund n)
        {
            var links = Bindewort().Replace(maske[Math.Max(0, n.Ab - 60)..n.Ab], "");
            var stueck = links.LastIndexOf('¤');
            // „Heizplatte, Zeichnungs-Nr. …“: Die Zeile beginnt mit dem Namen.
            if (n.Ab < 60 && stueck < 0 && links.Length > 0 && char.IsUpper(links[0]) && Teileangaben.Benennung(links) is { } vorn && links.StartsWith(vorn, StringComparison.Ordinal))
            {
                return links;
            }
            // Im Deutschen ist das letzte großgeschriebene Wort vor der Nummer der Name; ohne Großschreibung entscheidet die Stückzahl davor.
            return stueck >= 0 && links.Length - stueck < 45 ? links[stueck..] : Hauptwort().Match(links) is { Success: true } h ? h.Value : maske[(n.Ab + n.Laenge)..Math.Min(maske.Length, n.Ab + n.Laenge + 40)] is var rechts && rechts.TrimStart(' ', '¤').StartsWith('(') ? rechts : "";
        }

        [GeneratedRegex(@"(?:[\s,(]|(?<!\w)(?:nach|gemäß|laut|lt\.|gem\.|per|according to|as per|to|mit|mit der|with))+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Bindewort();

        [GeneratedRegex(@"(?<=[a-zäöüß] )[A-ZÄÖÜ][A-Za-zÄÖÜäöüß\-]{3,}$|(?<=\b(?:for|of|the|a|an|our) )[a-z]{3,}(?: [a-z]{3,}){0,2}$", RegexOptions.CultureInvariant)]
        private static partial Regex Hauptwort();

        private string Merkmale(Teil teil, string maske, string original, Schriftzeile z, Verlaesslichkeit stufe)
        {
            var stellen = new List<(int, int)>();
            var index = Teileangaben.Index(maske);
            foreach (var (ab, laenge, wert) in index)
            {
                teil.Nimm(FeldIndex, Wert(wert, stufe, z, original));
                stellen.Add((ab, laenge));
            }
            var werkstoffe = Teileangaben.Werkstoff(maske);
            foreach (var (ab, laenge, wert) in werkstoffe)
            {
                teil.Nimm(FeldWerkstoff, Wert(wert, stufe, z, original));
                stellen.Add((ab, laenge));
            }
            if (Teileangaben.Oberflaeche(maske) is { } o)
            {
                teil.Nimm(FeldOberflaeche, Wert(o.Text, Verlaesslichkeit.Wahrscheinlich, z, original));
                stellen.Add((o.Ab, o.Laenge));
            }
            if (Teileangaben.Gewicht(maske) is { } g)
            {
                teil.Nimm(FeldGewicht, Wert(g.Text, Verlaesslichkeit.Wahrscheinlich, z, original));
                stellen.Add((g.Ab, g.Laenge));
            }
            return Teileangaben.Maskiert(maske, stellen);
        }

        private void Menge(Teil teil, Mengenfund m, Schriftzeile z, string zitat, Verlaesslichkeit stufe)
        {
            if (m.Jahresbedarf)
            {
                _hinweise.Add($"„{m.Zitat}“ ({Quelle(z)}) ist ein Bedarf über einen Zeitraum und nicht als Menge übernommen.");
                return;
            }
            teil.Nimm(FeldMenge, Wert(m.Wert, m.Grund is null ? stufe : m.Grund.StartsWith("Das Komma", StringComparison.Ordinal) ? Verlaesslichkeit.Unsicher : Hoechstens(stufe, Verlaesslichkeit.Wahrscheinlich), z, zitat, m.Grund));
        }

        /// <summary>Satz ohne Teilenummer: Er ergänzt das Teil direkt darüber, nennt ein Teil beim Namen oder gilt für alle.</summary>
        private void OhneNummer(Absatz ort, string original, int aufzaehlung)
        {
            var z = ort.Zu(0);
            var mengen = Textmengen.Finden(ort.Text, _englisch);
            // Folgezeile einer Aufzählung: „1. ZB-1 Buchse“ und darunter „C45, 10/50 Stück“.
            if (aufzaehlung == 0 && _teile.LastOrDefault() is { } letztes && letztes.LetzteZeile == z.Nummer - 1 && z.Seite == 0 && original.Length < 90 && !SatzWort().IsMatch(original)
                && (mengen.Count > 0 || Teileangaben.Werkstoff(ort.Text).Count > 0 || Teileangaben.Index(ort.Text).Count > 0))
            {
                var rest = Merkmale(letztes, ort.Text, original, z, Verlaesslichkeit.Wahrscheinlich);
                Textmengen.Finden(rest, _englisch).ForEach(m => Menge(letztes, m, z, original, Verlaesslichkeit.Wahrscheinlich));
                letztes.LetzteZeile = z.Nummer;
                return;
            }
            WerkstoffFuerAlle(ort.Text, original, z);
            if (mengen is not [var menge])
            {
                if (mengen.Count > 1)
                {
                    mengen.ForEach(m => _mengen.Add((m, ort)));
                }
                return;
            }
            // „Distanzhülse: 500 / 1000 Stk“ oder „- 50 Stück Distanzhülse aus S235“
            var kurz = original.Length < 100 && !SatzWort().IsMatch(original);
            var maske = Teileangaben.Maskiert(ort.Text, [(menge.Ab, menge.Laenge), (0, aufzaehlung)]);
            var neu = new Teil { LetzteZeile = z.Nummer };
            maske = Merkmale(neu, maske, original, z, Verlaesslichkeit.Wahrscheinlich);
            var name = kurz ? Teileangaben.Benennung(maske) : null;
            var gemeint = _teile.Where(t => t.Name is { } n && original.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList();
            if (gemeint.Count == 1)
            {
                Menge(gemeint[0], menge, z, original, Verlaesslichkeit.Sicher);
            }
            else if (name is not null && !menge.Jahresbedarf && (aufzaehlung > 0 || original.Contains(':', StringComparison.Ordinal) || neu.Felder.ContainsKey(FeldWerkstoff)) && !Mengenwort().IsMatch(name))
            {
                neu.Nimm(FeldBezeichnung, Wert(name, Verlaesslichkeit.Wahrscheinlich, z, original, "Ohne Zeichnungsnummer genannt."));
                Menge(neu, menge, z, original, Verlaesslichkeit.Wahrscheinlich);
                Dazu(neu);
            }
            else
            {
                _mengen.Add((menge, ort));
            }
        }

        /// <summary>„Material ist 42CrMo4“ zum einzigen Teil, „Alles in 1.4305“ zu allen, die noch keinen Werkstoff haben.</summary>
        private void WerkstoffFuerAlle(string text, string original, Schriftzeile z)
        {
            if (Teileangaben.Werkstoff(text) is not [var w] || !Werkstoffwort().IsMatch(text) || (_teile.Count != 1 && !AlleWort().IsMatch(text)))
            {
                return;
            }
            foreach (var t in _teile.Where(t => !t.Felder.ContainsKey(FeldWerkstoff)))
            {
                t.Nimm(FeldWerkstoff, Wert(w.Text, Verlaesslichkeit.Wahrscheinlich, z, original, _teile.Count > 1 ? "Für alle Teile genannt." : null));
            }
        }

        private void Mengenangabe(Absatz a) => _mengen.AddRange(Textmengen.Finden(a.Text, _englisch).Select(m => (m with { Je = true }, a)));

        /// <summary>Mengen ohne Bezug auf ein Teil gelten für alle. Nennt die Mail mehrere verschiedene, entscheidet der Mensch.</summary>
        private void Mengen()
        {
            foreach (var (m, ort) in _mengen.Where(m => m.Fund.Jahresbedarf))
            {
                _hinweise.Add($"„{m.Zitat}“ ({Quelle(ort.Zu(m.Ab))}) ist ein Bedarf über einen Zeitraum und nicht als Menge übernommen.");
            }
            var alle = _mengen.Where(m => !m.Fund.Jahresbedarf).ToList();
            // „24 Stück … Alternativ bitte auch 48 Stück“: Beim einzigen Teil ist das eine weitere Menge der Staffel.
            if (_teile is [var einziges] && einziges.Felder.TryGetValue(FeldMenge, out var bisher) && bisher is [{ Stufe: not Verlaesslichkeit.Unsicher } erste] && alle is [var (weitere, wo)] && WeitereMenge().IsMatch(wo.Text)
                && !erste.Wert.Split('/').Intersect(weitere.Wert.Split('/'), StringComparer.Ordinal).Any())
            {
                einziges.Felder[FeldMenge] = [erste with { Wert = $"{erste.Wert}/{weitere.Wert}", Stufe = Verlaesslichkeit.Wahrscheinlich, Zitat = $"{erste.Zitat} … {weitere.Zitat}", Hinweis = "Aus zwei Sätzen zusammengesetzt." }];
                return;
            }
            var verschieden = alle.Select(m => m.Fund.Wert).Distinct().Count();
            // „24 Stück …, alternativ auch 48“: Hat schon jedes Teil seine Menge, ist offen, ob diese dazukommt oder sie ersetzt.
            var vergeben = _teile.Count > 0 && _teile.TrueForAll(t => t.Felder.ContainsKey(FeldMenge));
            foreach (var (m, ort) in alle)
            {
                var klar = m.Je || _teile.Count == 1;
                Kopf("mengen", Wert(m.Wert, verschieden > 1 || vergeben || m.Grund?.StartsWith("Das Komma", StringComparison.Ordinal) == true ? Verlaesslichkeit.Unsicher : klar && m.Grund is null ? Verlaesslichkeit.Sicher : Verlaesslichkeit.Wahrscheinlich, ort.Zu(m.Ab), ort.Text.Replace("¤", "", StringComparison.Ordinal),
                    verschieden > 1 ? "Mehrere verschiedene Mengen ohne Teil genannt." : vergeben ? "Die Teile haben schon eigene Mengen; diese steht zusätzlich in der Nachricht." : m.Grund ?? (klar ? null : "Nicht ausdrücklich für jedes Teil genannt.")));
            }
        }

        [GeneratedRegex(@"(?<!\w)(?:alternativ|auch|zusätzlich|ebenso|außerdem|also|alternatively|additionally)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex WeitereMenge();

        // ---------- Fristen ----------

        private void Fristen(Absatz a)
        {
            var daten = Textdaten.Finden(a.Text, _bezug);
            var ab = 0;
            string? voriges = null;
            for (var i = 0; i < daten.Count; i++)
            {
                var d = daten[i];
                var ende = i + 1 < daten.Count ? daten[i + 1].Ab : a.Text.Length;
                var vorn = a.Text[Math.Max(ab, d.Ab - 160)..d.Ab];
                var hinten = a.Text[(d.Ab + d.Laenge)..Math.Min(ende, d.Ab + d.Laenge + 90)];
                ab = d.Ab + d.Laenge;
                var (feld, nah) = Feld(vorn, hinten);
                // „… Muster bis 10.01., das für die Serie bis 31.01.“: Das zweite Datum meint dasselbe wie das erste.
                feld ??= voriges is not null && Bis().IsMatch(vorn) && !Vergangen().IsMatch(vorn) ? voriges : null;
                if (feld is null)
                {
                    continue;
                }
                voriges = feld;
                var z = a.Zu(d.Ab);
                var zitat = a.Text.Replace("¤", "", StringComparison.Ordinal);
                if (d.Tag is not { } tag || tag < _bezug)
                {
                    _hinweise.Add($"„{d.Zitat}“ ({Quelle(z)}) ist kein künftiges Datum und nicht als Termin übernommen.");
                    continue;
                }
                var stufe = d.Anderer is not null ? Verlaesslichkeit.Unsicher : d.Grund is not null || !nah || vorn.Contains("ca.", StringComparison.OrdinalIgnoreCase) ? Verlaesslichkeit.Wahrscheinlich : Verlaesslichkeit.Sicher;
                Kopf(feld, Wert(Tag(tag), stufe, z, zitat, d.Grund ?? (nah ? null : "Wofür der Tag steht, ist aus dem Satz geschlossen.")));
                if (d.Anderer is { } anderer && anderer >= _bezug)
                {
                    Kopf(feld, Wert(Tag(anderer), Verlaesslichkeit.Unsicher, z, zitat, d.Grund));
                }
            }
        }

        /// <summary>Wofür das Datum steht: Es zählt das nächste erklärende Wort davor, sonst das erste danach. Ohne ein solches Wort bleibt es liegen. Nah heißt: im selben Satzteil, sonst muss ein Mensch hinsehen.</summary>
        private static (string? Feld, bool Nah) Feld(string vorn, string hinten)
        {
            if (Vergangen().IsMatch(vorn[^Math.Min(40, vorn.Length)..]))
            {
                return (null, false);
            }
            static int Letzte(Regex r, string t) => r.Matches(t) is { Count: > 0 } m ? m[^1].Index : -1;
            static int Erste(Regex r, string t) => r.Match(t) is { Success: true } m ? m.Index : int.MaxValue;
            var (frist, liefer) = (Letzte(Fristwort(), vorn), Letzte(Lieferwort(), vorn));
            if (frist >= 0 || liefer >= 0)
            {
                return (frist > liefer ? "angebotsfrist" : "wunschtermin", Nah(vorn[Math.Max(frist, liefer)..]));
            }
            if (Letzte(Bedarfswort(), vorn) is >= 0 and var bedarf)
            {
                return (Fristwort().IsMatch(hinten) ? "angebotsfrist" : "wunschtermin", Nah(vorn[bedarf..]));
            }
            // „Bis 15.01. bitte anbieten“: Das Wort folgt; ohne „bis“ wäre es nur irgendein Tag.
            var (f, l) = (Erste(Fristwort(), hinten), Erste(Lieferwort(), hinten));
            return f == int.MaxValue && l == int.MaxValue || !Bis().IsMatch(vorn) ? (null, false) : f < l ? ("angebotsfrist", Nah(hinten[..f])) : ("wunschtermin", Nah(hinten[..l]));
        }

        private static bool Nah(string dazwischen) => dazwischen.Length <= 90 && !Nebensatz().IsMatch(dazwischen);

        [GeneratedRegex(@"[,;–]\s*(?:damit|weil|da|dass|denn|sodass|so dass|obwohl|während|because|since|while|so that)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Nebensatz();

        // ---------- Betreff ----------

        /// <summary>Der Betreff ergänzt nur: eine Zeichnungsnummer, wenn im Text kein Teil steht, sonst eine fehlende Benennung nicht.</summary>
        private void Betreff(string betreff)
        {
            Fristen(new(betreff, [(0, new("", 0))]));
            foreach (var f in new[] { "angebotsfrist", "wunschtermin" })
            {
                if (_kopf.TryGetValue(f, out var werte))
                {
                    _kopf[f] = [.. werte.Select(w => w.Quelle.EndsWith("Zeile 0", StringComparison.Ordinal) ? w with { Quelle = "Betreff" } : w)];
                }
            }
            if (_teile.Count > 0)
            {
                return;
            }
            var vorher = _teile.Count;
            Satz(new(betreff, [(0, new("", 0))]));
            foreach (var teil in _teile.Skip(vorher))
            {
                foreach (var (feld, werte) in teil.Felder.ToList())
                {
                    teil.Felder[feld] = [.. werte.Select(w => w with { Quelle = "Betreff" })];
                }
            }
        }

        // ---------- Zusammenführen ----------

        /// <summary>Dieselbe Nummer zweimal genannt (Text und Tabelle) ist ein Teil; mit anderem Index stehen beide zur Wahl. Zwei Tabellenzeilen mit verschiedenem Index sind zwei Teile.</summary>
        private void Dazu(Teil teil)
        {
            if (_teile.Count >= MaxPositionen)
            {
                return;
            }
            var da = teil.Nummer is { } nr
                ? _teile.Find(t => t.Nummer is { } n && Teileangaben.Vergleich(n) == Teileangaben.Vergleich(nr) && !(t.Felder.ContainsKey(FeldIndex) && teil.Felder.ContainsKey(FeldIndex) && t.AusTabelle && teil.AusTabelle && !Gleich(FeldIndex, t.Felder[FeldIndex][0].Wert, teil.Felder[FeldIndex][0].Wert)))
                : null;
            if (da is null)
            {
                _teile.Add(teil);
                return;
            }
            foreach (var (feld, werte) in teil.Felder)
            {
                werte.ForEach(w => da.Nimm(feld, w));
            }
        }

        private Anfragelesung Ergebnis(Mailkopf? kopf)
        {
            // Mehrere Werte ohne klaren Vorrang: keiner wird vorbelegt.
            static IReadOnlyList<Textwert> Geordnet(List<Textwert> werte) => werte.Count == 1 ? werte
                : [.. werte.OrderBy(w => w.Stufe).Select(w => w with { Stufe = Verlaesslichkeit.Unsicher, Hinweis = w.Hinweis is { } h && w.Stufe == Verlaesslichkeit.Unsicher ? h : "Die Nachricht nennt verschiedene Werte." })];
            var positionen = new List<Textposition>();
            foreach (var t in _teile)
            {
                var felder = t.Felder.ToDictionary(f => f.Key, f => Geordnet(f.Value), StringComparer.Ordinal);
                // Was die Teiletabelle nicht annähme, wird nur gezeigt, nicht eingetragen.
                var fehler = Positionsleser.Lesen(new(Erster(FeldNummer), Erster(FeldIndex), Erster(FeldBezeichnung), Erster(FeldWerkstoff), Erster(FeldOberflaeche), Erster(FeldGewicht), Erster(FeldMenge), null, Erster(FeldTermin), null, Erster(FeldSachnummer), Erster(FeldBemerkung)), heute).Fehler;
                string? Erster(string feld) => felder.GetValueOrDefault(feld)?[0].Wert;
                if (fehler.ContainsKey(FeldNummer) && t.Nummer is null)
                {
                    continue;
                }
                foreach (var (feld, meldung) in fehler)
                {
                    if (felder.TryGetValue(feld, out var werte))
                    {
                        felder[feld] = [.. werte.Select(w => w with { Stufe = Verlaesslichkeit.Unsicher, Hinweis = meldung })];
                    }
                }
                positionen.Add(new(felder));
            }
            return new(_kopf.ToDictionary(f => f.Key, f => f.Key == "firma" ? f.Value : Geordnet(f.Value), StringComparer.Ordinal), positionen, [.. _hinweise.Distinct().Take(12)]) { Absender = kopf?.AbsenderAdresse };
        }
    }

    [GeneratedRegex(@"(?<!\w)(?:(?<klar>(?:Ihre\s)?(?:unsere\s)?(?:Anfrage|RFQ|Inquiry|Enquiry|Request|Quotation request|Request for (?:quotation|quote|proposal)|Preisanfrage|Angebotsanfrage|BANF|Bestellanforderung)[\s\-]*(?:nummer|Nr\.?|No\.?|number|ID|#)\s*[:.]?|(?:RFQ|RFP|BANF|Anfragenummer|Belegnummer|Beleg-Nr\.?|Document|Vorgangsnummer|Vorgangs-Nr\.?|Unser Zeichen|Unsere Referenz|Our ref(?:erence)?\.?|Your reference for quotation)\s*(?:no\.?|nr\.?|#)?\s*[:.#]?|(?:Anfrage|Preisanfrage|Inquiry|Enquiry)\s*[:#])|(?<wort>Anfrage|Preisanfrage|Angebotsanfrage|Inquiry|Enquiry|Request for (?:quotation|quote)|Referenz|Reference|Ref\.?(?:\s?(?:no|nr)\.?)?|Vorgang|Aktenzeichen|(?<=^|\s)(?:Anfrage|Inquiry|Enquiry)\b[^.;:\d]{1,40}?\s(?:Nr\.?|No\.?|#|(?=20\d\d[\-/]\d{1,5}$)))\s*[:.#]?)\s*(?<nr>[A-Z0-9][A-Z0-9._/\-]{1,28}[A-Z0-9])(?![\w])|(?<kurz>(?<![\w\-])(?<nr>(?:RFQ|ANF|AF|INQ|ENQ|PA)[-_/]?\d[A-Z0-9._/\-]{2,24}[A-Z0-9])(?![\w]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Referenzform();

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}(\.\d{2,4})?$|^\d{4}-\d{2}-\d{2}$|^\d{1,2}/\d{1,2}/\d{2,4}$", RegexOptions.CultureInvariant)]
    private static partial Regex Datumswert();

    [GeneratedRegex(@"^\s*(Stück|Stk|Stck|pcs|pieces|Teile|parts|Positionen|items|mm\b|kg\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Stueckzahl();

    [GeneratedRegex(@"(Ihr|Ihre|your|letzte\w*|frühere\w*|alte\w*|previous|last|earlier)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeinRef();

    [GeneratedRegex(@"^\s*(Name|Titel|Title|Nr|No|Technologie)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NurKopf();

    [GeneratedRegex(@"jahr|annual|year|EAU", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Jahresspalte();

    [GeneratedRegex(@"^[\s|+\-=_]{4,}$", RegexOptions.CultureInvariant)]
    private static partial Regex Linie();

    /// <summary>Vergleich mit Früherem, kein Auftrag: „wie bei unserer Bestellung …“.</summary>
    [GeneratedRegex(@"^\s*(wie (bereits|zuletzt|bei)|vgl\.|zum vergleich|ersetzt|replaces|supersedes|nicht (mehr )?(benötigt|anbieten)|do not quote)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Verweis();

    /// <summary>„10/50/100“ ohne Einheit neben einer Teilenummer.</summary>
    [GeneratedRegex(@"(?<![\w.,/\-¤]|[x×Ø]\s?)([1-9]\d{0,5}(?:\s?/\s?[1-9]\d{0,5})+)(?![\w/.,]*\d|\s*(?:mm|cm|kg|x))", RegexOptions.CultureInvariant)]
    private static partial Regex Kurzmenge();

    /// <summary>„50 x Flansch“; „50 x 20“ ist ein Maß.</summary>
    [GeneratedRegex(@"(?<![\w.,/\-×]|x\s?)([1-9]\d{0,5})\s?x(?=\s+[A-Za-zÄÖÜ¤„])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Malmenge();

    [GeneratedRegex(@"\b(bitte|wir|uns|sie|please|we|you|benötigen|brauchen|senden|need|require|quote|anbieten|haben|sind|ist|are|is|will|werden|wird|gerne|möchten|would|liegt|beträgt|suchen|about|for)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SatzWort();

    [GeneratedRegex(@"(?<!\w)(Material|Werkstoff|alles?(?: teile)? (?:in|aus)|all(?: parts)? (?:in|made)|sämtliche|made (?:of|from))(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffwort();

    [GeneratedRegex(@"\b(alles?|sämtliche|all|beide|both|jeweils)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlleWort();

    [GeneratedRegex(@"^(menge|mengen|losgröße|losgrößen|staffel\w*|stückzahl\w*|quantit\w*|batch\w*|lot\w*|bedarf|jahresbedarf|preis\w*|losgröße\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mengenwort();

    [GeneratedRegex(@"(\bangebot\w*|offerte\w*|anbiet\w*|anzubieten|preis\w*|rückmeldung|rückantwort|antwort\w*|zurückmelden|abgabe\w*|einreich\w*|kalkulier\w*|quot\w*|\boffers?\b|pricing|prices?|submi\w+|reply|respond|response|feedback|bid|closing date|\bfrist\b|angebotsfrist)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fristwort();

    [GeneratedRegex(@"((?<!\w)(?:an)?liefer(?!zeit|ant|umfang|schein|programm|bar)\w*|geliefert|wunschtermin|bedarfstermin|(?<!\w)termin\s*:|eintreffen|bei uns|deliver\w*|ship\w*|requested date|on site|in house|arriv\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lieferwort();

    /// <summary>Sagt nur, dass etwas gebraucht wird; zählt, wenn kein deutlicheres Wort dabeisteht („Offer needed until …“).</summary>
    [GeneratedRegex(@"(benötig\w*|brauch\w*|gebraucht|need(?:ed|s)?|required?|due)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Bedarfswort();

    [GeneratedRegex(@"\b(bis|by|until|till|before|spätestens|no later than|latest|deadline|vor|zum)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Bis();

    /// <summary>„Ihr Angebot vom 12.01.“, „unser Telefonat am …“: ein Verweis, keine Frist.</summary>
    [GeneratedRegex(@"\b(vom|dated|of|telefonat\w*( (am|vom))?|gespräch\w*( (am|vom))?|besuch\w*( (am|vom))?|stand)\s*:?\s*$|^\s*(datum|date)\s*:?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Vergangen();
}
