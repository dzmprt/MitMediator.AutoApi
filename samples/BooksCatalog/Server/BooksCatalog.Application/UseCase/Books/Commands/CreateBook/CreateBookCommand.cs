using BooksCatalog.Domain;
using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace BooksCatalog.Application.UseCase.Books.Commands.CreateBook;

/// <summary>
/// Create book command.
/// </summary>
[EnableRateLimiting(RateLimiterPolicyNames.AddOrUpdateBookLimit)]
public struct CreateBookCommand : IRequest<CreatedBookResponse>
{
    /// <summary>
    /// Title.
    /// </summary>
    public required string Title { get; init; }
    
    /// <summary>
    /// Author id.
    /// </summary>
    public int AuthorId { get; init; }
    
    /// <summary>
    /// Genre.
    /// </summary>
    public required string GenreName { get; init; }
}