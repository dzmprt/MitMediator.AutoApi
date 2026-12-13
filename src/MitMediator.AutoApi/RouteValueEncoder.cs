using System.Globalization;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi;

internal static class RouteValueEncoder
{
    public static string? GetCreatedLocation<TRequest>(HttpContext context, RequestInfo info, TRequest request, object? result)
    {
        if (result is not IResourceKey resourceKey ||
            resourceKey.GetResourceKey() is not { Length: > 0 } key)
        {
            return null;
        }

        var route = info.Pattern.Trim('/');
        for (var index = 1; index <= info.KeysCount; index++)
        {
            var name = info.KeysCount == 1 ? "Key" : $"Key{index}";
            var placeholder = info.KeysCount == 1 ? "{key}" : $"{{key{index}}}";
            route = route.Replace(placeholder, EncodeRequestKey(request, name));
        }

        var pathBase = context.Request.PathBase.ToUriComponent().TrimEnd('/');
        var resourcePath = route.Length == 0 ? Encode(key) : route + "/" + Encode(key);
        return pathBase + "/" + resourcePath;
    }

    public static string EncodeRequestKey<TRequest>(
        TRequest request,
        string propertyName)
    {
        var property = typeof(TRequest).GetProperty(propertyName)
            ?? throw new InvalidOperationException(
                $"Request type '{typeof(TRequest).FullName}' does not contain key property '{propertyName}'.");

        return Encode(property.GetValue(request));
    }

    public static string Encode(object? value)
    {
        if (value is null)
        {
            return "null";
        }

        var routeValue = value switch
        {
            int i => i.ToString(CultureInfo.InvariantCulture),
            long l => l.ToString(CultureInfo.InvariantCulture),
            float f => f.ToString(CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            short s => s.ToString(CultureInfo.InvariantCulture),
            byte b => b.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "null"
        };

        return Uri.EscapeDataString(routeValue);
    }
}
