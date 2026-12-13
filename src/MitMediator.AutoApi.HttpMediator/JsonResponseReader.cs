using System.Buffers;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;

namespace MitMediator.AutoApi.HttpMediator;

internal static class JsonResponseReader
{
    // HttpResponseMessage owns the stream.
    private static readonly StreamPipeReaderOptions ReaderOptions = new(bufferSize: 16 * 1024, leaveOpen: true);

    internal static async ValueTask<T> ReadAsync<T>(HttpContent content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = content.Headers.ContentLength;
        if (length == 0)
            return default!;

        var charset = content.Headers.ContentType?.CharSet?.Trim('"');
        // For tiny responses setting up a pipe costs more than decoding the string.
        if (length is <= 256 || (!string.IsNullOrEmpty(charset) &&
            !charset.Equals("utf-8", StringComparison.OrdinalIgnoreCase)))
            return FromString<T>(await content.ReadAsStringAsync(cancellationToken));

        var stream = await content.ReadAsStreamAsync(cancellationToken);
        var reader = PipeReader.Create(stream, ReaderOptions);
        try
        {
            // Peek without seeking. Empty or whitespace-only responses represent default(T).
            var read = await reader.ReadAtLeastAsync(4, cancellationToken);
            var buffer = read.Buffer;
            var complete = read.IsCompleted || length == buffer.Length;
            if (buffer.StartsWith(Encoding.UTF8.Preamble))
                buffer = buffer.Slice(Encoding.UTF8.Preamble.Length);
            else if (string.IsNullOrEmpty(charset) && (buffer.StartsWith(Encoding.Unicode.Preamble) ||
                     buffer.StartsWith(Encoding.BigEndianUnicode.Preamble) || buffer.StartsWith(Encoding.UTF32.Preamble)))
            {
                reader.AdvanceTo(buffer.Start);
                using var text = new StreamReader(reader.AsStream(leaveOpen: true), detectEncodingFromByteOrderMarks: true);
                return FromString<T>(await text.ReadToEndAsync(cancellationToken));
            }

            while (true)
            {
                var start = SkipWhitespace(buffer);
                if (!start.Equals(buffer.End))
                {
                    if (complete && buffer.IsSingleSegment)
                    {
                        var result = JsonSerializer.Deserialize<T>(buffer.FirstSpan, HttpSerializerOptions.Response);
                        reader.AdvanceTo(buffer.End);
                        return result!;
                    }
                    reader.AdvanceTo(start);
                    return (await JsonSerializer.DeserializeAsync<T>(reader, HttpSerializerOptions.Response, cancellationToken))!;
                }

                reader.AdvanceTo(start);
                if (read.IsCompleted)
                    return default!;

                read = await reader.ReadAsync(cancellationToken);
                buffer = read.Buffer;
                complete = read.IsCompleted;
            }
        }
        finally
        {
            await reader.CompleteAsync();
        }
    }

    private static SequencePosition SkipWhitespace(ReadOnlySequence<byte> buffer)
    {
        var reader = new SequenceReader<byte>(buffer);
        reader.AdvancePastAny(" \t\r\n"u8);
        return reader.Position;
    }

    private static bool StartsWith(this ReadOnlySequence<byte> buffer, ReadOnlySpan<byte> prefix)
        => new SequenceReader<byte>(buffer).IsNext(prefix);

    private static T FromString<T>(string text) => string.IsNullOrWhiteSpace(text)
        ? default! : JsonSerializer.Deserialize<T>(text, HttpSerializerOptions.Response)!;
}
