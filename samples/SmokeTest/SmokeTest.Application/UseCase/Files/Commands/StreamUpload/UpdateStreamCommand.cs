using System.Text.Json.Serialization;
using MitMediator;
using MitMediator.AutoApi.Abstractions;

namespace SmokeTest.Application.UseCase.Files.Commands.StreamUpload;

public sealed class UpdateStreamCommand : StreamRequest, IKeyRequest<int>, IRequest<StreamReceipt>
{
    [JsonIgnore]
    public int Key { get; init; }

    public string? Label { get; init; }
}

public sealed class UpdateStreamCommandHandler : IRequestHandler<UpdateStreamCommand, StreamReceipt>
{
    public ValueTask<StreamReceipt> HandleAsync(UpdateStreamCommand request, CancellationToken cancellationToken)
        => StreamReceipt.ReadAsync(request, request.Key, request.Label, cancellationToken);
}
