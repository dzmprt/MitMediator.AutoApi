namespace MitMediator.AutoApi.Abstractions;

/// <summary>Base class for a raw binary upload. Public DTO properties are sent in the URL.</summary>
public abstract class StreamRequest : IStreamRequest
{
    private Stream? _file;
    private string? _fileName;

    public void SetFile(Stream file, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (fileName is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        _file = file;
        _fileName = fileName;
    }

    public Stream GetFileStream() => _file ?? throw new InvalidOperationException("Call SetFile before accessing the stream.");

    public string? GetFileName() => _fileName;
}
