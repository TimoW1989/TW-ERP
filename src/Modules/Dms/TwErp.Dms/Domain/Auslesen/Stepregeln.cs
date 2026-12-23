using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>
/// Vorschläge aus dem Kopf einer STEP-Datei. Der Produktsatz trägt oft die Zeichnungsnummer, aber ebenso oft einen Dateinamen oder eine
/// interne Kennung; deshalb gilt eine Nummer daraus höchstens als wahrscheinlich.
/// </summary>
internal static class Stepregeln
{
    public static Ausleseergebnis Auswerten(Rohstep step, string dateiname)
    {
        var angaben = new Stepangaben(step.Einheit, step.Dateiname, step.Schema, step.Produkte);
        var hinweise = new List<string> { "Aus STEP werden nur Namen und Einheit gelesen, keine Maße, kein Volumen und kein Gewicht." };
        if (step.Produkte.Count > 2)
        {
            hinweise.Add("Die Datei enthält mehrere Teile (Baugruppe).");
        }
        var nummern = step.Produkte.Select(Ohneendung).Select(p => Feldregeln.Pruefen(Zeichnungsfeld.Zeichnungsnummer, p)).Where(b => b.Guete == Wertguete.Gut).DistinctBy(b => b.Wert).ToList();
        var felder = Enum.GetValues<Zeichnungsfeld>().Select(f => new Feldergebnis(f, Feldstand.NichtGefunden, null, [])).ToList();
        if (nummern.Count > 0)
        {
            var werte = nummern.Take(4).Select(n =>
            {
                var bestaetigt = nummern.Count == 1 && Dateinamensquelle.Nummer(dateiname, n.Wert) == Namensbefund.Bestaetigt;
                return new Feldwert(n.Wert, bestaetigt ? Verlaesslichkeit.Wahrscheinlich : Verlaesslichkeit.Unsicher, Angabenherkunft.Step, null, "Name des Modells, nicht aus einem Schriftfeld.");
            }).ToList();
            felder[(int)Zeichnungsfeld.Zeichnungsnummer] = new(Zeichnungsfeld.Zeichnungsnummer, Feldstand.Gelesen, werte[0], werte[1..]);
            if (nummern[0].Index is { } index)
            {
                felder[(int)Zeichnungsfeld.Index] = new(Zeichnungsfeld.Index, Feldstand.Gelesen, new(index, Verlaesslichkeit.Unsicher, Angabenherkunft.Step, null, "Name des Modells, nicht aus einem Schriftfeld."), []);
            }
        }
        return new(Auslesestand.Gelesen, null, 0, felder, null, angaben, hinweise);
    }

    private static string Ohneendung(string produkt) => Path.GetExtension(produkt).ToLowerInvariant() is ".step" or ".stp" or ".prt" or ".sldprt" or ".ipt" or ".asm" or ".iam" ? Path.GetFileNameWithoutExtension(produkt) : produkt;
}
