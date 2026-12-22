using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Suche;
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

    private static Expression<Func<PartnerEintrag, bool>> Passt(PartnerDbContext db, string wort, bool kontakte, bool konditionen)
    {
        var bedingung = Suchfilter.InSpalte<PartnerEintrag>(wort, p => p.Suche);
        var gefaltet = Namensform.Falten(wort);
        if (gefaltet != wort)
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
            bedingung = bedingung.Oder<PartnerEintrag>(p => EF.Functions.ILike(p.EMail!, muster, "\\")
                || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && (EF.Functions.ILike(k.Name, muster, "\\") || EF.Functions.ILike(k.EMail!, muster, "\\"))));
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
