using System.Security.Cryptography;
using MitMediator.AutoApi.Abstractions;

namespace SmokeTest.Application.UseCase.Files.Commands.StreamUpload;

public sealed record StreamReceipt(int? Key, string? Label, string? FileName, string Sha256)
{
    internal static async ValueTask<StreamReceipt> ReadAsync(
        IStreamRequest request, int? key, string? label, CancellationToken cancellationToken)
    {
        var hash = await SHA256.HashDataAsync(request.GetFileStream(), cancellationToken);
        return new StreamReceipt(key, label, request.GetFileName(), Convert.ToHexString(hash));
    }
}
