namespace TwErp.Kernel.Ereignisse;

/// <summary>
/// Ereignis-Vertrag (Vertragsart „Ereignis“): versionierter, serialisierbarer record im <c>*.Contracts</c> des
/// veröffentlichenden Moduls, gekennzeichnet mit <see cref="EreignisAttribute"/> und im Manifest unter
/// <c>Veroeffentlicht</c> angemeldet. Mandant, Zeit und Auslöser stehen im Umschlag (<see cref="Ereigniskontext"/>).
/// </summary>
#pragma warning disable CA1040 // Markierungsschnittstelle: Ereignisse sind reine Daten, die Kennzeichnung trägt das Attribut.
public interface IEreignis;
#pragma warning restore CA1040

/// <summary>Art und Version eines Ereignisses.</summary>
/// <param name="art"><c>&lt;modul&gt;.&lt;objekt&gt;.&lt;geschehen&gt;</c>, z. B. <c>material.artikelindex.freigegeben</c>; stabil.</param>
/// <param name="version">Schemaversion des records ab 1; neue Pflichtfelder → neue Version.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EreignisAttribute(string art, int version = 1) : Attribute
{
    public string Art { get; } = art;

    public int Version { get; } = version;
}

/// <summary>Umschlag eines zugestellten Ereignisses.</summary>
/// <param name="Id">Ereignis-Id (idempotente Zustellung: je Behandler höchstens einmal wirksam).</param>
/// <param name="Mandant">Mandant, in dessen Namen das Ereignis entstand; der Behandler läuft im Systemkontext dieses Mandanten.</param>
/// <param name="Ausloeser">Benutzer, dessen Aktion das Ereignis auslöste („system“ ohne Sitzung).</param>
public sealed record Ereigniskontext(Guid Id, string Art, int Version, string Mandant, DateTimeOffset Zeit, string Ausloeser, int Versuch);

/// <summary>
/// Abonnent eines Ereignisses (im Manifest unter <c>Abonniert</c>), registriert in <c>RegisterServices</c>. Der Zusteller
/// ruft ihn im Systemkontext des Mandanten auf, wiederholt bei Fehlern und kann ein Ereignis mehrfach liefern:
/// Behandler sind idempotent (Basis <c>Ereignisbehandler&lt;T, TDb&gt;</c> mit Eingangsbuch im eigenen Schema).
/// </summary>
public interface IEreignisbehandler<in T>
    where T : IEreignis
{
    Task BehandelnAsync(T ereignis, Ereigniskontext kontext, CancellationToken ct = default);
}
