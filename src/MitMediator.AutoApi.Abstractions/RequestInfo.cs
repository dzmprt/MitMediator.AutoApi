using System.Collections.Frozen;
using System.Reflection;
using System.Text;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Abstractions;

/// <summary>
/// Request info.
/// </summary>
public class RequestInfo
{
    public string BasePath { get; set; }

    /// <summary>
    /// Main tag. Example TAG in "api/tag/action".
    /// </summary>
    public string Tag { get; }

    /// <summary>
    /// Pluralized main tag. Example TAG in "api/tag/action".
    /// </summary>
    public string PluralizedTag { get; }

    /// <summary>
    /// API version. Used url and swagger. Example V2 in "api/v2/tag/action".
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Endpoint description.
    /// </summary>
    public string? Description { get; }

    /// <summary>
    /// Endpoint method pattern.
    /// </summary>
    public string Pattern { get; }

    /// <summary>
    /// Endpoint method pattern with type of route params (like books/{key:int}).
    /// </summary>
    public string PatternWithTypesOfRoutParams { get; }

    /// <summary>
    /// Pattern suffix. Example ACTION in "api/tag/action"
    /// </summary>
    public string? Suffix { get; set; }

    /// <summary>
    /// Set Http Method.
    /// </summary>
    public MethodType MethodType { get; }

    /// <summary>
    /// Custom HTTP response ContentType.
    /// </summary>
    public string? ContentType { get; }

    public Type RequestType { get; }

    public bool IsIgnored { get; }

    public Type ResponseType { get; }

    public bool IsKeyRequest { get; }

    public int? KeysCount { get; }

    public bool IsDisableAntiforgery { get; }

    /// <summary>
    /// Rate limiter policy name.
    /// </summary>
    public string? RateLimiterPolicyName { get; }

    /// <summary>
    /// Create RequestInfo.
    /// </summary>
    public RequestInfo(Type requestType, string? basePath = null)
        : this(requestType, basePath, GetContract(requestType)) { }

    internal static RequestInfo? TryCreate(Type requestType, string? basePath)
    {
        var contract = GetContract(requestType);
        return contract.Response is null ? null : new RequestInfo(requestType, basePath, contract);
    }

    private static (Type? Response, Type[] Keys) GetContract(Type requestType)
    {
        var interfaces = requestType.GetInterfaces();
        var response = FindResponseType(interfaces);
        var keys = response is null ? null : FindKeyInterface(interfaces)?.GenericTypeArguments;
        return (response, keys ?? Type.EmptyTypes);
    }

    private RequestInfo(Type requestType, string? basePath, (Type? Response, Type[] Keys) contract)
    {
        ResponseType = contract.Response ??
            throw new ArgumentException($"{nameof(requestType)} must implement IRequest<T>", nameof(requestType));
        BasePath = basePath ?? string.Empty;
        RequestType = requestType;
        KeyTypes = contract.Keys;
        IsKeyRequest = KeyTypes.Length != 0;
        KeysCount = IsKeyRequest ? KeyTypes.Length : null;

        var route = GetRoute(requestType, basePath, KeyTypes.Length);
        Tag = route.Tag;
        PluralizedTag = route.PluralizedTag;
        Version = route.Version;
        Suffix = route.Suffix;
        Pattern = route.Pattern;
        PatternWithTypesOfRoutParams = IsKeyRequest
            ? MapKeyTypesInPattern(Pattern, KeyTypes) : Pattern;
        Description = GetDescription(requestType);
        MethodType = GetHttpMethod(requestType);
        if (typeof(IStreamRequest).IsAssignableFrom(requestType))
        {
            if (typeof(IFileRequest).IsAssignableFrom(requestType))
                throw new NotSupportedException($"{requestType.Name} cannot implement both IStreamRequest and IFileRequest.");
            if (MethodType is not (MethodType.Post or MethodType.PostCreate or MethodType.Put))
                throw new NotSupportedException($"{requestType.Name} requires HTTP POST or PUT for streaming.");
        }
        ContentType = GetContentType(requestType);
        IsIgnored = GetIsIgnored(requestType);
        IsDisableAntiforgery = GetIsDisableAntiforgery(requestType);
        RateLimiterPolicyName = GetRateLimiterPolicyName(requestType);
    }

    internal Type[] KeyTypes { get; }

    private static string? GetRateLimiterPolicyName(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<EnableRateLimitingAttribute>();
        return attribute?.PolicyName;
    }

    private static bool GetIsDisableAntiforgery(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<DisableAntiforgeryAttribute>();
        return attribute is not null;
    }

    private static string? GetContentType(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<ResponseContentTypeAttribute>();
        return attribute?.ResponseContentType;
    }

    private static bool GetIsIgnored(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<IgnoreRequestAttribute>();
        return attribute != null;
    }

    private static string GetVersion(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<VersionAttribute>();
        var version = attribute?.Version;
        if (string.IsNullOrWhiteSpace(version))
        {
            version = "v1";
        }

        return version;
    }

    private static string? GetDescription(Type requestType)
    {
        var attribute = requestType.GetCustomAttribute<DescriptionAttribute>();
        return attribute?.Description;
    }

    public static string GetPattern(Type requestType, string? basePath = null, bool useRouteOptionsConstraintMap = false)
    {
        var keys = GetKeyRequestInterface(requestType)?.GenericTypeArguments ?? Type.EmptyTypes;
        var pattern = GetRoute(requestType, basePath, keys.Length).Pattern;
        return useRouteOptionsConstraintMap && keys.Length != 0
            ? MapKeyTypesInPattern(pattern, keys) : pattern;
    }

    private static (string Tag, string PluralizedTag, string Version, string? Suffix, string Pattern)
        GetRoute(Type requestType, string? basePath, int keyCount)
    {
        var customPattern = requestType.GetCustomAttribute<PatternAttribute>()?.Pattern;
        var suffixAttribute = requestType.GetCustomAttribute<SuffixAttribute>();
        if (customPattern is not null && suffixAttribute is not null)
            throw new Exception("Suffix can't be specified when a custom pattern is provided.");

        var parts = RemoveKeywordsAndSplitToKebab(requestType.Name).Split('-');
        var customTag = requestType.GetCustomAttribute<TagAttribute>()?.Tag;
        var tag = string.IsNullOrWhiteSpace(customTag) ? parts[0] : SplitPascalCaseToKebab(customTag);
        var pluralizedTag = string.IsNullOrWhiteSpace(customTag)
            ? SplitPascalCaseToKebab(Pluralizer.Pluralize(tag)) : tag;
        var version = GetVersion(requestType);
        var suffix = suffixAttribute is null ? GetSuffix(parts, pluralizedTag) : suffixAttribute.Suffix;

        if (customPattern is not null)
        {
            for (var i = 1; i <= keyCount; i++)
            {
                var placeholder = keyCount == 1 ? "{key}" : $"{{key{i}}}";
                if (!customPattern.Contains(placeholder))
                    throw new Exception($"Custom pattern must contain '{placeholder}'.");
            }

            return (tag, pluralizedTag, version, suffix, customPattern);
        }

        var path = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(basePath))
            path.Append(basePath.TrimEnd('/')).Append('/');
        path.Append(version).Append('/').Append(pluralizedTag);
        if (keyCount == 1)
        {
            path.Append("/{key}");
        }
        else
        {
            for (var i = 1; i <= keyCount; i++)
                path.Append("/{key").Append(i).Append('}');
        }
        if (!string.IsNullOrWhiteSpace(suffix))
            path.Append('/').Append(suffix);

        return (tag, pluralizedTag, version, suffix, path.ToString());
    }

    private static string MapKeyTypesInPattern(string pattern, Type[] keyTypes)
    {
        for (var i = 0; i < keyTypes.Length; i++)
        {
            var constraint = MapKeyTypeToRouteOptionsConstraint(keyTypes[i]);
            if (constraint.Length == 0) continue;
            var name = keyTypes.Length == 1 ? "key" : $"key{i + 1}";
            pattern = pattern.Replace($"{{{name}}}", $"{{{name}{constraint}}}");
        }

        return pattern;
    }

    private static string? GetSuffix(string[] parts, string pluralizedTag)
    {
        if (parts.Length < 2) return null;
        if (!pluralizedTag.Contains('-')) return string.Join("-", parts, 1, parts.Length - 1);

        var tag = pluralizedTag.Split('-');
        var skip = 1;
        if (tag.Length > 1 && tag.Length <= parts.Length &&
            parts.AsSpan(0, tag.Length - 1).SequenceEqual(tag.AsSpan(0, tag.Length - 1)))
        {
            var last = parts[tag.Length - 1];
            if (tag[^1] == last || tag[^1] == Pluralizer.Pluralize(last))
                skip = tag.Length;
        }

        return string.Join("-", parts, skip, parts.Length - skip);
    }

    private static readonly FrozenSet<Type> KeyRequestInterfaces = new HashSet<Type>
    {
        typeof(IKeyRequest<>),
        typeof(IKeyRequest<,>),
        typeof(IKeyRequest<,,>),
        typeof(IKeyRequest<,,,>),
        typeof(IKeyRequest<,,,,>),
        typeof(IKeyRequest<,,,,,>),
        typeof(IKeyRequest<,,,,,,>)
    }.ToFrozenSet();

    internal static Type? GetKeyRequestInterface(Type requestType) =>
        FindKeyInterface(requestType.GetInterfaces());

    private static Type? FindKeyInterface(Type[] interfaces) =>
        Array.Find(interfaces, static i =>
            i.IsGenericType && KeyRequestInterfaces.Contains(i.GetGenericTypeDefinition()));

    public static bool GetIsKeyRequest(Type requestType) => GetKeyRequestInterface(requestType) is not null;

    public static int GetKeysCount(Type requestType) =>
        GetKeyRequestInterface(requestType)?.GenericTypeArguments.Length ?? throw new Exception(
            $"Invalid number of generic arguments for type {requestType.Name}. Type must implement IKeyRequest<> interface.");

    public static Type[] GetKeysTypes(Type requestType)
    {
        return GetKeyRequestInterface(requestType)?.GenericTypeArguments ?? throw new Exception(
            $"Invalid generic arguments for type {requestType.Name}. Type must implement IKeyRequest<> interface.");
    }

    private static string RemoveKeywordsAndSplitToKebab(string name)
    {
        name = RemoveActionName(name);

        name = name switch
        {
            var s when s.EndsWith("command", StringComparison.OrdinalIgnoreCase) =>
                name.Substring(0, name.Length - "command".Length),
            var s when s.EndsWith("query", StringComparison.OrdinalIgnoreCase) =>
                name.Substring(0, name.Length - "query".Length),
            var s when s.EndsWith("request", StringComparison.OrdinalIgnoreCase) =>
                name.Substring(0, name.Length - "request".Length),
            _ => name
        };
        name = SplitPascalCaseToKebab(name);
        return name;
    }

    private static string SplitPascalCaseToKebab(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var builder = new StringBuilder();
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                    builder.Append('-');

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string RemoveActionName(string name)
    {
        foreach (var kvp in ActionNamesMaps)
        {
            if (name.StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                return name[kvp.Key.Length..];
        }

        return name;
    }

    public static MethodType GetHttpMethod(Type requestType)
    {
        var methodAttribute = requestType.GetCustomAttribute<MethodAttribute>();
        if (methodAttribute is not null)
        {
            return methodAttribute.MethodType;
        }

        var typeValue = typeof(IStreamRequest).IsAssignableFrom(requestType) ? MethodType.Post : MethodType.Get;
        foreach (var kvp in ActionNamesMaps)
        {
            if (requestType.Name.StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                typeValue = kvp.Value;
        }

        if (typeof(IFileRequest).IsAssignableFrom(requestType) && typeValue != MethodType.Post &&
            typeValue != MethodType.PostCreate)
        {
            return MethodType.Post;
        }

        return typeValue;
    }

    private static readonly FrozenDictionary<string, MethodType> ActionNamesMaps =
        new Dictionary<string, MethodType>(StringComparer.InvariantCultureIgnoreCase)
        {
            ["get"] = MethodType.Get,
            ["load"] = MethodType.Get,
            ["download"] = MethodType.Get,
            ["fetch"] = MethodType.Get,

            ["update"] = MethodType.Put,
            ["change"] = MethodType.Put,
            ["edit"] = MethodType.Put,
            ["modify"] = MethodType.Put,
            ["put"] = MethodType.Put,
            ["set"] = MethodType.Put,
            ["reset"] = MethodType.Put,

            ["post"] = MethodType.Post,
            ["import"] = MethodType.Post,
            ["upload"] = MethodType.Post,

            ["add"] = MethodType.PostCreate,
            ["create"] = MethodType.PostCreate,

            ["delete"] = MethodType.Delete,
            ["remove"] = MethodType.Delete,
            ["drop"] = MethodType.Delete
        }.ToFrozenDictionary(StringComparer.InvariantCultureIgnoreCase);

    public static Type GetResponseType(Type requestType) =>
        FindResponseType(requestType.GetInterfaces()) ??
        throw new ArgumentException($"{nameof(requestType)} must implement IRequest<T>", nameof(requestType));

    private static Type? FindResponseType(Type[] interfaces) =>
        Array.Find(interfaces, static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
            ?.GenericTypeArguments[0];

    // see https://github.com/dotnet/aspnetcore/blob/c5f8422073be4a98c9cf3f75c58f9a0d59fdf073/src/Http/Routing/src/RouteOptions.cs#L102
    private static readonly FrozenDictionary<Type, string> RouteOptionsConstraintMap = new Dictionary<Type, string>
    {
        // { typeof(string), "string" },
        { typeof(int), "int" },
        { typeof(long), "long" },
        { typeof(bool), "bool" },
        { typeof(DateTime), "datetime" },
        { typeof(DateTimeOffset), "datetime" },
        { typeof(decimal), "decimal" },
        { typeof(double), "double" },
        { typeof(float), "float" },
        { typeof(Guid), "guid" }
    }.ToFrozenDictionary();

    private static string MapKeyTypeToRouteOptionsConstraint(Type key)
    {
        if (key == typeof(string))
        {
            return string.Empty;
        }
        return RouteOptionsConstraintMap.TryGetValue(key, out var constraint) ? $":{constraint}" : throw new ArgumentException($"Unsupported key route options type {key.FullName}");
    }

}