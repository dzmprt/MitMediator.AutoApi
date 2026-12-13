using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Tests;

public class HttpContractTests
{
    [Theory]
    [InlineData("POST", "/api/v1/actions", 201)]
    [InlineData("DELETE", "/api/v1/actions", 200)]
    public async Task UnitResponses_HaveEmptyBodyAndNoInventedLocation(string method, string path, int status)
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST") request.Content = JsonContent.Create(new { });
        using var response = await client.SendAsync(request);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("count=invalid")]
    [InlineData("count=2147483648")]
    [InlineData("enabled=maybe")]
    [InlineData("amount=oops")]
    public async Task MalformedQuery_ReturnsBadRequest(string query)
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/v1/contract-values?" + query);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_RoundTripsIndexedObjectsAndNullableItems()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new DeleteContractValuesCommand
        {
            Filters = [new() { Label = "one" }, new() { Label = "two" }],
            Numbers = [0, null, 3]
        };
        var response = await mediator.SendAsync<DeleteContractValuesCommand, DeleteContractValuesCommand>(request, default);
        Assert.Equal(["one", "two"], response.Filters.Select(f => f.Label));
        Assert.Equal(request.Numbers, response.Numbers);

        using var client = app.GetTestClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var parameters = document.RootElement.GetProperty("paths").GetProperty("/api/v1/contract-values")
            .GetProperty("delete").GetProperty("parameters");
        Assert.Contains(parameters.EnumerateArray(), p => p.GetProperty("name").GetString() == "Numbers");
    }

    [Fact]
    public async Task StreamUpload_PreservesRouteQueryUnicodeNameAndBinaryBody()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new UpdateContractBlobCommand { Key = 42, Label = "a & b", Count = 0 };
        using var input = new ForwardOnlyStream([0, 255, 13, 10]);
        request.SetFile(input, "обложка 1.png");

        var response = await mediator.SendAsync<UpdateContractBlobCommand, ContractBlob>(request, default);

        Assert.Equal(42, response.Key);
        Assert.Equal("a & b", response.Label);
        Assert.Equal(0, response.Count);
        Assert.Equal("обложка 1.png", response.FileName);
        Assert.Equal(new byte[] { 0, 255, 13, 10 }, response.Data);
    }

    [Fact]
    public async Task StreamUpload_PostWithoutFileName_UsesTaskHandler()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new UploadContractBlobCommand();
        using var input = new MemoryStream("body"u8.ToArray());
        request.SetFile(input);

        Assert.Equal("body", await mediator.SendAsync<UploadContractBlobCommand, string>(request, default));
    }

    [Fact]
    public async Task StreamUpload_PostCreate_BindsTwoKeysAndReturnsEncodedLocation()
    {
        // Use Kestrel so the binder can distinguish escaped slashes from literal "%2F" via RawTarget.
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddOnlyMitMediator();
        builder.Services.AddTransient<IRequestHandler<CreateContractBlobCommand, CreatedBlob>, CreateBlobHandler>();
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.UseAutoApi("api", [typeof(CreateContractBlobCommand).Assembly]);
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var body = new ByteArrayContent([0, 255, 13]);
        body.Headers.ContentType = new("application/octet-stream");
        body.Headers.ContentDisposition = new("attachment") { FileName = "part 1.bin" };

        using var response = await client.PostAsync("/api/v1/blobs/42/a%2Fb?Label=front%26back", body);

        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/v1/blobs/42/a%2Fb/part%201.bin", response.Headers.Location?.OriginalString);
        var result = await response.Content.ReadFromJsonAsync<CreatedBlob>();
        Assert.Equal(new CreatedBlob(42, "a/b", "front&back", "part 1.bin", "00FF0D"), result);
    }

    [Fact]
    public async Task StreamUpload_EmptyBodyRoundTrips()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new UpdateContractBlobCommand { Key = 1 };
        request.SetFile(Stream.Null);

        var result = await mediator.SendAsync<UpdateContractBlobCommand, ContractBlob>(request, default);

        Assert.Empty(result.Data);
        Assert.Null(result.FileName);
    }

    [Fact]
    public async Task StreamUpload_MalformedDispositionReturnsBadRequest()
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var content = new ByteArrayContent([1]);
        content.Headers.ContentType = new("application/octet-stream");
        content.Headers.TryAddWithoutValidation("Content-Disposition", "invalid header");

        using var response = await client.PutAsync("/api/v1/blobs/1", content);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task StreamUpload_RejectsWrongContentTypeAndInvalidQuery()
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var wrong = await client.PutAsync("/api/v1/blobs/1", new StringContent("wrong"));
        Assert.Equal(System.Net.HttpStatusCode.UnsupportedMediaType, wrong.StatusCode);
        using var content = new ByteArrayContent([1]);
        content.Headers.ContentType = new("application/octet-stream");
        using var invalid = await client.PutAsync("/api/v1/blobs/1?Count=bad", content);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task OpenApi_StreamUpload_DescribesRawBodyRouteAndQuery()
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var doc = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var operation = doc.RootElement.GetProperty("paths").GetProperty("/api/v1/blobs/{key}").GetProperty("put");
        var parameters = operation.GetProperty("parameters").EnumerateArray().ToArray();
        Assert.Single(parameters, p => p.GetProperty("in").GetString() == "path");
        Assert.Contains(parameters, p => p.GetProperty("name").GetString() == "Label");
        Assert.DoesNotContain(parameters, p => p.GetProperty("name").GetString() == "Key");
        Assert.Contains(parameters, p => p.GetProperty("in").GetString() == "header" &&
            p.GetProperty("name").GetString() == "Content-Disposition");
        var body = operation.GetProperty("requestBody").GetProperty("content");
        Assert.Equal("application/octet-stream", Assert.Single(body.EnumerateObject()).Name);
        Assert.Equal("binary", body.GetProperty("application/octet-stream").GetProperty("schema").GetProperty("format").GetString());
    }

    [Fact]
    public async Task Registration_DoesNotConstructHandlersOrDuplicateRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddTransient<IRequestHandler<GetContractValuesQuery, ContractValues>>(
            _ => throw new InvalidOperationException("Handler should only be resolved during a request"));
        await using var app = builder.Build();
        var assembly = typeof(GetContractValuesQuery).Assembly;
        app.UseAutoApi("api", [assembly, assembly]);
        await app.StartAsync();

        var routes = app.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>();
        Assert.Single(routes.Endpoints);
    }

    [Fact]
    public async Task Get_PreservesQueryValuesThroughHttpMediator()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new GetContractValuesQuery
        {
            Amount = 12.34m,
            Enabled = false,
            Count = 0,
            Key = "ordinary",
            Filter = new() { Label = "nested" }
        };

        var response = await mediator.SendAsync<GetContractValuesQuery, ContractValues>(request, default);

        Assert.Equal(new ContractValues(12.34m, false, 0, "ordinary", "nested"), response);

        using var client = app.GetTestClient();
        var lowerCase = await client.GetFromJsonAsync<ContractValues>(
            "/api/v1/contract-values?amount=12.34&filter.label=lowercase");
        Assert.Equal(new ContractValues(12.34m, null, null, null, "lowercase"), lowerCase);
    }

    [Fact]
    public async Task Multipart_BindsFileAndDtoFieldsThroughHttpMediator()
    {
        await using var app = await StartAppAsync();
        using var services = CreateClientServices(app);
        var mediator = new HttpMediator.HttpMediator(services, "api");
        var request = new ImportContractFileCommand
        {
            Key = 42,
            Label = "upload",
            Enabled = false,
            Filter = new() { Label = "nested" },
            Numbers = [0, 7]
        };
        using var upload = new MemoryStream("contents"u8.ToArray());
        request.SetFile(upload, "sample.txt");

        var response = await mediator.SendAsync<ImportContractFileCommand, ContractFile>(request, default);

        Assert.Equal(42, response.Key);
        Assert.Equal("upload", response.Label);
        Assert.False(response.Enabled);
        Assert.Equal("nested", response.NestedLabel);
        Assert.NotNull(response.Numbers);
        Assert.Equal([0, 7], response.Numbers);
        Assert.Equal("sample.txt", response.FileName);
        Assert.Equal("contents", response.Contents);
    }

    [Fact]
    public async Task OpenApi_ExcludesRouteKeyFromActualJsonBodySchema()
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;
        var operation = root.GetProperty("paths").GetProperty("/api/v1/contract-values/{key}").GetProperty("put");
        var parameter = Assert.Single(operation.GetProperty("parameters").EnumerateArray());
        Assert.Equal("key", parameter.GetProperty("name").GetString());
        Assert.Equal("path", parameter.GetProperty("in").GetString());
        var bodySchema = operation.GetProperty("requestBody").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        var property = Assert.Single(ResolveSchema(root, bodySchema).GetProperty("properties").EnumerateObject());
        Assert.Equal("note", property.Name);

        var responseSchema = operation.GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        Assert.True(ResolveSchema(root, responseSchema).GetProperty("properties").TryGetProperty("key", out _));
    }

    [Fact]
    public async Task OpenApi_DescribesBinaryDownloadAndExcludesMultipartRouteKey()
    {
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;
        var path = root.GetProperty("paths").GetProperty("/api/v1/contract-files/{key}");
        var content = path.GetProperty("get").GetProperty("responses").GetProperty("200").GetProperty("content");
        Assert.Equal("image/png", Assert.Single(content.EnumerateObject()).Name);

        var parts = path.GetProperty("post").GetProperty("requestBody").GetProperty("content")
            .GetProperty("multipart/form-data").GetProperty("schema").GetProperty("allOf");
        var fields = parts.EnumerateArray().SelectMany(part =>
            ResolveSchema(root, part).GetProperty("properties").EnumerateObject()).Select(p => p.Name).ToList();
        Assert.Contains("formFile", fields);
        Assert.Contains("label", fields);
        Assert.DoesNotContain("key", fields, StringComparer.OrdinalIgnoreCase);
    }

    private static JsonElement ResolveSchema(JsonElement document, JsonElement schema)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var schemaName = reference.GetString()!.Split('/')[^1];
            return document.GetProperty("components").GetProperty("schemas").GetProperty(schemaName);
        }

        return schema;
    }

    private static async Task<WebApplication> StartAppAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddOpenApi();
        builder.Services.AddOnlyMitMediator();
        builder.Services.AddTransient<IRequestHandler<CreateActionCommand, Unit>, UnitHandler<CreateActionCommand>>();
        builder.Services.AddTransient<IRequestHandler<DeleteActionCommand, Unit>, UnitHandler<DeleteActionCommand>>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<IRequestHandler<UpdateContractBlobCommand, ContractBlob>, BlobHandler>();
        builder.Services.AddTransient<MitMediator.Tasks.IRequestHandler<UploadContractBlobCommand, string>, UploadHandler>();
        builder.Services.AddTransient<IRequestHandler<GetContractFileQuery, FileResponse>, DownloadHandler>();
        builder.Services.AddTransient<IRequestHandler<DeleteContractValuesCommand, DeleteContractValuesCommand>, DeleteHandler>();
        builder.Services.AddTransient<IRequestHandler<GetContractValuesQuery, ContractValues>, GetValuesHandler>();
        builder.Services.AddTransient<IRequestHandler<ImportContractFileCommand, ContractFile>, ImportFileHandler>();
        builder.Services.AddTransient<IRequestHandler<UpdateContractValuesCommand, UpdateContractValuesCommand>, UpdateValuesHandler>();
        var app = builder.Build();
        app.UseAutoApi("api", [typeof(GetContractValuesQuery).Assembly]);
        app.MapOpenApi();
        await app.StartAsync();
        return app;
    }

    private static ServiceProvider CreateClientServices(WebApplication app)
    {
        var services = new ServiceCollection();
        services.AddHttpClient(string.Empty, client => client.BaseAddress = new Uri("http://localhost"))
            .ConfigurePrimaryHttpMessageHandler(() => app.GetTestServer().CreateHandler());
        return services.BuildServiceProvider();
    }

    private sealed class UnitHandler<T> : IRequestHandler<T, Unit> where T : IRequest
    {
        public ValueTask<Unit> HandleAsync(T request, CancellationToken cancellationToken)
            => ValueTask.FromResult(Unit.Value);
    }

    private sealed class ForwardOnlyStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }

    private sealed class CreateBlobHandler : IRequestHandler<CreateContractBlobCommand, CreatedBlob>
    {
        public async ValueTask<CreatedBlob> HandleAsync(CreateContractBlobCommand request, CancellationToken cancellationToken)
        {
            using var output = new MemoryStream();
            await request.GetFileStream().CopyToAsync(output, cancellationToken);
            return new(request.Key1, request.Key2, request.Label, request.GetFileName()!, Convert.ToHexString(output.ToArray()));
        }
    }

    private sealed class BlobHandler(Microsoft.AspNetCore.Http.IHttpContextAccessor accessor)
        : IRequestHandler<UpdateContractBlobCommand, ContractBlob>
    {
        public async ValueTask<ContractBlob> HandleAsync(UpdateContractBlobCommand request, CancellationToken cancellationToken)
        {
            var http = accessor.HttpContext!.Request;
            Assert.Same(http.Body, request.GetFileStream());
            Assert.False(http.Query.ContainsKey("Key"));
            using var output = new MemoryStream();
            await request.GetFileStream().CopyToAsync(output, cancellationToken);
            return new(request.Key, request.Label, request.Count, request.GetFileName(), output.ToArray());
        }
    }

    private sealed class UploadHandler : MitMediator.Tasks.IRequestHandler<UploadContractBlobCommand, string>
    {
        public async Task<string> Handle(UploadContractBlobCommand request, CancellationToken cancellationToken)
        {
            Assert.Null(request.GetFileName());
            using var reader = new StreamReader(request.GetFileStream(), leaveOpen: true);
            return await reader.ReadToEndAsync(cancellationToken);
        }
    }

    private sealed class DownloadHandler : IRequestHandler<GetContractFileQuery, FileResponse>
    {
        public ValueTask<FileResponse> HandleAsync(GetContractFileQuery request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FileResponse([1, 2], "sample.png"));
    }

    private sealed class DeleteHandler : IRequestHandler<DeleteContractValuesCommand, DeleteContractValuesCommand>
    {
        public ValueTask<DeleteContractValuesCommand> HandleAsync(DeleteContractValuesCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(request);
    }

    private sealed class GetValuesHandler : IRequestHandler<GetContractValuesQuery, ContractValues>
    {
        public ValueTask<ContractValues> HandleAsync(GetContractValuesQuery request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new ContractValues(
                request.Amount, request.Enabled, request.Count, request.Key, request.Filter?.Label));
    }

    private sealed class ImportFileHandler : IRequestHandler<ImportContractFileCommand, ContractFile>
    {
        public async ValueTask<ContractFile> HandleAsync(
            ImportContractFileCommand request, CancellationToken cancellationToken) =>
            new(request.Key, request.Label, request.Enabled, request.Filter?.Label, request.Numbers,
                request.GetFileName(), Encoding.UTF8.GetString(await request.ReadToEndAsync(cancellationToken)));
    }

    private sealed class UpdateValuesHandler : IRequestHandler<UpdateContractValuesCommand, UpdateContractValuesCommand>
    {
        public ValueTask<UpdateContractValuesCommand> HandleAsync(
            UpdateContractValuesCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(request);
    }
}

[Pattern("api/v1/contract-values")]
public sealed class GetContractValuesQuery : IRequest<ContractValues>
{
    public decimal Amount { get; init; }
    public bool? Enabled { get; init; }
    public int? Count { get; init; }
    public string? Key { get; init; }
    public ContractFilter? Filter { get; init; }
}

public sealed class ContractFilter
{
    public string? Label { get; init; }
}

public sealed record ContractValues(decimal Amount, bool? Enabled, int? Count, string? Key, string? Label);

[Pattern("api/v1/contract-files/{key}")]
[DisableAntiforgery]
public sealed class ImportContractFileCommand : FileRequest, IKeyRequest<int>, IRequest<ContractFile>
{
    public int Key { get; init; }
    public string? Label { get; init; }
    public bool? Enabled { get; init; }
    public ContractFilter? Filter { get; init; }
    public int[]? Numbers { get; init; }
}

public sealed record ContractFile(
    int Key, string? Label, bool? Enabled, string? NestedLabel, int[]? Numbers, string FileName, string Contents);

[Pattern("api/v1/contract-values/{key}")]
public sealed class UpdateContractValuesCommand : IKeyRequest<int>, IRequest<UpdateContractValuesCommand>
{
    public int Key { get; init; }
    public string? Note { get; init; }
}

[Pattern("api/v1/contract-values")]
public sealed class DeleteContractValuesCommand : IRequest<DeleteContractValuesCommand>
{
    public List<ContractFilter> Filters { get; init; } = [];
    public int?[] Numbers { get; init; } = [];
}

[Pattern("api/v1/contract-files/{key}")]
[ResponseContentType("image/png")]
public sealed class GetContractFileQuery : KeyRequest<int>, IRequest<FileResponse>;

[Pattern("api/v1/blobs/{key1}/{key2}")]
public struct CreateContractBlobCommand : IStreamRequest, IKeyRequest<int, string>, IRequest<CreatedBlob>
{
    private Stream _body;
    private string? _name;
    public int Key1 { get; init; }
    public string Key2 { get; init; }
    public string? Label { get; init; }

    public void SetFile(Stream file, string? fileName = null) => (_body, _name) = (file, fileName);
    public Stream GetFileStream() => _body;
    public string? GetFileName() => _name;
}

public sealed record CreatedBlob(int Parent, string Folder, string? Label, string Name, string Hex) : IResourceKey
{
    public string GetResourceKey() => Name;
}

[Pattern("api/v1/blobs/{key}")]
public sealed class UpdateContractBlobCommand : StreamRequest, IKeyRequest<int>, IRequest<ContractBlob>
{
    [JsonIgnore]
    public int Key { get; init; }

    public string? Label { get; init; }
    public int? Count { get; init; }
}

public sealed record ContractBlob(int Key, string? Label, int? Count, string? FileName, byte[] Data);

[Pattern("api/v1/blobs")]
public sealed class UploadContractBlobCommand : StreamRequest, IRequest<string>;

[Pattern("api/v1/actions")]
public sealed class CreateActionCommand : IRequest;

[Pattern("api/v1/actions")]
public sealed class DeleteActionCommand : IRequest;
