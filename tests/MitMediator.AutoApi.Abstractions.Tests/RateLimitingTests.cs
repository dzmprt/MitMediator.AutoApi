using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Abstractions.Tests;

public class RateLimitingTests
{
    [Fact]
    public void Attribute_RejectsNullPolicyName()
    {
        Assert.Throws<ArgumentNullException>("policyName", () => new EnableRateLimitingAttribute(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Attribute_RejectsEmptyOrWhitespacePolicyName(string policyName)
    {
        Assert.Throws<ArgumentException>("policyName", () => new EnableRateLimitingAttribute(policyName));
    }

    [Theory]
    [InlineData(typeof(GetBookQuery), "ReadBooks")]
    [InlineData(typeof(CreateBookCommand), "WriteBooks")]
    [InlineData(typeof(GetAuthorQuery), null)]
    public void RequestInfo_ReadsPolicyNameOnlyWhenSpecified(Type requestType, string? expected)
    {
        var info = new RequestInfo(requestType);

        Assert.Equal(expected, info.RateLimiterPolicyName);
    }

    [EnableRateLimiting("ReadBooks")]
    private sealed class GetBookQuery : IRequest<int>;

    [EnableRateLimiting("WriteBooks")]
    private struct CreateBookCommand : IRequest<int>;

    private sealed class GetAuthorQuery : IRequest<int>;
}
