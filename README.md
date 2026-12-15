[![Build and Test](https://github.com/dzmprt/MitMediator/actions/workflows/dotnet.yml/badge.svg)](https://github.com/dzmprt/MitMediator/actions/workflows/dotnet.yml)
![NuGet](https://img.shields.io/nuget/v/MitMediator.AutoApi)
![.NET 10.0](https://img.shields.io/badge/Version-.NET%2010-informational?style=flat&logo=dotnet)
![License](https://img.shields.io/github/license/dzmprt/MitMediator.AutoApi)

# MitMediator.AutoApi

## An extension for [MitMediator](https://github.com/dzmprt/MitMediator) that automatically registers API endpoints and generates strongly-typed HTTP clients from mediator request types, with customizable behavior driven by attributes

- [🚀 Installation](#-Installation)
- [How It Works](#how-it-works)
- [Examples](#examples)
- [Change default mapping](#change-default-mapping)
- [Rate limiting](#rate-limiting)
- [Upload and download files](#upload-and-download-files)
- [X-Total-Count Header](#x-total-count-header)
- [Location header](#location-header)
- [Auto client HttpMediator](#auto-client-httpmediator)
- [Samples](./samples)
- [License](LICENSE)

## 🚀 Installation

### 1. Add package

```bash
# for ASP.NET API projects
dotnet add package MitMediator.AutoApi -v 10.1.0-rc-3

# for application layer
dotnet add package MitMediator.AutoApi.Abstractions -v 10.1.0-rc-3

# for client application (MAUI, Blazor, UWP, etc.)
dotnet add package MitMediator.AutoApi.HttpMediator -v 10.1.0-rc-3
```

### 2. Use extension for IEndpointRouteBuilder

```csharp
var builder = WebApplication.CreateBuilder(args);
// Register handlers and IMediator.
builder.Services.AddMitMediator();

var app = builder.Build();

// Automatically maps endpoints based on IRequest
app.UseAutoApi();

app.Run();
```

> To use base path "**api**" and select assemblies to scan: `app.UseAutoApi("api", new []{typeof(GetQuery).Assembly});`

### 3. Done! All public requests have endpoints

## How It Works

1. Scans all loaded assemblies for `IRequest` types
2. Dynamically generates and registers endpoints for each match
3. Maps routes using `MapPost`, `MapGet`, `MapPut`, and `MapDelete`, internally calling `IMediator.SendAsync`

### Transformation Logic

HTTP Method is inferred from the leading verb in the type name:

| Request name start with | HTTP Method         |
|-------------------------|---------------------|
| `get`                   | GET                 |
| `load`                  | GET                 |
| `download`              | GET                 |
| `fetch`                 | GET                 |
| `update`                | PUT                 |
| `change`                | PUT                 |
| `edit`                  | PUT                 |
| `modify`                | PUT                 |
| `put`                   | PUT                 |
| `set`                   | PUT                 |
| `reset`                 | PUT                 |
| `post`                  | POST                |
| `import`                | POST                |
| `upload`                | POST                |
| `add`                   | POST (201 response) |
| `create`                | POST (201 response) |
| `delete`                | DELETE              |
| `remove`                | DELETE              |
| `drop`                  | DELETE              |

Resource Name (main tag) is derived from the first noun after the verb, and pluralized:

- Book -> /books
- Author -> /authors

Route suffix includes any remaining parts of the type name, converted to lowercase and kebab-case:

- Count -> /count
- WithAuthor -> /with-author

> Custom suffix will be added as is

Suffixes `Command`, `Query`, and `Request` are automatically removed from the end

Version prefix (v1, v2, etc.) is prepended to the route as part of the base path

> Default version is `v1`

## Examples

| Request name                | Endpoint                       |
|-----------------------------|--------------------------------|
| GetBookCountQuery           | `GET /v1/books/count`          |
| CreateBookCommand           | `POST /v1/books`                |
| RemoveBookWithAuthorCommand | `DELETE /v1/books/with-author` |
| UpdateAuthorBioRequest      | `PUT /v1/authors/bio`          |

### `GET` endpoint with query params

GET and DELETE support nested fields such as `Filter.Label=blue`, repeated scalar values such as
`Ids=1&Ids=2`, and indexed objects such as `Filters[0].Label=blue&Filters[1].Label=red`.
Start indices at zero and keep them consecutive. Invalid numbers, dates and enum names return HTTP 400.

```csharp
// Api URL: GET /v1/books?limit=1&offset=1&freeText=clara
public struct GetBooksQuery : IRequest<Book[]>
{
    public int? Limit { get; init; }

    public int? Offset { get; init; }

    public string? FreeText { get; init; }
}
```

### `POST` endpoint with 201 response

```csharp
// Api URL: POST /v1/books
public class CreateBookCommand : IRequest<Book>
{
    public string Title { get; init; }

    public int AuthorId { get; init; }

    public string GenreName { get; init; }
}
```

If you need to use a route parameter, inherit from one of the classes `KeyRequest<TKey>` (recommended)
or implement one of the interfaces `IKeyRequest<TKey>`, `IKeyRequest<TKey1,TKey2>`, etc.
(up to 7 keys).

Route keys are exposed as `init`-only properties (`Key`, `Key1`, `Key2`, etc.), so they can be assigned when
creating a request and are automatically excluded from the query string.

### `GET` endpoint with suffix and key in url

```csharp
// URL: GET /v1/books/123/cover
public class GetBookCoverQuery : KeyRequest<int>, IRequest<Book>;
```
Use interface `IKeyRequest<int>` for structs or when you can't inherit KeyRequest:

> ```csharp
> // URL: GET /v1/books/123/cover
> public struct GetBookCoverQuery : IKeyRequest<int>, IRequest<Book>
> {
>     public int Key { get; init; }
> }
> ```

When implementing `IKeyRequest` directly, mark every route key property (`Key`, `Key1`, `Key2`, etc.) with
`[JsonIgnore]` from `System.Text.Json.Serialization`. This prevents route keys from being included in the body
of `POST`/`PUT` requests. If a key is included in the request body, its value is overwritten by the value
from the URL when the endpoint binds the request. The provided `KeyRequest<TKey>`, `KeyRequest<TKey1, TKey2>`, and other `KeyRequest` base classes already apply `[JsonIgnore]` to their route key properties.

## Change default mapping

Use attributes for the request type to change default mapping

Supported attributes:

| Attribute                      | Template                                       | Result for `GetBookRequest`                               |
|--------------------------------|------------------------------------------------|-----------------------------------------------------------|
| `TagAttribute`                 | `[Tag("CustomTag")]`                           | `GET v1/custom-tag`                                       |
| `VersionAttribute`             | `[Version("v2")]`                              | `GET v2/books`                                            |
| `SuffixAttribute`              | `[Suffix("cover")]`                            | `GET v1/books/cover`                                      |
| `PatternAttribute`             | `[Pattern("api/v3/books/{key1}/page/{key2}")]` | `GET api/v3/books/{key1}/page/{key2}`                     |
| `MethodAttribute`              | `[Method(MethodType.Post)]`                    | `POST v1/books`                                           |
| `DescriptionAttribute`         | `[Description("My custom description")]`       | See description (in xml doc or swagger)                   |
| `DisableAntiforgeryAttribute`  | `[DisableAntiforgery]`                         | Antiforgery protection has been disabled for the endpoint |
| `EnableRateLimitingAttribute`  | `[EnableRateLimiting("BookWrites")]`           | Applies a named [rate limiting](#rate-limiting) policy    |
| `ResponseContentTypeAttribute` | `[ResponseContentType("image/png")]`           | Result will have selected content type                    |
| `IgnoreRequestAttribute`       | `[IgnoreRequest]`                              | Request will be ignored 🚫                                |

When `[PatternAttribute]` is applied, it overrides the entire route. The base route, version attribute, and tag attribute will be ignored

### Examples

### `GET` endpoint with custom tag and custom suffix

```csharp
// URL: GET /v1/my-books/favorite?limit=1&offset=1&freeText=clara
[Tag("MyBooks")]
[Suffix("favorite")]
public struct GetBooksQuery : IRequest<Book[]>
{
    public int? Limit { get; init; }

    public int? Offset { get; init; }

    public string? FreeText { get; init; }
}
```

### `DELETE` endpoint with a custom route and two keys

For requests with multiple route keys, include each numbered placeholder in the pattern, starting with `{key1}`.

```csharp
// Custom URL pattern overrides base route
// URL: DELETE /with-keys/{key1}/field/{key2}
[Tag("books")]
[Pattern("with-keys/{key1}/field/{key2}")]
[Version("v3")]
[Method(MethodType.Delete)]
public class DoSomeWithBookAndDeleteCommand : KeyRequest<int, Guid>, IRequest<Book[]>;
```

### `GET` endpoint png file ("image/png")

```csharp
// Api URL: GET /v1/books/123/cover
[ResponseContentType("image/png")]
public class GetBookCoverQuery: KeyRequest<int>, IRequest<byte[]>;
```

## Rate limiting

Apply `[EnableRateLimiting]` to a request class or struct to select one named ASP.NET Core rate limiting
policy for the generated HTTP endpoint. Direct calls through the in-process mediator bypass HTTP middleware.

```csharp
using MitMediator;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

[EnableRateLimiting("BookWrites")]
public class DeleteBookCommand : KeyRequest<int>, IRequest;
```

## Upload and download files

### Download

Return `byte[]` or `Stream`. To include a file name, use `FileResponse` or `FileStreamResponse`.
The default content type is `application/octet-stream`. Override it with `[ResponseContentType("image/png")]`.

```csharp
public sealed class GetBookTextQuery : KeyRequest<int>, IRequest<byte[]>;
```

### Upload

Use `StreamRequest` for raw uploads or `FileRequest` for multipart forms. Add `IKeyRequest<...>` for route keys.

```csharp
public sealed class UploadCoverCommand : StreamRequest, IRequest;
public sealed class ImportDocumentCommand : FileRequest, IRequest<FileResponse>;
```

Both use `SetFile` on the client. The file name is optional for raw uploads.

```csharp
var request = new UploadCoverCommand();
request.SetFile(File.OpenRead("cover.png"), "cover.png");
await httpMediator.SendAsync(request, cancellationToken);
```

In the handler, use `await request.GetFileStream().CopyToAsync(destination, cancellationToken);`.
Treat raw uploads as forward-only. `HttpMediator` disposes the client stream, so open a new one for each retry.

ASP.NET Core validates antiforgery tokens by default for multipart forms. To disable validation for a
specific endpoint, apply `[DisableAntiforgery]` to its request type. With cookie authentication, protect
both upload types against CSRF.

### Choosing an upload contract

| | `IStreamRequest` | `IFileRequest` |
|---|---|---|
| Best for | Large files, direct writes to storage | HTML forms, rich metadata, repeated reads |
| Method | POST or PUT | POST |
| Body | `application/octet-stream` | `multipart/form-data` (`formFile` part) |
| Extra fields | Query string | Form fields |
| File name | Optional via `Content-Disposition` | Required |
| Server binding | Reads `HttpRequest.Body` directly | Buffers `IFormFile` in memory or on disk |

## X-Total-Count Header

To include the `X-Total-Count` header in the HTTP response, implement the `ITotalCount` interface in your response type.
This is useful for paginated endpoints or any scenario where the client needs to know the total number of items
available.

```csharp
public class GetBooksResponse : ITotalCount
{
    public Book[] Items { get; init; }

    public long TotalCount { get; init; }
}
```

When this interface is implemented, MitMediator.AutoApi will automatically include the `X-Total-Count` header in the
response, reflecting the value of the `TotalCount` property. Set the value when creating the response.

The HTTP client also exposes the value as `response.TotalCount` after deserialization.

## Location header

To insert the correct ID into the Location header of a 201 Created response, implement the `IResourceKey` interface in
your response type:

```csharp
// Api URL: POST /v1/books
public class CreateBookCommand : IRequest<CreatedBookResponse>
{
    public string Title { get; init; }
}

// Location Header: /v1/books/{BookId}
public class CreatedBookResponse : IResourceKey
{
    public int BookId { get; private set; }

    public string Title { get; private set; }

    public string GetResourceKey() => BookId.ToString();
}
```


# Auto client HttpMediator

You can reuse your `IRequest` types to seamlessly send HTTP requests to a server-side API using `HttpMediator`

`HttpMediator` supports `IClientPipelineBehavior<TRequest, TResponse>` for middleware-like extensibility, and
`IHttpHeaderInjector<TRequest, TResponse>` for injecting custom headers per request

### Sample usage:

```csharp
var mediator = new HttpMediator(serviceProvider, baseUrl: "https://api.example.com");
var response = await mediator.SendAsync<MyRequest, MyResponse>(new MyRequest(), cancellationToken);
```

### More

```csharp
var baseApiUrl = "api";
var httpClientName = "baseHttpClient";
var serviceCollection = new ServiceCollection();
serviceCollection.AddHttpClient(httpClientName, client => { client.BaseAddress = new Uri("https://localhost:7127/"); });
serviceCollection.AddScoped(typeof(IHttpHeaderInjector<,>), typeof(AuthorizationHeaderInjection<,>));
serviceCollection.AddScoped<IClientMediator, HttpMediator>(c => new HttpMediator(c, baseApiUrl, httpClientName));

var provider = serviceCollection.BuildServiceProvider();
var httpMediator = provider.GetRequiredService<IClientMediator>();

var query = new GetBookQuery { Key = 12 };
var data = await httpMediator.SendAsync<GetBookQuery, Book>(query, CancellationToken.None);

public class AuthorizationHeaderInjection<TRequest, TResponse> : IHttpHeaderInjector<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public ValueTask<(string, string)?> GetHeadersAsync(CancellationToken cancellationToken)
    {
        var result = ("Authorization", "Bearer token");
        return ValueTask.FromResult<(string, string)?>(result);
    }
}
```

## Running the [samples](./samples)

From the repository root, start a server in one terminal and its client in another.
The console clients accept an optional server URL as their first argument.

```sh
dotnet run --project samples/SmokeTest/SmokeTestWebApi --launch-profile http
dotnet run --project samples/SmokeTest/SmokeTestClient -- http://localhost:5035/
```

BooksCatalog starts with 30 books in an in-memory SQLite database. Restarting the server resets the catalog.

```sh
dotnet run --project samples/BooksCatalog/Server/BooksCatalog.WebApi --no-launch-profile -- --urls http://localhost:5043
dotnet run --project samples/BooksCatalog/BooksCatalogConsoleClient -- http://localhost:5043/
```

## MIT [License](LICENSE)
