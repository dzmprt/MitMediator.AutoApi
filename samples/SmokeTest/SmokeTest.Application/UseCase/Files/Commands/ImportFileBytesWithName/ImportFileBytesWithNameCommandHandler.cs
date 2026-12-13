using MitMediator;
using MitMediator.AutoApi.Abstractions;

namespace SmokeTest.Application.UseCase.Files.Commands.ImportFileBytesWithName;

public class ImportFileBytesWithNameCommandHandler : IRequestHandler<ImportFileBytesWithNameCommand, FileResponse>
{
    public async ValueTask<FileResponse> HandleAsync(ImportFileBytesWithNameCommand request, CancellationToken cancellationToken)
    {
        var bytes = await request.ReadToEndAsync(cancellationToken);
        return new FileResponse(bytes, request.GetFileName());
    }
}
