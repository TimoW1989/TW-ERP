using System.Globalization;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>
/// Zufällige Folgen aus dem Alltag gegen eine eigene Nachrechnung, die vom Programm nur die angelegten Mengen kennt: Nach jedem Schritt ist geliefert plus eingeplant gleich bestellt, oder das Programm nennt genau die Abweichung.
/// Von selbst plant es nie mehr als bestellt, und solange niemand bewusst abweicht, stimmt die Menge oder es fragt. Ein Fehlschlag nennt Startwert und Schritte.
/// </summary>
public sealed class DeckungsfolgenTests
{
    private const int Folgen = 300;

    [Fact]
    public void Dreihundert_zufaellige_Folgen_verlieren_und_verdoppeln_kein_Stueck()
    {
        for (var startwert = 1; startwert <= Folgen; startwert++)
        {
            new Folge(startwert, nurKunde: startwert % 3 == 0).Laufen();
        }
    }

    /// <summary>Eine Zeile im Buch der Nachrechnung.</summary>
    private sealed class Los(string nummer, int? teil, int menge)
    {
        public string Nummer { get; } = nummer;

        /// <summary>null = von Hand.</summary>
        public int? Teil { get; } = teil;

        public int Menge { get; set; } = menge;

        public Fertigungsstatus Status { get; set; } = Fertigungsstatus.Angelegt;

        public int Hinaus { get; set; }

        public int? Gut { get; set; }

        public bool VomProgrammBeendet { get; set; }

        public bool Da => Status != Fertigungsstatus.Abgebrochen;

        public bool Offen => Da && Status != Fertigungsstatus.Abgeschlossen;

        // Was das Programm sich merkt; die Nachrechnung benutzt es nicht.
        public int Soll { get; set; } = menge;

        public int? Frage { get; set; }

        public decimal Ausgeliefert { get; set; }

        public IReadOnlyList<Versandstand> Versandt { get; set; } = [];

        public Deckung Deckung => new(Nummer, Teil is not null, Teil, Status, Menge, Soll, 0, Ausgeliefert, Versandt, Frage, Gut);
    }

    private sealed class Folge(int startwert, bool nurKunde)
    {
#pragma warning disable CA5394 // Kein Geheimnis: Der Zufall muss sich wiederholen lassen.
        private readonly Random _zufall = new(startwert);

        private readonly List<string> _schritte = [];
        private readonly List<Los> _lose = [];
        private readonly SortedDictionary<int, (int Bestellt, int Geliefert)> _teile = [];
        private int _nummer = 4000000;

        /// <summary>Jemand hat bewusst mehr oder weniger eingeplant als bestellt.</summary>
        private bool _bewusst;

        /// <summary>Seit dem letzten Abgleich ist etwas geliefert, vielleicht aus dem Lager: Bis zum nächsten steht nur der Hinweis da.</summary>
        private bool _nurHinweis;

        private int Wuerfeln(int von, int bis) => _zufall.Next(von, bis + 1);

        public void Laufen()
        {
            _teile[1] = (100, 0);
            if (startwert % 4 == 0)
            {
                _teile[2] = (Wuerfeln(2, 8) * 10, 0);
            }
            _schritte.Add($"bestellt {Bestellung()}");
            if (nurKunde || Wuerfeln(0, 2) > 0)
            {
                Automatik("Automatik");
            }
            var anzahl = Wuerfeln(8, 12);
            for (var i = 0; i < anzahl; i++)
            {
                Schritt();
                Pruefen();
            }
            // Zum Schluss alle Fragen bejahen.
            Automatik("Automatik");
            Pruefen();
            for (var i = 0; i < 20 && _lose.Find(a => a.Offen && a.Frage is not null) is { } a; i++)
            {
                Antworten(a, true);
                Automatik("Automatik");
                Pruefen();
            }
            Sicher(!_lose.Exists(a => a.Offen && a.Frage is not null), "Die Fragen hören nicht auf.");
            Sicher(_bewusst || Abweichung() == 0 || SchonFertig(), $"Ohne bewusste Abweichung bleiben {Abweichung()}.");
        }

        private string Bestellung() => string.Join(" + ", _teile.Values.Select(t => t.Bestellt.ToString(CultureInfo.InvariantCulture)));

        // ---- Nachrechnung ----

        private int Abweichung()
        {
            var noch = _teile.Values.Sum(t => Math.Max(0, t.Bestellt - t.Geliefert));
            var fertig = _teile.Values.All(t => t.Geliefert >= t.Bestellt);
            return _lose.Where(a => a.Da && (a.Offen || !fertig)).Sum(a => Math.Max(0, (a.Gut is { } gut ? Math.Min(gut, a.Menge) : a.Menge) - a.Hinaus)) - noch;
        }

        /// <summary>Der Kunde will weniger, als schon abgeschlossen ist, und nichts ist mehr offen: Daran ist nichts zu entscheiden, die Abweichung steht nur da.</summary>
        private bool SchonFertig() => Abweichung() > 0 && !_lose.Exists(a => a.Offen && a.Menge > a.Hinaus);

        private void Pruefen()
        {
            var ist = Abweichung();
            var r = Rechnung();
            Sicher(r.Abweichung == ist, $"Das Programm nennt {r.Abweichung}, richtig ist {ist}.");
            Sicher(_bewusst || _nurHinweis || ist + r.Fehlend.Sum(f => f.Rest) == 0m || SchonFertig() || _lose.Exists(a => a.Offen && a.Frage is not null), $"Es weicht um {ist} ab, ohne dass jemand gefragt wird.");
            Sicher(r.Fehlend.Sum(f => f.Rest) <= Math.Max(0, -Abweichung()) + _lose.Where(a => a.Gut is not null).Sum(a => Math.Max(0, a.Menge - a.Gut!.Value)) || _lose.Exists(a => a.Frage is not null) || _bewusst || _nurHinweis, "Es fehlt angeblich mehr, als fehlt.");
        }

        private void Sicher(bool stimmt, string was) => Assert.True(stimmt, $"Startwert {startwert}: {was}\n{string.Join("\n", _schritte)}\nStand: {string.Join(", ", _lose.Select(a => $"{a.Nummer} {(a.Teil is { } t ? $"Teil {t}" : "Hand")} {a.Menge} {a.Status} Soll {a.Soll} Frage {a.Frage?.ToString(CultureInfo.InvariantCulture) ?? "-"} hinaus {a.Hinaus}"))}");

        // ---- Programm ----

        private Deckungsrechnung Rechnung(string? neu = null, string? geaendert = null) =>
            new(_teile.Select(t => new Teilbedarf(t.Key, t.Value.Bestellt, t.Value.Geliefert, t.Value.Geliefert >= t.Value.Bestellt)), _lose.Select(a => a.Deckung), neu, geaendert);

        private Deckungsrechnung Abgleichen(string? neu = null, string? geaendert = null)
        {
            var vorher = Abweichung();
            _nurHinweis = false;
            var r = Rechnung(neu, geaendert);
            foreach (var a in _lose.Where(a => a.Da))
            {
                var s = r.Schritte[a.Nummer];
                Sicher(s.Menge is null || (a.Teil is not null && a.Status == Fertigungsstatus.Angelegt), $"{a.Nummer} ändert sich ohne Frage.");
                if (s.Menge == 0)
                {
                    (a.Status, a.VomProgrammBeendet) = (Fertigungsstatus.Abgebrochen, true);
                }
                (a.Menge, a.Soll, a.Frage, a.Ausgeliefert, a.Versandt) = (s.Menge is > 0 and var m ? m : a.Menge, s.Soll, a.Offen ? s.Frage : null, s.Ausgeliefert, r.Versandt);
            }
            Sicher(Abweichung() <= Math.Max(0, vorher), $"Von selbst sind jetzt {Abweichung()} zu viel, vorher {vorher}.");
            // Was an einem abgeschlossenen misslang, ersetzt das Programm nicht; so viel darf offen bleiben. Bei zweien kann einer fehlen, während der andere kleiner wird.
            Sicher(_teile.Count > 1 || Abweichung() >= Math.Min(0, vorher) - _lose.Sum(a => a.Gut is { } gut ? Math.Max(0, a.Menge - gut) : 0), $"Von selbst sind jetzt {-Abweichung()} zu wenig, vorher {vorher}.");
            return r;
        }

        private void Automatik(string name, bool mensch = false)
        {
            if (name.Length > 0)
            {
                _schritte.Add(name);
            }
            var vorher = Abweichung();
            var r = Abgleichen();
            foreach (var f in r.Fehlend.Where(f => mensch || !_lose.Exists(a => a.Teil == f.Nummer && !a.Da && !a.VomProgrammBeendet)))
            {
                _lose.Add(new((++_nummer).ToString(CultureInfo.InvariantCulture), f.Nummer, (int)Math.Ceiling(f.Rest)) { Versandt = r.Versandt });
            }
            Sicher(Abweichung() <= Math.Max(0, vorher), $"Von selbst sind jetzt {Abweichung()} zu viel, vorher {vorher}.");
        }

        /// <summary>Vor jedem Eingriff eines Menschen: Eine Lieferung selbst meldet dem Programm nichts.</summary>
        private void Festhalten()
        {
            var r = Rechnung();
            foreach (var a in _lose.Where(a => a.Da))
            {
                (a.Ausgeliefert, a.Versandt) = (r.Schritte[a.Nummer].Ausgeliefert, r.Versandt);
            }
        }

        // ---- Schritte ----

        private Los? Eines(Func<Los, bool> welche) => _lose.Where(welche).ToList() is { Count: > 0 } l ? l[Wuerfeln(0, l.Count - 1)] : null;

        private void Schritt()
        {
            switch (Wuerfeln(1, nurKunde ? 9 : 16))
            {
                case 1 or 2 or 3:
                    var teil = _teile.Keys.ElementAt(Wuerfeln(0, _teile.Count - 1));
                    var menge = Math.Max(_teile[teil].Geliefert, Wuerfeln(1, 10) == 1 ? 0 : Wuerfeln(2, 16) * 10);
                    _teile[teil] = (menge, _teile[teil].Geliefert);
                    Automatik($"Kunde ändert Teil {teil} auf {menge}");
                    break;
                case 4 or 5:
                    Liefern();
                    break;
                case 6 or 7:
                    if (Eines(a => a.Status == Fertigungsstatus.Angelegt && a.Frage is null) is { } frei)
                    {
                        _schritte.Add($"{frei.Nummer} freigeben");
                        var bisher = frei.Menge;
                        Abgleichen();
                        // Braucht der Kunde inzwischen eine andere Menge, geht er nicht hinaus.
                        if (frei.Status == Fertigungsstatus.Angelegt && frei.Frage is null && frei.Menge == bisher)
                        {
                            Sicher(_bewusst || Abweichung() <= 0 || _lose.Exists(a => a.Offen && a.Frage is not null) || SchonFertig(), $"{frei.Nummer} geht hinaus, obwohl {Abweichung()} zu viel eingeplant sind.");
                            frei.Status = Fertigungsstatus.Freigegeben;
                        }
                    }
                    break;
                case 8:
                    if (Eines(a => a.Offen && a.Frage is not null) is { } gefragt)
                    {
                        Antworten(gefragt, nurKunde || Wuerfeln(0, 1) == 1);
                    }
                    break;
                case 9 when !nurKunde && Eines(a => a.Status == Fertigungsstatus.Freigegeben && a.Frage is null) is { } fertig:
                    fertig.Gut = Wuerfeln(0, 2) == 0 ? Math.Max(fertig.Hinaus, fertig.Menge - Wuerfeln(1, 5)) : fertig.Menge + Wuerfeln(0, 2);
                    _bewusst |= fertig.Gut < fertig.Menge;
                    _schritte.Add($"{fertig.Nummer} abschließen mit {fertig.Gut} gut");
                    fertig.Status = Fertigungsstatus.Abgeschlossen;
                    break;
                case 9 or 10:
                    Automatik("Automatik");
                    break;
                case 11 or 12:
                    VonHand();
                    break;
                case 13 or 14:
                    if (Eines(a => a.Offen) is { } a)
                    {
                        Aendern(a, Math.Max(1, a.Menge + (Wuerfeln(-4, 4) * 5)));
                    }
                    break;
                case 15:
                    if (Eines(a => a.Offen) is { } weg)
                    {
                        _schritte.Add($"{weg.Nummer} abbrechen");
                        Festhalten();
                        weg.Status = Fertigungsstatus.Abgebrochen;
                        weg.Frage = null;
                        _bewusst = true;
                        Abgleichen();
                    }
                    break;
                default:
                    Automatik("Alle fehlenden anlegen", mensch: true);
                    break;
            }
        }

        private void Liefern()
        {
            var teil = _teile.Keys.ElementAt(Wuerfeln(0, _teile.Count - 1));
            var (bestellt, geliefert) = _teile[teil];
            var menge = Math.Min(bestellt - geliefert, Wuerfeln(1, 6) * 10);
            if (menge <= 0)
            {
                return;
            }
            _teile[teil] = (bestellt, geliefert + menge);
            var rest = menge;
            foreach (var a in _lose.Where(a => a.Da && a.Status != Fertigungsstatus.Angelegt && (a.Teil is null || a.Teil == teil)))
            {
                var stueck = Math.Min(rest, Math.Max(0, a.Menge - a.Hinaus));
                a.Hinaus += stueck;
                rest -= stueck;
            }
            _nurHinweis = true;
            _schritte.Add($"{menge} zu Teil {teil} geliefert, davon {rest} aus dem Lager");
            if (_teile.Count > 1)
            {
                // Von Hand Angelegtes liefert zu jeder Teillieferung; hier zählt, was zuerst hinausging.
                Festhalten();
            }
        }

        private void Antworten(Los a, bool ja)
        {
            _schritte.Add($"{a.Nummer}: Frage nach {a.Frage} {(ja ? "übernommen" : "abgelehnt")}");
            Festhalten();
            a.Soll = a.Frage!.Value;
            a.Frage = null;
            if (!ja)
            {
                _bewusst = true;
            }
            else if (a.Soll == 0)
            {
                (a.Status, a.VomProgrammBeendet) = (Fertigungsstatus.Abgebrochen, true);
            }
            else
            {
                a.Menge = a.Soll;
            }
        }

        private void VonHand()
        {
            var fehlt = Math.Max(0, -Abweichung());
            var menge = fehlt > 0 && Wuerfeln(0, 2) > 0 ? Math.Max(1, fehlt - (Wuerfeln(0, 3) * 10)) : Wuerfeln(1, 8) * 10;
            _bewusst |= menge > fehlt;
            var neu = new Los((++_nummer).ToString(CultureInfo.InvariantCulture), null, menge);
            _schritte.Add($"{neu.Nummer}: {menge} von Hand");
            var ohne = Rechnung();
            neu.Versandt = ohne.Versandt;
            _lose.Add(neu);
            neu.Soll = menge - Deckungsrechnung.Zusatz(menge, ohne, Rechnung());
            Abgleichen(neu: neu.Nummer);
            // Fehlt noch etwas, füllt es die Automatik beim nächsten Ereignis auf.
            Automatik("");
        }

        private void Aendern(Los a, int menge)
        {
            _schritte.Add($"{a.Nummer}: {a.Menge} auf {menge} von Hand geändert");
            _bewusst = true;
            Festhalten();
            var vorher = a.Menge;
            a.Menge = menge;
            if (a.Teil is null)
            {
                a.Soll = Deckungsrechnung.SollVonHand(vorher, a.Soll, menge);
                Abgleichen(geaendert: menge == vorher ? null : a.Nummer);
            }
            else
            {
                Abgleichen();
            }
        }
#pragma warning restore CA5394
    }
}
