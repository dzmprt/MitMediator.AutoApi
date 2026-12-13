using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi;

internal static class QueryBinder
{
    public static T SetProperty<T>(T obj, string propertyName, object? value, HttpContext context)
    {
        var boxed = (object?)obj;
        var property = typeof(T).GetProperty(propertyName);
        property?.SetValue(boxed, DecodeRouteValue(context, propertyName, value));
        return boxed is null ? obj : (T)boxed;
    }

    public static T SetKeyProperties<T>(T obj, HttpContext context, params object?[] values)
    {
        var boxed = (object?)obj;
        for (var index = 0; index < values.Length; index++)
        {
            var propertyName = values.Length == 1 ? "Key" : $"Key{index + 1}";
            typeof(T).GetProperty(propertyName)?.SetValue(
                boxed,
                DecodeRouteValue(context, propertyName, values[index]));
        }

        return boxed is null ? obj : (T)boxed;
    }

    private static object? DecodeRouteValue(HttpContext context, string propertyName, object? value)
    {
        if (value is not string routeValue ||
            context.GetEndpoint() is not RouteEndpoint routeEndpoint ||
            context.Features.Get<IHttpRequestFeature>()?.RawTarget is not { } rawTarget)
        {
            return value;
        }

        var queryStart = rawTarget.IndexOf('?');
        var path = queryStart < 0 ? rawTarget.AsSpan() : rawTarget.AsSpan(0, queryStart);
        if (!path.Contains('%'))
            return routeValue;

        var segments = routeEndpoint.RoutePattern.PathSegments;
        for (var index = 0; index < segments.Count; index++)
        {
            var parts = segments[index].Parts;
            if (parts.Count != 1 || parts[0] is not RoutePatternParameterPart parameter ||
                !string.Equals(parameter.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                continue;

            // RawTarget includes PathBase. Match the route from the end without allocating split strings.
            var count = 0;
            foreach (var range in path.Split('/'))
                if (!path[range].IsEmpty) count++;

            var target = index + Math.Max(0, count - segments.Count);
            foreach (var range in path.Split('/'))
            {
                var segment = path[range];
                if (segment.IsEmpty || target-- != 0) continue;
                return Uri.UnescapeDataString(parameter.IsCatchAll ? path[range.Start..] : segment);
            }
            break;
        }

        return routeValue;
    }

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> BindableProperties = new();

    public static bool TryBindFromQuery<T>(HttpContext context, out T request)
    {
        try
        {
            request = BindFromQuery<T>(context);
            if (request is IStreamRequest upload)
            {
                string? fileName = null;
                if (context.Request.Headers.TryGetValue("Content-Disposition", out var header))
                {
                    if (!System.Net.Http.Headers.ContentDispositionHeaderValue.TryParse(header.ToString(), out var disposition))
                        return false;
                    fileName = disposition.FileNameStar ?? disposition.FileName?.Trim('"');
                    if (fileName is not null && string.IsNullOrWhiteSpace(fileName))
                        return false;
                }

                upload.SetFile(context.Request.Body, fileName);
                request = (T)upload;
            }
            return true;
        }
        catch (BadHttpRequestException)
        {
            request = default!;
            return false;
        }
    }

    public static T BindFromQuery<T>(HttpContext context)
    {
        var query = context.Request.Query;
        if (query.Count == 0)
            return Activator.CreateInstance<T>();

        // Index parent names once, instead of scanning all keys for every missing property.
        HashSet<string>? parents = null;
        foreach (var key in query.Keys)
        {
            var depth = 0;
            for (var i = 0; i < key.Length; i++)
            {
                if (key[i] is not ('.' or '[')) continue;
                if (++depth > 64)
                    throw new BadHttpRequestException("Query nesting is too deep.");
                (parents ??= new(StringComparer.OrdinalIgnoreCase)).Add(key[..i]);
            }
        }

        return (T)BindObject(typeof(T), "", query, parents)!;
    }

    private static object? BindObject(Type type, string prefix, IQueryCollection query, HashSet<string>? parents)
    {
        var actualType = Nullable.GetUnderlyingType(type) ?? type;
        if (actualType == typeof(string) || actualType.IsPrimitive || actualType.IsEnum ||
            actualType == typeof(decimal) || actualType == typeof(Guid) ||
            actualType == typeof(DateTime) || actualType == typeof(DateTimeOffset))
            return ConvertSimple(query[prefix].ToString(), type);

        if (type.IsArray || (typeof(IEnumerable).IsAssignableFrom(type) && type.IsGenericType))
        {
            var itemType = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
            var values = query[prefix];
            if (type.IsArray && parents?.Contains(prefix) != true)
            {
                var array = Array.CreateInstance(itemType, values.Count);
                for (var i = 0; i < values.Count; i++)
                    array.SetValue(ConvertSimple(values[i] ?? "", itemType), i);
                return array;
            }

            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType))!;
            foreach (var value in values)
                list.Add(ConvertSimple(value ?? "", itemType));
            for (var i = 0; ; i++)
            {
                var name = $"{prefix}[{i}]";
                if (parents?.Contains(name) != true && !query.ContainsKey(name)) break;
                list.Add(BindObject(itemType, name, query, parents));
            }

            if (!type.IsArray) return list;
            var result = Array.CreateInstance(itemType, list.Count);
            list.CopyTo(result, 0);
            return result;
        }

        var obj = Activator.CreateInstance(actualType)!;
        var properties = BindableProperties.GetOrAdd(actualType, static t =>
        {
            var keys = KeyRequestProperties.GetNames(t);
            return t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0 && !keys.Contains(p.Name))
                .ToArray();
        });
        foreach (var prop in properties)
        {
            var key = prefix.Length == 0 ? prop.Name : $"{prefix}.{prop.Name}";
            if (query.ContainsKey(key) || parents?.Contains(key) == true)
                prop.SetValue(obj, BindObject(prop.PropertyType, key, query, parents));
        }

        return obj;
    }

    private static object? ConvertSimple(string value, Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            if (value.Length == 0) return null;
            type = underlying;
        }

        try
        {
            return ParseValue(value, type);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            throw new BadHttpRequestException($"Invalid query value for {type.Name}.", ex);
        }
    }

    private static object? ParseValue(string value, Type type)
    {
        if (type == typeof(string)) return value;
        if (type == typeof(int)) return int.Parse(value, CultureInfo.InvariantCulture);
        if (type == typeof(long)) return long.Parse(value, CultureInfo.InvariantCulture);
        if (type == typeof(bool)) return bool.Parse(value);
        if (type == typeof(Guid)) return Guid.Parse(value);
        if (type.IsEnum) return Enum.Parse(type, value, ignoreCase: true);
        if (type == typeof(DateTime))
        {
            if (value.EndsWith("Z") || value.Contains("+") || value.Contains("-"))
            {
                var dto = DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                return dto.UtcDateTime;
            }
            
            return DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        }
        if (type == typeof(DateTimeOffset))
        {
            return DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        }
        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }
}