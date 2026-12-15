namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Custom endpoint description.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class DescriptionAttribute(string description) : Attribute
{
    /// <summary>
    /// Custom endpoint description.
    /// </summary>
    public string Description { get; } = description;
}