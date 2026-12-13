namespace MitMediator.AutoApi.HttpMediator;

internal readonly struct ClientRequestPipeline<TRequest, TResponse>(
    IReadOnlyList<IClientPipelineBehavior<TRequest, TResponse>> behaviors,
    IClientRequestHandler<TRequest, TResponse> handler,
    int index = 0) : IClientRequestHandlerNext<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public ValueTask<TResponse> InvokeAsync(TRequest request, CancellationToken cancellationToken)
    {
        if (index == behaviors.Count)
            return handler.HandleAsync(request, cancellationToken);

        // A retry must pass through the same downstream behaviors as the first attempt.
        var next = new ClientRequestPipeline<TRequest, TResponse>(behaviors, handler, index + 1);
        return behaviors[index].HandleAsync(request, next, cancellationToken);
    }
}
