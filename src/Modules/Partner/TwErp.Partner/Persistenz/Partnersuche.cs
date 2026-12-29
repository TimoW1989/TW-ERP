using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Suche;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>
/// Suche über Nummer, Namen, PLZ und Ort (Suchspalte), dazu nur mit dem jeweiligen Feldrecht über Ansprechpartner, Telefon, E-Mail bzw.
/// USt-IdNr. und Buchungsnummern. „Mueller“ findet „Müller“, die Rechtsform grenzt nicht ein.
/// </summary>
internal static class Partnersuche
{
    public static IQueryable<PartnerEintrag> Filtern(PartnerDbContext db, IQueryable<PartnerEintrag> abfrage, string? eingabe, bool kontakte, bool konditionen)
    {
        var worte = Suchtext.Woerter(eingabe);
        var ohneRechtsform = worte.Where(w => !Namensform.NurRechtsform(w)).ToList();
        foreach (var wort in ohneRechtsform.Count > 0 ? ohneRechtsform : worte)
        {
            abfrage = abfrage.Where(Passt(db, wort, kontakte, konditionen));
        }
        return abfrage;
    }

    /// <summary>
    /// Reihenfolge der Treffer: die genaue Nummer schlägt alles, dann Nummernanfang, Name, Ort (samt PLZ), zuletzt Kontakte und Kennungen; darin
    /// gesperrte Stammsätze hinter den übrigen. Wer eine Nummer tippt, bekommt nie einen anderen Partner, dessen Telefonnummer sie enthält.
    /// </summary>
    public static Func<IQueryable<PartnerEintrag>, IOrderedQueryable<PartnerEintrag>>? NachTreffer(PartnerDbContext db, string? eingabe)
    {
        var worte = Suchtext.Woerter(eingabe);
        if (worte.Count == 0)
        {
            return null;
        }
        var nummer = eingabe!.Trim();
        var anfang = Suchtext.Muster(nummer)[1..];
        Expression<Func<PartnerEintrag, bool>> name = p => false;
        Expression<Func<PartnerEintrag, bool>> kontakt = p => false;
        foreach (var wort in worte.Where(w => !Namensform.NurRechtsform(w)))
        {
            var gefaltet = Namensform.Falten(wort);
            // Andere Schreibweisen stehen gefaltet in den Suchbegriffen, die nur aus den Namen bestehen.
            name = name.Oder(Suchfilter.PasstWieGetippt<PartnerEintrag>(wort, p => p.Name, p => p.Name2, p => p.Kurzname)).Oder(p => p.Suchbegriffe.Contains(gefaltet));
            if (Namensform.Schluessel(wort) is { Length: > 0 } schluessel)
            {
                name = name.Oder(p => p.Namensschluessel.Contains(schluessel));
            }
            kontakt = kontakt.Oder(p => !p.Suche.Contains(wort) && !p.Suche.Contains(gefaltet));
        }
        var gesperrt = PartnerAuskunft.WirksameSperren(db).Where(s => s.Art == nameof(Sperrart.Stammsatzsperre));
        return q => q.OrderByDescending(p => p.Nummer == nummer).ThenByDescending(p => EF.Functions.ILike(p.Nummer, anfang, "\\")).ThenBy(kontakt).ThenByDescending(name)
            .ThenBy(p => gesperrt.Any(s => s.PartnerId == p.Id)).ThenBy(p => p.Name).ThenBy(p => p.Nummer);
    }

    /// <summary>
    /// Passt eine getippte Ziffernfolge nur zu Telefon oder Buchungsnummer, ist der Partner ein Vorschlag: Er steht in der Liste, gilt aber nie ungesehen
    /// (Enter, Tab).
    /// </summary>
    public static bool NurVorschlag(PartnerEintrag p, string? eingabe) =>
        Suchtext.Woerter(eingabe).Any(w => Kontaktform.IstTelefon(w) && !p.Suche.Contains(w, StringComparison.Ordinal));

    private static Expression<Func<PartnerEintrag, bool>> Passt(PartnerDbContext db, string wort, bool kontakte, bool konditionen)
    {
        var bedingung = Suchfilter.InSpalte<PartnerEintrag>(wort, p => p.Suche);
        // Umlaute kennt schon die gemeinsame Suche; hier bleiben die Akzente: „café“ steht als „cafe“ in den Suchbegriffen.
        var gefaltet = Namensform.Falten(wort);
        if (!Fachbegriffe.Suchformen(wort).Contains(gefaltet))
        {
            bedingung = bedingung.Oder(Suchfilter.InSpalte<PartnerEintrag>(gefaltet, p => p.Suche));
        }
        var muster = Suchtext.Muster(wort);
        if (konditionen)
        {
            var kennung = Suchtext.Muster(wort.ToUpperInvariant());
            bedingung = bedingung.Oder<PartnerEintrag>(p => EF.Functions.Like(p.UstIdNr!, kennung, "\\") || EF.Functions.ILike(p.Debitorennummer!, muster, "\\") || EF.Functions.ILike(p.Kreditorennummer!, muster, "\\"));
        }
        if (kontakte)
        {
            // Der Name steht nur, wie er eingetragen ist: hier das Wort in allen Schreibweisen.
            var namen = Umlaute.Schreibweisen(wort).Select(Suchtext.Muster).ToArray();
            bedingung = bedingung.Oder<PartnerEintrag>(p => EF.Functions.ILike(p.EMail!, muster, "\\")
                || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && (namen.Any(n => EF.Functions.ILike(k.Name, n)) || EF.Functions.ILike(k.EMail!, muster, "\\"))));
            // „030/1234“ steht als 49301234 im Schlüssel: Vorwahlnull weg, ab drei Ziffern.
            var ziffern = string.Concat(wort.Where(char.IsAsciiDigit)).TrimStart('0');
            if (ziffern.Length >= 3 && Kontaktform.IstTelefon(wort))
            {
                var nummer = $"%{ziffern}%";
                bedingung = bedingung.Oder<PartnerEintrag>(p => EF.Functions.Like(p.Telefonschluessel!, nummer)
                    || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && (EF.Functions.Like(k.Telefonschluessel!, nummer) || EF.Functions.Like(k.Mobilschluessel!, nummer))));
            }
        }
        return bedingung;
    }
}
