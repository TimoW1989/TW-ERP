using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Objekte;

namespace TwErp.Werkzeuge.Contracts;

/// <summary>Der Bestand an neuen Stücken hat den Meldebestand erreicht. Kommt einmal, bis der Bestand wieder darüber lag.</summary>
/// <param name="Bestand">Neue Stücke an allen Lagerorten.</param>
/// <param name="Vorschlag">Vorgeschlagene Bestellmenge in ganzen Packungen.</param>
[Ereignis("werkzeuge.meldebestand.unterschritten", 1)]
public sealed record MeldebestandUnterschritten(string Komponente, string Bezeichnung, int Bestand, int Meldebestand, int Vorschlag) : IEreignis;

/// <summary>Eine Version der Werkzeugliste ist freigegeben und ab jetzt unveränderlich.</summary>
[Ereignis("werkzeuge.werkzeugliste.freigegeben", 1)]
public sealed record WerkzeuglisteFreigegeben(string Nummer, int Versionsnummer, string Arbeitsplatz, string Programm, string? Artikel, string? Index, string? Arbeitsgang) : IEreignis;

/// <summary>Ein Werkzeug in einem gekennzeichneten Halter ist gebrochen oder verschlissen gemeldet.</summary>
/// <param name="Halter">Kennzeichen am Halter.</param>
/// <param name="Bruch">Gebrochen statt verschlissen.</param>
/// <param name="Arbeitsplatz">Maschine, in der es steckt; null außerhalb.</param>
/// <param name="Bezug">Arbeitsgang, der gerade lief.</param>
[Ereignis("werkzeuge.exemplar.verschlissen", 1)]
public sealed record ExemplarVerschlissen(string Halter, string Komplettwerkzeug, bool Bruch, string? Arbeitsplatz, int? Platz, Objektbezug? Bezug) : IEreignis;
