using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MitMediator;

namespace BooksCatalog.Application.Behaviors;

/// <summary>
/// Request validation pipeline behavior. 
/// </summary>
/// <typeparam name="TRequest">Request type.</typeparam>
/// <typeparam name="TResponse">Response type.</typeparam>
internal class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationBehavior{TRequest,TResponse}"/>.
    /// </summary>
    /// <param name="serviceProvider"><see cref="IServiceProvider"/>.</param>
    public ValidationBehavior(IServiceProvider serviceProvider)
    {
        _validators = serviceProvider.GetServices<IValidator<TRequest>>();
    }

    /// <inheritdoc/>
    public async ValueTask<TResponse> HandleAsync(TRequest request, IRequestHandlerNext<TRequest, TResponse> next, CancellationToken cancellationToken)
    {
        List<FluentValidation.Results.ValidationFailure>? failures = null;
        foreach (var validator in _validators)
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                (failures ??= []).AddRange(validation.Errors);
        }

        if (failures is not null) throw new ValidationException(failures);

        return await next.InvokeAsync(request, cancellationToken);    
    }
}