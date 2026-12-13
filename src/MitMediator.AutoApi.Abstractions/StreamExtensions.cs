namespace MitMediator.AutoApi.Abstractions;

internal static class StreamExtensions
{
    internal static async Task<byte[]> ReadToEndAsync(this Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (stream.CanSeek)
        {
            stream.Seek(0, SeekOrigin.Begin);
            var buffer = GC.AllocateUninitializedArray<byte>(checked((int)stream.Length));
            await stream.ReadExactlyAsync(buffer, cancellationToken);
            return buffer;
        }

        using var output = new MemoryStream();
        await stream.CopyToAsync(output, cancellationToken);
        return output.ToArray();
    }
}
