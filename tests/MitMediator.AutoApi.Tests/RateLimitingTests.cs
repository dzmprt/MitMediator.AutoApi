using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MitMediator.AutoApi.Abstractions.Attributes;

namespace MitMediator.AutoApi.Tests;

public class RateLimitingTests
{
    [Fact]
    public async Task UseAutoApi_EnforcesNamedPolicyOnlyOnAttributedEndpoint()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddOnlyMitMediator();
        builder.Services.AddTransient<IRequestHandler<GetLimitedQuery, int>, Handler<GetLimitedQuery>>();
        builder.Services.AddTransient<IRequestHandler<GetUnlimitedQuery, int>, Handler<GetUnlimitedQuery>>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter("OneRequest", limiter =>
            {
                limiter.PermitLimit = 1;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
            });
        });

        await using var app = builder.Build();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAutoApi("api", [typeof(GetLimitedQuery).Assembly]);
        await app.StartAsync();
        using var client = app.GetTestClient();

        using var first = await client.GetAsync("/rate-tests/limited");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await client.GetAsync("/rate-tests/limited");
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);

        using var unlimited = await client.GetAsync("/rate-tests/unlimited");
        Assert.Equal(HttpStatusCode.OK, unlimited.StatusCode);
    }

    private sealed class Handler<T> : IRequestHandler<T, int> where T : IRequest<int>
    {
        public ValueTask<int> HandleAsync(T request, CancellationToken cancellationToken) => new(42);
    }
}

[Pattern("rate-tests/limited")]
[Abstractions.Attributes.EnableRateLimiting("OneRequest")]
public sealed class GetLimitedQuery : IRequest<int>;

[Pattern("rate-tests/unlimited")]
public sealed class GetUnlimitedQuery : IRequest<int>;
