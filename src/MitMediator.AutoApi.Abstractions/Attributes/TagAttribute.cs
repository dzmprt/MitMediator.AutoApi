namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Custom main tag. Example "book" in "api/books/action".
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class TagAttribute(string tag) : Attribute
{
    /// <summary>
    /// Custom main tag. Example "book" in "api/books/action".
    /// </summary>
    public string Tag { get; } = tag;
}