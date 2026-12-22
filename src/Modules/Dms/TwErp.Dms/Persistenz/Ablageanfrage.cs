using System.IO.Pipelines;
using System.Text.Json;

namespace TwErp.Dms.Persistenz;

/// <summary>Angaben vor dem Inhalt. Alles ist ungeprüfte Eingabe.</summary>
internal sealed class Ablagekopf
{
    public string? Modul { get; set; }

    public string? Objektart { get; set; }

    public string? Schluessel { get; set; }

    public string? Dateiname { get; set; }

    public string? Art { get; set; }

    public string? Dokument { get; set; }

    public int? Stand { get; set; }

    public string? Grund { get; set; }
}

/// <summary>
/// Liest eine Ablage aus dem JSON-Inhalt der Anfrage, ohne sie ganz in den Speicher zu nehmen:
/// <c>{ "modul": …, "dateiname": …, "bloecke": ["&lt;Base64&gt;", …] }</c>, der Inhalt steht zuletzt. JSON statt eines eigenen
/// Inhaltstyps, damit für Dateien derselbe Schutz gegen fremde Seiten gilt wie für jede schreibende Anfrage (Leitplanke T14).
/// </summary>
internal sealed class Ablageanfrage(PipeReader quelle)
{
    /// <summary>Längster einzelner Text (ein Block Base64); mehr hält der Leser nie im Speicher.</summary>
    public const int MaxText = 700_000;

    private JsonReaderState _stand;

    private readonly record struct Zeichen(JsonTokenType Art, string? Text = null, byte[]? Daten = null);

    /// <summary>Liest bis zum Anfang der Blöcke.</summary>
    public async Task<Ablagekopf> KopfAsync(CancellationToken ct)
    {
        var kopf = new Ablagekopf();
        await ErwarteAsync(JsonTokenType.StartObject, ct);
        while (true)
        {
            var name = await ErwarteAsync(JsonTokenType.PropertyName, ct);
            if (name.Text == "bloecke")
            {
                await ErwarteAsync(JsonTokenType.StartArray, ct);
                return kopf;
            }
            var wert = await NaechstesAsync(false, ct);
            if (wert.Art is not (JsonTokenType.String or JsonTokenType.Number or JsonTokenType.Null))
            {
                throw new JsonException($"Unerwarteter Wert bei {name.Text}.");
            }
            switch (name.Text)
            {
                case "modul": kopf.Modul = wert.Text; break;
                case "objektart": kopf.Objektart = wert.Text; break;
                case "schluessel": kopf.Schluessel = wert.Text; break;
                case "dateiname": kopf.Dateiname = wert.Text; break;
                case "art": kopf.Art = wert.Text; break;
                case "dokument": kopf.Dokument = wert.Text; break;
                case "grund": kopf.Grund = wert.Text; break;
                case "stand": kopf.Stand = wert.Text is null ? null : int.TryParse(wert.Text, out var n) ? n : throw new JsonException("stand ist keine Zahl."); break;
                default: throw new JsonException("Unbekannte Angabe.");
            }
        }
    }

    /// <summary>Der Inhalt als Strom. Er endet nur, wenn die Anfrage vollständig ist; bricht sie ab, wirft das Lesen.</summary>
    public Stream Inhalt() => new Blockstrom(this);

    private async Task<Zeichen> ErwarteAsync(JsonTokenType art, CancellationToken ct) =>
        await NaechstesAsync(false, ct) is var z && z.Art == art ? z : throw new JsonException($"{art} erwartet.");

    /// <summary>Nächster Block; null am Ende des Inhalts, nachdem auch der Rest der Anfrage stimmt.</summary>
    private async Task<byte[]?> BlockAsync(CancellationToken ct)
    {
        var z = await NaechstesAsync(true, ct);
        if (z.Art == JsonTokenType.String)
        {
            return z.Daten;
        }
        if (z.Art != JsonTokenType.EndArray)
        {
            throw new JsonException("Block erwartet.");
        }
        await ErwarteAsync(JsonTokenType.EndObject, ct);
        return null;
    }

    private async ValueTask<Zeichen> NaechstesAsync(bool daten, CancellationToken ct)
    {
        while (true)
        {
            var gelesen = await quelle.ReadAsync(ct);
            if (Versuche(gelesen, daten, out var zeichen, out var verbraucht))
            {
                quelle.AdvanceTo(verbraucht);
                return zeichen;
            }
            if (gelesen.IsCompleted)
            {
                throw new JsonException("Die Anfrage ist unvollständig.");
            }
            if (gelesen.Buffer.Length > MaxText)
            {
                throw new JsonException("Ein Block ist zu groß.");
            }
            quelle.AdvanceTo(verbraucht, gelesen.Buffer.End);
        }
    }

    private bool Versuche(ReadResult gelesen, bool daten, out Zeichen zeichen, out SequencePosition verbraucht)
    {
        var leser = new Utf8JsonReader(gelesen.Buffer, gelesen.IsCompleted, _stand);
        var ok = leser.Read();
        _stand = leser.CurrentState;
        verbraucht = leser.Position;
        zeichen = !ok ? default : leser.TokenType switch
        {
            JsonTokenType.String when daten => new(JsonTokenType.String, Daten: leser.TryGetBytesFromBase64(out var b) ? b : throw new JsonException("Kein Base64.")),
            JsonTokenType.String or JsonTokenType.PropertyName => new(leser.TokenType, leser.GetString()),
            JsonTokenType.Number => new(JsonTokenType.Number, leser.TryGetInt32(out var n) ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""),
            var art => new(art),
        };
        return ok;
    }

    private sealed class Blockstrom(Ablageanfrage anfrage) : Stream
    {
        private ReadOnlyMemory<byte> _rest;
        private bool _ende;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (_rest.IsEmpty && !_ende)
            {
                var block = await anfrage.BlockAsync(cancellationToken);
                _rest = block;
                _ende = block is null;
            }
            var n = Math.Min(buffer.Length, _rest.Length);
            _rest[..n].CopyTo(buffer);
            _rest = _rest[n..];
            return n;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Bitte asynchron lesen.");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
