namespace TwErp.Kernel.Sicherheit;

/// <summary>
/// Sensibles Feld eines Vertrags-records (Regel R8, Zielmodell „Feldrechte in Verträgen“): der Feldfilter lässt die
/// Eigenschaft in jeder Antwort weg, gleich unter welcher Modulroute, wenn dem Benutzer die Feldberechtigung des
/// liefernden Moduls fehlt. So gelten Feldrechte auch, wenn ein anderes Modul den record ausliefert.
/// </summary>
/// <param name="schluessel">Feldberechtigung des besitzenden Moduls, z. B. <c>fertigungsplanung.saetze.sehen</c>.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, Inherited = false)]
public sealed class FeldrechtAttribute(string schluessel) : Attribute
{
    public string Schluessel { get; } = schluessel;
}
