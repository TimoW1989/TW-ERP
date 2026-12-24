namespace TwErp.Material.Domain.Verschnitt;

/// <summary>Richtung der Maße, die ein Schnitt trennt: X = Plattenlänge (Querschnitt), Y = Plattenbreite (Längsschnitt).</summary>
internal enum Achse
{
    X,
    Y,
}

/// <summary>
/// Knoten eines Schnittplans, alle Maße in Zehntelmillimetern. Ein Plan ist immer ein Baum: Eine <see cref="Kette"/> schneidet ein Rechteck in einer Richtung
/// in Streifen, jeder Streifen wird in der anderen Richtung weiter geteilt oder ist ein Teil. Andere Pläne lassen sich nicht darstellen, also auch nicht erzeugen.
/// </summary>
internal abstract record Knoten;

internal sealed record Teilknoten(int Sorte, bool Gedreht) : Knoten;

/// <param name="Streifen">In Sägereihenfolge; was danach übrig ist, bleibt als Rest.</param>
internal sealed record Kette(Achse Achse, IReadOnlyList<(int Mass, Knoten Inhalt)> Streifen) : Knoten;

/// <summary>Ein Maß mit seinen zulässigen Lagen. <paramref name="A"/> liegt gerade in X-Richtung.</summary>
internal sealed record Teilsorte(int A, int B, bool Drehbar)
{
    public long Flaeche => (long)A * B;

    /// <summary>Lagen als (Maß in X, Maß in Y, gedreht); ein Quadrat hat nur eine. Die Säge kann eine davon ausschließen.</summary>
    public IReadOnlyList<(int X, int Y, bool Gedreht)> Lagen { get; init; } = Drehbar && A != B ? [(A, B, false), (B, A, true)] : [(A, B, false)];
}

/// <summary>Rechenwerte einer Suche in Zehntelmillimetern.</summary>
/// <param name="Schnittlaenge">int.MaxValue = keine Grenze, ebenso <paramref name="Anschlag"/>.</param>
/// <param name="Klemmrand">0 = keine Grenze, siehe <see cref="Haelt"/>.</param>
internal sealed record Suchrahmen(int Laenge, int Breite, int Fuge, int RestKurz, int RestLang, int Schnittlaenge, int Anschlag, int Stufen, int Klemmrand = 0)
{
    /// <summary>
    /// Bedeutung des Klemmrands (Annahme vom 24.12.2026, nur hier): Der Spanner hält das Stück am hinteren Ende und schiebt es vor. Beim letzten Schnitt einer Richtung
    /// bleibt ein Stück im Spanner; es muss mindestens so breit sein wie der Klemmrand, darf aber ein gutes Teil, eine Lagerplatte oder ein Rest sein. Die Reihenfolge der
    /// Streifen ist frei, ein schmaler Rest wird zuerst abgetrennt (<see cref="Plattenlayout"/>). Sägbar ist eine Kette deshalb, wenn irgendein Streifen oder der Rest breit genug
    /// ist. Gefragt wird beim Abtrennen von <paramref name="mass"/>, ob dieses Stück oder das, was dahinter bleibt, dafür noch reicht. Gilt in jeder Schnittstufe neu, denn
    /// nach dem Drehen klemmt eine andere Kante.
    /// </summary>
    public bool Haelt(int mass, int dahinter) => Math.Max(mass, dahinter) >= Klemmrand;

    /// <summary>Beginnt eine Kette ohne offene Forderung des Klemmrands?</summary>
    public bool Frei => Klemmrand == 0;

    /// <summary>So tief dürfen sich Suchen verschachteln (ein Aufruf je Streifen); passend zu <see cref="Verschnittrechner.Stapel"/>.</summary>
    public const int Suchtiefe = 2_500;

    public long Restwert(int w, int h) => Math.Min(w, h) >= RestKurz && Math.Max(w, h) >= RestLang ? (long)w * h : 0;

    /// <summary>So viele Teile der Länge <paramref name="t"/> liegen auf der Strecke <paramref name="s"/>: abrunden((s + f) / (t + f)).</summary>
    public int Anzahl(int s, int t) => (s + Fuge) / (t + Fuge);

    /// <summary>Rechnerische Obergrenze der Stückzahl aus der Fläche, Teil und Rechteck je um die Fuge vergrößert.</summary>
    public long Flaechenschranke(int w, int h, Teilsorte t) => (long)(w + Fuge) * (h + Fuge) / ((long)(t.A + Fuge) * (t.B + Fuge));

    /// <summary>Lässt sich vom Rest <paramref name="w"/> ein Streifen <paramref name="p"/> absägen? Gemessen wird das kleinere der beiden Stücke.</summary>
    public bool Messbar(int w, int p) => p == w || Math.Min(p, w - p - Fuge) <= Anschlag;
}
