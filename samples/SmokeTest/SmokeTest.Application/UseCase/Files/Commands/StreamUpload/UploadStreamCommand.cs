using MitMediator;
using MitMediator.AutoApi.Abstractions;

namespace SmokeTest.Application.UseCase.Files.Commands.StreamUpload;

public sealed class UploadStreamCommand : StreamRequest, IRequest<StreamReceipt>;

public sealed class UploadStreamCommandHandler : IRequestHandler<UploadStreamCommand, StreamReceipt>
{
    public ValueTask<StreamReceipt> HandleAsync(UploadStreamCommand request, CancellationToken cancellationToken)
        => StreamReceipt.ReadAsync(request, null, null, cancellationToken);
}
