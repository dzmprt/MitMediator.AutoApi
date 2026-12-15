using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace BooksCatalog.Application.UseCase.Books.Commands.UploadBookCover;

[EnableRateLimiting(RateLimiterPolicyNames.AddOrUpdateBookLimit)]
public class UploadBookCoverCommand : StreamRequest, IKeyRequest<int>, IRequest
{
    /// <summary>
    /// Book id.
    /// </summary>
    public int Key { get; init; }
}