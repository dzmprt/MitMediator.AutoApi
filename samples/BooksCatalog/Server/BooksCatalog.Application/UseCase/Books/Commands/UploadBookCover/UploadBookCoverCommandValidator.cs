using BooksCatalog.Domain;
using FluentValidation;

namespace BooksCatalog.Application.UseCase.Books.Commands.UploadBookCover;

/// <summary>
/// Validator for <see cref="UploadBookCoverCommand"/>
/// </summary>
public class UploadBookCoverCommandValidator : AbstractValidator<UploadBookCoverCommand>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UploadBookCoverCommandValidator"/>.
    /// </summary>
    public UploadBookCoverCommandValidator()
    {
        RuleFor(c => c.Key).GreaterThan(0);
        RuleFor(c => c.GetFileStream().Length).LessThanOrEqualTo(Book.MaxCoverBytes)
            .When(c => c.GetFileStream().CanSeek);
    }
}