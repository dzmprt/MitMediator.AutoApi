namespace MitMediator.AutoApi.Abstractions;

/// <summary>
/// File stream response with custom file name.
/// </summary>
public sealed class FileStreamResponse(Stream file, string fileName)
{
    public string FileName { get; } = fileName;
    public Stream File { get; } = file;

    public Task<byte[]> ReadToEndAsync(CancellationToken cancellationToken)
        => File.ReadToEndAsync(cancellationToken);
}
