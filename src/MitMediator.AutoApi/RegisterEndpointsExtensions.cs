using System.Reflection;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi;

public static class RegisterEndpointsExtensions
{
    /// <summary>
    /// Register all IRequest as minimal API endpoints.
    /// </summary>
    /// <param name="app"><see cref="IEndpointRouteBuilder"/>.</param>
    /// <param name="basePath">Base path (for example, "api")</param>
    /// <param name="requestsAssemblies">Assembly to scan.</param>
    /// <returns><see cref="IEndpointRouteBuilder"/></returns>
    public static WebApplication UseAutoApi(this WebApplication app, string? basePath = null,
        Assembly[]? requestsAssemblies = null)
    {
        requestsAssemblies ??= AppDomain.CurrentDomain.GetAssemblies();
        var requestsInfos = RequestHelper.GetRequestsInfos(requestsAssemblies, basePath);
        foreach (var request in requestsInfos)
        {
            if (request.IsIgnored)
            {
                continue;
            }

            app.MapRequest(request);
        }

        return app;
    }

    private static void MapRequest(this WebApplication app, RequestInfo requestInfo)
    {
        var services = app.Services.GetRequiredService<IServiceProviderIsService>();
        var requestType = requestInfo.RequestType;
        var responseType = requestInfo.ResponseType;
        Type endpointsType;
        if (services.IsService(typeof(IRequestHandler<,>).MakeGenericType(requestType, responseType)))
            endpointsType = typeof(EndpointsMethods);
        else if (services.IsService(typeof(MitMediator.Tasks.IRequestHandler<,>).MakeGenericType(requestType, responseType)))
            endpointsType = typeof(EndpointsMethodsForTaskHandlers);
        else
            return;

        var isStream = typeof(IStreamRequest).IsAssignableFrom(requestType);
        var fromQuery = isStream || requestInfo.MethodType is MethodType.Get or MethodType.Delete;
        var isFile = typeof(IFileRequest).IsAssignableFrom(requestType);
        if (isFile && requestInfo.MethodType is not (MethodType.Post or MethodType.PostCreate))
            throw new NotSupportedException("IFileRequest requires HTTP POST.");

        var methods = fromQuery ? QueryMethods : isFile ? FileMethods : BodyMethods;
        var keyTypes = requestInfo.KeyTypes;
        var factory = endpointsType.GetMethod(methods[keyTypes.Length], BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod([requestType, responseType, .. keyTypes]);
        var requestDelegate = (Delegate)factory.Invoke(null, [requestInfo])!;
        var pattern = requestInfo.PatternWithTypesOfRoutParams;
        var routeHandlerBuilder = requestInfo.MethodType switch
        {
            MethodType.Get => app.MapGet(pattern, requestDelegate),
            MethodType.Put => app.MapPut(pattern, requestDelegate),
            MethodType.Post or MethodType.PostCreate => app.MapPost(pattern, requestDelegate),
            MethodType.Delete => app.MapDelete(pattern, requestDelegate),
            _ => throw new NotSupportedException($"Http method {requestInfo.MethodType} is not supported")
        };

        var status = requestInfo.MethodType == MethodType.PostCreate
            ? StatusCodes.Status201Created : StatusCodes.Status200OK;
        if (responseType == typeof(Unit))
            routeHandlerBuilder.Produces(status);
        else if (responseType == typeof(byte[]) ||
                responseType == typeof(FileResponse) ||
                responseType == typeof(FileStreamResponse) ||
                typeof(Stream).IsAssignableFrom(responseType))
        {
            routeHandlerBuilder.Produces(StatusCodes.Status200OK, typeof(Stream),
                requestInfo.ContentType ?? "application/octet-stream");
        }
        else
            routeHandlerBuilder.Produces(status, responseType,
                responseType == typeof(string) ? requestInfo.ContentType : null);

        if (isStream)
            routeHandlerBuilder.Accepts<Stream>("application/octet-stream");

        if (fromQuery)
        {
            routeHandlerBuilder.AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Parameters ??= new List<IOpenApiParameter>();
                if (isStream)
                {
                    if (operation.RequestBody?.Content?["application/octet-stream"] is { } media)
                        media.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" };
                    operation.Parameters.Add(new OpenApiParameter
                    {
                        Name = "Content-Disposition",
                        In = ParameterLocation.Header,
                        Description = "Optional attachment file name (filename* or filename).",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                    });
                }

                foreach (var parameter in OpenApiParameterGenerator.GenerateFromType(requestType))
                    operation.Parameters.Add(parameter);

                return Task.CompletedTask;
            });
        }

        if (!fromQuery && requestInfo.IsKeyRequest)
        {
            routeHandlerBuilder.AddOpenApiOperationTransformer((operation, context, _) =>
            {
                var serializerOptions = context.ApplicationServices.GetRequiredService<IOptions<JsonOptions>>()
                    .Value.SerializerOptions;
                OpenApiParameterGenerator.RemoveKeyPropertiesFromRequestBody(
                    operation, requestInfo.RequestType, serializerOptions, context.Document);
                return Task.CompletedTask;
            });
        }

        var pluralizedTag = requestInfo.PluralizedTag;
        if (!string.IsNullOrWhiteSpace(pluralizedTag))
        {
            pluralizedTag = char.ToUpper(pluralizedTag[0]) + pluralizedTag[1..];
            routeHandlerBuilder = routeHandlerBuilder.WithTags(pluralizedTag);
        }

        routeHandlerBuilder.WithDescription(!string.IsNullOrWhiteSpace(requestInfo.Description)
            ? requestInfo.Description
            : $"{requestInfo.MethodType.ToString().ToUpperInvariant()} {requestInfo.Pattern}");

        routeHandlerBuilder.WithGroupName(requestInfo.Version);

        if (requestInfo.IsDisableAntiforgery)
        {
            routeHandlerBuilder.DisableAntiforgery();
        }

        if (requestInfo.RateLimiterPolicyName != null)
        {
            routeHandlerBuilder.RequireRateLimiting(requestInfo.RateLimiterPolicyName);
        }
    }

    private static readonly string[] QueryMethods =
    [
        nameof(EndpointsMethods.WithGetParams),
        nameof(EndpointsMethods.WithGetParamsAnd1Key),
        nameof(EndpointsMethods.WithGetParamsAnd2Keys),
        nameof(EndpointsMethods.WithGetParamsAnd3Keys),
        nameof(EndpointsMethods.WithGetParamsAnd4Keys),
        nameof(EndpointsMethods.WithGetParamsAnd5Keys),
        nameof(EndpointsMethods.WithGetParamsAnd6Keys),
        nameof(EndpointsMethods.WithGetParamsAnd7Keys),
    ];

    private static readonly string[] BodyMethods =
    [
        nameof(EndpointsMethods.WithBody),
        nameof(EndpointsMethods.WithBodyAnd1Key),
        nameof(EndpointsMethods.WithBodyAnd2Keys),
        nameof(EndpointsMethods.WithBodyAnd3Keys),
        nameof(EndpointsMethods.WithBodyAnd4Keys),
        nameof(EndpointsMethods.WithBodyAnd5Keys),
        nameof(EndpointsMethods.WithBodyAnd6Keys),
        nameof(EndpointsMethods.WithBodyAnd7Keys),
    ];

    private static readonly string[] FileMethods =
    [
        nameof(EndpointsMethods.FormWithFile),
        nameof(EndpointsMethods.FormWithFileAnd1Key),
        nameof(EndpointsMethods.FormWithFileAnd2Key),
        nameof(EndpointsMethods.FormWithFileAnd3Key),
        nameof(EndpointsMethods.FormWithFileAnd4Key),
        nameof(EndpointsMethods.FormWithFileAnd5Key),
        nameof(EndpointsMethods.FormWithFileAnd6Key),
        nameof(EndpointsMethods.FormWithFileAnd7Key),
    ];
}
