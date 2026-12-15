namespace MitMediator.AutoApi.Abstractions.Attributes;

/// <summary>
/// Add rate limiting. 
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class EnableRateLimitingAttribute : Attribute
{
    /// <summary>
    /// Constructor EnableRateLimitingAttribute.
    /// </summary>
    /// <param name="policyName">Rate limiter policy name.</param>
    public EnableRateLimitingAttribute(string policyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        PolicyName = policyName;
    }

    /// <summary>
    /// Rate limiting policy name.
    /// </summary>
    public string PolicyName { get; }
}