using BooksCatalog.Domain;
using MitMediator.AutoApi.Abstractions;

namespace BooksCatalog.Application.UseCase.Authors.Commands.CreateAuthor;

[method: System.Text.Json.Serialization.JsonConstructor]
public sealed record CreateAuthorResponse(int AuthorId, string FirstName, string LastName) : IResourceKey
{
    public CreateAuthorResponse(Author author) : this(author.AuthorId, author.FirstName, author.LastName) { }

    public string GetResourceKey() => AuthorId.ToString();
}
