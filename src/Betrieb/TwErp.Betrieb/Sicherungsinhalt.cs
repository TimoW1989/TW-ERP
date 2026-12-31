using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TwErp.Betrieb;

/// <summary>Eine Tabelle in einer Sicherung.</summary>
/// <param name="Summe">Summe der SHA-256-Werte aller Zeilen: gleich, wenn dieselben Zeilen darin stehen, egal in welcher Reihenfolge.</param>
public sealed record Tabelleninhalt(long Zeilen, string Summe);

/// <summary>
/// Was in einer Sicherung steht. Zwei Sicherungen mit gleichem Inhalt haben dieselben Tabellen, Zeilen und Zählerstände; so lässt sich nach dem
/// Einspielen beweisen, dass alles angekommen ist, ohne die Quelle noch einmal zu brauchen.
/// </summary>
/// <param name="Tabellen">Je Tabelle <c>schema.name</c>.</param>
/// <param name="Zaehler">Stände der automatischen Zähler (Sequenzen).</param>
/// <param name="Migrationen">Angewendete Datenbankschritte, <c>schema/Kennung</c>.</param>
/// <param name="Umgebung">Umgebungsmarke; null, wenn keine darin steht.</param>
/// <param name="WindowsSchluessel">Anmeldeschlüssel, die nur der Windows-Rechner öffnen kann, auf dem sie entstanden.</param>
public sealed record Sicherungsinhalt(
    IReadOnlyDictionary<string, Tabelleninhalt> Tabellen, IReadOnlyDictionary<string, string> Zaehler, IReadOnlySet<string> Migrationen, string? Umgebung, int WindowsSchluessel)
{
    /// <summary>Jede abgelegte Datei (Zeichnung, E-Mail, Beleg) ist eine Zeile dieser Tabelle; ihr Inhalt steht daneben und zählt in den Prüfsummen mit.</summary>
    private const string Dateitabelle = "dms.datei";

    public long Zeilen => Tabellen.Values.Sum(t => t.Zeilen);

    public long Dateien => Tabellen.GetValueOrDefault(Dateitabelle)?.Zeilen ?? 0;

    /// <summary>Eine Zeile für das Fenster.</summary>
    public string Kurz() => string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{Tabellen.Count:N0} Tabellen, {Zeilen:N0} Zeilen, {Dateien:N0} abgelegte Dateien, {Migrationen.Count:N0} Datenbankschritte");

    /// <summary>Was in <paramref name="ist"/> anders ist als hier; leer, wenn beide gleich sind.</summary>
    public IReadOnlyList<string> Abweichungen(Sicherungsinhalt ist)
    {
        ArgumentNullException.ThrowIfNull(ist);
        var liste = new List<string>();
        foreach (var name in Tabellen.Keys.Union(ist.Tabellen.Keys).Order(StringComparer.Ordinal))
        {
            var (soll, da) = (Tabellen.GetValueOrDefault(name), ist.Tabellen.GetValueOrDefault(name));
            if (soll is null || da is null)
            {
                liste.Add($"{name}: {(da is null ? "fehlt" : "ist zu viel")}");
            }
            else if (soll.Zeilen != da.Zeilen)
            {
                liste.Add($"{name}: {da.Zeilen} statt {soll.Zeilen} Zeilen");
            }
            else if (soll.Summe != da.Summe)
            {
                liste.Add($"{name}: Inhalt weicht ab ({soll.Zeilen} Zeilen)");
            }
        }
        liste.AddRange(Zaehler.Keys.Union(ist.Zaehler.Keys).Order(StringComparer.Ordinal)
            .Where(n => Zaehler.GetValueOrDefault(n) != ist.Zaehler.GetValueOrDefault(n)).Select(n => $"Zähler {n}: {ist.Zaehler.GetValueOrDefault(n) ?? "fehlt"} statt {Zaehler.GetValueOrDefault(n) ?? "keiner"}"));
        return liste;
    }
}

/// <summary>
/// Liest den Datenteil, den <c>pg_restore --data-only</c> als Text schreibt, im Vorbeigehen: Zeilen können viele Megabyte lang sein (Dokumente) und
/// werden nie ganz gehalten. Zeitpunkte mit Zeitzone vergleicht er als Zeitpunkt, denn jeder Rechner schreibt sie in seiner eigenen Zone.
/// </summary>
internal sealed class Inhaltsleser
{
    /// <summary>Längere Felder sind sicher kein Zeitpunkt und laufen direkt in die Prüfsumme.</summary>
    private const int Kurzfeld = 40;

    /// <summary>Längere Felder der mitgelesenen Tabellen werden abgeschnitten; Schlüssel und Kennungen sind kürzer.</summary>
    private const int Mitlesegrenze = 1 << 16;

    private static readonly SearchValues<byte> Feldende = SearchValues.Create("\t\n\r"u8);

    private readonly Dictionary<string, Tabelleninhalt> _tabellen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _zaehler = new(StringComparer.Ordinal);
    private readonly HashSet<string> _migrationen = new(StringComparer.Ordinal);
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly ArrayBufferWriter<byte> _feld = new();
    private readonly ArrayBufferWriter<byte> _anweisung = new();
    private readonly ulong[] _summe = new ulong[4];

    private string? _tabelle;
    private string[] _spalten = [];
    private int _spalte;
    private bool _feldLang;
    private bool _mitlesen;
    private long _zeilen;
    private string? _umgebung;
    private int _windowsSchluessel;

    public void Lesen(ReadOnlySpan<byte> stueck)
    {
        while (!stueck.IsEmpty)
        {
            stueck = _tabelle is null ? Anweisung(stueck) : Feld(stueck);
        }
    }

    public Sicherungsinhalt Fertig()
    {
        _hash.Dispose();
        return _tabelle is null
            ? new Sicherungsinhalt(_tabellen, _zaehler, _migrationen, _umgebung, _windowsSchluessel)
            : throw new BetriebsException($"Die Sicherung bricht in der Tabelle {_tabelle} ab.");
    }

    private ReadOnlySpan<byte> Anweisung(ReadOnlySpan<byte> stueck)
    {
        var ende = stueck.IndexOf((byte)'\n');
        _anweisung.Write(ende < 0 ? stueck : stueck[..ende]);
        if (ende < 0)
        {
            return [];
        }
        var zeile = Encoding.UTF8.GetString(_anweisung.WrittenSpan).TrimEnd('\r');
        _anweisung.ResetWrittenCount();
        if (zeile.StartsWith("COPY ", StringComparison.Ordinal) && zeile.EndsWith(" FROM stdin;", StringComparison.Ordinal))
        {
            var klammer = zeile.IndexOf(" (", StringComparison.Ordinal);
            _tabelle = (klammer < 0 ? zeile[5..^12] : zeile[5..klammer]).Replace("\"", "", StringComparison.Ordinal);
            _spalten = klammer < 0 ? [] : zeile[(klammer + 2)..zeile.LastIndexOf(')')].Replace("\"", "", StringComparison.Ordinal).Split(", ");
            _mitlesen = _tabelle is "kern.installation" or "benutzer.schluessel" || _tabelle.EndsWith(".__ef_migrations_history", StringComparison.Ordinal);
            _zeilen = 0;
            Array.Clear(_summe);
        }
        else if (zeile.StartsWith("SELECT pg_catalog.setval(", StringComparison.Ordinal))
        {
            var teile = zeile[25..].Split(", ", 2);
            _zaehler[teile[0].Trim('\'').Replace("\"", "", StringComparison.Ordinal)] = teile[^1].TrimEnd(';').TrimEnd(')');
        }
        return stueck[(ende + 1)..];
    }

    private ReadOnlySpan<byte> Feld(ReadOnlySpan<byte> stueck)
    {
        var ende = stueck.IndexOfAny(Feldende);
        Aufnehmen(ende < 0 ? stueck : stueck[..ende]);
        if (ende < 0)
        {
            return [];
        }
        if (stueck[ende] == (byte)'\r')
        {
            // Unter Windows beendet pg_restore Zeilen mit CR LF. Zu den Daten gehört ein rohes CR nie, darin steht es als \r.
            return stueck[(ende + 1)..];
        }
        var zeilenende = stueck[ende] == (byte)'\n';
        if (zeilenende && _spalte == 0 && !_feldLang && _feld.WrittenSpan.SequenceEqual("\\."u8))
        {
            _tabellen[_tabelle!] = new Tabelleninhalt(_zeilen, string.Concat(_summe.Select(s => s.ToString("x16", CultureInfo.InvariantCulture))));
            _tabelle = null;
            _feld.ResetWrittenCount();
            return stueck[(ende + 1)..];
        }
        Feldfertig();
        _hash.AppendData(zeilenende ? "\n"u8 : "\t"u8);
        _spalte = zeilenende ? 0 : _spalte + 1;
        if (zeilenende)
        {
            Span<byte> wert = stackalloc byte[32];
            _hash.GetHashAndReset(wert);
            for (var i = 0; i < _summe.Length; i++)
            {
                _summe[i] += BitConverter.ToUInt64(wert[(8 * i)..]);
            }
            _zeilen++;
        }
        return stueck[(ende + 1)..];
    }

    private void Aufnehmen(ReadOnlySpan<byte> teil)
    {
        if (!_feldLang && _feld.WrittenCount + teil.Length > Kurzfeld)
        {
            _hash.AppendData(_feld.WrittenSpan);
            _feldLang = true;
        }
        if (_feldLang)
        {
            _hash.AppendData(teil);
        }
        if (!_feldLang || (_mitlesen && _feld.WrittenCount + teil.Length <= Mitlesegrenze))
        {
            _feld.Write(teil);
        }
    }

    private void Feldfertig()
    {
        if (!_feldLang)
        {
            _hash.AppendData(Zeitpunkt(_feld.WrittenSpan) is { } z ? Encoding.UTF8.GetBytes(z) : _feld.WrittenSpan);
        }
        if (_mitlesen)
        {
            Merken(_spalte < _spalten.Length ? _spalten[_spalte] : "", Encoding.UTF8.GetString(_feld.WrittenSpan));
        }
        _feld.ResetWrittenCount();
        _feldLang = false;
    }

    private void Merken(string spalte, string wert)
    {
        if (_tabelle == "kern.installation")
        {
            _umgebung = spalte == "umgebung" ? wert : _umgebung;
        }
        else if (_tabelle == "benutzer.schluessel")
        {
            // Namen der Entschlüsseler für DPAPI und DPAPI-NG im Schlüsselblatt von ASP.NET Core.
            _windowsSchluessel += wert.Contains("DpapiXmlDecryptor", StringComparison.Ordinal) || wert.Contains("DpapiNGXmlDecryptor", StringComparison.Ordinal) ? 1 : 0;
        }
        else if (_spalte == 0)
        {
            _migrationen.Add($"{_tabelle![.._tabelle!.IndexOf('.', StringComparison.Ordinal)]}/{wert}");
        }
    }

    /// <summary>
    /// <c>2026-01-02 03:04:05.678+01</c> als Zeitpunkt in UTC. Der Versatz kann Minuten und bei sehr alten Daten Sekunden haben; das leere Datum
    /// 0001-01-01 läge in UTC vor dem Kalenderanfang, deshalb wird gerechnet statt umgewandelt.
    /// </summary>
    internal static string? Zeitpunkt(ReadOnlySpan<byte> feld)
    {
        if (feld.Length < 22 || feld[4] != (byte)'-' || feld[10] != (byte)' ')
        {
            return null;
        }
        var stelle = feld[19..].IndexOfAny((byte)'+', (byte)'-') + 19;
        if (stelle < 19 || !DateTime.TryParseExact(Encoding.ASCII.GetString(feld[..stelle]), "yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ort))
        {
            return null;
        }
        long versatz = 0;
        var einheit = 3600L;
        foreach (var teil in Encoding.ASCII.GetString(feld[(stelle + 1)..]).Split(':'))
        {
            if (einheit == 0 || teil.Length != 2 || !int.TryParse(teil, NumberStyles.None, CultureInfo.InvariantCulture, out var wert))
            {
                return null;
            }
            versatz += wert * einheit;
            einheit /= 60;
        }
        return "t" + (ort.Ticks - ((feld[stelle] == (byte)'-' ? -versatz : versatz) * TimeSpan.TicksPerSecond)).ToString(CultureInfo.InvariantCulture);
    }
}
