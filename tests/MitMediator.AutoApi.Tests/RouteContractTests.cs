using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Tests;

public class RouteContractTests
{
    [Fact]
    public void RouteEncoder_FormatsNullAndSmallIntegers()
    {
        Assert.Equal("null", RouteValueEncoder.Encode(null));
        Assert.Equal("255", RouteValueEncoder.Encode(byte.MaxValue));
        Assert.Equal("-32768", RouteValueEncoder.Encode(short.MinValue));
    }

    [Pattern("items/{key}")]
    private sealed class GetItemQuery<T> : KeyRequest<T>, IRequest<string>;

    public static TheoryData<object, string> RouteValues => new()
    {
        { true, "True" },
        { Guid.Empty, "00000000-0000-0000-0000-000000000000" },
        { -123, "-123" },
        { long.MaxValue, "9223372036854775807" },
        { 1.25f, "1.25" },
        { -1.125d, "-1.125" },
        { 123.45m, "123.45" },
        { new DateTime(2026, 2, 1, 3, 4, 5, DateTimeKind.Utc), "2026-02-01T03%3A04%3A05.0000000Z" },
        { new DateTimeOffset(2026, 2, 1, 3, 4, 5, TimeSpan.FromHours(3)), "2026-02-01T03%3A04%3A05.0000000%2B03%3A00" },
        { "a/b %2F?#", "a%2Fb%20%252F%3F%23" }
    };

    [Theory]
    [MemberData(nameof(RouteValues))]
    public void ClientAndCreatedLocation_UseSameInvariantEscaping<T>(T value, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal(expected, RouteValueEncoder.Encode(value));
            using var services = new ServiceCollection().AddHttpClient().BuildServiceProvider();
            var mediator = new HttpMediator.HttpMediator(services, null);
            var url = mediator.GetRequestAbsoluteUrl<GetItemQuery<T>, string>(new() { Key = value });
            Assert.Equal("items/" + expected, url);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
