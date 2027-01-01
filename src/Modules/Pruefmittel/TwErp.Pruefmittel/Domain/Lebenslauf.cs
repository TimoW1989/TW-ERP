using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Domain;

/// <summary>Ein abgeschlossener, nicht stornierter Kalibriervorgang.</summary>
/// <param name="ErfasstAm">War der Vorgang am Tag einer Meldung schon vor ihr eingetragen, sagt er nichts über sie, auch wenn ihn erst später jemand bewertet.</param>
/// <param name="NaechsteFaelligkeit">Beim Abschluss festgehalten; null, wenn nicht bestanden oder ohne Intervall.</param>
public sealed record Kalibrierstand(string Nummer, Kalibrierart Art, Kalibrierweg Weg, DateOnly Datum, DateTimeOffset ErfasstAm, DateTimeOffset AbgeschlossenAm, Kalibrierurteil Hinterlassen, DateOnly? NaechsteFaelligkeit)
{
    /// <summary>Eine Zwischenprüfung ersetzt die Kalibrierung nur, wo der Plan nichts anderes verlangt.</summary>
    public bool Zaehlt => Art != Kalibrierart.Zwischenpruefung || Weg == Kalibrierweg.NurZwischenpruefung;
}

/// <summary>Eine Meldung, die sperrt, bis eine spätere Kalibrierung sie erledigt.</summary>
public sealed record Meldestand(Guid Id, Sperrgrund Grund, string? Text, DateOnly Tag, DateTimeOffset Zeit)
{
    /// <summary>Unterwegs verloren: Ein Zeugnis bringt das Prüfmittel nicht zurück, nur der Rücklauf oder „Wieder da“.</summary>
    public bool Fehlt { get; init; }

    /// <summary>Rücklauf: Ist der Versand nachträglich gebucht, liegt <see cref="Tag"/> vor <see cref="Zeit"/>. Was vor der Buchung schon eingetragen war, stammt nicht aus der Sendung.</summary>
    public bool NurDanachErfasst { get; init; }

    public bool ErledigtVon(Kalibrierstand v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return !Fehlt && v.Zaehlt && v.Hinterlassen == Kalibrierurteil.Bestanden && (v.Datum > Tag ? !NurDanachErfasst || v.ErfasstAm > Zeit : v.Datum == Tag && v.ErfasstAm > Zeit);
    }
}

/// <summary>Ergebnis aus allen Vorgängen und Meldungen.</summary>
/// <param name="Erledigt">Meldung → Vorgang, der sie erledigt.</param>
public sealed record Verlaufsergebnis(Pruefmittelstatus Status, string? Sperrtext, DateOnly? FaelligAm, IReadOnlyDictionary<Guid, string> Erledigt);

/// <summary>
/// Leitet Status und Fälligkeit immer aus dem ganzen Verlauf ab. Ein Storno braucht so keine Umkehrbuchung, und die Reihenfolge des Erfassens ist gleich.
/// </summary>
public static class Lebenslauf
{
    /// <param name="intervall">Geltendes Intervall. Ein kürzeres wirkt sofort, ein längeres erst ab der nächsten Kalibrierung.</param>
    /// <param name="uebernommen">Frist aus der Zeit vor diesem Modul; gilt, solange es keine Kalibrierung gibt.</param>
    /// <param name="meldungen">Bei Hilfsmitteln ohne die von Hand freigegebenen.</param>
    public static Verlaufsergebnis Rechnen(Pruefmittelklasse klasse, int? intervall, DateOnly? uebernommen, IEnumerable<Kalibrierstand> vorgaenge, IEnumerable<Meldestand> meldungen)
    {
        var folge = vorgaenge.OrderBy(v => v.Datum).ThenBy(v => v.AbgeschlossenAm).ThenBy(v => v.Nummer, StringComparer.Ordinal).ToList();
        var erledigt = new Dictionary<Guid, string>();
        Meldestand? offen = null;
        foreach (var m in meldungen.OrderBy(m => m.Zeit))
        {
            if (folge.FirstOrDefault(m.ErledigtVon) is { } v)
            {
                erledigt[m.Id] = v.Nummer;
            }
            else
            {
                offen = m;
            }
        }
        var gut = folge.FindLastIndex(v => v.Zaehlt && v.Hinterlassen == Kalibrierurteil.Bestanden);
        // Ein Hilfsmittel wird nicht für die Abnahme benutzt: Durchgefallen ist dort gerade der Grund, warum es eines ist.
        var schlecht = klasse == Pruefmittelklasse.Hilfsmittel ? null : folge.FindLast(v => v.Hinterlassen == Kalibrierurteil.NichtBestanden && folge.IndexOf(v) > gut);
        var faellig = klasse == Pruefmittelklasse.Hilfsmittel ? null : gut >= 0 ? Frist(folge[gut], intervall) : uebernommen;
        var (status, text) = offen is { Grund: Sperrgrund.Verloren } ? (Pruefmittelstatus.Verloren, "Verloren")
            : offen is not null ? (Pruefmittelstatus.Gesperrt, Sperrtext(offen.Grund, offen.Text))
            : schlecht is not null ? (Pruefmittelstatus.Gesperrt, NichtBestanden(schlecht.Nummer))
            : klasse == Pruefmittelklasse.Hilfsmittel || gut >= 0 || uebernommen is not null ? (Pruefmittelstatus.Frei, (string?)null)
            : (Pruefmittelstatus.Ungeprueft, null);
        return new(status, text, faellig, erledigt);
    }

    public static string NichtBestanden(string vorgang) => $"Kalibrierung {vorgang} nicht bestanden";

    public static string Sperrtext(Sperrgrund grund, string? text) => grund == Sperrgrund.Sonstiges && text is not null ? text : text is null ? Pruefmittelregeln.Text(grund) : $"{Pruefmittelregeln.Text(grund)}: {text}";

    private static DateOnly? Frist(Kalibrierstand v, int? intervall)
    {
        DateOnly? nachPlan = intervall is { } i ? Pruefmittelregeln.Faelligkeit(v.Datum, i) : null;
        return v.NaechsteFaelligkeit is { } n && nachPlan is { } p ? (p < n ? p : n) : v.NaechsteFaelligkeit ?? nachPlan;
    }
}
