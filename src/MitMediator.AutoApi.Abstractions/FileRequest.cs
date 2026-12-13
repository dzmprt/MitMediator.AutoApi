namespace MitMediator.AutoApi.Abstractions;

public class FileRequest : IFileRequest
{
    private Stream? _file;

    private string? _fileName;
    
    public void SetFile(Stream file, string fileName)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        _file = file;
        _fileName = fileName;
    }

    public Stream GetFileStream()
    {
        return _file ?? throw new InvalidOperationException("Call SetFile before accessing the file.");
    }
    
    public string GetFileName()
    {
        return _fileName ?? throw new InvalidOperationException("Call SetFile before accessing the file name.");
    }

    public Task<byte[]> ReadToEndAsync(CancellationToken cancellationToken)
        => GetFileStream().ReadToEndAsync(cancellationToken);
}
