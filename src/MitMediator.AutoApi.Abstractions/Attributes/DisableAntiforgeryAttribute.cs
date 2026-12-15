namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Disable antiforgery check.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class DisableAntiforgeryAttribute : Attribute;