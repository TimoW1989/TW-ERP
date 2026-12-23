using System.Text;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Domain;

/// <summary>Kennzeichen „Demobeleg“: ob es gilt und wie es heißt. Es gibt dafür bewusst keine Einstellung.</summary>
internal static class Demobeleg
{
    public const string Wort = "DEMOBELEG";

    /// <summary>
    /// Echt ist ein Beleg nur, wenn beides feststeht: Die Installation ist mit <c>Umgebung:Kennung=prod</c> eingerichtet (der Host startet nur
    /// gegen eine Datenbank mit derselben Marke), und der Mandant ist bekannt und kein Demomandant. Alles andere ist ein Demobeleg.
    /// </summary>
    public static bool Gilt(UmgebungOptionen umgebung, Mandant? mandant) => umgebung.Kennung != UmgebungOptionen.Prod || mandant is not { IstDemo: false };

    /// <summary>Nur ASCII-Buchstaben, Ziffern, Punkt und Bindestrich aus der Nummer, damit jedes Betriebssystem den Namen annimmt.</summary>
    public static string Dateiname(Beleg b, bool demo)
    {
        var name = new StringBuilder(demo ? Wort + "_" : "").Append(b.Art).Append('_');
        foreach (var z in b.Nummer.Trim())
        {
            name.Append(char.IsAsciiLetterOrDigit(z) || z == '.' ? z : '-');
        }
        if (b.Version > 1)
        {
            name.Append("_V").Append(b.Version);
        }
        if (b.Zustand != Belegzustand.Endgueltig)
        {
            name.Append('_').Append(b.Zustand);
        }
        return name.Append(".pdf").ToString();
    }
}
