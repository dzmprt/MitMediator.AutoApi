using BooksCatalog.Domain;
using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace BooksCatalog.Application.UseCase.Books.Commands.UpdateBook;

/// <summary>
/// Update book command.
/// </summary>
[EnableRateLimiting(RateLimiterPolicyNames.AddOrUpdateBookLimit)]
public class UpdateBookCommand : KeyRequest<int>, IRequest<Book>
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