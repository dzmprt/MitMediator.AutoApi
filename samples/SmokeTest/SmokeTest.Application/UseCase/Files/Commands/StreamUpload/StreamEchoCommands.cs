using MitMediator;
using MitMediator.AutoApi.Abstractions;

namespace SmokeTest.Application.UseCase.Files.Commands.StreamUpload;

public sealed class ImportRawStreamCommand : StreamRequest, IRequest<Stream>;

public sealed class ImportRawStreamCommandHandler : IRequestHandler<ImportRawStreamCommand, Stream>
{
    public ValueTask<Stream> HandleAsync(ImportRawStreamCommand request, CancellationToken cancellationToken)
        => ValueTask.FromResult(request.GetFileStream());
}

public sealed class ImportRawStreamWithNameCommand : StreamRequest, IRequest<FileStreamResponse>;

public sealed class ImportRawStreamWithNameCommandHandler : IRequestHandler<ImportRawStreamWithNameCommand, FileStreamResponse>
{
    public ValueTask<FileStreamResponse> HandleAsync(ImportRawStreamWithNameCommand request, CancellationToken cancellationToken)
        => ValueTask.FromResult(new FileStreamResponse(request.GetFileStream(), request.GetFileName() ?? "upload.bin"));
}

public sealed class ImportRawBytesCommand : StreamRequest, IRequest<byte[]>;

public sealed class ImportRawBytesCommandHandler : IRequestHandler<ImportRawBytesCommand, byte[]>
{
    public async ValueTask<byte[]> HandleAsync(ImportRawBytesCommand request, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await request.GetFileStream().CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}

public sealed class ImportRawBytesWithNameCommand : StreamRequest, IRequest<FileResponse>;

public sealed class ImportRawBytesWithNameCommandHandler : IRequestHandler<ImportRawBytesWithNameCommand, FileResponse>
{
    public async ValueTask<FileResponse> HandleAsync(ImportRawBytesWithNameCommand request, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await request.GetFileStream().CopyToAsync(buffer, cancellationToken);
        return new FileResponse(buffer.ToArray(), request.GetFileName() ?? "upload.bin");
    }
}
