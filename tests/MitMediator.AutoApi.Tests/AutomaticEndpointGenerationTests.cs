using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Tests;

public class AutomaticEndpointGenerationTests
{
    public static TheoryData<string, int, bool> RequestMatrix()
    {
        var data = new TheoryData<string, int, bool>();
        foreach (var prefix in new[] { "Get", "Update", "Post", "Create", "Delete" })
        {
            for (var keysCount = 0; keysCount <= 7; keysCount++)
            {
                data.Add(prefix, keysCount, false);
                data.Add(prefix, keysCount, true);
            }
        }

        return data;
    }

    public static TheoryData<int, bool> FileRequestMatrix()
    {
        var data = new TheoryData<int, bool>();
        for (var keysCount = 0; keysCount <= 7; keysCount++)
        {
            data.Add(keysCount, false);
            data.Add(keysCount, true);
        }

        return data;
    }

    public static TheoryData<Type, string> RouteConstraintMatrix()
    {
        return new TheoryData<Type, string>
        {
            { typeof(int), "{key:int}" },
            { typeof(long), "{key:long}" },
            { typeof(bool), "{key:bool}" },
            { typeof(DateTime), "{key:datetime}" },
            { typeof(DateTimeOffset), "{key:datetime}" },
            { typeof(decimal), "{key:decimal}" },
            { typeof(double), "{key:double}" },
            { typeof(float), "{key:float}" },
            { typeof(Guid), "{key:guid}" },
            { typeof(string), "{key}" }
        };
    }

    [Theory]
    [InlineData(true, MethodType.Put, "IFileRequest requires HTTP POST")]
    [InlineData(true, MethodType.Get, "IFileRequest requires HTTP POST")]
    [InlineData(false, (MethodType)999, "not supported")]
    public async Task UseAutoApi_RejectsUnsupportedMethodsBeforeStartup(bool file, MethodType method, string expected)
    {
        var type = TypeFactory.CreateApiRequestType("InvalidMatrixRequest", 0, file, method);
        await using var app = BuildApp(type, false);
        var exception = Assert.Throws<NotSupportedException>(() => app.UseAutoApi("api", [type.Assembly]));
        Assert.Contains(expected, exception.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Multipart_RequiresAntiforgeryUnlessExplicitlyDisabled(bool disabled)
    {
        var type = disabled ? typeof(ImportMatrix0Request) :
            TypeFactory.CreateApiRequestType("ImportProtectedRequest", 0, isFileRequest: true);
        await using var app = BuildApp(type, false);
        app.UseAutoApi("api", [type.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(app.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>());
        var metadata = endpoint.Metadata.GetMetadata<IAntiforgeryMetadata>();
        Assert.NotNull(metadata);
        Assert.Equal(!disabled, metadata.RequiresValidation);
    }

    [Theory]
    [MemberData(nameof(RequestMatrix))]
    public async Task UseAutoApi_DispatchesEveryMethodAndKeyCount(
        string prefix,
        int keysCount,
        bool taskHandler)
    {
        var requestType = TypeFactory.CreateApiRequestType(
            $"{prefix}MatrixRequest",
            keysCount);
        await using var app = BuildApp(requestType, taskHandler);
        var requestInfos = RequestHelper.GetRequestsInfos([requestType.Assembly], "api").ToArray();
        Assert.Contains(requestInfos, info => info.RequestType == requestType);

        app.UseAutoApi("api", [requestType.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(
            app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText!.StartsWith("api/", StringComparison.Ordinal));

        Assert.Equal(GetExpectedHttpMethod(prefix), GetHttpMethod(endpoint));
        Assert.Equal(GetExpectedPattern(keysCount), endpoint.RoutePattern.RawText);

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var path = MatrixPath(keysCount);
        using var message = new HttpRequestMessage(new HttpMethod(GetExpectedHttpMethod(prefix)), path);
        if (prefix is "Get" or "Delete")
        {
            // Excessive query nesting must fail before invoking the handler, for every key count.
            using var nested = new HttpRequestMessage(message.Method, path + "?" + new string('.', 65) + "x=1");
            using var invalid = await client.SendAsync(nested);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Null(app.Services.GetRequiredService<Capture>().Request);
        }
        else
        {
            message.Content = JsonContent.Create(new { Key = -1, Key1 = -1 });
        }

        using var response = await client.SendAsync(message);
        Assert.Equal(prefix == "Create" ? HttpStatusCode.Created : HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(42, await response.Content.ReadFromJsonAsync<int>());
        AssertRouteKeys(app, requestType, keysCount);
    }

    [Theory]
    [MemberData(nameof(FileRequestMatrix))]
    public async Task UseAutoApi_DispatchesMultipartRequestForEveryKeyCount(
        int keysCount,
        bool taskHandler)
    {
        var requestType = GetFileRequestType(keysCount);
        await using var app = BuildApp(requestType, taskHandler);

        app.UseAutoApi("api", [requestType.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(
            app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText!.StartsWith("api/", StringComparison.Ordinal));

        Assert.Equal("POST", GetHttpMethod(endpoint));
        Assert.Equal(GetExpectedPattern(keysCount), endpoint.RoutePattern.RawText);

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([0, 255, 13]), "formFile", "payload.bin");
        using var response = await client.PostAsync(MatrixPath(keysCount), form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(42, await response.Content.ReadFromJsonAsync<int>());
        AssertRouteKeys(app, requestType, keysCount);
        var capture = app.Services.GetRequiredService<Capture>();
        Assert.Equal("payload.bin", Assert.IsAssignableFrom<IFileRequest>(capture.Request).GetFileName());
        Assert.Equal(new byte[] { 0, 255, 13 }, capture.Bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseAutoApi_StreamWithSevenKeys_AcceptsRawPutWithoutFormValidation(bool taskHandler)
    {
        var requestType = typeof(UpdateStreamMatrixRequest);
        await using var app = BuildApp(requestType, taskHandler);
        app.UseAutoApi("api", [requestType.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(app.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>());
        Assert.Equal("PUT", GetHttpMethod(endpoint));
        Assert.Equal(GetExpectedPattern(7), endpoint.RoutePattern.RawText);
        var accepts = endpoint.Metadata.GetMetadata<IAcceptsMetadata>();
        Assert.NotNull(accepts);
        Assert.Equal(typeof(Stream), accepts.RequestType);
        Assert.Equal("application/octet-stream", Assert.Single(accepts.ContentTypes));
        Assert.Null(endpoint.Metadata.GetMetadata<IAntiforgeryMetadata>());
    }

    [Theory]
    [MemberData(nameof(RouteConstraintMatrix))]
    public async Task UseAutoApi_GeneratesExpectedRouteConstraint(
        Type keyType,
        string expectedKeyPattern)
    {
        var requestType = TypeFactory.CreateSingleKeyApiRequestType(
            $"GetMatrix{keyType.Name}Request",
            keyType);
        await using var app = BuildApp(requestType, taskHandler: false);

        app.UseAutoApi("api", [requestType.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(
            app.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText!.StartsWith("api/", StringComparison.Ordinal));

        Assert.Equal($"api/v1/matrix/{expectedKeyPattern}", endpoint.RoutePattern.RawText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseAutoApi_PostCreate_AdvertisesCreatedResponse(bool taskHandler)
    {
        var requestType = TypeFactory.CreateApiRequestType("CreateMatrixRequest", 0);
        await using var app = BuildApp(requestType, taskHandler);

        app.UseAutoApi("api", [requestType.Assembly]);
        await app.StartAsync();

        var endpoint = Assert.Single(
            app.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>());
        var produces = endpoint.Metadata.GetMetadata<IProducesResponseTypeMetadata>();

        Assert.NotNull(produces);
        Assert.Equal(StatusCodes.Status201Created, produces.StatusCode);
    }

    [Fact]
    public async Task UseAutoApi_WithoutRegisteredHandler_DoesNotGenerateEndpoint()
    {
        var requestType = TypeFactory.CreateApiRequestType("GetMatrixRequest", 0);
        await using var app = BuildAppWithoutHandler();

        app.UseAutoApi("api", [requestType.Assembly]);

        Assert.DoesNotContain(
            app.Services.GetRequiredService<EndpointDataSource>().Endpoints,
            endpoint => endpoint is RouteEndpoint route &&
                        route.RoutePattern.RawText!.StartsWith("api/", StringComparison.Ordinal));
    }

    private static WebApplication BuildApp(Type requestType, bool taskHandler)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel();
        builder.Services.AddOnlyMitMediator();
        builder.Services.AddSingleton<Capture>();
        var responseType = typeof(int);
        var handlerInterface = (taskHandler
                ? typeof(MitMediator.Tasks.IRequestHandler<,>)
                : typeof(IRequestHandler<,>))
            .MakeGenericType(requestType, responseType);
        var handlerType = (taskHandler
                ? typeof(TaskMatrixHandler<>)
                : typeof(MatrixHandler<>))
            .MakeGenericType(requestType);
        builder.Services.AddTransient(handlerInterface, handlerType);
        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        Assert.NotNull(app.Services.GetService(handlerInterface));
        return app;
    }

    private static WebApplication BuildAppWithoutHandler()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel();
        builder.Services.AddOnlyMitMediator();
        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        return app;
    }

    private static string GetExpectedPattern(int keysCount)
    {
        var pattern = "api/v1/matrix";
        if (keysCount == 0)
        {
            return pattern;
        }

        var keys = keysCount == 1
            ? "{key:int}"
            : string.Join("/", Enumerable.Range(1, keysCount).Select(index => $"{{key{index}:int}}"));
        return $"{pattern}/{keys}";
    }

    private static string GetExpectedHttpMethod(string prefix)
    {
        return prefix switch
        {
            "Get" => "GET",
            "Update" => "PUT",
            "Post" or "Create" => "POST",
            "Delete" => "DELETE",
            _ => throw new ArgumentOutOfRangeException(nameof(prefix), prefix, null)
        };
    }

    private static string GetHttpMethod(RouteEndpoint endpoint)
    {
        return Assert.Single(
            endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
    }

    private static Type GetFileRequestType(int keysCount)
    {
        return keysCount switch
        {
            0 => typeof(ImportMatrix0Request),
            1 => typeof(ImportMatrix1Request),
            2 => typeof(ImportMatrix2Request),
            3 => typeof(ImportMatrix3Request),
            4 => typeof(ImportMatrix4Request),
            5 => typeof(ImportMatrix5Request),
            6 => typeof(ImportMatrix6Request),
            7 => typeof(ImportMatrix7Request),
            _ => throw new ArgumentOutOfRangeException(nameof(keysCount))
        };
    }

    private static string MatrixPath(int count) =>
        "/api/v1/matrix" + string.Concat(Enumerable.Range(1, count).Select(i => $"/{i}"));

    private static void AssertRouteKeys(WebApplication app, Type requestType, int count)
    {
        var request = app.Services.GetRequiredService<Capture>().Request;
        Assert.IsType(requestType, request);
        for (var i = 1; i <= count; i++)
        {
            var property = requestType.GetProperty(count == 1 ? "Key" : $"Key{i}");
            Assert.Equal(i, property!.GetValue(request));
        }
    }

    private sealed class Capture
    {
        public object? Request { get; private set; }
        public byte[]? Bytes { get; private set; }

        public async Task<int> RecordAsync(object request, CancellationToken cancellationToken)
        {
            Request = request;
            if (request is FileRequest file)
                Bytes = await file.ReadToEndAsync(cancellationToken);
            return 42;
        }
    }

    private sealed class MatrixHandler<T>(Capture capture) : IRequestHandler<T, int> where T : IRequest<int>
    {
        public ValueTask<int> HandleAsync(T request, CancellationToken cancellationToken)
            => new(capture.RecordAsync(request, cancellationToken));
    }

    private sealed class TaskMatrixHandler<T>(Capture capture) : MitMediator.Tasks.IRequestHandler<T, int> where T : IRequest<int>
    {
        public Task<int> Handle(T request, CancellationToken cancellationToken)
            => capture.RecordAsync(request, cancellationToken);
    }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix0Request : FileRequest, IRequest<int>;

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix1Request : FileRequest, IRequest<int>, IKeyRequest<int>
{
    public int Key { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix2Request : FileRequest, IRequest<int>, IKeyRequest<int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix3Request : FileRequest, IRequest<int>, IKeyRequest<int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix4Request
    : FileRequest, IRequest<int>, IKeyRequest<int, int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
    public int Key4 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix5Request
    : FileRequest, IRequest<int>, IKeyRequest<int, int, int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
    public int Key4 { get; init; }
    public int Key5 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix6Request
    : FileRequest, IRequest<int>, IKeyRequest<int, int, int, int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
    public int Key4 { get; init; }
    public int Key5 { get; init; }
    public int Key6 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
[DisableAntiforgery]
public sealed class ImportMatrix7Request
    : FileRequest, IRequest<int>, IKeyRequest<int, int, int, int, int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
    public int Key4 { get; init; }
    public int Key5 { get; init; }
    public int Key6 { get; init; }
    public int Key7 { get; init; }
}

[Tag("matrix")]
[Suffix("")]
public sealed class UpdateStreamMatrixRequest
    : StreamRequest, IRequest<int>, IKeyRequest<int, int, int, int, int, int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public int Key3 { get; init; }
    public int Key4 { get; init; }
    public int Key5 { get; init; }
    public int Key6 { get; init; }
    public int Key7 { get; init; }
}
