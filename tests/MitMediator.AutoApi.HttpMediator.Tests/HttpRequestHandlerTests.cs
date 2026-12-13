using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MitMediator.AutoApi.Abstractions.Attributes;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions;
using Moq;
using Moq.Protected;

namespace MitMediator.AutoApi.HttpMediator.Tests;

public class GetListQuery : IRequest<GetListResponse>
{
}

public class GetListResponse : ITotalCount
{
    public string[] Items { get; init; } = [];

    public long TotalCount { get; init; }
}

public class GetFileStreamQuery : IRequest<Stream>
{
}

public class GetFileWithNameQuery : IRequest<FileResponse>
{
}

public class GetFileStreamWithNameQuery : IRequest<FileStreamResponse>
{
}

public class GetFileQuery : IRequest<byte[]>
{
}

public class GetCommand : IRequest<string>
{
}

public class PostCommand : IRequest<string>
{
}

public class PutCommand : IRequest<string>
{
}

public class DeleteCommand : IRequest<string>
{
}

public class PostCreateCommand : IRequest<string>
{
}

public class PostSingleKeyCommand : IRequest<string>, IKeyRequest<int>
{
    public int Key { get; init; }
    public string Name { get; init; } = string.Empty;
}

public class PutMultipleKeyCommand : IRequest<string>, IKeyRequest<int, int>
{
    public int Key1 { get; init; }
    public int Key2 { get; init; }
    public string Name { get; init; } = string.Empty;
}

public class HttpRequestHandlerTests
{
    public sealed class CyclicUpload : FileRequest, IRequest<string>
    {
        public CyclicUpload Loop => this;
    }

    [Fact]
    public async Task Multipart_FieldSerializationFailureDisposesSource()
    {
        using var source = new MemoryStream([1, 2]);
        var request = new CyclicUpload();
        request.SetFile(source, "test.bin");
        var handler = BuildHandler<CyclicUpload, string>(MethodType.Post, "ok");
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(request, default).AsTask());
        Assert.False(source.CanRead);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n\t")]
    [InlineData("null")]
    public async Task EmptyJsonResponse_ReturnsDefault(string value)
    {
        var content = new TrackingContent(value);
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(content);
        Assert.Null(await handler.HandleAsync(new GetListQuery(), default));
        Assert.True(content.IsDisposed);
    }

    [Theory]
    [InlineData("utf-8", true)]
    [InlineData("utf-8", false)]
    [InlineData("utf-16", true)]
    [InlineData("utf-16", false)]
    public async Task JsonResponse_RespectsCharsetOrByteOrderMark(string charset, bool explicitCharset)
    {
        var encoding = Encoding.GetEncoding(charset);
        var json = """{"items":["обложка"],"totalCount":42}""";
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(json)];
        var content = new StreamContent(new NonSeekableReadStream(bytes));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
        {
            CharSet = explicitCharset ? charset : null
        };
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(content);
        var response = await handler.HandleAsync(new GetListQuery(), default);
        Assert.Equal("обложка", Assert.Single(response.Items));
        Assert.Equal(42, response.TotalCount);
    }

    [Theory]
    [InlineData(true, 512)]
    [InlineData(true, 65536)]
    [InlineData(false, 65536)]
    public async Task LargeJsonResponse_HandlesSplitTokensAndLeadingWhitespace(bool knownLength, int size)
    {
        var label = new string('x', size) + "音";
        var data = Encoding.UTF8.GetBytes(new string(' ', knownLength ? 2 : 20000) +
            $$"""{"items":["{{label}}"],"totalCount":123}""");
        using Stream source = knownLength ? new MemoryStream(data) : new NonSeekableReadStream(data);
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(new StreamContent(source));

        var response = await handler.HandleAsync(new GetListQuery(), default);

        Assert.Equal(label, Assert.Single(response.Items));
        Assert.Equal(123, response.TotalCount);
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task JsonResponse_RejectsTruncatedChunkedJson()
    {
        var data = Encoding.UTF8.GetBytes("{\"items\":[\"" + new string('a', 20000));
        var content = new StreamContent(new NonSeekableReadStream(data));
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(content);
        await Assert.ThrowsAsync<JsonException>(() => handler.HandleAsync(new GetListQuery(), default).AsTask());
    }

    [Fact]
    public async Task JsonResponse_RejectsMultipleRootValues()
    {
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(new TrackingContent("{} {}"));
        await Assert.ThrowsAsync<JsonException>(() => handler.HandleAsync(new GetListQuery(), default).AsTask());
    }

    [Fact]
    public async Task JsonResponse_UnknownLengthWhitespaceReturnsDefault()
    {
        var content = new StreamContent(new NonSeekableReadStream(Encoding.UTF8.GetBytes(new string(' ', 32768))));
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(content);
        Assert.Null(await handler.HandleAsync(new GetListQuery(), default));
    }

    [Fact]
    public async Task InvalidJson_DisposesResponseBeforePropagatingError()
    {
        var content = new TrackingContent("{");
        var handler = BuildTrackingHandler<GetListQuery, GetListResponse>(content);
        await Assert.ThrowsAsync<JsonException>(() => handler.HandleAsync(new GetListQuery(), default).AsTask());
        Assert.True(content.IsDisposed);
    }

    [Fact]
    public async Task ResponseStream_DelegatesReadsAndCanBeDisposedTwice()
    {
        using var source = new MemoryStream([1, 2, 3], writable: false);
        var content = new StreamContent(source);
        var handler = BuildTrackingHandler<GetFileStreamQuery, Stream>(content);
        var stream = await handler.HandleAsync(new GetFileStreamQuery(), default);
        await using (stream)
        {
            Assert.True(stream.CanRead);
            Assert.True(stream.CanSeek);
            Assert.False(stream.CanWrite);
            stream.Flush();
            stream.Position = 1;
            var buffer = new byte[2];
            Assert.Equal(2, stream.Read(buffer, 0, 2));
            Assert.Equal(new byte[] { 2, 3 }, buffer);
            Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
            Assert.Equal(2, await stream.ReadAsync(buffer, 0, 2, default));
            Assert.Equal(new byte[] { 1, 2 }, buffer);
            Assert.Throws<NotSupportedException>(() => stream.Write(buffer, 0, 1));
            Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
        }
        await stream.DisposeAsync();
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Download_PrefersUnicodeFileName()
    {
        var content = new TrackingContent("data");
        content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
        {
            FileName = "fallback.txt",
            FileNameStar = "отчёт 1.txt"
        };
        var handler = BuildTrackingHandler<GetFileWithNameQuery, FileResponse>(content);
        var result = await handler.HandleAsync(new GetFileWithNameQuery(), default);
        Assert.Equal("отчёт 1.txt", result.FileName);
        Assert.True(content.IsDisposed);
    }

    [Fact]
    public async Task StreamDownload_RemovesFileNameQuotes()
    {
        var content = new TrackingContent("data");
        content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
        {
            FileName = "report 1.txt"
        };
        var handler = BuildTrackingHandler<GetFileStreamWithNameQuery, FileStreamResponse>(content);
        var result = await handler.HandleAsync(new GetFileStreamWithNameQuery(), default);
        await using var stream = result.File;
        Assert.Equal("report 1.txt", result.FileName);
        Assert.False(content.IsDisposed);
    }

    private static HttpRequestHandler<TReq, TResponse> BuildHandler<TReq, TResponse>(MethodType method,
        TResponse? responseContent,
        Func<HttpRequestMessage, Task>? capture = null, bool throwError = false,
        string? errorMessage = null, bool plainText = false)
        where TReq : IRequest<TResponse>
    {
        var msgHandlerMock = new Mock<HttpMessageHandler>();
        msgHandlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken _) =>
            {
                Assert.Equal(method switch
                {
                    MethodType.Post or MethodType.PostCreate => HttpMethod.Post,
                    MethodType.Put => HttpMethod.Put,
                    MethodType.Delete => HttpMethod.Delete,
                    _ => HttpMethod.Get
                }, request.Method);

                if (capture is not null)
                {
                    await capture(request);
                }

                if (throwError)
                {
                    return errorMessage == null
                        ? new HttpResponseMessage(HttpStatusCode.BadRequest) { ReasonPhrase = "Bad" }
                        : new HttpResponseMessage(HttpStatusCode.BadRequest)
                            { ReasonPhrase = "Bad", Content = new StringContent(errorMessage) };
                }

                if (typeof(TResponse) == typeof(string))
                {
                    if (plainText)
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                            { Content = new StringContent(responseContent?.ToString() ?? string.Empty, Encoding.UTF8, "text/plain") };
                    }

                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = JsonContent.Create(responseContent) };
                }
                
                if (typeof(TResponse) == typeof(Stream))
                {
                    var resp = Assert.IsAssignableFrom<Stream>(responseContent);
                    var context = new StreamContent(resp);
                    var fileResp = new HttpResponseMessage(HttpStatusCode.OK) { Content = context };
                    fileResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    return fileResp;
                }

                if (typeof(TResponse) == typeof(FileStreamResponse))
                {
                    var resp = Assert.IsType<FileStreamResponse>(responseContent);
                    var context = new StreamContent(resp.File);
                    var fileResp = new HttpResponseMessage(HttpStatusCode.OK) { Content = context };
                    fileResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    fileResp.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
                    {
                        FileName = resp.FileName
                    };
                    return fileResp;
                }
                
                if (typeof(TResponse) == typeof(FileResponse))
                {
                    var resp = Assert.IsType<FileResponse>(responseContent);
                    var context = new ByteArrayContent(resp.File);
                    var fileResp = new HttpResponseMessage(HttpStatusCode.OK) { Content = context };
                    fileResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    fileResp.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
                    {
                        FileName = resp.FileName
                    };
                    return fileResp;
                }

                if (responseContent is ITotalCount totalCount)
                {
                    var jsonResponse = JsonSerializer.Serialize(responseContent);
                    var httpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new StringContent(jsonResponse) };
                    httpResponseMessage.Headers.Add("X-Total-Count", totalCount.TotalCount.ToString());
                    return httpResponseMessage;
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new ByteArrayContent(Assert.IsType<byte[]>(responseContent)) };
            });

        var httpClient = new HttpClient(msgHandlerMock.Object)
        {
            BaseAddress = new Uri("https://host")
        };

        var clientFactory = new Mock<IHttpClientFactory>();
        clientFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        var headerMock = new Mock<IHttpHeaderInjector<TReq, TResponse>>();
        headerMock.Setup(h => h.GetHeadersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(("X-Demo", "value"));

        var services = new ServiceCollection();
        services.AddSingleton(clientFactory.Object);
        services.AddSingleton<IEnumerable<IHttpHeaderInjector<TReq, TResponse>>>(new[] { headerMock.Object });

        return new HttpRequestHandler<TReq, TResponse>(services.BuildServiceProvider(), "https://base", httpClient);
    }

    [Fact]
    public async Task Get_ShouldReturn_Response()
    {
        var handler = BuildHandler<GetCommand, string>(MethodType.Get, "get-value");
        var result = await handler.HandleAsync(new GetCommand(), CancellationToken.None);
        Assert.Equal("get-value", result);
    }

    [Theory]
    [InlineData("/string%key?value=true")]
    [InlineData("\"quoted\" trailing text")]
    [InlineData("\"quoted\"")]
    [InlineData("   ")]
    [InlineData("")]
    public async Task Get_PlainText_ShouldReturnRawResponse(string text)
    {
        var handler = BuildHandler<GetCommand, string>(MethodType.Get, text, plainText: true);

        var result = await handler.HandleAsync(new GetCommand(), CancellationToken.None);

        Assert.Equal(text, result);
    }

    [Pattern("uploads/{key1}/{key2}")]
    public sealed class UpdateStreamCommand : StreamRequest, IRequest<string>, IKeyRequest<int, int>
    {
        public int Key1 { get; init; }
        public int Key2 { get; init; }
        public string? Label { get; init; }
    }

    public sealed class UploadStreamCommand : StreamRequest, IRequest<string>;

    [Fact]
    public async Task Put_Stream_SendsRemainingBytesWithFileNameAndQuery()
    {
        var handler = BuildHandler<UpdateStreamCommand, string>(MethodType.Put, "ok", async message =>
        {
            Assert.Equal("/uploads/12/34?Label=a%26b", message.RequestUri!.PathAndQuery);
            var content = Assert.IsType<StreamContent>(message.Content);
            Assert.Equal("application/octet-stream", content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("отчёт 1.bin", content.Headers.ContentDisposition?.FileNameStar);
            Assert.Equal(new byte[] { 0, 255, 13 }, await content.ReadAsByteArrayAsync());
        });
        using var source = new MemoryStream([42, 0, 255, 13]) { Position = 1 };
        var request = new UpdateStreamCommand { Key1 = 12, Key2 = 34, Label = "a&b" };
        request.SetFile(source, "отчёт 1.bin");

        Assert.Equal("ok", await handler.HandleAsync(request, default));
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Post_Stream_AllowsForwardOnlyBodyWithoutFileName()
    {
        var handler = BuildHandler<UploadStreamCommand, string>(MethodType.Post, "ok", async message =>
        {
            var content = Assert.IsType<StreamContent>(message.Content);
            Assert.Null(content.Headers.ContentDisposition);
            Assert.Null(content.Headers.ContentLength);
            Assert.Equal("body"u8.ToArray(), await content.ReadAsByteArrayAsync());
        });
        using var source = new NonSeekableReadStream("body"u8.ToArray());
        var request = new UploadStreamCommand();
        request.SetFile(source);

        Assert.Equal("ok", await handler.HandleAsync(request, default));
    }

    [Fact]
    public async Task Post_Stream_RejectsMissingSourceBeforeSending()
    {
        var handler = BuildHandler<UploadStreamCommand, string>(MethodType.Post, "ok");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new UploadStreamCommand(), default).AsTask());
    }

    [Fact]
    public async Task StreamUpload_HttpErrorPreservesStatusAndDisposesSource()
    {
        using var source = new MemoryStream([1]);
        var request = new UploadStreamCommand();
        request.SetFile(source);
        var handler = BuildHandler<UploadStreamCommand, string>(MethodType.Post, null,
            throwError: true, errorMessage: "Invalid upload");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => handler.HandleAsync(request, default).AsTask());

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        Assert.Equal("Invalid upload", error.Message);
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task StreamUpload_CancellationDisposesSource()
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new MemoryStream([1]);
        var request = new UploadStreamCommand();
        request.SetFile(source);
        var transport = new Mock<HttpMessageHandler>();
        transport.Protected().Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns((HttpRequestMessage _, CancellationToken token) =>
            {
                cancellation.Cancel();
                Assert.True(token.IsCancellationRequested);
                return Task.FromCanceled<HttpResponseMessage>(token);
            });
        using var client = new HttpClient(transport.Object) { BaseAddress = new Uri("https://host/") };
        using var services = new ServiceCollection().BuildServiceProvider();
        var handler = new HttpRequestHandler<UploadStreamCommand, string>(services, null, client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.HandleAsync(request, cancellation.Token).AsTask());
        Assert.False(source.CanRead);
    }

    [Fact]
    public async Task Post_Multipart_SendsFileAndRequestFieldsWithoutRouteKey()
    {
        var handler = BuildHandler<ImportAttachmentCommand, string>(MethodType.Post, "ok", async message =>
        {
            Assert.Equal("/v1/attachments/42", message.RequestUri!.AbsolutePath);
            var form = Assert.IsType<MultipartFormDataContent>(message.Content);
            var fields = form.ToDictionary(field => field.Headers.ContentDisposition!.Name!.Trim('"'));
            var file = fields["formFile"];
            Assert.Equal("notes.txt", file.Headers.ContentDisposition!.FileName!.Trim('"'));
            Assert.Equal("data", await file.ReadAsStringAsync());
            Assert.Equal("label", await fields["Label"].ReadAsStringAsync());
            Assert.Equal("false", await fields["Enabled"].ReadAsStringAsync());
            Assert.DoesNotContain("Key", fields.Keys);
        });
        var request = new ImportAttachmentCommand { Key = 42, Label = "label", Enabled = false };
        using var stream = new MemoryStream("data"u8.ToArray());
        request.SetFile(stream, "notes.txt");

        Assert.Equal("ok", await handler.HandleAsync(request, CancellationToken.None));
    }

    [Tag("attachments")]
    [Suffix("")]
    public sealed class ImportAttachmentCommand : FileRequest, IRequest<string>, IKeyRequest<int>
    {
        public int Key { get; init; }
        public string? Label { get; init; }
        public bool Enabled { get; init; }
    }

    [Fact]
    public void HttpResponseStream_ShouldUseContentLengthForNonSeekableStream()
    {
        var stream = new NonSeekableReadStream("test"u8.ToArray());
        using var response = new HttpResponseMessage
        {
            Content = new StreamContent(stream)
        };
        response.Content.Headers.ContentLength = 4;
        using var responseStream = new HttpResponseStream(stream, response);

        Assert.False(responseStream.CanSeek);
        Assert.Equal(4, responseStream.Length);
    }

    [Fact]
    public async Task Post_ShouldReturn_Response()
    {
        var handler = BuildHandler<PostCommand, string>(MethodType.Post, "post-value");
        var result = await handler.HandleAsync(new PostCommand(), CancellationToken.None);
        Assert.Equal("post-value", result);
    }

    [Fact]
    public async Task Put_ShouldReturn_Response()
    {
        var handler = BuildHandler<PutCommand, string>(MethodType.Put, "put-value");
        var result = await handler.HandleAsync(new PutCommand(), CancellationToken.None);
        Assert.Equal("put-value", result);
    }

    [Fact]
    public async Task Post_ShouldNotSerializeSingleRouteKey()
    {
        string? body = null;
        var handler = BuildHandler<PostSingleKeyCommand, string>(
            MethodType.Post,
            "created",
            capture: async request => body = await request.Content!.ReadAsStringAsync());

        await handler.HandleAsync(
            new PostSingleKeyCommand { Key = 42, Name = "value" },
            CancellationToken.None);

        var json = JsonDocument.Parse(body!);
        Assert.False(json.RootElement.TryGetProperty("Key", out _));
        Assert.Equal("value", json.RootElement.GetProperty("Name").GetString());
    }

    [Fact]
    public async Task Put_ShouldNotSerializeMultipleRouteKeys()
    {
        string? body = null;
        var handler = BuildHandler<PutMultipleKeyCommand, string>(
            MethodType.Put,
            "updated",
            capture: async request => body = await request.Content!.ReadAsStringAsync());

        await handler.HandleAsync(
            new PutMultipleKeyCommand { Key1 = 1, Key2 = 2, Name = "value" },
            CancellationToken.None);

        var json = JsonDocument.Parse(body!);
        Assert.False(json.RootElement.TryGetProperty("Key1", out _));
        Assert.False(json.RootElement.TryGetProperty("Key2", out _));
        Assert.Equal("value", json.RootElement.GetProperty("Name").GetString());
    }

    [Fact]
    public async Task Delete_ShouldReturn_Response()
    {
        var handler = BuildHandler<DeleteCommand, string>(MethodType.Delete, "delete-value");
        var result = await handler.HandleAsync(new DeleteCommand(), CancellationToken.None);
        Assert.Equal("delete-value", result);
    }

    [Fact]
    public async Task PostCreate_ShouldReturn_Response()
    {
        var handler = BuildHandler<PostCreateCommand, string>(MethodType.PostCreate, "create-value");
        var result = await handler.HandleAsync(new PostCreateCommand(), CancellationToken.None);
        Assert.Equal("create-value", result);
    }

    [Fact]
    public async Task ShouldThrow_HttpRequestException_WhenStatusCodeIsError()
    {
        var handler = BuildHandler<DeleteCommand, string>(
            MethodType.Delete,
            null,
            throwError: true);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            handler.HandleAsync(new DeleteCommand(), CancellationToken.None).AsTask());

        Assert.Equal("Bad", exception.Message);
        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
    }

    [Fact]
    public async Task ShouldThrow_HttpRequestException_WhenStatusCodeIsErrorAndBodyHaveErrorMessage()
    {
        var handler = BuildHandler<DeleteCommand, string>(
            MethodType.Delete,
            null,
            throwError: true,
            errorMessage: "{error:\"error message\"}");

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            handler.HandleAsync(new DeleteCommand(), CancellationToken.None).AsTask());

        Assert.Equal("{error:\"error message\"}", exception.Message);
        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
    }

    [Fact]
    public async Task GetFileQuery_ShouldReturn_Response()
    {
        var handler = BuildHandler<GetFileQuery, byte[]>(MethodType.Get, "test"u8.ToArray());
        var result = await handler.HandleAsync(new GetFileQuery(), CancellationToken.None);
        Assert.Equal("test", Encoding.UTF8.GetString(result));
    }
    
    [Fact]
    public async Task GetFileWithNameQuery_ShouldReturn_Response()
    {
        var handler = BuildHandler<GetFileWithNameQuery,
            FileResponse>(MethodType.Get,
            new FileResponse("test"u8.ToArray(), "testfile.txt"));
        var result = await handler.HandleAsync(new GetFileWithNameQuery(), CancellationToken.None);
        Assert.Equal("test", Encoding.UTF8.GetString(result.File));
        Assert.Equal("testfile.txt", result.FileName);
    }

    [Fact]
    public async Task GetFileStreamWithNameQuery_ShouldReturn_Response()
    {
       using var memoryStream = new MemoryStream("test"u8.ToArray());

        var handler = BuildHandler<GetFileStreamWithNameQuery,
            FileStreamResponse>(MethodType.Get,
            new FileStreamResponse(memoryStream, "testfile.txt"));
        var result = await handler.HandleAsync(new GetFileStreamWithNameQuery(), CancellationToken.None);
        memoryStream.Seek(0, SeekOrigin.Begin);
        Assert.Equal("test", Encoding.UTF8.GetString(await result.ReadToEndAsync(CancellationToken.None)));
        Assert.Equal("testfile.txt", result.FileName);
    }
    
    [Fact]
    public async Task GetFileStreamQuery_ShouldReturn_Response()
    {
        using var memoryStream = new MemoryStream("test"u8.ToArray());

        var handler = BuildHandler<GetFileStreamQuery, Stream>(MethodType.Get, memoryStream);
        var result = await handler.HandleAsync(new GetFileStreamQuery(), CancellationToken.None);
        memoryStream.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(result, Encoding.UTF8, leaveOpen: true);
        var content = await reader.ReadToEndAsync();
        Assert.Equal("test", content);
    }

    [Fact]
    public async Task TaskGetListQuery_ShouldReturn_Response()
    {
        var response = new GetListResponse()
        {
            Items = Enumerable.Range(0, 3).Select(x => $"Record #{x}").ToArray(),
            TotalCount = 100
        };
        var handler = BuildHandler<GetListQuery, GetListResponse>(MethodType.Get, response);
        var result = await handler.HandleAsync(new GetListQuery(), CancellationToken.None);
        Assert.Equal(3, result.Items.Length);
        Assert.Equal(100, result.TotalCount);
        Assert.NotStrictEqual(result, response);
    }

    [Fact]
    public async Task JsonResponse_ShouldDisposeResponseAfterConversion()
    {
        var content = new TrackingContent("\"value\"");
        var handler = BuildTrackingHandler<GetCommand, string>(content);

        var result = await handler.HandleAsync(new GetCommand(), CancellationToken.None);

        Assert.Equal("value", result);
        Assert.True(content.IsDisposed);
    }

    [Fact]
    public async Task StreamResponse_ShouldDisposeResponseWhenReturnedStreamIsDisposed()
    {
        var content = new TrackingContent("stream");
        var handler = BuildTrackingHandler<GetFileStreamQuery, Stream>(content);

        var result = await handler.HandleAsync(new GetFileStreamQuery(), CancellationToken.None);

        Assert.False(content.IsDisposed);
        await result.DisposeAsync();
        Assert.True(content.IsDisposed);
    }

    [Fact]
    public async Task InjectedHeaders_ShouldBeScopedToEachRequest()
    {
        var values = new List<string?>();
        var messageHandler = new Mock<HttpMessageHandler>();
        messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, _) =>
                values.Add(request.Headers.GetValues("X-Correlation").Single()))
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create("value")
            });
        var httpClient = new HttpClient(messageHandler.Object)
        {
            BaseAddress = new Uri("https://host")
        };
        var injector = new Mock<IHttpHeaderInjector<GetCommand, string>>();
        injector.SetupSequence(i => i.GetHeadersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(("X-Correlation", "first"))
            .ReturnsAsync(("X-Correlation", "second"));
        var services = new ServiceCollection()
            .AddSingleton(injector.Object)
            .BuildServiceProvider();
        var handler = new HttpRequestHandler<GetCommand, string>(services, null, httpClient);

        await handler.HandleAsync(new GetCommand(), CancellationToken.None);
        await handler.HandleAsync(new GetCommand(), CancellationToken.None);

        Assert.Equal(["first", "second"], values);
        Assert.False(httpClient.DefaultRequestHeaders.Contains("X-Correlation"));
    }

    private static HttpRequestHandler<TRequest, TResponse> BuildTrackingHandler<TRequest, TResponse>(
        HttpContent content)
        where TRequest : IRequest<TResponse>
    {
        var messageHandler = new Mock<HttpMessageHandler>();
        messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        var httpClient = new HttpClient(messageHandler.Object)
        {
            BaseAddress = new Uri("https://host")
        };
        var services = new ServiceCollection()
            .BuildServiceProvider();

        return new HttpRequestHandler<TRequest, TResponse>(services, "https://base", httpClient);
    }

    private sealed class TrackingContent(string value) : StringContent(value, Encoding.UTF8, "application/json")
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class NonSeekableReadStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }
}