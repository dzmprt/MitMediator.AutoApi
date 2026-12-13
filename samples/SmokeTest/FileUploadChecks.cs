using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.HttpMediator;

namespace SmokeTest;

internal static class FileUploadChecks
{
    public static async Task<string> VerifyEchoAsync<TRequest, TResponse>(
        IClientMediator mediator, byte[] bytes, string? fileName = null)
        where TRequest : StreamRequest, IRequest<TResponse>, new()
    {
        using var source = new MemoryStream(bytes, writable: false);
        var request = new TRequest();
        request.SetFile(source, fileName);
        var response = await mediator.SendAsync<TRequest, TResponse>(request, CancellationToken.None);

        var (body, name) = response switch
        {
            FileStreamResponse file => (file.File, file.FileName),
            FileResponse file => (new MemoryStream(file.File), file.FileName),
            Stream stream => (stream, null),
            byte[] data => (new MemoryStream(data), null),
            _ => throw new InvalidDataException($"Unexpected response for {typeof(TRequest).Name}")
        };

        await using var result = body;
        if (name != fileName)
            throw new InvalidDataException($"Expected file name '{fileName}', received '{name}'.");

        var buffer = new byte[8192];
        var offset = 0;
        int read;
        while ((read = await result.ReadAsync(buffer)) > 0)
        {
            if (read > bytes.Length - offset || !bytes.AsSpan(offset, read).SequenceEqual(buffer.AsSpan(0, read)))
                throw new InvalidDataException($"File content differs at or after byte {offset}.");
            offset += read;
        }

        if (offset != bytes.Length)
            throw new InvalidDataException($"Expected {bytes.Length} bytes, received {offset}.");

        return name is null ? $"Verified {offset} bytes" : $"Verified {offset} bytes, {name}";
    }
}
