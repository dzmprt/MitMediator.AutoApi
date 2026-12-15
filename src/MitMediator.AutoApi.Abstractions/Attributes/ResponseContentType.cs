namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Custom response content type. Example "image/png".
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class ResponseContentTypeAttribute(string responseContentType) : Attribute
{
    /// <summary>
    /// Custom response content type. Example "image/png".
    /// </summary>
    public string ResponseContentType { get; } = responseContentType;
}