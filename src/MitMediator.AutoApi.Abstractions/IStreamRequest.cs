namespace MitMediator.AutoApi.Abstractions;

/// <summary>A single application/octet-stream body with optional file name and query parameters.</summary>
public interface IStreamRequest
{
    /// <summary>Attach the stream at its current position. The file name is optional.</summary>
    void SetFile(Stream file, string? fileName = null);

    /// <summary>Read the body during request handling. It may be forward-only.</summary>
    Stream GetFileStream();

    /// <summary>Returns the untrusted file name supplied by the sender, if any.</summary>
    string? GetFileName();
}
