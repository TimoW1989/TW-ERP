using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Tests;

public sealed class ReklamationsregelnTests
{
    private static readonly DateTimeOffset Zeit = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Tag = new(2027, 4, 1);

    private static Massnahmenstand M(int nr, Massnahmenart art, Massnahmenstatus status) => new(nr, art, status);

    [Fact]
    public void Massnahme_ist_erst_nach_der_Wirksamkeitspruefung_erledigt()
    {
        Assert.Equal(Massnahmenstatus.Offen, Reklamationsregeln.Status(false, null, Tag, null));
        Assert.Equal(Massnahmenstatus.Pruefen, Reklamationsregeln.Status(false, Zeit, Tag, null));
        Assert.Equal(Massnahmenstatus.Erledigt, Reklamationsregeln.Status(false, Zeit, null, null));
        Assert.Equal(Massnahmenstatus.Erledigt, Reklamationsregeln.Status(false, Zeit, Tag, true));
        Assert.Equal(Massnahmenstatus.Unwirksam, Reklamationsregeln.Status(false, Zeit, Tag, false));
        Assert.Equal(Massnahmenstatus.Entfallen, Reklamationsregeln.Status(true, null, Tag, null));
    }

    [Fact]
    public void Berechtigt_braucht_Ursache_Abstellmassnahme_und_nichts_Offenes()
    {
        Assert.Equal(["Die Ursache fehlt.", "Es gibt noch keine Abstellmaßnahme."], Reklamationsregeln.Hindernisse(true, null, null, []));
        Assert.Equal(["Maßnahme 1 ist noch offen.", "Die Wirksamkeit von Maßnahme 2 ist noch nicht geprüft."],
            Reklamationsregeln.Hindernisse(true, "Werkzeug stumpf", null, [M(2, Massnahmenart.Abstellen, Massnahmenstatus.Pruefen), M(1, Massnahmenart.Sofort, Massnahmenstatus.Offen)]));
        Assert.Empty(Reklamationsregeln.Hindernisse(true, "Werkzeug stumpf", null, [M(1, Massnahmenart.Abstellen, Massnahmenstatus.Erledigt), M(2, Massnahmenart.Sofort, Massnahmenstatus.Entfallen)]));
    }

    [Fact]
    public void Unwirksame_Massnahme_braucht_eine_andere_derselben_Art()
    {
        var unwirksam = M(1, Massnahmenart.Abstellen, Massnahmenstatus.Unwirksam);
        Assert.Equal(["Maßnahme 1 war nicht wirksam. Bitte eine andere anlegen."], Reklamationsregeln.Hindernisse(true, "x", null, [unwirksam, M(2, Massnahmenart.Vorbeugen, Massnahmenstatus.Erledigt)]));
        Assert.Empty(Reklamationsregeln.Hindernisse(true, "x", null, [unwirksam, M(2, Massnahmenart.Abstellen, Massnahmenstatus.Erledigt)]));
    }

    [Fact]
    public void Unberechtigt_braucht_nur_die_Begruendung()
    {
        Assert.Equal(["Bitte kurz begründen, warum die Beanstandung nicht zutrifft (Abschluss)."], Reklamationsregeln.Hindernisse(false, null, null, []));
        Assert.Empty(Reklamationsregeln.Hindernisse(false, null, "Maß liegt in der Toleranz.", [M(1, Massnahmenart.Sofort, Massnahmenstatus.Erledigt)]));
    }
}
