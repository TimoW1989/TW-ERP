using TwErp.Kernel.Ereignisse;

namespace TwErp.Werkzeuge.Contracts;

/// <summary>Der Bestand an neuen Stücken hat den Meldebestand erreicht. Kommt einmal, bis der Bestand wieder darüber lag.</summary>
/// <param name="Bestand">Neue Stücke an allen Lagerorten.</param>
/// <param name="Vorschlag">Vorgeschlagene Bestellmenge in ganzen Packungen.</param>
[Ereignis("werkzeuge.meldebestand.unterschritten", 1)]
public sealed record MeldebestandUnterschritten(string Komponente, string Bezeichnung, int Bestand, int Meldebestand, int Vorschlag) : IEreignis;

/// <summary>Eine Version der Werkzeugliste ist freigegeben und ab jetzt unveränderlich.</summary>
[Ereignis("werkzeuge.werkzeugliste.freigegeben", 1)]
public sealed record WerkzeuglisteFreigegeben(string Nummer, int Versionsnummer, string Arbeitsplatz, string Programm, string? Artikel, string? Index, string? Arbeitsgang) : IEreignis;
