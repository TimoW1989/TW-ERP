namespace TwErp.Preise.Domain;

/// <summary>Wann ein befristetes Preisblatt erneuert werden muss.</summary>
public static class Preisblattfrist
{
    public const int VorwarnzeitAbWerk = 30;
    public const int VorwarnzeitMax = 365;

    /// <summary>Das Ende liegt höchstens so viele Tage in der Zukunft oder ist schon vorbei; der Tag selbst zählt mit.</summary>
    public static bool Faellig(DateOnly? gueltigBis, DateOnly heute, int vorwarnzeitTage) => gueltigBis is { } bis && bis <= heute.AddDays(vorwarnzeitTage);
}
