using System.Text.Json.Serialization;
using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Contracts;

/// <summary>Wofür ein Preis gilt. Ein Kunde kann für dasselbe Halbzeug beide haben, sie werden nie vermischt.</summary>
public enum Preisart
{
    /// <summary>Verkauf der Ware.</summary>
    Verkauf,

    /// <summary>Material, das in der Bearbeitung eingesetzt wird. Diese Preise liefert nur <see cref="IEinsatzpreisAuskunft"/>; die Preisauskunft antwortet mit „kein Preis“.</summary>
    Einsatzmaterial,
}

/// <summary>Quelle eines Preises, in der Reihenfolge des Vorrangs: Die frühere gewinnt immer, auch wenn sie teurer ist.</summary>
public enum Preisquelle
{
    /// <summary>Einzelvereinbarung zu Kunde, Artikel und Index (<see cref="IPreisvereinbarung"/>).</summary>
    Vereinbarung,
    KundeArtikel,
    KundePreisgruppe,
    StandardArtikel,
    StandardPreisgruppe,
}

public enum Preishinweisart
{
    /// <summary>Das Preisblatt des Kunden ist abgelaufen; der Text sagt, was stattdessen gilt.</summary>
    KundenblattAbgelaufen,

    /// <summary>Ein Preis mit geringerem Vorrang (Kundenblatt, Standard) wäre niedriger als der gefundene; er gilt nicht.</summary>
    StandardGuenstiger,

    /// <summary>Die Liste hat eine andere Währung als der Kunde; umgerechnet wird nicht.</summary>
    Waehrung,

    /// <summary>Der gerundete Preis verändert den Positionswert spürbar; besser je 100 oder 1.000 anfragen.</summary>
    Rundung,

    /// <summary>Der gefragte Kundensatz ist durch einen anderen ersetzt.</summary>
    KundeErsetzt,

    /// <summary>Der Mindestpreis der Preiszeile hebt den Positionswert an.</summary>
    Mindestpreis,

    /// <summary>Die gewünschte Stärke entsteht durch Hobeln aus einer dickeren Platte; bezahlt wird deren Dicke.</summary>
    Zwischenstaerke,

    /// <summary>So viel Abtrag, dass eine eigene Pressung günstiger sein kann.</summary>
    AbtragGross,

    /// <summary>Der Zuschnitt ist größer als die Platte.</summary>
    Plattenformat,

    /// <summary>Ein Zuschlag oder der Mindestauftragswert ließ sich nicht rechnen (Gewicht, Währung oder Recht fehlt); der Text sagt, was fehlt.</summary>
    ZuschlagFehlt,

    /// <summary>Der Kunde will kein Rezyklat, die Ware ist aber welches (oder es steht nicht fest); der Text nennt die passende Neuware. Warnung, keine Sperre.</summary>
    RezyklatVorgabe,

    /// <summary>Es gibt eine Vereinbarung zum Artikel, sie gilt hier aber nicht: abgelaufen, anderer Index oder zu kleine Menge.</summary>
    VereinbarungGiltNicht,

    /// <summary>Gehobelt, aber mit anderer Dickentoleranz als der Vorgabe, und niemand hat die Dicke der Platte festgelegt: Der Preis gilt für die übliche Platte (<see cref="Zuschnittangabe.Dickenwahl"/>).</summary>
    AusgangsdickePruefen,
}

/// <summary>
/// Zuschnitt nach Maß: kein eigener Artikel, sondern eine Position auf der Platte, aus der er entsteht. Bezahlt wird das Gewicht mit der Dicke dieser Platte, auch
/// wenn sie danach dünner gehobelt wird. Die Platte ist der Artikel der Anfrage; ohne ihn sucht die Auskunft sie nach Werkstoff, Sorte und Farbe.
/// </summary>
/// <param name="StaerkeMm">Gewünschte Dicke; null = Dicke der Platte. Gibt es keine solche Platte, gilt die nächstdickere, die nicht pressblank ist.</param>
/// <param name="AusgangsdickeMm">Dicke der Platte vorgeben; nur ohne Artikel.</param>
/// <param name="TeileJeZuschnitt">Teile, die aus einem Zuschnitt entstehen. Die Menge der Anfrage zählt dann Teile, bezahlt werden ganze Zuschnitte.</param>
/// <param name="Oberflaeche">„Gehobelt“ oder „Pressblank“, eigene Artikel mit eigenem Preis. null ist nur erlaubt, wenn sich die Oberfläche ergibt; kommt beides infrage, fragt die Auskunft nach.</param>
/// <param name="DickentoleranzMm">Zulässige Abweichung der Dicke nach oben, ohne <paramref name="DickentoleranzMinusMm"/> auch nach unten; null = Vorgabe der Oberfläche.</param>
/// <param name="Kante">„Saegerau“, „Gefast“ oder „Gehobelt“; null = nicht vereinbart.</param>
/// <param name="DickentoleranzMinusMm">Andere Abweichung nach unten, ohne Vorzeichen.</param>
/// <param name="Rezyklat">„Neuware“ oder „Rezyklat“, wenn es jemand ausdrücklich verlangt; null = wie die Platte. Bindend: Gibt es keine solche Platte, gibt es keinen Preis, sondern den Grund und, wenn möglich,
/// eine andere Platte (<see cref="Preisergebnis.Vorschlag"/>).</param>
public sealed record Zuschnittanfrage(decimal LaengeMm, decimal BreiteMm, decimal? StaerkeMm = null, decimal? AusgangsdickeMm = null, int TeileJeZuschnitt = 1, string? Werkstoff = null, string? Sorte = null,
    string? Farbe = null, string? Oberflaeche = null, decimal? DickentoleranzMm = null, string? Kante = null, decimal? DickentoleranzMinusMm = null, string? Rezyklat = null);

/// <summary>Frage nach dem Verkaufspreis einer Position.</summary>
/// <param name="Stichtag">Tag, der den Preis bestimmt; den legt der Beleg fest (Angebotsdatum, Bestelleingang). Die Auskunft liest keine Uhr.</param>
/// <param name="Menge">Menge der ganzen Position; danach richtet sich die Staffel.</param>
/// <param name="Artikel">Artikelnummer; beim Zuschnitt die der Platte oder null.</param>
/// <param name="Kunde">Partnernummer; null = Standardpreis.</param>
/// <param name="Index">Zeichnungsindex; Preise, die für einen Index vereinbart sind, gelten nur für ihn.</param>
/// <param name="Preismenge">Preis je so viele Einheiten der Menge, z. B. 100; null = wie in der Liste, sonst 1.</param>
/// <param name="Zuschnitt">Zuschnitt nach Maß; die Menge steht dann in ganzen Stück.</param>
public sealed record Preisanfrage(DateOnly Stichtag, Menge Menge, string? Artikel, string? Kunde = null, string? Index = null, decimal? Preismenge = null, Preisart Preisart = Preisart.Verkauf,
    Zuschnittanfrage? Zuschnitt = null);

/// <summary>Woher ein Preis kommt; der Beleg speichert das als Stand von damals.</summary>
/// <param name="Liste">Nummer der Preisliste.</param>
/// <param name="Zeile">Nummer der Zeile in dieser Version.</param>
/// <param name="AbMenge">Erreichte Staffelstufe in <paramref name="Basis"/>.</param>
/// <param name="Listenpreis">Preis der Stufe, wie er in der Liste steht: je <paramref name="Listenpreismenge"/> <paramref name="Basis"/>.</param>
/// <param name="Text">Lesbar, z. B. „Kundenblatt 500001/1, Zeile 2, Stufe ab 100 kg, gültig bis 30.06.2027“.</param>
public sealed record Preisherkunft(Preisquelle Quelle, string Liste, int Version, int Zeile, decimal AbMenge, string Basis, decimal Listenpreis, decimal Listenpreismenge, DateOnly GueltigAb,
    DateOnly? GueltigBis, string Text);

/// <summary>Gefundener Preis.</summary>
/// <param name="Betrag">Gerundeter Preis je <paramref name="Preismenge"/> <paramref name="Einheit"/>; größer als 0.</param>
/// <param name="Ungerundet">Vor dem Runden, zum Nachvollziehen.</param>
/// <param name="Positionswert"><c>Betrag × Menge ÷ Preismenge</c>, auf Cent, mindestens <paramref name="Mindestpreis"/>. Beim Zuschnitt ist die Menge die der Zuschnitte, nicht der Teile.</param>
/// <param name="GewichtKg">Berechnetes Gewicht der ganzen Position, bei gehobelten Zuschnitten das vor dem Hobeln; null, wenn der Artikel keines hat.</param>
/// <param name="Mindestpreis">Gesetzt, wenn er den Positionswert angehoben hat.</param>
public sealed record Preisangabe(decimal Betrag, decimal Ungerundet, decimal Preismenge, string Einheit, string Waehrung, decimal Positionswert, decimal? GewichtKg, Preisherkunft Herkunft,
    decimal? Mindestpreis = null);

/// <summary>Wie der Zuschnitt entsteht; steht neben dem Preis, damit der Aufwand sichtbar ist.</summary>
/// <param name="Platte">Artikelnummer der Platte; null, wenn nur ihre Dicke vorgegeben war.</param>
/// <param name="AbtragMm">Ausgangsdicke − Stärke, auf beide Seiten verteilt; 0 = nicht gehobelt.</param>
/// <param name="Zuschnitte">Ganze Zuschnitte: Teile ÷ Teile je Zuschnitt, aufgerundet.</param>
/// <param name="FreiePlaetze">Teile, die aus den Zuschnitten noch zusätzlich entstehen könnten.</param>
/// <param name="FertiggewichtKg">Gewicht aller Zuschnitte nach dem Hobeln.</param>
/// <param name="WertJeTeil">Positionswert ÷ Teile, ungerundet, nur zur Information.</param>
public sealed record Zuschnittangabe(string? Platte, decimal AusgangsdickeMm, decimal StaerkeMm, decimal AbtragMm, int Zuschnitte, int TeileJeZuschnitt, int FreiePlaetze, decimal KgJeZuschnitt, decimal FertiggewichtKg,
    decimal? WertJeTeil)
{
    /// <summary>Nur bei abweichender Toleranz: die übliche Dicke der Platte, die nächste vorhandene darüber und die vorgegebene. Leer = nichts zu entscheiden.</summary>
    public IReadOnlyList<decimal> Dickenwahl { get; init; } = [];
}

/// <summary>
/// Was geliefert wird, so genau, wie es auf einem Beleg stehen muss. Für Zuschnitte nach Maß und Standardzuschnitte. Ein leeres Feld heißt „nicht festgelegt“, nie „Regelfall“; der Beleg
/// lässt es sichtbar offen oder fragt nach.
/// </summary>
/// <param name="Rezyklat">Neuware, Rezyklat oder Mahlgut; null, wenn nur die Dicke der Platte vorgegeben war.</param>
/// <param name="StaerkeMm">Endmaß nach dem Hobeln.</param>
/// <param name="Oberflaeche">„Gehobelt“ oder „Pressblank“; bei Platten immer gesetzt, null nur bei Blech. Eine Zwischenstärke ist immer gehobelt.</param>
/// <param name="Kante">„Saegerau“, „Gefast“ oder „Gehobelt“.</param>
/// <param name="Stueck">Gelieferte Zuschnitte; bei mehreren Teilen je Zuschnitt nicht die Teile.</param>
/// <param name="KgJeStueck">Gewicht nach dem Hobeln. Bezahlt wird das davor (<see cref="Zuschnittangabe.KgJeZuschnitt"/>).</param>
/// <param name="Text">Alles, was feststeht, in einer Zeile: „PE1000 REIN natur, Neuware, 1.000 × 500 × 18 ± 0,2 mm, gehobelt, Kanten gefast“.</param>
public sealed record Zuschnittware(string Werkstoff, string? Sorte, string? Farbe, string? Rezyklat, decimal LaengeMm, decimal BreiteMm, decimal StaerkeMm, decimal? DickentoleranzMm, string? Oberflaeche,
    string? Kante, decimal Stueck, decimal FlaecheJeStueckM2, decimal KgJeStueck, string Text)
{
    /// <summary>Abweichung nach unten, wenn sie anders ist als die nach oben.</summary>
    public decimal? DickentoleranzMinusMm { get; init; }

    /// <summary>Norm für Länge und Breite, z. B. „DIN ISO 2768-m“.</summary>
    public string? LaengeBreiteNorm { get; init; }
}

/// <param name="Warnung">Der Benutzer muss den Hinweis sehen; sonst genügt es, ihn anzubieten.</param>
public sealed record Preishinweis(Preishinweisart Art, string Text, bool Warnung);

/// <summary>Ein Schritt des Rechenwegs, z. B. „Preis je Stk“ · „6,80 € je kg × 11,625 kg“ · „79,05 €“.</summary>
public sealed record Preisschritt(string Bezeichnung, string Rechnung, string Ergebnis);

/// <summary>Antwort: genau ein Preis oder der Grund, warum es keinen gibt. 0 ist nie ein Ergebnis.</summary>
/// <param name="KeinPreis">Grund in Klartext; null, wenn <paramref name="Preis"/> gesetzt ist.</param>
/// <param name="Zuschnitt">Nur beim Zuschnitt nach Maß.</param>
/// <param name="Ware">Material, Endmaß und Oberfläche für die Belegposition; bei Zuschnitten nach Maß und Standardzuschnitten.</param>
/// <param name="Position">Was <see cref="IPreisAuskunft.BelegregelnAsync"/> über diese Position wissen muss; der Beleg setzt Nummer und, nach einem Nachlass, den Wert.</param>
public sealed record Preisergebnis(Preisangabe? Preis, string? KeinPreis, IReadOnlyList<Preishinweis> Hinweise, IReadOnlyList<Preisschritt> Rechenweg, Zuschnittangabe? Zuschnitt = null,
    Belegposition? Position = null, Zuschnittware? Ware = null)
{
    /// <summary>Platte, die eine unerfüllbare Vorgabe (Neuware oder Regenerat) erfüllt; mit ihren Werten gefragt, gibt es einen Preis. Nur ohne Preis.</summary>
    public Plattenvorschlag? Vorschlag { get; init; }

    /// <summary>Nur wenn der Preis aus einer Preisvereinbarung stammt: wer sie angelegt hat und was ohne sie gälte. Für die Freigabe im Beleg, nicht für die Anzeige.</summary>
    [JsonIgnore]
    public Vereinbarungsvergleich? Vereinbarung { get; init; }
}

/// <param name="Von">Anmeldename dessen, der sie angelegt hat.</param>
/// <param name="AusAngebot">Aus einem angenommenen Angebot übernommen, nicht von Hand angelegt.</param>
/// <param name="Standard">Standardpreis für dieselbe Anfrage und Preismenge; null = es gibt keinen.</param>
/// <param name="Geprueft">Am Standardpreis gemessen und innerhalb der Grenze, oder von einer zweiten Person freigegeben: ein ordentlich gefundener Preis. false, wenn es keinen Standardpreis zum Vergleichen gab.</param>
public sealed record Vereinbarungsvergleich(string Nummer, string Von, bool AusAngebot, Preisangabe? Standard, bool Geprueft);

/// <summary>Andere Platte desselben Werkstoffs, auf die der Zuschnitt passt. Gewählt wird sie erst, wenn der Benutzer sie übernimmt.</summary>
/// <param name="Rezyklat">„Neuware“ oder „Rezyklat“.</param>
public sealed record Plattenvorschlag(string Platte, string Bezeichnung, decimal DickeMm, string? Sorte, string? Farbe, string? Rezyklat);

/// <summary>Material einer Position, nach dem Zuschläge je Preisgruppe gelten.</summary>
/// <param name="DickeMm">Dicke der Platte vor dem Hobeln.</param>
public sealed record Belegmaterial(string Werkstoff, string? Sorte, string Form, string? Farbe, string? Oberflaeche, decimal? DickeMm);

/// <summary>Warenposition eines Belegs. Einmalkosten, Texte und Zuschläge gehören nicht dazu.</summary>
/// <param name="Nr">Nummer im Beleg, eindeutig; Zuschläge je Position nennen sie.</param>
/// <param name="GewichtKg">Berechnetes Gewicht der ganzen Position; null = unbekannt.</param>
/// <param name="Material">null bei kalkulierten Teilen und Artikeln ohne Werkstoff: Für sie gilt kein Materialteuerungszuschlag.</param>
/// <param name="Zuschnitte">Zahl der Zuschnitte, für die Zuschnitt- und Hobelpauschale; 0 = kein Zuschnitt oder ein eigener Stückpreis, der alles enthält.</param>
public sealed record Belegposition(int Nr, decimal Positionswert, decimal? GewichtKg = null, Belegmaterial? Material = null, decimal Zuschnitte = 0m, bool Gehobelt = false)
{
    /// <summary>
    /// Nur intern: größere Mengen, die für sich weniger kosten, aufsteigend, je Staffelstufe höchstens eine. <see cref="IPreisAuskunft.BelegregelnAsync"/> prüft sie am ganzen Beleg;
    /// angezeigt wird nur, was in <see cref="Belegregeln.Mengenvorteile"/> steht. Ändert der Beleg den Positionswert (Nachlass, eigener Preis), rechnet er sie mit um oder leert sie;
    /// Einträge, die nicht zum Positionswert passen, zählen nicht.
    /// </summary>
    public IReadOnlyList<Mengenvorteil> Groessere { get; init; } = [];
}

/// <summary>
/// Nur intern, ein Hinweis für den Vertrieb: Eine größere Menge kostet insgesamt weniger als die gefragte. Gehört nie in eine Belegzeile, den Rechenweg eines Dokuments oder ein PDF.
/// Sehen darf ihn, wer den Verkaufspreis des Kunden sehen darf. Die Menge ändert nur der Benutzer.
/// </summary>
/// <param name="Position">Nummer der Position im Beleg.</param>
/// <param name="Menge">Kleinste solche Menge in der Einheit der Anfrage, bei gezählten Einheiten ganz; beim Zuschnitt in Teilen.</param>
/// <param name="Gesamtpreis">Positionswert bei dieser Menge, vor Zuschlägen und Mindestauftragswert.</param>
/// <param name="Ersparnis">Positionswert der gefragten Menge − <paramref name="Gesamtpreis"/>.</param>
/// <param name="GewichtKg">Gewicht bei dieser Menge, wie <see cref="Belegposition.GewichtKg"/>.</param>
/// <param name="Zuschnitte">Zuschnitte bei dieser Menge, wie <see cref="Belegposition.Zuschnitte"/>.</param>
public sealed record Mengenvorteil(int Position, decimal Menge, string Einheit, decimal Gesamtpreis, decimal Ersparnis, string Waehrung, decimal? GewichtKg, decimal Zuschnitte);

/// <param name="Stichtag">Derselbe wie für die Preise des Belegs.</param>
/// <param name="Kunde">Partnernummer; ohne sie gibt es keinen Mindestauftragswert.</param>
public sealed record Beleganfrage(DateOnly Stichtag, IReadOnlyList<Belegposition> Positionen, string? Kunde = null, string Waehrung = "EUR");

public enum Zuschlagsart
{
    /// <summary>Je kg oder in % auf den Materialpreis, je Preisgruppe.</summary>
    Materialteuerung,

    /// <summary>In % auf den Warenwert oder je kg, einmal je Beleg.</summary>
    Energie,

    /// <summary>Ohne Regel ist Hobeln im Preis enthalten.</summary>
    Hobelpauschale,

    /// <summary>Ohne Regel ist das Sägen im Preis enthalten.</summary>
    Zuschnittpauschale,

    /// <summary>Hebt einen Beleg unter dem Mindestauftragswert des Kunden an.</summary>
    Mindermenge,
}

/// <summary>Zeile, die der Beleg zusätzlich zu den Warenpositionen ausweist.</summary>
/// <param name="Betrag">Auf Cent, größer als 0.</param>
/// <param name="Position">Position, zu der sie gehört; null = ganzer Beleg.</param>
public sealed record Zuschlagszeile(Zuschlagsart Art, string Bezeichnung, string Rechnung, decimal Betrag, int? Position);

/// <param name="Warenwert">Summe der Positionswerte ohne Zuschläge; an ihm misst sich der Mindestauftragswert.</param>
/// <param name="Summe">Netto: Warenwert und alle Zeilen.</param>
public sealed record Belegregeln(IReadOnlyList<Zuschlagszeile> Zeilen, decimal Warenwert, decimal Summe, IReadOnlyList<Preishinweis> Hinweise)
{
    /// <summary>
    /// Nur intern, nie auf dem Dokument: je Position höchstens die kleinste größere Menge, mit der dieser Beleg samt Zuschlägen und Mindestauftragswert weniger kostet. Hebt das Auffüllen den
    /// Vorteil auf, fehlt sie.
    /// </summary>
    public IReadOnlyList<Mengenvorteil> Mengenvorteile { get; init; } = [];

    /// <summary>
    /// Die Regeln hinter den Zeilen, ohne Bezug auf eine Menge: Ein Staffelangebot hat keine Summe und nennt sie als Text. Auch Regeln, deren Betrag sich nicht rechnen ließ.
    /// </summary>
    public IReadOnlyList<Zuschlagssatz> Saetze { get; init; } = [];

    /// <summary>Gilt für diesen Beleg, auch wenn der Warenwert darüber liegt; null = keiner oder ohne Kunde. Sichtbar nur wie die Zeile „Mindermengenzuschlag“.</summary>
    public Mindestauftragssatz? Mindestauftragswert { get; init; }
}

/// <summary>Worauf sich ein Zuschlag bezieht.</summary>
public enum Zuschlagsbezug
{
    /// <summary>€ je kg.</summary>
    JeKg,
    Prozent,

    /// <summary>€ je Zuschnitt.</summary>
    JeStueck,

    /// <summary>€ einmal je Position.</summary>
    JePosition,
}

/// <summary>Angewandte Zuschlagsregel.</summary>
/// <param name="Wert">In € oder %, größer als 0.</param>
/// <param name="Position">Position, für die sie gilt; null = ganzer Beleg.</param>
public sealed record Zuschlagssatz(Zuschlagsart Art, string Bezeichnung, Zuschlagsbezug Bezug, decimal Wert, int? Position);

/// <param name="BetragEuro">Netto, größer als 0.</param>
/// <param name="PauschaleEuro">Fester Zuschlag unter dem Betrag; null = es wird aufgefüllt.</param>
public sealed record Mindestauftragssatz(decimal BetragEuro, decimal? PauschaleEuro);

/// <summary>
/// Verkaufspreise des aktiven Mandanten. Rechte prüft der Aufrufer (<see cref="PreiseRechte.ListeSehen"/>).
/// </summary>
public interface IPreisAuskunft
{
    Task<Preisergebnis> PreisAsync(Preisanfrage anfrage, CancellationToken ct = default);

    /// <summary>
    /// Zuschläge und Mindermenge zu den Warenpositionen eines Belegs. Der Mindestauftragswert kommt vom Kunden (Modul partner); wer ihn nicht sehen darf, dem darf der Aufrufer
    /// die Zeile „Mindermengenzuschlag“ nicht zeigen.
    /// </summary>
    Task<Belegregeln> BelegregelnAsync(Beleganfrage anfrage, CancellationToken ct = default);

    /// <summary>Preisblätter des Kunden (auch unter Nummern, die er ersetzt) ohne Entwürfe, Zurückgezogenes und Abgelöstes: gültige, künftige und abgelaufene. Ohne Preise.</summary>
    Task<IReadOnlyList<KundenlisteInfo>> ListenZuKundeAsync(string kunde, CancellationToken ct = default);
}

/// <param name="Stand">Gueltig, Kuenftig oder Abgelaufen, von heute aus gesehen.</param>
public sealed record KundenlisteInfo(string Nummer, int Version, string Bezeichnung, DateOnly GueltigAb, DateOnly? GueltigBis, string Stand);

/// <summary>Schlüssel, die Aufrufer der Auskunft brauchen.</summary>
public static class PreiseRechte
{
    public const string ListeSehen = "preise.liste.sehen";

    /// <summary>Vereinbarungen anlegen und beenden.</summary>
    public const string VereinbarungAendern = "preise.vereinbarung.aendern";

    /// <summary>Preise für Einsatzmaterial sehen: Einkaufspreise, also Kosten.</summary>
    public const string EinsatzSehen = "preise.einsatz.sehen";
}
