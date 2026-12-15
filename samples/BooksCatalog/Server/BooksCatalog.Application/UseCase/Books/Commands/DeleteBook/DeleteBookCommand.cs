using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace BooksCatalog.Application.UseCase.Books.Commands.DeleteBook;

/// <summary>
/// Delete book command.
/// </summary>
[EnableRateLimiting(RateLimiterPolicyNames.AddOrUpdateBookLimit)]
public class DeleteBookCommand : KeyRequest<int>, IRequest;