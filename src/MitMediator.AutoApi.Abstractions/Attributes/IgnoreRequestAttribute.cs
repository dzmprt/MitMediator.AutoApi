namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Ignore request.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class IgnoreRequestAttribute : Attribute;