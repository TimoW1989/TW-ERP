using Npgsql;
using TwErp.Kernel.Data;

namespace TwErp.Datenbank.Tests;

/// <summary>Verbindungspool bleibt unter der Grenze des Servers (Anlass: 53300 bei 100 gleichzeitigen Vorartikeln).</summary>
public sealed class PoolgrenzeTests
{
    [Fact]
    public void Ohne_Angabe_gilt_die_eigene_Grenze_und_der_Rest_bleibt()
    {
        var teile = new NpgsqlConnectionStringBuilder(DatenbankDienste.MitPoolgrenze("Host=server;Port=5444;Database=probe;Username=probe"));

        Assert.Equal(DatenbankDienste.Poolgrenze, teile.MaxPoolSize);
        Assert.Equal(("server", 5444, "probe", "probe"), (teile.Host, teile.Port, teile.Database, teile.Username));
    }

    [Theory]
    [InlineData("Host=server;Database=probe;Maximum Pool Size=20")]
    [InlineData("Host=server;Database=probe;MaxPoolSize=250")]
    [InlineData("kein gueltiger Text")]
    [InlineData("")]
    [InlineData(null)]
    public void Eigene_Angaben_und_Unlesbares_bleiben_unveraendert(string? verbindung) =>
        Assert.Equal(verbindung, DatenbankDienste.MitPoolgrenze(verbindung));
}
