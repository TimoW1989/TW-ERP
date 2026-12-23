namespace TwErp.Druck.Contracts;

/// <summary>Pflichtangaben, die vom Beleg selbst kommen und nicht aus den Firmendaten. Welche Belegart welche braucht, steht in der Prüfliste (OX02).</summary>
public enum Belegpflicht
{
    /// <summary>Tag oder Zeitraum der Lieferung oder Leistung.</summary>
    Leistungszeitpunkt,

    /// <summary>Entgelt, Steuersatz und Steuerbetrag je Satz oder der Grund der Steuerbefreiung; steht unter der Summe.</summary>
    Steuerausweis,

    /// <summary>Nummer und Datum der Rechnung, auf die sich Gutschrift oder Mahnung bezieht.</summary>
    Rechnungsbezug,
}

/// <param name="Wert">Fertiger Text in der Sprache des Belegs, höchstens 200 Zeichen.</param>
public sealed record Pflichtangabe(Belegpflicht Art, string Wert);

/// <summary>Pflichtangabe, ohne die es keinen endgültigen Beleg gibt.</summary>
/// <param name="Grundlage">Woraus die Pflicht folgt, z. B. „§ 35a GmbHG“.</param>
/// <param name="Sprungziel">Adresse der Pflegeseite mit dem Feld (<c>#/t/OX02?feld=…</c>); null, wenn die Angabe am Beleg fehlt.</param>
public sealed record FehlendeAngabe(string Bezeichnung, string Grundlage, string? Sprungziel);
