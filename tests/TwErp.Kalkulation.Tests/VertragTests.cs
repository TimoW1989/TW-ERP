using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Der Vertrag folgt dem Modul: Statuswerte heißen gleich, sonst scheitert die Übersetzung erst beim Nutzer.</summary>
public class VertragTests
{
    [Fact]
    public void Statuswerte_der_Mappe_stimmen_mit_dem_Modul_ueberein()
    {
        Assert.Equal(Enum.GetNames<Anfragestatus>(), Enum.GetNames<Mappenstatus>());
        Assert.Equal(Enum.GetNames<Positionsstatus>(), Enum.GetNames<Mappenpositionsstatus>());
    }
}
