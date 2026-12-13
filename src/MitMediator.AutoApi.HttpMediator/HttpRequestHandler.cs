using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.HttpMediator.Extensions;

namespace MitMediator.AutoApi.HttpMediator;

internal sealed class HttpRequestHandler<TRequest, TResponse> : IClientRequestHandler<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    private readonly IServiceProvider _serviceProvider;
    
    private readonly string? _baseUrl;

    private readonly HttpClient _httpClient;

    public HttpRequestHandler(IServiceProvider serviceProvider, string? baseUrl, HttpClient httpClient)
    {
        _serviceProvider = serviceProvider;
        _baseUrl = baseUrl;
        _httpClient = httpClient;
    }
    
    public async ValueTask<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var requestInfo = RequestInfoCache.Get(typeof(TRequest), _baseUrl);
        var requestUrl = HttpRequestsHelper.GetUrl(request, requestInfo);
        using var httpRequest = CreateHttpRequest(request, requestUrl, requestInfo.MethodType);
        var httpHeaderInjectors = _serviceProvider
            .GetServices<IHttpHeaderInjector<TRequest, TResponse>>();
        foreach (var httpHeaderInjector in httpHeaderInjectors)
        {
            var header = await httpHeaderInjector.GetHeadersAsync(cancellationToken);
            if (header.HasValue)
            {
                httpRequest.Headers.Add(header.Value.Item1, header.Value.Item2);
            }
        }

        var response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        try
        {
            var convertedResponse = await ConvertResponseAsync(response, cancellationToken);
            if (typeof(TResponse) == typeof(Stream) || typeof(TResponse) == typeof(FileStreamResponse))
            {
                return convertedResponse;
            }

            response.Dispose();
            return convertedResponse;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static HttpRequestMessage CreateHttpRequest(
        TRequest request,
        string requestUrl,
        MethodType methodType)
    {
        var method = methodType switch
        {
            MethodType.Post or MethodType.PostCreate => HttpMethod.Post,
            MethodType.Put => HttpMethod.Put,
            MethodType.Delete => HttpMethod.Delete,
            _ => HttpMethod.Get
        };
        var httpRequest = new HttpRequestMessage(method, requestUrl);

        if (method == HttpMethod.Post || method == HttpMethod.Put)
        {
            if (request is IStreamRequest upload)
            {
                var fileName = upload.GetFileName();
                var content = new StreamContent(upload.GetFileStream());
                content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                if (fileName is not null)
                    content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
                    {
                        FileNameStar = fileName
                    };
                httpRequest.Content = content;
            }
            else if (request is IFileRequest fileRequest)
            {
                var form = new MultipartFormDataContent();
                httpRequest.Content = form;
                try
                {
                    form.Add(new StreamContent(fileRequest.GetFileStream()), "formFile", fileRequest.GetFileName());
                    foreach (var field in request.GetFormFields())
                    {
                        form.Add(new StringContent(field.Value), field.Key);
                    }
                }
                catch
                {
                    httpRequest.Dispose();
                    throw;
                }
            }
            else
            {
                httpRequest.Content = new ByteArrayContent(
                    JsonSerializer.SerializeToUtf8Bytes(request, HttpSerializerOptions.Request));
                httpRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");
            }
        }

        return httpRequest;
    }
    
    private static async ValueTask<TResponse> ConvertResponseAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(string.IsNullOrWhiteSpace(error) ? response.ReasonPhrase : error, null, response.StatusCode);
        }
        
        if (typeof(TResponse) == typeof(byte[]))
        {
            var result = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return (TResponse)(object)result;
        }
        if (typeof(TResponse) == typeof(FileResponse))
        {
            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var fileName = GetFileName(response.Content.Headers.ContentDisposition);
            var result = new FileResponse(data, fileName);
            return (TResponse)(object)result;
        }
        if (typeof(TResponse) == typeof(Stream))
        {
            var result = new HttpResponseStream(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                response);
            return (TResponse)(object)result;
        }
        if (typeof(TResponse) == typeof(FileStreamResponse))
        {
            var fileName = GetFileName(response.Content.Headers.ContentDisposition);
            var result = new FileStreamResponse(new HttpResponseStream(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                response), fileName);
            return (TResponse)(object)result;
        }
        if (typeof(TResponse) == typeof(string) &&
            response.Content.Headers.ContentType?.MediaType?.StartsWith("text/", StringComparison.OrdinalIgnoreCase) == true)
        {
            return (TResponse)(object)await response.Content.ReadAsStringAsync(cancellationToken);
        }

        return await JsonResponseReader.ReadAsync<TResponse>(response.Content, cancellationToken);
    }

    private static string GetFileName(ContentDispositionHeaderValue? disposition)
    {
        return disposition?.FileNameStar ?? disposition?.FileName?.Trim('"') ?? string.Empty;
    }
}
