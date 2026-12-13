using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi.HttpMediator.Extensions;

internal static class HttpRequestsHelper
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> KeyProperties = new();

    public static string GetUrl<TRequest>(TRequest request, string? baseUrl = null)
    {
        return GetUrl(request, RequestInfoCache.Get(typeof(TRequest), baseUrl));
    }

    internal static string GetUrl<TRequest>(TRequest request, RequestInfo requestInfo)
    {
        ArgumentNullException.ThrowIfNull(request);
        var url = requestInfo.Pattern;
        if (requestInfo.IsKeyRequest)
        {
            var properties = KeyProperties.GetOrAdd(requestInfo.RequestType, CreateKeyProperties);
            for (var i = 0; i < properties.Length; i++)
            {
                var placeholder = properties.Length == 1 ? "{key}" : $"{{key{i + 1}}}";
                url = url.Replace(placeholder, ToRouteString(properties[i].GetValue(request)));
            }
        }

        if (requestInfo.MethodType is MethodType.Delete or MethodType.Get || request is IStreamRequest)
        {
            url += request.ToQueryString();
        }

        return url;
    }

    private static PropertyInfo[] CreateKeyProperties(Type type)
    {
        var keyInterface = RequestInfo.GetKeyRequestInterface(type)!;
        var keysCount = keyInterface.GetGenericArguments().Length;
        var properties = new PropertyInfo[keysCount];
        for (var index = 0; index < keysCount; index++)
        {
            var propertyName = index == 0 && keysCount == 1 ? "Key" : $"Key{index + 1}";
            properties[index] = keyInterface.GetProperty(propertyName)!;
        }

        return properties;
    }

    public static string ToRouteString(object? value)
    {
        if (value == null)
            return "null";

        var routeValue = value switch
        {
            int i => i.ToString(CultureInfo.InvariantCulture),
            long l => l.ToString(CultureInfo.InvariantCulture),
            float f => f.ToString(CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            short s => s.ToString(CultureInfo.InvariantCulture),
            byte b => b.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture), // ISO 8601 (round-trip)
            DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? "null"
        };

        return Uri.EscapeDataString(routeValue);
    }
}